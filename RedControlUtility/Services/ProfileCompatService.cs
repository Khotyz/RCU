using RedControlUtility.Models;

namespace RedControlUtility.Services;

public static class ProfileCompatService
{
    public static List<string> Adapt(UtilityProfile p, GpuInfo gpu, IReadOnlyList<string> localDisplayKeys)
    {
        var skipped = new List<string>();
        bool sameModel = !string.IsNullOrWhiteSpace(p.GpuModel) && string.Equals(p.GpuModel.Trim(), gpu.Name.Trim(), StringComparison.OrdinalIgnoreCase);

        var t = p.Tuning;
        if (!sameModel)
        {
            if (t.GpuMinMhz != null) { t.GpuMinMhz = null; Add(skipped, "Tuning.GpuMin"); }
            if (t.GpuMaxMhz != null) { t.GpuMaxMhz = null; Add(skipped, "Tuning.GpuMax"); }
            if (t.VoltageMv != null) { t.VoltageMv = null; Add(skipped, "Tuning.Voltage"); }
            if (t.VramMaxMhz != null) { t.VramMaxMhz = null; Add(skipped, "Tuning.VramClock"); }
            if (t.VramTiming != null) { t.VramTiming = null; Add(skipped, "Tuning.VramTiming"); }
            if (t.VfStates is { Count: > 0 }) { t.VfStates = null; Add(skipped, "Tuning.Voltage"); }
            if (t.FanMinRpm != null) { t.FanMinRpm = null; Add(skipped, "Tuning.FanMinRpm"); }
            if (t.FanTargetRpm != null) { t.FanTargetRpm = null; Add(skipped, "Tuning.FanTargetRpm"); }
        }

        if (gpu.Architecture != GpuArchitecture.Unknown && gpu.Architecture < GpuArchitecture.Rdna2)
        {
            bool had = StripFsr(p.Graphics) | StripFsr(p.GlobalGame.Graphics);
            foreach (var a in p.Apps) had |= StripFsr(a.Graphics);
            if (had) Add(skipped, "Feature.Fsr");
        }

        RemapDisplays(p, localDisplayKeys);

        p.GpuModel = gpu.Name;
        p.Architecture = gpu.Architecture;
        return skipped;
    }

    private static void RemapDisplays(UtilityProfile p, IReadOnlyList<string> local)
    {
        if (local.Count == 0 || p.Displays.Count == 0) return;
        var result = new Dictionary<string, DisplaySettings>();
        var free = local.Where(k => !p.Displays.ContainsKey(k)).ToList();
        foreach (var (key, value) in p.Displays)
        {
            if (local.Contains(key)) result[key] = value;
            else if (free.Count > 0)
            {
                result[free[0]] = value;
                free.RemoveAt(0);
            }
        }
        p.Displays = result;
    }

    private static bool StripFsr(GraphicsSettings g)
    {
        bool had = g.Fsr != null || g.FsrFg != null;
        g.Fsr = null;
        g.FsrFg = null;
        return had;
    }

    private static void Add(List<string> skipped, string key)
    {
        if (!skipped.Contains(key)) skipped.Add(key);
    }
}
