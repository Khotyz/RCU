using System.Diagnostics;
using Microsoft.Win32;

namespace RedControlUtility.Services;

public enum SystemSettingKind
{
    Hags,
    Mpo
}

public enum SystemWriteResult
{
    Ok,
    NeedsAdmin,
    Unavailable,
    Failed
}

public sealed record SystemSettingState(bool Available, bool On, bool Configured, bool RebootPending);

public static class GraphicsSystemService
{
    private const string GraphicsDriversKey = @"SYSTEM\CurrentControlSet\Control\GraphicsDrivers";
    private const string DwmKey = @"SOFTWARE\Microsoft\Windows\Dwm";
    private const string HagsValue = "HwSchMode";
    private const string MpoValue = "OverlayTestMode";
    private const int HagsOn = 2;
    private const int HagsOff = 1;
    private const int MpoDisabled = 5;
    private const int HagsMinBuild = 19041;

    public static SystemSettingState Read(SystemSettingKind kind)
    {
        try
        {
            bool pending = IsPending(kind);
            if (kind == SystemSettingKind.Hags)
            {
                if (Environment.OSVersion.Version.Build < HagsMinBuild) return new SystemSettingState(false, false, false, false);
                using var key = Registry.LocalMachine.OpenSubKey(GraphicsDriversKey);
                if (key == null) return new SystemSettingState(false, false, false, false);
                object? raw = key.GetValue(HagsValue);
                return new SystemSettingState(true, raw is int v && v == HagsOn, raw is int, pending);
            }

            using var dwm = Registry.LocalMachine.OpenSubKey(DwmKey);
            if (dwm == null) return new SystemSettingState(false, false, false, false);
            object? mpo = dwm.GetValue(MpoValue);
            return new SystemSettingState(true, mpo is int m && m == MpoDisabled, mpo is int, pending);
        }
        catch (Exception ex)
        {
            LogService.Warn($"System setting {kind}: {ex.Message}");
            return new SystemSettingState(false, false, false, false);
        }
    }

    public static SystemWriteResult Write(SystemSettingKind kind, bool on)
    {
        if (!ProcessElevation.IsElevated()) return SystemWriteResult.NeedsAdmin;
        if (!Read(kind).Available) return SystemWriteResult.Unavailable;
        try
        {
            if (kind == SystemSettingKind.Hags)
            {
                using var key = Registry.LocalMachine.CreateSubKey(GraphicsDriversKey, true);
                key.SetValue(HagsValue, on ? HagsOn : HagsOff, RegistryValueKind.DWord);
            }
            else
            {
                using var key = Registry.LocalMachine.CreateSubKey(DwmKey, true);
                if (on) key.SetValue(MpoValue, MpoDisabled, RegistryValueKind.DWord);
                else key.DeleteValue(MpoValue, false);
            }

            MarkChanged(kind);
            AppliesLogService.Record(kind == SystemSettingKind.Hags ? "hags" : "mpo", on ? "on" : "off", "ok, reboot required");
            return SystemWriteResult.Ok;
        }
        catch (UnauthorizedAccessException)
        {
            return SystemWriteResult.NeedsAdmin;
        }
        catch (System.Security.SecurityException)
        {
            return SystemWriteResult.NeedsAdmin;
        }
        catch (Exception ex)
        {
            LogService.Error($"System setting {kind} write: {ex.Message}");
            return SystemWriteResult.Failed;
        }
    }

    public static string Describe(SystemSettingKind kind)
    {
        var s = Read(kind);
        if (!s.Available) return UiHelper.L("System.Unavailable");
        string text;
        if (kind == SystemSettingKind.Hags)
            text = !s.Configured ? UiHelper.L("System.StateDefault") : s.On ? UiHelper.L("Common.On") : UiHelper.L("Common.Off");
        else
            text = s.On ? UiHelper.L("System.MpoDisabled") : UiHelper.L("System.MpoDefault");
        return s.RebootPending ? $"{text} ({UiHelper.L("System.RebootPending")})" : text;
    }

    public static string DiagnosticLine(SystemSettingKind kind)
    {
        var s = Read(kind);
        string name = kind == SystemSettingKind.Hags ? "HAGS" : "MPO";
        if (!s.Available) return $"{name}: not available on this Windows build";
        string value = kind == SystemSettingKind.Hags
            ? (s.Configured ? (s.On ? "on (HwSchMode=2)" : "off (HwSchMode set)") : "default (HwSchMode not set)")
            : (s.On ? "disabled (OverlayTestMode=5)" : "default (OverlayTestMode not set)");
        return s.RebootPending ? $"{name}: {value}, reboot required" : $"{name}: {value}";
    }

    public static void Restart()
    {
        try
        {
            Process.Start(new ProcessStartInfo("shutdown.exe", "/r /t 10") { UseShellExecute = false, CreateNoWindow = true });
        }
        catch (Exception ex)
        {
            LogService.Error($"Restart Windows: {ex.Message}");
        }
    }

    private static DateTime BootUtc() => DateTime.UtcNow - TimeSpan.FromMilliseconds(Environment.TickCount64);

    private static bool IsPending(SystemSettingKind kind)
    {
        long ticks = kind == SystemSettingKind.Hags ? App.Settings.Current.HagsChangedUtc : App.Settings.Current.MpoChangedUtc;
        return ticks > 0 && new DateTime(ticks, DateTimeKind.Utc) > BootUtc();
    }

    private static void MarkChanged(SystemSettingKind kind)
    {
        if (kind == SystemSettingKind.Hags) App.Settings.Current.HagsChangedUtc = DateTime.UtcNow.Ticks;
        else App.Settings.Current.MpoChangedUtc = DateTime.UtcNow.Ticks;
        App.Settings.Save();
    }
}
