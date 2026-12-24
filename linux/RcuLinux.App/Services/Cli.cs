using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using RedControlUtility.Models;
using RedControlUtility.Services;
using RedControlUtility.Services.Adlx;

namespace RedControlUtility.Linux.App.Services;

public static class Cli
{
    private static readonly string[] Commands = { "--get-sensors", "--list-profiles", "--profile", "--set-tuning", "--diagnose", "--launch", "--reset", "--version", "--help" };

    public static bool IsCommand(string[] args) => args.Length > 0 && Commands.Contains(args[0]);

    public static int Run(string[] args)
    {
        try
        {
            Backend.Settings.Load();
            string lang = Backend.Settings.Current.Language;
            UiHelper.Localization.LoadLanguage(string.IsNullOrWhiteSpace(lang) ? LocalizationService.DetectSystemLanguage() : lang);
            Backend.SelectGpu(Backend.Settings.Current.GpuIndex);
            Backend.Store.Load();
            return args[0] switch
            {
                "--version" => Print(typeof(Cli).Assembly.GetName().Version?.ToString(3) ?? "0.4.2"),
                "--help" => Help(),
                "--get-sensors" => Sensors(),
                "--list-profiles" => ListProfiles(),
                "--profile" => args.Length > 1 ? SwitchProfile(string.Join(' ', args.Skip(1))) : Fail("Missing profile name"),
                "--set-tuning" => args.Length > 1 ? SetTuning(args[1]) : Fail("Missing JSON"),
                "--reset" => ApplyResult(Backend.ResetAsync().GetAwaiter().GetResult()),
                "--diagnose" => Diagnose(),
                "--launch" => Launch(args.Skip(1).ToArray()),
                _ => Help()
            };
        }
        catch (Exception ex)
        {
            LogService.Error($"CLI: {ex}");
            return Fail(ex.Message);
        }
    }

    private static int Print(string text)
    {
        Console.Out.WriteLine(text);
        return 0;
    }

    private static int Fail(string text)
    {
        Console.Error.WriteLine(text);
        return 1;
    }

    private static int Help() => Print(
        "rcu                      open the app\n" +
        "rcu --get-sensors        print live sensor values as JSON\n" +
        "rcu --list-profiles      list profiles\n" +
        "rcu --profile <name>     activate a profile\n" +
        "rcu --set-tuning <json>  apply tuning values\n" +
        "rcu --reset              reset tuning to stock\n" +
        "rcu --diagnose           print a diagnostic report\n" +
        "rcu --launch <command>   run a command with the matching app profile (Steam: rcu --launch %command%)");

    private static int Sensors()
    {
        if (Backend.Gpu == null) return Fail(UiHelper.L("Linux.Gpu.None"));
        var m = Backend.Gpu.ReadMetrics();
        var data = new Dictionary<string, object?>
        {
            ["gpu"] = Backend.Gpu.Info.Name,
            ["usage"] = m.GpuUsage,
            ["clock"] = m.GpuClockMhz,
            ["vramClock"] = m.VramClockMhz,
            ["temperature"] = m.TempEdgeC,
            ["hotspot"] = m.TempHotspotC,
            ["memoryTemperature"] = m.TempMemoryC,
            ["power"] = m.PowerW,
            ["fanRpm"] = m.FanRpm,
            ["fanPercent"] = m.FanDutyPercent,
            ["vramUsedMb"] = m.VramUsedMb,
            ["voltage"] = m.VoltageMv
        };
        return Print(JsonSerializer.Serialize(data, new JsonSerializerOptions { WriteIndented = true, DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull }));
    }

    private static int ListProfiles()
    {
        foreach (var p in Backend.Store.List()) Console.Out.WriteLine((p.Active ? "* " : "  ") + p.Profile.ProfileName);
        return 0;
    }

    private static int SwitchProfile(string name)
    {
        var match = Backend.Store.List().FirstOrDefault(p => string.Equals(p.Profile.ProfileName, name, StringComparison.CurrentCultureIgnoreCase));
        if (match == null) return Fail($"Profile not found: {name}");
        if (match.Active && !match.Profile.Tuning.HasValues()) return Print("OK");
        var report = ProfileActions.ActivateAsync(match.Id).GetAwaiter().GetResult();
        return report == null ? Fail("Profile not found") : ApplyResult(report);
    }

    private static int SetTuning(string json)
    {
        TuningSettings? t;
        try { t = JsonSerializer.Deserialize<TuningSettings>(json, Json.Options); }
        catch (JsonException ex) { return Fail(ex.Message); }
        if (t == null || !t.HasValues()) return Fail("No values");
        var report = Backend.ApplyAsync(t).GetAwaiter().GetResult();
        if (report.AllOk)
        {
            Backend.Store.Current.Tuning = t;
            Backend.Store.SaveCurrent();
        }

        return ApplyResult(report);
    }

    private static int ApplyResult(ApplyReport report)
    {
        Console.Out.WriteLine(report.Detail.Length == 0 ? report.Summary : report.Detail);
        return report.AllOk ? 0 : 2;
    }

    private static int Diagnose()
    {
        Console.Out.WriteLine(Diagnostics.Report());
        return 0;
    }

    private static int Launch(string[] cmd)
    {
        if (cmd.Length == 0) return Fail("Missing command");
        var profile = FindProfile(cmd);
        var psi = new ProcessStartInfo(cmd[0]) { UseShellExecute = false };
        foreach (string a in cmd.Skip(1)) psi.ArgumentList.Add(a);
        if (profile != null)
        {
            foreach (var kv in profile.LaunchEnv) psi.Environment[kv.Key] = kv.Value;
            GameWatcher.RunCommand(profile.RunOnStart);
        }

        int? restore = null;
        if (profile?.PowerLimitPercent is int p && Backend.Caps.PowerSupported)
        {
            restore = Backend.Store.Current.Tuning.PowerLimitPercent ?? 0;
            Backend.ApplyAsync(new TuningSettings { PowerLimitPercent = p }, false).GetAwaiter().GetResult();
        }

        int code;
        try
        {
            using var proc = Process.Start(psi);
            if (proc == null) return Fail("Could not start the command");
            proc.WaitForExit();
            code = proc.ExitCode;
        }
        catch (Exception ex)
        {
            return Fail(ex.Message);
        }

        if (restore is int r) Backend.ApplyAsync(new TuningSettings { PowerLimitPercent = r }, false).GetAwaiter().GetResult();
        if (profile != null) GameWatcher.RunCommand(profile.RunOnExit);
        return code;
    }

    private static AppProfile? FindProfile(string[] cmd)
    {
        var names = new List<string>();
        foreach (string a in cmd)
        {
            int cut = Math.Max(a.LastIndexOf('/'), a.LastIndexOf('\\'));
            names.Add(cut >= 0 ? a[(cut + 1)..] : a);
        }

        return Backend.Store.Current.Apps.FirstOrDefault(a => a.Enabled && GameWatcher.Matches(a, names));
    }
}
