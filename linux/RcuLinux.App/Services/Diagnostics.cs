using System.Text;
using RedControlUtility.Services;

namespace RedControlUtility.Linux.App.Services;

public static class Diagnostics
{
    public static string Report()
    {
        var sb = new StringBuilder();
        sb.AppendLine("Red Control Utility " + (typeof(Diagnostics).Assembly.GetName().Version?.ToString(3) ?? string.Empty));
        sb.AppendLine("Kernel: " + (Sysfs.Read("/proc/sys/kernel/osrelease") ?? "?"));
        sb.AppendLine("Distribution: " + OsName());
        sb.AppendLine("Session: " + (Environment.GetEnvironmentVariable("XDG_SESSION_TYPE") ?? "?") + " / " + (Environment.GetEnvironmentVariable("XDG_CURRENT_DESKTOP") ?? "?"));
        sb.AppendLine("Boot parameters: " + (Sysfs.Read("/proc/cmdline") ?? "?"));
        sb.AppendLine("ppfeaturemask: " + (Sysfs.Read("/sys/module/amdgpu/parameters/ppfeaturemask") ?? "?"));
        sb.AppendLine("Helper socket: " + HelperPaths.Socket + (File.Exists(HelperPaths.Socket) ? " (present)" : " (missing)"));
        sb.AppendLine("Helper status: " + (Backend.HelperOnline ? "online" : Backend.LastHelperError));
        var gpus = AmdGpu.Discover();
        sb.AppendLine("GPUs: " + gpus.Count);
        foreach (var g in gpus)
        {
            sb.AppendLine($"- {g.Card}: {g.Info.Name} ({g.Info.Architecture})");
            sb.AppendLine($"  device: {g.DevicePath}");
            sb.AppendLine($"  hwmon: {g.HwmonPath ?? "none"}");
            sb.AppendLine($"  pp_od_clk_voltage: {(File.Exists(g.OdFile) ? "present" : "missing")}");
            sb.AppendLine($"  fan_curve: {g.FanCurveFile ?? "none"}");
            sb.AppendLine($"  zero rpm: {g.ZeroRpmFile ?? "none"}");
            var c = g.ReadCapabilities();
            sb.AppendLine($"  clocks: {c.GfxMode}, min {c.MinFreqRange.Min}-{c.MinFreqRange.Max}, max {c.MaxFreqRange.Min}-{c.MaxFreqRange.Max}, offset {c.VoltageRange.Min}..{c.VoltageRange.Max}");
            sb.AppendLine($"  vram: {c.VramFreqSupported} {c.VramFreqRange.Min}-{c.VramFreqRange.Max}; power: {c.PowerSupported} {c.PowerRange.Min}..{c.PowerRange.Max}; fan: {c.FanSupported} points {c.FanPointCount}");
        }

        return sb.ToString();
    }

    private static string OsName()
    {
        string? text = Sysfs.Read("/etc/os-release");
        if (text == null) return "?";
        foreach (string line in text.Split('\n'))
        {
            if (line.StartsWith("PRETTY_NAME=", StringComparison.Ordinal)) return line[12..].Trim('"');
        }

        return "?";
    }
}
