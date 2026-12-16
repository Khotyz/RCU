using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using Microsoft.Win32.SafeHandles;
using RedControlUtility.Models;
using RedControlUtility.Services.Adlx;

namespace RedControlUtility.Services;

public static class CliService
{
    private static readonly string[] Flags = { "--get-sensors", "--profile", "--list-profiles", "--set-tuning", "--diagnose" };

    private const int StdOutput = -11;
    private const int StdError = -12;
    private const uint GenericWrite = 0x40000000;
    private const uint ShareWrite = 2;
    private const uint OpenExisting = 3;

    [DllImport("kernel32.dll")] private static extern IntPtr GetStdHandle(int id);
    [DllImport("kernel32.dll")] private static extern uint GetFileType(IntPtr handle);
    [DllImport("kernel32.dll")] private static extern bool AttachConsole(int pid);
    [DllImport("kernel32.dll")] private static extern bool SetStdHandle(int id, IntPtr handle);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CreateFile(string name, uint access, uint share, IntPtr security, uint disposition, uint flags, IntPtr template);

    private static TextWriter _out = TextWriter.Null;
    private static TextWriter _err = TextWriter.Null;

    public static bool IsCli(string[] args) => args.Any(a => Flags.Contains(a, StringComparer.OrdinalIgnoreCase));

    public static async Task<int> RunAsync(string[] args)
    {
        _out = Open(StdOutput);
        _err = Open(StdError);
        try
        {
            if (Has(args, "--get-sensors")) return await GetSensorsAsync();
            if (Has(args, "--list-profiles")) return ListProfiles();
            if (Has(args, "--diagnose")) return Diagnose();
            if (Has(args, "--profile")) return await SwitchAsync(ValueOf(args, "--profile"));
            if (Has(args, "--set-tuning")) return SetTuning(ValueOf(args, "--set-tuning"));
            return 2;
        }
        catch (Exception ex)
        {
            _err.WriteLine(ex.Message);
            LogService.Error($"CLI: {ex.Message}");
            return 1;
        }
        finally
        {
            _out.Flush();
            _err.Flush();
        }
    }

    private static bool Has(string[] args, string flag) => args.Any(a => string.Equals(a, flag, StringComparison.OrdinalIgnoreCase));

    private static string? ValueOf(string[] args, string flag)
    {
        int i = Array.FindIndex(args, a => string.Equals(a, flag, StringComparison.OrdinalIgnoreCase));
        return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
    }

    private static TextWriter Open(int id)
    {
        try
        {
            IntPtr h = GetStdHandle(id);
            bool valid = h != IntPtr.Zero && h != new IntPtr(-1) && GetFileType(h) != 0;
            if (!valid)
            {
                AttachConsole(-1);
                h = CreateFile("CONOUT$", GenericWrite, ShareWrite, IntPtr.Zero, OpenExisting, 0, IntPtr.Zero);
                if (h == IntPtr.Zero || h == new IntPtr(-1)) return TextWriter.Null;
                SetStdHandle(id, h);
            }

            var stream = new FileStream(new SafeFileHandle(h, false), FileAccess.Write, 1, false);
            return new StreamWriter(stream, new UTF8Encoding(false)) { AutoFlush = true };
        }
        catch
        {
            return TextWriter.Null;
        }
    }

    private static readonly JsonSerializerOptions Pretty = new() { WriteIndented = true };

    private static async Task<int> GetSensorsAsync()
    {
        var snap = App.Hardware.ReadMetrics();
        if (snap.Valid)
        {
            await Task.Delay(300);
            var next = App.Hardware.ReadMetrics();
            if (next.Valid) snap = next;
        }

        bool ok = snap.Valid;
        var data = new Dictionary<string, object?>
        {
            ["usage_pct"] = ok ? snap.GpuUsage : null,
            ["clock_mhz"] = ok ? snap.GpuClockMhz : null,
            ["vram_clock_mhz"] = ok ? snap.VramClockMhz : null,
            ["temp_c"] = ok ? snap.TempEdgeC : null,
            ["hotspot_c"] = ok ? snap.TempHotspotC : null,
            ["memory_temp_c"] = ok ? snap.TempMemoryC : null,
            ["power_w"] = ok ? snap.BoardPowerW ?? snap.PowerW : null,
            ["fan_rpm"] = ok ? snap.FanRpm : null,
            ["fan_pct"] = ok ? snap.FanDutyPercent : null,
            ["vram_used_mb"] = ok ? snap.VramUsedMb : null,
            ["vram_total_mb"] = App.Hardware.CurrentGpu.VramMb > 0 ? App.Hardware.CurrentGpu.VramMb : null,
            ["voltage_mv"] = ok ? snap.VoltageMv : null
        };
        _out.WriteLine(JsonSerializer.Serialize(data, Pretty));
        return 0;
    }

    private static int ListProfiles()
    {
        var list = App.Library.List().Select(e => new Dictionary<string, object?>
        {
            ["id"] = e.Active ? "active" : e.Id,
            ["name"] = e.Profile.ProfileName,
            ["architecture"] = e.Profile.Architecture.ToString(),
            ["gpuModel"] = e.Profile.GpuModel,
            ["appCount"] = e.Profile.Apps.Count,
            ["active"] = e.Active
        }).ToList();
        _out.WriteLine(JsonSerializer.Serialize(list, Pretty));
        return 0;
    }

    private static int Diagnose()
    {
        _out.WriteLine(App.Hardware.BuildDiagnostics());
        return 0;
    }

    private static async Task<int> SwitchAsync(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            _err.WriteLine("--profile needs a profile name.");
            return 2;
        }

        var entry = App.Library.List().FirstOrDefault(e => string.Equals(e.Profile.ProfileName.Trim(), name.Trim(), StringComparison.CurrentCultureIgnoreCase));
        if (entry == null)
        {
            _err.WriteLine($"Profile '{name}' was not found.");
            return 3;
        }

        var now = App.Hardware.CurrentGpu.Architecture;
        var arch = entry.Profile.Architecture;
        if (arch != GpuArchitecture.Unknown && now != GpuArchitecture.Unknown && arch != now)
        {
            _err.WriteLine($"Profile '{entry.Profile.ProfileName}' was made for {arch.DisplayName()} and this GPU is {now.DisplayName()}.");
            return 4;
        }

        string profileName = entry.Profile.ProfileName;
        var report = entry.Active ? App.ApplyProfile(entry.Profile, "profile switch") : await App.SwitchProfileAsync(entry.Id);
        bool ok = report.Items.Count == 0 || report.AllOk;
        _out.WriteLine(JsonSerializer.Serialize(new Dictionary<string, object?> { ["profile"] = profileName, ["ok"] = ok, ["summary"] = report.Summary }, Pretty));
        return ok ? 0 : 1;
    }

    private static int SetTuning(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            _err.WriteLine("--set-tuning needs a JSON string.");
            return 2;
        }

        TuningSettings? tuning;
        try
        {
            tuning = JsonSerializer.Deserialize<TuningSettings>(json, Json.Options);
        }
        catch (JsonException ex)
        {
            _err.WriteLine($"Invalid tuning JSON: {ex.Message}");
            return 2;
        }

        if (tuning == null || !tuning.HasValues())
        {
            _err.WriteLine("The tuning JSON has no values to apply.");
            return 2;
        }

        var report = App.Hardware.ApplyTuning(tuning, "cli");
        bool ok = report.AllOk;
        var items = report.Items.Select(i => new Dictionary<string, object?> { ["feature"] = i.Feature, ["ok"] = i.Result.Succeeded(), ["result"] = i.Result.Describe() }).ToList();
        _out.WriteLine(JsonSerializer.Serialize(new Dictionary<string, object?> { ["ok"] = ok, ["summary"] = report.Summary, ["items"] = items }, Pretty));
        return ok ? 0 : 1;
    }
}
