using Avalonia;
using Avalonia.Media;
using Avalonia.Styling;

namespace RedControlUtility.Linux.App;

public enum AppTheme { Dark = 0, Light = 1, Dracula = 2, System = 3, CyberGreen = 4, CrimsonCarbon = 5, ArcCobalt = 6, Legacy = 7 }

public sealed record Palette(bool Dark, Color Window, Color Panel, Color Surface, Color Border, Color ControlBorder, Color Text, Color Muted, Color Accent, Color AccentText);

public static class Skin
{
    private static Color C(string hex) => Color.Parse(hex);

    private static Palette P(bool dark, string w, string p, string s, string b, string cb, string t, string m, string a, string at) =>
        new(dark, C(w), C(p), C(s), C(b), C(cb), C(t), C(m), C(a), C(at));

    private static readonly Dictionary<AppTheme, Palette> Defs = new()
    {
        [AppTheme.Dark] = P(true, "#202020", "#2B2B2B", "#2B2B2B", "#3A3A3A", "#7A7A7A", "#FFFFFF", "#B4B4B4", "#E5252A", "#FF5A5F"),
        [AppTheme.Light] = P(false, "#F3F3F3", "#FFFFFF", "#FFFFFF", "#D0D0D0", "#7A7A7A", "#1A1A1A", "#4F4F4F", "#C21B20", "#C21B20"),
        [AppTheme.Dracula] = P(true, "#282A36", "#343746", "#383B4D", "#44475A", "#6272A4", "#F8F8F2", "#C8C9D3", "#BD93F9", "#BD93F9"),
        [AppTheme.CyberGreen] = P(true, "#0D0E10", "#17191C", "#1D2024", "#26292E", "#4B525C", "#F3F4F6", "#9CA3AF", "#76B900", "#76B900"),
        [AppTheme.CrimsonCarbon] = P(true, "#111113", "#1C1C1F", "#232327", "#2E2E33", "#55555E", "#FFFFFF", "#A1A1AA", "#ED1C24", "#F43F5E"),
        [AppTheme.ArcCobalt] = P(true, "#0B101B", "#131B2E", "#1A2540", "#1E293B", "#41516B", "#F8FAFC", "#94A3B8", "#38BDF8", "#38BDF8"),
        [AppTheme.Legacy] = P(true, "#1F1F1F", "#2D2D2D", "#323232", "#404040", "#8A8A8A", "#FFFFFF", "#C5C5C5", "#60CDFF", "#60CDFF")
    };

    public static Palette Colors { get; private set; } = Defs[AppTheme.Dark];

    public static event Action? Changed;

    public static IBrush Window => new SolidColorBrush(Colors.Window);
    public static IBrush Panel => new SolidColorBrush(Colors.Panel);
    public static IBrush Surface => new SolidColorBrush(Colors.Surface);
    public static IBrush Border => new SolidColorBrush(Colors.Border);
    public static IBrush ControlBorder => new SolidColorBrush(Colors.ControlBorder);
    public static IBrush Text => new SolidColorBrush(Colors.Text);
    public static IBrush Muted => new SolidColorBrush(Colors.Muted);
    public static IBrush Accent => new SolidColorBrush(Colors.Accent);
    public static IBrush Good => new SolidColorBrush(Colors.Dark ? Color.FromRgb(0x6C, 0xCB, 0x5F) : Color.FromRgb(0x2E, 0x8B, 0x3A));
    public static IBrush Warn => new SolidColorBrush(Colors.Dark ? Color.FromRgb(0xF7, 0xB8, 0x4B) : Color.FromRgb(0xB8, 0x6E, 0x00));
    public static IBrush Bad => new SolidColorBrush(Colors.Dark ? Color.FromRgb(0xE8, 0x4A, 0x4A) : Color.FromRgb(0xC6, 0x28, 0x28));
    public static IBrush AccentText => new SolidColorBrush(Colors.AccentText);

    public static void Apply(int theme)
    {
        var app = Application.Current;
        if (app == null) return;
        var mode = (AppTheme)theme;
        if (mode == AppTheme.System)
        {
            bool dark = app.PlatformSettings?.GetColorValues().ThemeVariant != Avalonia.Platform.PlatformThemeVariant.Light;
            mode = dark ? AppTheme.Dark : AppTheme.Light;
        }

        if (!Defs.TryGetValue(mode, out var def)) def = Defs[AppTheme.Dark];
        Colors = def;
        app.RequestedThemeVariant = def.Dark ? ThemeVariant.Dark : ThemeVariant.Light;
        var accent = def.Accent;
        app.Resources["SystemAccentColor"] = accent;
        app.Resources["SystemAccentColorLight1"] = Lighten(accent, 0.15);
        app.Resources["SystemAccentColorLight2"] = Lighten(accent, 0.3);
        app.Resources["SystemAccentColorLight3"] = Lighten(accent, 0.45);
        app.Resources["SystemAccentColorDark1"] = Lighten(accent, -0.15);
        app.Resources["SystemAccentColorDark2"] = Lighten(accent, -0.3);
        app.Resources["SystemAccentColorDark3"] = Lighten(accent, -0.45);
        app.Resources["SystemControlBackgroundAccentBrush"] = new SolidColorBrush(accent);
        Changed?.Invoke();
    }

    private static Color Lighten(Color c, double amount)
    {
        double f = Math.Abs(amount);
        byte Mix(byte v) => (byte)Math.Clamp(amount >= 0 ? v + (255 - v) * f : v * (1 - f), 0, 255);
        return Color.FromRgb(Mix(c.R), Mix(c.G), Mix(c.B));
    }

    public static IReadOnlyList<(int Id, string Key)> Names { get; } = new[]
    {
        ((int)AppTheme.System, "Theme.System"), ((int)AppTheme.Dark, "Theme.Dark"), ((int)AppTheme.Light, "Theme.Light"),
        ((int)AppTheme.Dracula, "Theme.Dracula"), ((int)AppTheme.CyberGreen, "Theme.CyberGreen"),
        ((int)AppTheme.CrimsonCarbon, "Theme.CrimsonCarbon"), ((int)AppTheme.ArcCobalt, "Theme.ArcCobalt"), ((int)AppTheme.Legacy, "Theme.Legacy")
    };
}
