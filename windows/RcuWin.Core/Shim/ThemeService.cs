using Windows.UI;

namespace RedControlUtility.Services;

public static class ThemeService
{
    public sealed record ThemeColors(Color Window, Color Panel, Color Surface, Color Border, Color ControlBorder, Color Text, Color Muted, Color Accent, Color AccentText);

    public static ThemeColors Colors { get; set; } = new(
        Color.FromArgb(255, 32, 32, 32), Color.FromArgb(255, 43, 43, 43), Color.FromArgb(255, 43, 43, 43), Color.FromArgb(255, 58, 58, 58),
        Color.FromArgb(255, 122, 122, 122), Color.FromArgb(255, 255, 255, 255), Color.FromArgb(255, 180, 180, 180), Color.FromArgb(255, 229, 37, 42), Color.FromArgb(255, 255, 90, 95));
}
