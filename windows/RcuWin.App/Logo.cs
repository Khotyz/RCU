using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace RedControlUtility.Desktop;

public enum LogoStyle
{
    Factory,
    Tuned,
    Game
}

public static class Logo
{
    private static readonly Point[] Body = { new(20, 25), new(29, 16), new(53, 16), new(55.46, 16.14), new(57.9, 16.55), new(60.27, 17.23), new(62.55, 18.18), new(64.7, 19.37), new(66.72, 20.8), new(68.56, 22.44), new(70.2, 24.28), new(71.63, 26.3), new(72.82, 28.45), new(73.77, 30.73), new(74.45, 33.1), new(74.86, 35.54), new(75, 38), new(74.86, 40.46), new(74.45, 42.9), new(73.77, 45.27), new(72.82, 47.55), new(71.63, 49.7), new(70.2, 51.72), new(68.56, 53.56), new(66.72, 55.2), new(64.7, 56.63), new(62.55, 57.82), new(60.27, 58.77), new(57.9, 59.45), new(55.46, 59.86), new(53, 60), new(37, 60), new(37, 84), new(20, 84) };
    private static readonly Point[] Counter = { new(37, 30), new(53, 30), new(54.56, 30.15), new(56.06, 30.61), new(57.44, 31.35), new(58.66, 32.34), new(59.65, 33.56), new(60.39, 34.94), new(60.85, 36.44), new(61, 38), new(60.85, 39.56), new(60.39, 41.06), new(59.65, 42.44), new(58.66, 43.66), new(57.44, 44.65), new(56.06, 45.39), new(54.56, 45.85), new(53, 46), new(37, 46) };
    private static readonly Point[] Leg = { new(41, 65), new(62, 65), new(85, 84), new(63, 84) };

    private static Color Mix(Color a, Color b, double t) =>
        Color.FromRgb((byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t));

    private static Color Shade(Color c, double f) => Color.FromRgb((byte)(c.R * f), (byte)(c.G * f), (byte)(c.B * f));

    private static double Luminance(Color c) => (0.2126 * c.R + 0.7152 * c.G + 0.0722 * c.B) / 255.0;

    private static StreamGeometry Poly(double size, double scale, params Point[][] shapes)
    {
        var geo = new StreamGeometry();
        using var ctx = geo.Open();
        foreach (var shape in shapes)
        {
            for (int i = 0; i < shape.Length; i++)
            {
                var p = new Point((shape[i].X - 50) * scale / 100 * size + size / 2, (shape[i].Y - 50) * scale / 100 * size + size / 2);
                if (i == 0) ctx.BeginFigure(p, true);
                else ctx.LineTo(p);
            }

            ctx.EndFigure(true);
        }

        return geo;
    }

    public static Control Build(int size, Color accent, LogoStyle style)
    {
        Color c0, c1, glyph;
        switch (style)
        {
            case LogoStyle.Factory:
                c0 = Color.FromRgb(70, 70, 78);
                c1 = Color.FromRgb(34, 34, 40);
                glyph = Colors.White;
                break;
            case LogoStyle.Game:
                c0 = Colors.White;
                c1 = Mix(Colors.White, accent, 0.12);
                glyph = Shade(accent, 0.95);
                break;
            default:
                c0 = Mix(accent, Colors.White, 0.12);
                c1 = Shade(accent, 0.62);
                glyph = Luminance(accent) > 0.62 ? Color.FromRgb(17, 17, 20) : Colors.White;
                break;
        }

        double scale = size <= 24 ? 0.90 : 0.80;
        var canvas = new Canvas { Width = size, Height = size };
        canvas.Children.Add(new Border
        {
            Width = size,
            Height = size,
            CornerRadius = new CornerRadius(size * 0.23),
            Background = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0.2, 0, RelativeUnit.Relative),
                EndPoint = new RelativePoint(0.8, 1, RelativeUnit.Relative),
                GradientStops = new GradientStops { new GradientStop(c0, 0), new GradientStop(c1, 1) }
            }
        });
        canvas.Children.Add(new Avalonia.Controls.Shapes.Path { Data = Poly(size, scale, Body, Counter), Fill = new SolidColorBrush(glyph), Width = size, Height = size });
        canvas.Children.Add(new Avalonia.Controls.Shapes.Path { Data = Poly(size, scale, Leg), Fill = new SolidColorBrush(glyph), Width = size, Height = size });
        return canvas;
    }

    public static Control Glyph(int size, Color color)
    {
        var brush = new SolidColorBrush(color);
        var canvas = new Canvas { Width = size, Height = size };
        canvas.Children.Add(new Avalonia.Controls.Shapes.Path { Data = Poly(size, 1.2, Body, Counter), Fill = brush, Width = size, Height = size });
        canvas.Children.Add(new Avalonia.Controls.Shapes.Path { Data = Poly(size, 1.2, Leg), Fill = brush, Width = size, Height = size });
        return canvas;
    }

    public static WindowIcon Icon(int size, Color accent, LogoStyle style)
    {
        var control = Build(size, accent, style);
        control.Measure(new Size(size, size));
        control.Arrange(new Rect(0, 0, size, size));
        var bmp = new RenderTargetBitmap(new PixelSize(size, size), new Vector(96, 96));
        bmp.Render(control);
        var ms = new MemoryStream();
        bmp.Save(ms);
        ms.Position = 0;
        return new WindowIcon(ms);
    }
}
