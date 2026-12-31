using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;
using RedControlUtility.Models;
using RedControlUtility.Services;

namespace RedControlUtility.Desktop;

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
    public static IBrush OnAccent
    {
        get
        {
            var a = Colors.Accent;
            double lum = (0.299 * a.R + 0.587 * a.G + 0.114 * a.B) / 255.0;
            return lum > 0.6 ? Brushes.Black : Brushes.White;
        }
    }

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
        if (mode == AppTheme.Legacy)
        {
            try
            {
                var sys = app.PlatformSettings?.GetColorValues().AccentColor2;
                if (sys is { } c && c.A > 0) def = def with { Accent = c, AccentText = c };
            }
            catch
            {
            }
        }

        Colors = def;
        ThemeService.Colors = new ThemeService.ThemeColors(W(def.Window), W(def.Panel), W(def.Surface), W(def.Border), W(def.ControlBorder), W(def.Text), W(def.Muted), W(def.Accent), W(def.AccentText));
        app.RequestedThemeVariant = def.Dark ? ThemeVariant.Dark : ThemeVariant.Light;
        var accent = def.Accent;
        var fluent = app.Styles.OfType<FluentTheme>().FirstOrDefault();
        if (fluent != null)
        {
            var variant = def.Dark ? ThemeVariant.Dark : ThemeVariant.Light;
            var palette = new ColorPaletteResources
            {
                Accent = accent,
                RegionColor = def.Window,
                AltHigh = def.Window,
                BaseHigh = def.Text,
                BaseMediumHigh = def.Text,
                BaseMedium = def.Muted,
                ChromeLow = def.Panel,
                ChromeMediumLow = def.Panel,
                ChromeHigh = def.ControlBorder,
                ListLow = def.Surface,
                ListMedium = def.Border
            };
            fluent.Palettes.Remove(variant);
            fluent.Palettes[variant] = palette;
        }

        app.Resources["SystemAccentColor"] = accent;
        app.Resources["SystemAccentColorLight1"] = Lighten(accent, 0.15);
        app.Resources["SystemAccentColorLight2"] = Lighten(accent, 0.3);
        app.Resources["SystemAccentColorLight3"] = Lighten(accent, 0.45);
        app.Resources["SystemAccentColorDark1"] = Lighten(accent, -0.15);
        app.Resources["SystemAccentColorDark2"] = Lighten(accent, -0.3);
        app.Resources["SystemAccentColorDark3"] = Lighten(accent, -0.45);
        app.Resources["SystemControlBackgroundAccentBrush"] = new SolidColorBrush(accent);

        Res("ButtonBackground", Blend(def.Panel, def.Text, 0.10));
        Res("ButtonBackgroundPointerOver", Blend(def.Panel, def.Text, 0.17));
        Res("ButtonBackgroundPressed", Blend(def.Panel, def.Text, 0.06));
        Res("ButtonBackgroundDisabled", Blend(def.Panel, def.Text, 0.04));
        Res("ButtonBorderBrush", def.Border);
        Res("ButtonBorderBrushPointerOver", def.ControlBorder);
        Res("ButtonBorderBrushPressed", def.Border);
        Res("ButtonForeground", def.Text);
        Res("ButtonForegroundPointerOver", def.Text);
        Res("ButtonForegroundPressed", def.Text);
        foreach (var name in new[] { "TextControlBackground", "ComboBoxBackground" })
        {
            Res(name, Blend(def.Window, def.Text, 0.03));
            Res(name + "PointerOver", Blend(def.Window, def.Text, 0.08));
            Res(name + "Focused", def.Window);
            Res(name + "Pressed", Blend(def.Window, def.Text, 0.08));
            Res(name + "Disabled", Blend(def.Window, def.Text, 0.02));
        }

        Res("TextControlBorderBrush", def.ControlBorder);
        Res("TextControlBorderBrushPointerOver", def.Muted);
        Res("TextControlBorderBrushFocused", def.Accent);
        Res("ComboBoxBorderBrush", def.ControlBorder);
        Res("ComboBoxBorderBrushPointerOver", def.Muted);
        Res("ComboBoxBorderBrushFocused", def.Accent);
        Res("ComboBoxBorderBrushPressed", def.Accent);
        Res("ComboBoxDropDownBackground", def.Surface);
        Res("ComboBoxDropDownBorderBrush", def.Border);
        Res("FlyoutPresenterBackground", def.Surface);
        Res("FlyoutBorderThemeBrush", def.Border);
        Res("MenuFlyoutPresenterBackground", def.Surface);
        Res("MenuFlyoutPresenterBorderBrush", def.Border);
        var menuHover = Blend(def.Surface, def.Text, 0.14);
        var menuPress = Blend(def.Surface, def.Accent, 0.30);
        foreach (var k in new[] { "MenuFlyoutItemBackgroundPointerOver", "MenuItemBackgroundPointerOver", "MenuItemBackgroundSelected" }) Res(k, menuHover);
        foreach (var k in new[] { "MenuFlyoutItemBackgroundPressed", "MenuItemBackgroundPressed" }) Res(k, menuPress);
        foreach (var k in new[] { "MenuFlyoutItemForeground", "MenuFlyoutItemForegroundPointerOver", "MenuFlyoutItemForegroundPressed", "MenuItemForeground", "MenuItemForegroundPointerOver", "MenuItemForegroundPressed", "MenuItemForegroundSelected" }) Res(k, def.Text);
        Res("MenuFlyoutPresenterBackground", def.Surface);
        var comboSelected = Blend(def.Surface, def.Accent, 0.30);
        var comboSelectedHover = Blend(def.Surface, def.Accent, 0.42);
        Res("ComboBoxItemBackground", Avalonia.Media.Colors.Transparent);
        Res("ComboBoxItemBackgroundPointerOver", menuHover);
        Res("ComboBoxItemBackgroundPressed", menuPress);
        Res("ComboBoxItemBackgroundSelected", comboSelected);
        Res("ComboBoxItemBackgroundSelectedUnfocused", comboSelected);
        Res("ComboBoxItemBackgroundSelectedPointerOver", comboSelectedHover);
        Res("ComboBoxItemBackgroundSelectedPressed", comboSelectedHover);
        foreach (var k in new[] { "ComboBoxItemForeground", "ComboBoxItemForegroundPointerOver", "ComboBoxItemForegroundPressed", "ComboBoxItemForegroundSelected", "ComboBoxItemForegroundSelectedUnfocused", "ComboBoxItemForegroundSelectedPointerOver", "ComboBoxItemForegroundSelectedPressed" }) Res(k, def.Text);
        Res("ToolTipBackground", def.Surface);
        Res("ToolTipForeground", def.Text);
        Res("ToolTipBorderBrush", def.ControlBorder);
        Res("CheckBoxCheckBackgroundFillUnchecked", Blend(def.Window, def.Text, 0.03));
        Res("CheckBoxCheckBackgroundFillUncheckedPointerOver", Blend(def.Window, def.Text, 0.08));
        Res("CheckBoxCheckBackgroundStrokeUnchecked", def.ControlBorder);
        Res("CheckBoxCheckBackgroundStrokeUncheckedPointerOver", def.Muted);
        Res("ToggleSwitchStrokeOff", def.ControlBorder);
        Res("ToggleSwitchStrokeOffPointerOver", def.Muted);
        Res("ToggleSwitchFillOff", Blend(def.Window, def.Text, 0.03));
        Res("ToggleSwitchFillOffPointerOver", Blend(def.Window, def.Text, 0.08));
        Res("ToggleSwitchKnobFillOff", def.Text);
        Res("ToggleSwitchKnobFillOffPointerOver", def.Text);
        Res("ExpanderBackground", def.Panel);
        Res("ExpanderHeaderBackground", def.Panel);
        Res("ExpanderContentBackground", def.Panel);
        Res("ExpanderContentBorderBrush", def.Border);
        Res("ExpanderHeaderBorderBrush", def.Border);
        Res("SliderTrackFill", def.Border);
        Res("SliderTrackFillPointerOver", def.ControlBorder);
        Res("SliderTrackValueFill", def.Accent);
        Res("SliderTrackValueFillPointerOver", def.Accent);
        Res("SliderThumbBackground", def.Accent);
        Res("SliderThumbBackgroundPointerOver", def.AccentText);
        Res("ScrollBarThumbFill", def.ControlBorder);
        Res("ListBoxItemBackgroundPointerOver", def.Surface);
        Res("ListBoxItemBackgroundSelected", def.Surface);
        Res("ListBoxItemBackgroundSelectedPointerOver", def.Surface);
        Changed?.Invoke();
    }

    private static void Res(string key, Color color) => Application.Current!.Resources[key] = new SolidColorBrush(color);

    private static Color Blend(Color a, Color b, double t) => Color.FromRgb((byte)Math.Round(a.R + (b.R - a.R) * t), (byte)Math.Round(a.G + (b.G - a.G) * t), (byte)Math.Round(a.B + (b.B - a.B) * t));

    private static Windows.UI.Color W(Color c) => Windows.UI.Color.FromArgb(255, c.R, c.G, c.B);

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
