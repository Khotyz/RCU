using System.Globalization;
using System.Text;
using RedControlUtility.Models;

namespace RedControlUtility.Services;

public sealed record AppliesEntry(DateTime Time, string Operation, string Diff, string Result);

public static class AppliesLogService
{
    private const int MaxBytes = 256 * 1024;
    private const int KeepLines = 800;
    private static readonly object Gate = new();

    public static void Record(string operation, string diff, string result)
    {
        try
        {
            string line = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} | {Clean(operation)} | {Clean(diff)} | {Clean(result)}";
            lock (Gate)
            {
                File.AppendAllText(AppPaths.AppliesLog, line + Environment.NewLine, new UTF8Encoding(false));
                var info = new FileInfo(AppPaths.AppliesLog);
                if (info.Exists && info.Length > MaxBytes)
                {
                    var lines = File.ReadAllLines(AppPaths.AppliesLog);
                    File.WriteAllLines(AppPaths.AppliesLog, lines.Skip(Math.Max(0, lines.Length - KeepLines)), new UTF8Encoding(false));
                }
            }
        }
        catch (Exception ex)
        {
            LogService.Warn($"Applies log: {ex.Message}");
        }
    }

    public static void RecordApply(string operation, TuningSettings requested, ApplyReport report)
    {
        string result = report.Empty ? "nothing" : report.AllOk ? "ok" : report.AnyOk ? "partial" : "failed";
        Record(operation, Describe(requested), result);
    }

    public static void RecordReset(string operation, bool ok, string detail)
    {
        Record(operation, "factory", ok ? "ok" : $"failed {detail}");
    }

    public static string Describe(TuningSettings t)
    {
        var parts = new List<string>();
        void Add(string name, int? v, string unit)
        {
            if (v != null) parts.Add($"{name}={v}{unit}");
        }

        Add("min", t.GpuMinMhz, "MHz");
        Add("max", t.GpuMaxMhz, "MHz");
        Add("v", t.VoltageMv, "mV");
        Add("pl", t.PowerLimitPercent, "%");
        Add("vram", t.VramMaxMhz, "MHz");
        Add("fanmin", t.FanMinRpm, "rpm");
        Add("fantarget", t.FanTargetRpm, "rpm");
        if (t.VramTiming != null) parts.Add($"timing={t.VramTiming}");
        if (t.ZeroRpm != null) parts.Add($"zerorpm={(t.ZeroRpm == true ? "on" : "off")}");
        if (t.FanCurve is { Count: > 0 }) parts.Add($"fancurve={t.FanCurve.Count}pts");
        if (t.VfStates is { Count: > 0 }) parts.Add($"vfstates={t.VfStates.Count}");
        return parts.Count == 0 ? "none" : string.Join(" ", parts);
    }

    public static List<AppliesEntry> ReadAll()
    {
        var list = new List<AppliesEntry>();
        try
        {
            if (!File.Exists(AppPaths.AppliesLog)) return list;
            string[] lines;
            lock (Gate) lines = File.ReadAllLines(AppPaths.AppliesLog);
            foreach (string line in lines)
            {
                var p = line.Split(" | ");
                if (p.Length < 4) continue;
                if (!DateTime.TryParseExact(p[0], "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var t)) continue;
                list.Add(new AppliesEntry(t, p[1], p[2], p[3]));
            }
        }
        catch (Exception ex)
        {
            LogService.Warn($"Applies log read: {ex.Message}");
        }

        return list;
    }

    public static string[] ReadLastLines(int count)
    {
        try
        {
            if (!File.Exists(AppPaths.AppliesLog)) return Array.Empty<string>();
            string[] lines;
            lock (Gate) lines = File.ReadAllLines(AppPaths.AppliesLog);
            return lines.Where(l => l.Length > 0).Reverse().Take(count).ToArray();
        }
        catch
        {
            return Array.Empty<string>();
        }
    }

    public static AppliesEntry? ActiveAt(DateTime time, List<AppliesEntry>? entries = null)
    {
        entries ??= ReadAll();
        for (int i = entries.Count - 1; i >= 0; i--)
        {
            var e = entries[i];
            if (e.Time > time) continue;
            if (e.Result.StartsWith("failed", StringComparison.OrdinalIgnoreCase) || e.Result == "nothing") continue;
            return e;
        }

        return null;
    }

    private static string Clean(string s) => (s ?? string.Empty).Replace('\r', ' ').Replace('\n', ' ').Replace(" | ", " / ");
}
