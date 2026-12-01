using RedControlUtility.Models;
using static RedControlUtility.UiHelper;

namespace RedControlUtility.Services;

public static class TuningDiff
{
    private sealed record Field(string Key, string Unit, int Tolerance, Func<TuningSettings, int?> Get);

    private static readonly Field[] Fields =
    {
        new("Diff.MinClock", "MHz", 1, s => s.GpuMinMhz),
        new("Diff.MaxClock", "MHz", 1, s => s.GpuMaxMhz),
        new("Diff.Voltage", "mV", 1, s => s.VoltageMv),
        new("Diff.Power", "%", 0, s => s.PowerLimitPercent),
        new("Diff.VramClock", "MHz", 1, s => s.VramMaxMhz),
        new("Diff.FanMin", "RPM", 50, s => s.FanMinRpm),
        new("Diff.FanTarget", "RPM", 50, s => s.FanTargetRpm)
    };

    private static string OnOff(bool v) => L(v ? "Common.On" : "Common.Off");

    public static string Describe(TuningSettings before, TuningSettings after, TuningSettings requested)
    {
        var parts = new List<string>();
        foreach (var f in Fields)
        {
            int? want = f.Get(requested), b = f.Get(before), a = f.Get(after);
            if (a == null) continue;
            bool moved = b != null && Math.Abs(a.Value - b.Value) > f.Tolerance;
            bool clamped = want != null && Math.Abs(a.Value - want.Value) > f.Tolerance;
            if (!moved && !clamped) continue;
            string text = b != null && moved ? $"{L(f.Key)}: {b} → {a} {f.Unit}" : $"{L(f.Key)}: {a} {f.Unit}";
            if (clamped) text += $" ({L("Diff.Asked", want!.Value)})";
            parts.Add(text);
        }

        if (requested.ZeroRpm != null && after.ZeroRpm != null && before.ZeroRpm != after.ZeroRpm)
            parts.Add($"{L("Diff.ZeroRpm")}: {OnOff(before.ZeroRpm == true)} → {OnOff(after.ZeroRpm == true)}");

        if (requested.FanCurve is { Count: > 0 } && CurveDiffers(before.FanCurve, after.FanCurve))
            parts.Add($"{L("Diff.FanCurve")}: {L("Diff.Updated")}");

        int states = StatesChanged(before.VfStates, after.VfStates);
        if (requested.VfStates is { Count: > 0 } && states > 0)
            parts.Add($"{L("Diff.States")}: {L("Diff.PointsChanged", states)}");

        return string.Join(" · ", parts);
    }

    public static string DriftNames(TuningSettings saved, TuningSettings current)
    {
        var names = new List<string>();
        foreach (var f in Fields)
        {
            int? want = f.Get(saved), have = f.Get(current);
            if (want != null && have != null && Math.Abs(want.Value - have.Value) > f.Tolerance) names.Add(L(f.Key));
        }

        if (saved.ZeroRpm != null && current.ZeroRpm != null && saved.ZeroRpm != current.ZeroRpm) names.Add(L("Diff.ZeroRpm"));
        if (saved.VramTiming != null && current.VramTiming != null && saved.VramTiming != current.VramTiming) names.Add(L("Diff.VramTiming"));
        if (CurveDiffers(saved.FanCurve, current.FanCurve)) names.Add(L("Diff.FanCurve"));
        if (StatesChanged(saved.VfStates, current.VfStates) > 0) names.Add(L("Diff.States"));
        return names.Count == 0 ? L("Diff.Tuning") : string.Join(", ", names);
    }

    private static bool CurveDiffers(List<FanCurvePoint>? a, List<FanCurvePoint>? b)
    {
        if (a is not { Count: > 0 } || b is not { Count: > 0 }) return false;
        if (a.Count != b.Count) return true;
        for (int i = 0; i < a.Count; i++)
        {
            if (Math.Abs(a[i].TemperatureC - b[i].TemperatureC) > 1 || Math.Abs(a[i].FanSpeedPercent - b[i].FanSpeedPercent) > 1) return true;
        }

        return false;
    }

    private static int StatesChanged(List<VfCurvePoint>? a, List<VfCurvePoint>? b)
    {
        if (a is not { Count: > 0 } || b is not { Count: > 0 }) return 0;
        int n = Math.Min(a.Count, b.Count), changed = Math.Abs(a.Count - b.Count);
        for (int i = 0; i < n; i++)
        {
            if (Math.Abs(a[i].FrequencyMHz - b[i].FrequencyMHz) > 1 || Math.Abs(a[i].VoltageMv - b[i].VoltageMv) > 1) changed++;
        }

        return changed;
    }
}
