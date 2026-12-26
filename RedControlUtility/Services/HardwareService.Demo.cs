using RedControlUtility.Models;
using RedControlUtility.Services.Adlx;

namespace RedControlUtility.Services;

public sealed partial class HardwareService
{
    private bool _demo;
    private readonly DateTime _demoStart = DateTime.UtcNow;

    private static bool DemoRequested() => Environment.GetEnvironmentVariable("RCU_DEMO") == "1";

    private void LoadDemo()
    {
        _demo = true;
        var gpu = new GpuInfo
        {
            Name = "AMD Radeon RX 9070 XT",
            DeviceId = "7550",
            RevisionId = "C0",
            SubSystemId = "0E3A",
            SubSystemVendorId = "1002",
            Architecture = GpuArchitecture.Rdna4,
            ChipName = "Navi 48",
            VramMb = 16304,
            VramType = "GDDR6",
            IsDiscrete = true,
            DriverVersion = "32.0.22010.2001",
            BiosVersion = "113-D7140100-101",
            FromAdlx = true
        };
        CurrentGpu = gpu;
        _gpus.Add(gpu);
        _adlxTuning = DemoTuningCaps();
        Caps = new GpuCapabilities
        {
            AdlxAvailable = true,
            MetricsAvailable = true,
            SamSupported = true,
            SamEnabled = true,
            Graphics = DemoGraphicsCaps(),
            Tuning = _adlxTuning
        };
        InitReport = "demo";
    }

    private static TuningCapabilities DemoTuningCaps() => new()
    {
        GfxMode = GfxTuningMode.MinMaxVoltage,
        MinFreqRange = new AdlxRange(500, 2900, 1),
        MaxFreqRange = new AdlxRange(1800, 3400, 1),
        VoltageRange = new AdlxRange(700, 1200, 1),
        DefaultMinFreq = 500,
        DefaultMaxFreq = 3000,
        DefaultVoltage = 1100,
        PowerSupported = true,
        PowerRange = new AdlxRange(-30, 10, 1),
        PowerDefault = 0,
        FanSupported = true,
        FanPointCount = 5,
        FanMinRpmRange = new AdlxRange(0, 2500, 10),
        FanTargetRpmRange = new AdlxRange(500, 3500, 10),
        FanSpeedRange = new AdlxRange(0, 100, 1),
        FanTempRange = new AdlxRange(25, 100, 1),
        ZeroRpmSupported = true,
        VramSupported = true,
        VramFreqSupported = true,
        VramFreqRange = new AdlxRange(2000, 2700, 1),
        VramTimingSupported = true,
        VramTimings = new List<AdlxMemoryTiming> { AdlxMemoryTiming.Default, AdlxMemoryTiming.FastTiming, AdlxMemoryTiming.FastTimingLevel2 },
        AtFactoryKnown = true,
        IsAtFactory = true
    };

    private static GraphicsCapabilities DemoGraphicsCaps() => new()
    {
        AntiLag = true,
        Afmf = true,
        Fsr = true,
        Chill = true,
        ChillRange = new AdlxRange(30, 300, 1),
        Frtc = true,
        FrtcRange = new AdlxRange(30, 300, 1),
        ImageSharpening = true,
        ImageSharpeningRange = new AdlxRange(0, 100, 1),
        Rsr = true,
        RsrRange = new AdlxRange(0, 100, 1),
        EnhancedSync = true,
        Boost = true,
        BoostRange = new AdlxRange(50, 100, 1),
        VSync = true,
        AnisotropicFiltering = true,
        Tessellation = true,
        ResetShaderCache = true,
        AntiAliasing = true,
        Mlaa = true,
        TripleBuffer = true,
        SurfaceFormatOpt = true
    };

    private MetricsSnapshot DemoMetrics()
    {
        double t = (DateTime.UtcNow - _demoStart).TotalSeconds;
        double w = Math.Sin(t / 4.0);
        double v = Math.Sin(t / 9.0 + 1);
        return new MetricsSnapshot
        {
            Valid = true,
            Timestamp = DateTime.Now,
            GpuUsage = Math.Round(72 + 22 * w),
            GpuClockMhz = (int)(2950 + 90 * w),
            VramClockMhz = 2518,
            TempEdgeC = Math.Round(62 + 4 * w),
            TempHotspotC = Math.Round(74 + 5 * w),
            TempMemoryC = Math.Round(66 + 2 * v),
            PowerW = Math.Round(225 + 25 * w),
            BoardPowerW = Math.Round(262 + 25 * w),
            FanRpm = (int)(1500 + 140 * w),
            FanDutyPercent = (int)(48 + 6 * w),
            VramUsedMb = (int)(9600 + 400 * v),
            VoltageMv = (int)(1075 + 25 * w)
        };
    }

    private static TuningSettings DemoTuning() => new()
    {
        GpuMinMhz = 500,
        GpuMaxMhz = 3000,
        VoltageMv = 1100,
        PowerLimitPercent = 0,
        VramMaxMhz = 2518,
        VramTiming = AdlxMemoryTiming.Default,
        ZeroRpm = true,
        FanCurve = new List<FanCurvePoint>
        {
            new() { TemperatureC = 40, FanSpeedPercent = 0 },
            new() { TemperatureC = 55, FanSpeedPercent = 30 },
            new() { TemperatureC = 70, FanSpeedPercent = 50 },
            new() { TemperatureC = 80, FanSpeedPercent = 70 },
            new() { TemperatureC = 90, FanSpeedPercent = 100 }
        }
    };

    private static GraphicsSettings DemoGraphics() => new()
    {
        AntiLag = true,
        Afmf = false,
        Fsr = true,
        Chill = false,
        ChillMinFps = 60,
        ChillMaxFps = 144,
        Frtc = true,
        FrtcFps = 144,
        ImageSharpening = true,
        ImageSharpeningLevel = 50,
        Rsr = false,
        RsrSharpness = 80,
        EnhancedSync = false,
        Boost = false,
        BoostResolution = 80,
        VSyncMode = (int)AdlxVSyncMode.OffUnlessAppSpecifies,
        AnisotropicFiltering = false,
        AnisotropicLevel = 16,
        TessellationMode = (int)AdlxTessellationMode.AmdOptimized,
        TessellationLevel = 64,
        Mlaa = false,
        TripleBuffer = false,
        SurfaceFormatOpt = true
    };

    private static AdlxExtras DemoExtras()
    {
        var e = new AdlxExtras { CurrentPreset = "Balanced", VideoSuperResolution = true, VideoSuperResolutionOn = true, VideoUpscale = true, VideoUpscaleOn = true, SharpnessMin = 0, SharpnessMax = 100, Sharpness = 60 };
        e.Presets.AddRange(new[] { "Quiet", "Balanced", "Turbo" });
        e.Sam = true;
        e.SamOn = true;
        return e;
    }

    private List<DisplayInfo> DemoDisplays()
    {
        var list = new List<DisplayInfo>
        {
            new()
            {
                Index = 0,
                Name = "Demo Monitor",
                UniqueId = 1,
                NativeWidth = 2560,
                NativeHeight = 1440,
                RefreshRate = 165,
                Caps = new DisplayCapabilities
                {
                    FreeSync = true,
                    FreeSyncColorAccuracy = true,
                    FreeSyncMinHz = 48,
                    FreeSyncMaxHz = 165,
                    Vsr = true,
                    GpuScaling = true,
                    IntegerScaling = true,
                    ScalingMode = true,
                    Hue = true,
                    HueRange = new AdlxRange(-30, 30, 1),
                    Saturation = true,
                    SaturationRange = new AdlxRange(0, 200, 1),
                    Brightness = true,
                    BrightnessRange = new AdlxRange(-100, 100, 1),
                    Contrast = true,
                    ContrastRange = new AdlxRange(0, 200, 1),
                    Temperature = true,
                    TemperatureRange = new AdlxRange(3000, 10000, 100)
                },
                Current = new DisplaySettings
                {
                    FreeSync = true,
                    FreeSyncColorAccuracy = false,
                    Vsr = false,
                    GpuScaling = false,
                    IntegerScaling = false,
                    ScalingMode = 0,
                    Hue = 0,
                    Saturation = 100,
                    Brightness = 0,
                    Contrast = 100,
                    Temperature = 6500
                }
            }
        };
        _displayCache = list;
        return list;
    }
}
