namespace RedControlUtility.Linux.App.Services;

public sealed record MesaOption(string Id, string LabelKey, string TipKey, string Variable, string Value);

public static class MesaOptions
{
    public const string FrameLimitVariable = "DXVK_FRAME_RATE";

    public static readonly MesaOption[] Toggles =
    {
        new("glthread", "Linux.Mesa.GlThread", "Linux.Mesa.GlThreadTip", "mesa_glthread", "true"),
        new("novsync", "Linux.Mesa.NoVsync", "Linux.Mesa.NoVsyncTip", "vblank_mode", "0"),
        new("antilag", "Linux.Mesa.AntiLag", "Linux.Mesa.AntiLagTip", "ENABLE_LAYER_MESA_ANTI_LAG", "1")
    };

    public static bool IsOn(IReadOnlyDictionary<string, string> env, MesaOption o) =>
        env.TryGetValue(o.Variable, out var v) && v == o.Value;

    public static void Set(IDictionary<string, string> env, MesaOption o, bool on)
    {
        if (on) env[o.Variable] = o.Value;
        else env.Remove(o.Variable);
    }

    public static int FrameLimit(IReadOnlyDictionary<string, string> env) =>
        env.TryGetValue(FrameLimitVariable, out var v) && int.TryParse(v, out int n) ? n : 0;

    public static void SetFrameLimit(IDictionary<string, string> env, int fps)
    {
        if (fps > 0) env[FrameLimitVariable] = fps.ToString();
        else env.Remove(FrameLimitVariable);
    }
}
