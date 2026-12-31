using RedControlUtility.Services.Adlx;

namespace RedControlUtility.Models;

public enum ApplyMode
{
    Instant = 0,
    Manual = 1
}

public enum AppTheme
{
    Dark = 0,
    Light = 1,
    Dracula = 2,
    System = 3,
    CyberGreen = 4,
    CrimsonCarbon = 5,
    ArcCobalt = 6,
    Legacy = 7
}

public sealed class AppSettings
{
    public int Theme { get; set; }
    public string Language { get; set; } = string.Empty;
    public ApplyMode GraphicsApplyMode { get; set; } = ApplyMode.Manual;
    public bool ConfirmTuning { get; set; } = true;
    public bool LiveApplyUndervolt { get; set; }
    public bool KeepMinClockBelowMax { get; set; }
    public bool AdvancedMode { get; set; }
    public bool AutoRevertTuning { get; set; } = true;

    public bool MinimizeToTray { get; set; }
    public bool RecordSessions { get; set; }
    public bool NavPaneOpen { get; set; } = true;

    public bool OverheatWarn { get; set; }
    public int OverheatTempC { get; set; } = 80;
    public bool OverheatAlwaysOn { get; set; }
    public bool OverheatAuto { get; set; }
    public int OverheatSeconds { get; set; } = 10;

    public bool AutoResetOnInstability { get; set; } = true;
    public bool PerAppProfilesEnabled { get; set; } = true;
    public bool NotifyOnProfile { get; set; } = true;
    public bool AutoAdaptiveSync { get; set; } = true;

    private double _overlaySeconds = 3;

    public double OverlaySeconds { get => _overlaySeconds; set => _overlaySeconds = Math.Round(value); }

    public int OverlayCorner { get; set; }
    public bool OverlayHotkeyEnabled { get; set; }
    public uint OverlayHotkeyMods { get; set; } = 1;
    public uint OverlayHotkeyKey { get; set; } = 0x52;
    public bool MetricsHotkeyEnabled { get; set; }
    public uint MetricsHotkeyMods { get; set; } = 6;
    public uint MetricsHotkeyKey { get; set; } = 0x4F;
    public bool BatteryProfileEnabled { get; set; }
    public string BatteryProfileName { get; set; } = string.Empty;
    public bool AutoSyncGames { get; set; }
    public List<string> GameSyncIgnored { get; set; } = new();
    public bool ProfileHotkeyEnabled { get; set; }
    public uint ProfileHotkeyMods { get; set; } = 3;
    public uint ProfileHotkeyKey { get; set; } = 0x50;
    public int MetricsCorner { get; set; } = 1;
    public int MetricsItems { get; set; } = 0x3F;
    public int MetricsLayout { get; set; }
    public int MetricsColumns { get; set; } = 3;
    public int MetricsPreset { get; set; } = 6;
    public bool MetricsAutoOpen { get; set; }
    public int MetricsStyle { get; set; }
    public int MetricsCorners { get; set; }
    public int MetricsOpacity { get; set; } = 92;
    public int MetricsScale { get; set; } = 100;
    public string MetricsFont { get; set; } = "Segoe UI";
    public int MetricsFanUnit { get; set; }
    public bool MetricsHeat { get; set; }
    public bool StartWithWindows { get; set; }
    public bool StartMinimized { get; set; }
    public int SensorIntervalMs { get; set; } = 1000;
    public int WindowX { get; set; }
    public int WindowY { get; set; }
    public int WindowW { get; set; }
    public int WindowH { get; set; }
    public bool HideAdminNotice { get; set; }
    public bool TraceGroupAdded { get; set; }
    public string WhatsNewSeen { get; set; } = string.Empty;
    public bool CheckDriverUpdates { get; set; } = true;
    public string LastKnownDriverVersion { get; set; } = string.Empty;
    public string DismissedDriverVersion { get; set; } = string.Empty;
    public long HagsChangedUtc { get; set; }
    public long MpoChangedUtc { get; set; }

    public bool CheckForUpdates { get; set; } = true;
    public AdlxBackendKind Backend { get; set; } = AdlxBackendKind.Auto;
    public int GpuIndex { get; set; }
    public string GamesViewMode { get; set; } = "List";
}
