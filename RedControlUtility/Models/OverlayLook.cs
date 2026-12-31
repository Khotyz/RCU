namespace RedControlUtility.Models;

public sealed class OverlayLook
{
    public int Style { get; set; }
    public int Corners { get; set; }
    public int Opacity { get; set; } = 92;
    public int Scale { get; set; } = 100;
    public string Font { get; set; } = "Segoe UI";
    public int FanUnit { get; set; }
    public bool Heat { get; set; }
    public int Items { get; set; } = 0x3F;
    public int Layout { get; set; }
    public int Columns { get; set; } = 3;
    public int Preset { get; set; } = 6;
    public int Position { get; set; } = 1;

    public static OverlayLook From(AppSettings s) => new()
    {
        Style = s.MetricsStyle,
        Corners = s.MetricsCorners,
        Opacity = s.MetricsOpacity,
        Scale = s.MetricsScale,
        Font = s.MetricsFont,
        FanUnit = s.MetricsFanUnit,
        Heat = s.MetricsHeat,
        Items = s.MetricsItems,
        Layout = s.MetricsLayout,
        Columns = s.MetricsColumns,
        Preset = s.MetricsPreset,
        Position = s.MetricsCorner
    };

    public void ApplyTo(AppSettings s)
    {
        s.MetricsStyle = Math.Clamp(Style, 0, 4);
        s.MetricsCorners = Math.Clamp(Corners, 0, 1);
        s.MetricsOpacity = Math.Clamp(Opacity, 30, 100);
        s.MetricsScale = Math.Clamp(Scale, 70, 200);
        s.MetricsFont = string.IsNullOrWhiteSpace(Font) ? "Segoe UI" : Font;
        s.MetricsFanUnit = Math.Clamp(FanUnit, 0, 2);
        s.MetricsHeat = Heat;
        s.MetricsItems = Items == 0 ? s.MetricsItems : Items;
        s.MetricsLayout = Math.Max(0, Layout);
        s.MetricsColumns = Math.Clamp(Columns, 2, 6);
        s.MetricsPreset = Preset;
        s.MetricsCorner = Math.Clamp(Position, 0, 3);
    }
}
