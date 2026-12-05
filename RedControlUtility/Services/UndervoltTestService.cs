using System.Text.Json;
using RedControlUtility.Models;
using RedControlUtility.Services.Adlx;

namespace RedControlUtility.Services;

public enum UvPhase
{
    Idle,
    Light,
    Heavy
}

public enum UvOutcome
{
    Stable,
    Unstable,
    Cancelled,
    Blocked,
    Failed
}

public sealed record UvProgress(UvPhase Phase, TimeSpan PhaseRemaining, TimeSpan TotalRemaining, double Percent, int OffsetMv);

public sealed record UvResult(UvOutcome Outcome, int OffsetMv, int Tdr, int Wheas, string Detail, TuningSettings? Tested);

public sealed class UndervoltTestService
{
    public static UndervoltTestService Shared { get; } = new();

    public static readonly TimeSpan IdleTime = TimeSpan.FromMinutes(10);
    public static readonly TimeSpan LightTime = TimeSpan.FromMinutes(5);
    public static readonly TimeSpan HeavyTime = TimeSpan.FromMinutes(5);
    private const int FirstStepMv = -25;
    private const int NextStepMv = -10;
    private const int LightDuty = 35;
    private const int HeavyDuty = 100;

    private readonly ManualResetEventSlim _done = new(true);
    private CancellationTokenSource? _cts;
    private volatile string? _instability;

    public bool IsRunning { get; private set; }
    public UvProgress? LastProgress { get; private set; }
    public UvResult? LastResult { get; private set; }

    public event Action<UvProgress>? Progress;
    public event Action<UvResult>? Finished;

    public static bool NotifyInstability(string what)
    {
        if (!Shared.IsRunning) return false;
        Shared._instability = what;
        LogService.Warn($"Undervolt test: instability reported ({what}).");
        return true;
    }

    public void Cancel()
    {
        try { _cts?.Cancel(); } catch { }
    }

    public bool CancelAndWait(int milliseconds)
    {
        Cancel();
        return _done.Wait(milliseconds);
    }

    public static int? TakeInterrupted()
    {
        try
        {
            if (Shared.IsRunning || !File.Exists(AppPaths.UvTestFile)) return null;
            using var doc = JsonDocument.Parse(File.ReadAllText(AppPaths.UvTestFile));
            int offset = doc.RootElement.TryGetProperty("OffsetMv", out var o) ? o.GetInt32() : 0;
            File.Delete(AppPaths.UvTestFile);
            AppliesLogService.Record("undervolt test", $"{offset} mV", "interrupted");
            return offset;
        }
        catch (Exception ex)
        {
            LogService.Warn($"Undervolt test marker: {ex.Message}");
            return null;
        }
    }

    public static (TuningSettings? Test, int Offset, string Error) BuildTest(TuningSettings before)
    {
        var caps = App.Hardware.Caps.Tuning;
        var baseline = App.Hardware.TuningBaseline;

        if (caps.GfxMode == GfxTuningMode.MinMaxVoltage && caps.VoltageRange.IsValid)
        {
            int def = caps.DefaultVoltage ?? baseline?.VoltageMv ?? before.VoltageMv ?? caps.VoltageRange.Max;
            int cur = before.VoltageMv ?? def;
            int curOffset = cur - def;
            int offset = curOffset < 0 ? curOffset + NextStepMv : FirstStepMv;
            int target = caps.VoltageRange.Clamp(def + offset);
            if (target >= cur) return (null, 0, UiHelper.L("Uv.AtLimit"));
            var test = new TuningSettings { GpuMinMhz = before.GpuMinMhz, GpuMaxMhz = before.GpuMaxMhz, VoltageMv = target };
            return (test, target - def, string.Empty);
        }

        if (caps.GfxMode == GfxTuningMode.StateList && before.VfStates is { Count: > 0 } now && (baseline?.VfStates ?? before.VfStates) is { Count: > 0 } basis)
        {
            int n = Math.Min(now.Count, basis.Count);
            int curOffset = (int)Math.Round(Enumerable.Range(0, n).Average(i => now[i].VoltageMv - basis[i].VoltageMv));
            int offset = curOffset < 0 ? curOffset + NextStepMv : FirstStepMv;
            var states = basis.Select(p =>
            {
                var c = p.Clone();
                int v = p.VoltageMv + offset;
                c.VoltageMv = caps.StateVoltageRange.IsValid ? caps.StateVoltageRange.Clamp(v) : v;
                return c;
            }).ToList();
            bool lower = Enumerable.Range(0, Math.Min(n, states.Count)).Any(i => states[i].VoltageMv < now[i].VoltageMv);
            if (!lower) return (null, 0, UiHelper.L("Uv.AtLimit"));
            return (new TuningSettings { VfStates = states }, offset, string.Empty);
        }

        return (null, 0, UiHelper.L("Uv.NotAvailable"));
    }

    public async Task<UvResult> RunAsync()
    {
        if (IsRunning) return new UvResult(UvOutcome.Blocked, 0, 0, 0, UiHelper.L("Uv.AlreadyRunning"), null);
        if (App.SafeMode || App.ArchMismatchPending || App.RecoveredFromCrash)
            return Done(new UvResult(UvOutcome.Blocked, 0, 0, 0, UiHelper.L("Uv.Blocked"), null));
        if (!App.Hardware.Caps.Tuning.AnyTuning)
            return Done(new UvResult(UvOutcome.Blocked, 0, 0, 0, UiHelper.L("Uv.NotAvailable"), null));
        if (!App.Stability.Running) App.Stability.Start();

        IsRunning = true;
        _done.Reset();
        _instability = null;
        _cts = new CancellationTokenSource();
        var ct = _cts.Token;
        using var load = new GpuLoadService();
        TuningSettings? before = null;
        TuningSettings? test = null;
        int offset = 0;
        bool applied = false;
        DateTime startUtc = DateTime.UtcNow;
        UvResult result;

        bool flagged = false;
        try
        {
            before = await Task.Run(() => App.Hardware.ReadTuning(), ct).ConfigureAwait(false);
            var plan = BuildTest(before);
            if (plan.Test == null)
            {
                result = new UvResult(UvOutcome.Blocked, 0, 0, 0, plan.Error, null);
            }
            else
            {
                test = plan.Test;
                offset = plan.Offset;
                try { File.WriteAllText(AppPaths.PendingFlag, DateTime.Now.ToString("o")); flagged = true; } catch { }
                try { File.WriteAllText(AppPaths.UvTestFile, JsonSerializer.Serialize(new { OffsetMv = offset, StartedUtc = DateTime.UtcNow })); } catch { }

                startUtc = DateTime.UtcNow;
                UiHelper.LastTuningApplyUtc = DateTime.UtcNow;
                var report = await Task.Run(() => App.Hardware.ApplyTuning(test, "undervolt test")).ConfigureAwait(false);
                UiHelper.LastTuningApplyUtc = DateTime.UtcNow;
                applied = true;
                result = report.AnyOk
                    ? await RunPhasesAsync(load, offset, startUtc, test, ct).ConfigureAwait(false)
                    : new UvResult(UvOutcome.Failed, offset, 0, 0, report.Summary, test);
            }
        }
        catch (OperationCanceledException)
        {
            result = new UvResult(UvOutcome.Cancelled, offset, 0, 0, UiHelper.L("Uv.Cancelled"), test);
        }
        catch (Exception ex)
        {
            LogService.Error($"Undervolt test: {ex.Message}");
            result = new UvResult(UvOutcome.Failed, offset, 0, 0, ex.Message, test);
        }
        finally
        {
            load.Stop();
        }

        if (applied && before != null) result = await RevertAsync(before, result).ConfigureAwait(false);
        if (flagged)
        {
            try { File.Delete(AppPaths.PendingFlag); } catch { }
            try { File.Delete(AppPaths.UvTestFile); } catch { }
            AppliesLogService.Record("undervolt test", $"{offset} mV", $"{result.Outcome.ToString().ToLowerInvariant()}, tdr {result.Tdr}, whea {result.Wheas}");
        }

        IsRunning = false;
        _cts?.Dispose();
        _cts = null;
        _done.Set();
        return Done(result);
    }

    private UvResult Done(UvResult result)
    {
        LastResult = result;
        Finished?.Invoke(result);
        if (result.Outcome is UvOutcome.Stable or UvOutcome.Unstable)
        {
            string text = result.Outcome == UvOutcome.Stable ? UiHelper.L("Uv.Short.Stable", result.OffsetMv) : UiHelper.L("Uv.Short.Unstable", result.OffsetMv);
            bool ok = result.Outcome == UvOutcome.Stable;
            App.MainWindowInstance?.DispatcherQueue.TryEnqueue(() =>
            {
                try
                {
                    OverlayService.Shared.Show(UiHelper.L("Uv.Title"), new List<OverlayItem> { new(UiHelper.L("Uv.Title"), text, ok) }, Math.Max(8, App.Settings.Current.OverlaySeconds), App.Settings.Current.OverlayCorner);
                }
                catch (Exception ex)
                {
                    LogService.Error($"Undervolt overlay: {ex.Message}");
                }
            });
        }

        return result;
    }

    private async Task<UvResult> RunPhasesAsync(GpuLoadService load, int offset, DateTime startUtc, TuningSettings test, CancellationToken ct)
    {
        var total = IdleTime + LightTime + HeavyTime;
        var started = DateTime.UtcNow;
        DateTime nextCheck = started.AddSeconds(20);
        string loadNote = string.Empty;
        bool loadStarted = false;
        StabilityCounts counts = new(0, 0);

        while (true)
        {
            ct.ThrowIfCancellationRequested();
            var elapsed = DateTime.UtcNow - started;
            if (elapsed >= total) break;

            UvPhase phase;
            TimeSpan phaseEnd;
            if (elapsed < IdleTime)
            {
                phase = UvPhase.Idle;
                phaseEnd = IdleTime;
            }
            else if (elapsed < IdleTime + LightTime)
            {
                phase = UvPhase.Light;
                phaseEnd = IdleTime + LightTime;
            }
            else
            {
                phase = UvPhase.Heavy;
                phaseEnd = total;
            }

            if (phase != UvPhase.Idle)
            {
                int duty = phase == UvPhase.Light ? LightDuty : HeavyDuty;
                if (!loadStarted)
                {
                    loadStarted = true;
                    if (!load.Start(duty)) loadNote = load.Error;
                }
                else if (load.Running) load.SetDuty(duty);
            }

            var progress = new UvProgress(phase, phaseEnd - elapsed, total - elapsed, Math.Clamp(elapsed.TotalSeconds / total.TotalSeconds * 100, 0, 100), offset);
            LastProgress = progress;
            Progress?.Invoke(progress);

            if (_instability != null || DateTime.UtcNow >= nextCheck)
            {
                nextCheck = DateTime.UtcNow.AddSeconds(20);
                counts = await Task.Run(() => TdrHistoryService.CountSince(startUtc)).ConfigureAwait(false);
                if (_instability != null || counts.Tdr > 0 || counts.Wheas > 0) return Unstable(offset, counts, test);
            }

            await Task.Delay(1000, ct).ConfigureAwait(false);
        }

        load.Stop();
        counts = await Task.Run(() => TdrHistoryService.CountSince(startUtc)).ConfigureAwait(false);
        if (_instability != null || counts.Tdr > 0 || counts.Wheas > 0) return Unstable(offset, counts, test);

        int next = offset + NextStepMv;
        string detail = UiHelper.L("Uv.ResultStable", offset, counts.Tdr, counts.Wheas, next);
        if (loadNote.Length > 0) detail += " " + UiHelper.L("Uv.NoLoad", loadNote);
        return new UvResult(UvOutcome.Stable, offset, counts.Tdr, counts.Wheas, detail, test);
    }

    private UvResult Unstable(int offset, StabilityCounts counts, TuningSettings test)
    {
        string detail = UiHelper.L("Uv.ResultUnstable", offset, counts.Tdr, counts.Wheas);
        return new UvResult(UvOutcome.Unstable, offset, counts.Tdr, counts.Wheas, detail, test);
    }

    private static async Task<UvResult> RevertAsync(TuningSettings before, UvResult result)
    {
        try
        {
            UiHelper.LastTuningApplyUtc = DateTime.UtcNow;
            var back = await Task.Run(() => App.Hardware.ApplyTuning(before, "undervolt test revert")).ConfigureAwait(false);
            UiHelper.LastTuningApplyUtc = DateTime.UtcNow;
            LogService.Info($"Undervolt test reverted: {back.Summary}");
            if (!back.AnyOk)
            {
                var reset = await Task.Run(() => App.Hardware.ResetTuningToFactory()).ConfigureAwait(false);
                LogService.Warn($"Undervolt test revert fallback to factory: {reset.Describe()}");
                return result with { Detail = result.Detail + " " + UiHelper.L("Uv.RevertFallback") };
            }
        }
        catch (Exception ex)
        {
            LogService.Error($"Undervolt test revert: {ex.Message}");
        }

        return result;
    }
}
