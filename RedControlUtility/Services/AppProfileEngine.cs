using System.Diagnostics;
using RedControlUtility.Models;
using RedControlUtility.Services.Adl;

namespace RedControlUtility.Services;

public sealed class AppProfileEngine : IDisposable
{
    private readonly HardwareService _hardware;
    private readonly Func<IEnumerable<AppProfile>> _profiles;
    private readonly Func<AppProfile>? _global;
    private Timer? _timer;
    private readonly object _lock = new();
    private bool _busy;

    private AppProfile? _active;
    private GraphicsSettings? _restoreGraphics;
    private TuningSettings? _restoreTuning;
    private bool? _restoreFsr;
    private (int Index, DisplaySettings Settings)? _restoreDisplay;
    private int _restoreRefresh;
    private readonly HashSet<uint> _family = new();
    private DateTime _activatedAt = DateTime.UtcNow;
    private DateTime _lastMatch = DateTime.UtcNow;
    private static readonly TimeSpan LauncherGrace = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan LauncherMaxLife = TimeSpan.FromSeconds(30);

    public AppProfile? Active => _active;

    public ApplyReport LastReport { get; private set; } = new();

    public event Action<AppProfile?>? ActiveChanged;

    private const int HistoryCapacity = 5;
    private readonly Queue<(DateTime Time, string Name, string Summary)> _history = new();

    public IReadOnlyList<(DateTime Time, string Name, string Summary)> History
    {
        get
        {
            lock (_history) return _history.Reverse().ToList();
        }
    }

    private void RecordActivation(AppProfile profile)
    {
        string summary;
        try
        {
            var items = ProfileSummary.Build(profile, _hardware.Caps.Graphics,
                _hardware.CurrentGpu.Architecture.SupportsFsr4() && (_hardware.Caps.Graphics.Fsr || DriverFsrService.IsSupported()));
            string on = UiHelper.L("Common.On");
            summary = string.Join(", ", items.Where(i => i.On).Select(i => i.Value == on ? i.Name : $"{i.Name} {i.Value}"));
        }
        catch
        {
            summary = string.Empty;
        }

        lock (_history)
        {
            _history.Enqueue((DateTime.Now, string.IsNullOrWhiteSpace(profile.Name) ? profile.ExeName : profile.Name, summary.Length > 0 ? summary : "-"));
            while (_history.Count > HistoryCapacity) _history.Dequeue();
        }
    }

    public AppProfileEngine(HardwareService hardware, Func<IEnumerable<AppProfile>> profiles, Func<AppProfile>? global = null)
    {
        _global = global;
        _hardware = hardware;
        _profiles = profiles;
    }

    public bool IsRunning => _timer != null;

    public void Start()
    {
        Stop();
        _timer = new Timer(_ => Tick(), null, 500, 1000);
    }

    public void Stop()
    {
        _timer?.Dispose();
        _timer = null;
        lock (_lock)
        {
            if (_active != null) Deactivate();
        }
    }

    private void Tick()
    {
        if (_busy) return;
        lock (_lock)
        {
            _busy = true;
            try
            {
                var candidates = _profiles().Where(x => x.Enabled && !string.IsNullOrEmpty(x.ExeName)).ToList();
                if (candidates.Count == 0 && _active == null) return;
                var names = new string[candidates.Count];
                for (int i = 0; i < names.Length; i++) names[i] = Path.GetFileNameWithoutExtension(candidates[i].ExeName);
                var snap = ProcessListService.Snapshot();
                var matches = new List<int>();
                for (int i = 0; i < names.Length; i++)
                {
                    foreach (var s in snap)
                    {
                        if (string.Equals(s.Name, names[i], StringComparison.OrdinalIgnoreCase))
                        {
                            matches.Add(i);
                            break;
                        }
                    }
                }

                AppProfile? match = null;
                string? matchName = null;
                if (matches.Count > 0)
                {
                    int pick = matches[0];
                    if (matches.Count > 1)
                    {
                        uint fg = ProcessListService.ForegroundPid();
                        string? fgName = null;
                        foreach (var s in snap)
                            if (s.Pid == fg) { fgName = s.Name; break; }

                        int byFg = fgName == null ? -1 : matches.FirstOrDefault(i => string.Equals(names[i], fgName, StringComparison.OrdinalIgnoreCase), -1);
                        if (byFg >= 0) pick = byFg;
                        else if (_active != null)
                        {
                            int cur = matches.FirstOrDefault(i => ReferenceEquals(candidates[i], _active), -1);
                            if (cur >= 0) pick = cur;
                        }
                    }

                    match = candidates[pick];
                    matchName = names[pick];
                }

                bool same = match != null && _active != null &&
                            (ReferenceEquals(match, _active) || string.Equals(match.ExecutablePath, _active.ExecutablePath, StringComparison.OrdinalIgnoreCase));
                if (same)
                {
                    _lastMatch = DateTime.UtcNow;
                    TrackFamily(snap, matchName);
                    return;
                }

                if (_active != null && match == null)
                {
                    if (TrackFamily(snap, null)) return;
                    if (_lastMatch - _activatedAt < LauncherMaxLife && DateTime.UtcNow - _lastMatch < LauncherGrace) return;
                }

                if (_active != null) Deactivate();

                if (match != null)
                {
                    Activate(match);
                    _activatedAt = DateTime.UtcNow;
                    _lastMatch = _activatedAt;
                    _family.Clear();
                                TrackFamily(snap, matchName);
                }
            }
            catch (Exception ex)
            {
                LogService.Error($"AppProfileEngine: {ex.Message}");
            }
            finally
            {
                _busy = false;
            }
        }
    }

    private bool TrackFamily(List<(uint Pid, uint Parent, string Name)> snap, string? exeName)
    {
        if (exeName != null)
        {
            foreach (var s in snap)
                if (string.Equals(s.Name, exeName, StringComparison.OrdinalIgnoreCase)) _family.Add(s.Pid);
        }

        bool grew = true;
        for (int pass = 0; grew && pass < 8; pass++)
        {
            grew = false;
            foreach (var s in snap)
            {
                if (s.Pid != 0 && !_family.Contains(s.Pid) && _family.Contains(s.Parent))
                {
                    _family.Add(s.Pid);
                    grew = true;
                }
            }
        }

        var alive = new HashSet<uint>();
        foreach (var s in snap) alive.Add(s.Pid);
        _family.RemoveWhere(p => !alive.Contains(p));
        return _family.Count > 0;
    }

    private static void RunCommand(string? command, string profileName, string phase)
    {
        if (string.IsNullOrWhiteSpace(command)) return;
        try
        {
            string text = command.Trim();
            string file, args = string.Empty;
            if (text.StartsWith('"'))
            {
                int end = text.IndexOf('"', 1);
                if (end < 0) return;
                file = text.Substring(1, end - 1);
                args = text.Substring(end + 1).Trim();
            }
            else
            {
                int sp = text.IndexOf(' ');
                file = sp < 0 ? text : text.Substring(0, sp);
                args = sp < 0 ? string.Empty : text.Substring(sp + 1).Trim();
            }

            if (!File.Exists(file))
            {
                LogService.Error($"Command {phase} '{profileName}': file not found: {file}");
                return;
            }

            var psi = new ProcessStartInfo(file, args)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                WorkingDirectory = Path.GetDirectoryName(file) ?? string.Empty
            };
            using var p = Process.Start(psi);
            LogService.Info($"Command {phase} '{profileName}': started {Path.GetFileName(file)}");
        }
        catch (Exception ex)
        {
            LogService.Error($"Command {phase} '{profileName}': {ex.Message}");
        }
    }

    private void Activate(AppProfile profile)
    {
        LogService.Info($"Per-app profile: activating '{profile.Name}' ({profile.ExeName})");
        FsrCompatService.WarmUp();

        var src = profile.UseGlobal && _global != null ? _global() : profile;
        var gfx = src.Graphics;

        _restoreFsr = null;
        if (gfx.Fsr == true && FsrCompatService.Evaluate(profile).NativeCurrent)
        {
            LogService.Info($"Profile '{profile.Name}': native FSR already current, driver swap skipped");
            gfx = gfx.Clone();
            gfx.Fsr = null;
        }

        if (gfx.Fsr != null)
        {
            bool fsrGpu = _hardware.CurrentGpu.Architecture.SupportsFsr4();
            if (fsrGpu && !_hardware.Caps.Graphics.Fsr && DriverFsrService.IsSupported())
            {
                _restoreFsr = DriverFsrService.Get();
                var fr = DriverFsrService.Set(gfx.Fsr.Value);
                LogService.Info($"Profile '{profile.Name}' (driver FSR): {(fr.Ok ? "ok" : "failed")} - {fr.Message}");
                if (!fr.Ok) _restoreFsr = null;
            }

            if (!fsrGpu || !_hardware.Caps.Graphics.Fsr)
            {
                gfx = gfx.Clone();
                gfx.Fsr = null;
            }
        }

        var current = _hardware.ReadGraphics();
        _restoreGraphics = current.Mask(gfx);
        _restoreTuning = null;
        var report = new ApplyReport();

        if (!gfx.IsEmpty)
        {
            var r = _hardware.ApplyGraphics(gfx);
            LogService.Info($"Profile '{profile.Name}' (graphics): {r.Summary}");
            foreach (var item in r.Items) report.Add(item.Feature, item.Result);
        }
        else
        {
            LogService.Info($"Profile '{profile.Name}': no graphics option configured.");
        }

        if (src.PowerLimitPercent != null && _hardware.Caps.Tuning.AnyTuning)
        {
            var cur = _hardware.ReadTuning();
            _restoreTuning = new TuningSettings { PowerLimitPercent = cur.PowerLimitPercent };
            var t = new TuningSettings { PowerLimitPercent = src.PowerLimitPercent };
            var rt = _hardware.ApplyTuning(t, "app profile");
            LogService.Info($"Profile '{profile.Name}' (tuning): {rt.Summary}");
            foreach (var item in rt.Items) report.Add(item.Feature, item.Result);
        }

        ApplyGameDisplay(src.Display, profile.Name, report);

        LastReport = report;
        _active = profile;
        ShaderCacheSessionService.Begin(profile.ExeName);
        RunCommand(profile.RunOnStart, profile.Name, "start");
        RecordActivation(profile);
        ActiveChanged?.Invoke(profile);
    }

    private void Deactivate()
    {
        var profile = _active;
        LogService.Info($"Per-app profile: ending '{profile?.Name}'");

        {
            if (_restoreGraphics != null && !_restoreGraphics.IsEmpty)
            {
                var r = _hardware.ApplyGraphics(_restoreGraphics);
                LogService.Info($"Restore graphics: {r.Summary}");
            }

            if (_restoreTuning != null)
            {
                var r = _hardware.ApplyTuning(_restoreTuning, "app restore");
                LogService.Info($"Restore tuning: {r.Summary}");
            }

            if (_restoreFsr != null)
            {
                var r = DriverFsrService.Set(_restoreFsr.Value);
                LogService.Info($"Restore driver FSR: {(r.Ok ? "ok" : "failed")} - {r.Message}");
            }

            RestoreGameDisplay();
        }

        if (profile != null) RunCommand(profile.RunOnExit, profile.Name, "exit");
        ShaderCacheSessionService.End(profile?.ExeName);
        _active = null;
        _family.Clear();
        _restoreGraphics = null;
        _restoreTuning = null;
        _restoreFsr = null;
        ActiveChanged?.Invoke(null);
    }

    private void ApplyGameDisplay(GameDisplaySettings? d, string name, ApplyReport report)
    {
        _restoreDisplay = null;
        _restoreRefresh = 0;
        if (d == null || d.IsEmpty) return;
        try
        {
            DisplayPersistenceService.Paused = true;
            var displays = _hardware.ReadDisplays(false, true);
            if (displays.Count > 0)
            {
                var info = displays[0];
                var caps = info.Caps;
                var want = new DisplaySettings();
                var back = new DisplaySettings();
                if (d.Temperature != null && caps.Temperature)
                {
                    want.Temperature = caps.TemperatureRange.IsValid ? caps.TemperatureRange.Clamp(d.Temperature.Value) : d.Temperature;
                    back.Temperature = info.Current.Temperature;
                }

                if (d.GpuScaling != null && caps.GpuScaling)
                {
                    want.GpuScaling = d.GpuScaling;
                    back.GpuScaling = info.Current.GpuScaling;
                }

                if (d.Vsr != null && caps.Vsr)
                {
                    want.Vsr = d.Vsr;
                    back.Vsr = info.Current.Vsr;
                }

                if (want.Temperature != null || want.GpuScaling != null || want.Vsr != null)
                {
                    _restoreDisplay = (info.Index, back);
                    var r = _hardware.ApplyDisplay(info.Index, want);
                    LogService.Info($"Profile '{name}' (display): {r.Summary}");
                    foreach (var item in r.Items) report.Add(item.Feature, item.Result);
                }
            }

            if (d.RefreshRate is > 0)
            {
                int before = DisplayModeService.CurrentRefresh();
                if (before > 0 && before != d.RefreshRate.Value && DisplayModeService.SetRefresh(d.RefreshRate.Value)) _restoreRefresh = before;
            }
        }
        catch (Exception ex)
        {
            LogService.Error($"Profile '{name}' (display): {ex.Message}");
        }
        finally
        {
            if (_restoreDisplay == null && _restoreRefresh == 0) DisplayPersistenceService.Paused = false;
        }
    }

    private void RestoreGameDisplay()
    {
        try
        {
            if (_restoreDisplay is { } rd)
            {
                var r = _hardware.ApplyDisplay(rd.Index, rd.Settings);
                LogService.Info($"Restore display: {r.Summary}");
            }

            if (_restoreRefresh > 0) DisplayModeService.SetRefresh(_restoreRefresh);
        }
        catch (Exception ex)
        {
            LogService.Error($"Restore display: {ex.Message}");
        }
        finally
        {
            _restoreDisplay = null;
            _restoreRefresh = 0;
            DisplayPersistenceService.Paused = false;
        }
    }

    public ApplyReport ApplyNow(AppProfile profile)
    {
        lock (_lock)
        {
            try
            {
                if (_active != null) Deactivate();
                Activate(profile);
            }
            catch (Exception ex)
            {
                LogService.Error($"Apply profile now: {ex.Message}");
            }

            return LastReport;
        }
    }

    public void ActivateNow(AppProfile profile)
    {
        lock (_lock)
        {
            if (_active != null) Deactivate();
            Activate(profile);
        }
    }

    public void DeactivateNow()
    {
        lock (_lock)
        {
            if (_active != null) Deactivate();
        }
    }

    public void Dispose() => Stop();
}
