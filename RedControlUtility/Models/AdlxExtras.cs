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

    public bool Sam { get; set; }
    public bool SamOn { get; set; }

    public bool Vgm { get; set; }
    public List<string> VgmOptions { get; } = new();
    public int VgmCurrent { get; set; } = -1;

    public bool AnyTuning => Presets.Count > 0 || Sam || Vgm;
    public bool AnyVideo => VideoSuperResolution || VideoUpscale;
}
