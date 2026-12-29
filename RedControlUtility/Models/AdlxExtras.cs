namespace RedControlUtility.Models;

public sealed class AdlxExtras
{
    public static readonly string[] PresetIds = { "PowerSaver", "Quiet", "Balanced", "Turbo", "Rage" };

    public List<string> Presets { get; } = new();
    public string CurrentPreset { get; set; } = string.Empty;

    public bool VideoSuperResolution { get; set; }
    public bool VideoSuperResolutionOn { get; set; }

    public bool VideoUpscale { get; set; }
    public bool VideoUpscaleOn { get; set; }
    public int SharpnessMin { get; set; }
    public int SharpnessMax { get; set; }
    public int Sharpness { get; set; }


    public bool Vgm { get; set; }
    public List<string> VgmOptions { get; } = new();
    public int VgmCurrent { get; set; } = -1;

    public bool SmartShiftMax { get; set; }
    public bool SmartShiftAuto { get; set; } = true;
    public int SmartShiftMin { get; set; }
    public int SmartShiftHigh { get; set; }
    public int SmartShiftBias { get; set; }

    public bool SmartShiftEco { get; set; }
    public bool SmartShiftEcoOn { get; set; }

    public bool AutoUndervolt { get; set; }
    public bool AutoOverclockGpu { get; set; }
    public bool AutoOverclockVram { get; set; }

    public bool VariBright { get; set; }
    public bool VariBrightOn { get; set; }
    public int VariBrightLevel { get; set; } = -1;

    public bool AnyAuto => AutoUndervolt || AutoOverclockGpu || AutoOverclockVram;
    public bool AnyPower => SmartShiftMax || SmartShiftEco || VariBright;
    public bool AnyTuning => Presets.Count > 0 || Vgm || AnyAuto || AnyPower;
    public bool AnyVideo => VideoSuperResolution || VideoUpscale;
}
