using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace RedControlUtility.Services;

public enum LogoStyle
{
    Factory,
    Tuned,
    Game
}

public static class LogoRenderer
{
    [DllImport("user32.dll")] private static extern bool DestroyIcon(IntPtr handle);

    [DllImport("user32.dll")] private static extern int GetSystemMetrics(int index);
    [DllImport("user32.dll")] private static extern IntPtr SendMessageW(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam);

    public static void SetWindowIcons(IntPtr hwnd, Windows.UI.Color accent, ref IntPtr small, ref IntPtr big)
    {
        int smallSize = GetSystemMetrics(49);
        int bigSize = GetSystemMetrics(11);
        IntPtr newSmall = CreateIcon(smallSize > 0 ? smallSize : 16, accent, LogoStyle.Tuned);
        IntPtr newBig = CreateIcon(bigSize > 0 ? bigSize : 32, accent, LogoStyle.Tuned);
        if (newSmall == IntPtr.Zero || newBig == IntPtr.Zero)
        {
            Release(newSmall);
            Release(newBig);
            return;
        }

        SendMessageW(hwnd, 0x0080, IntPtr.Zero, newSmall);
        SendMessageW(hwnd, 0x0080, (IntPtr)1, newBig);
        LogService.Info($"Window icon applied: hwnd 0x{hwnd.ToInt64():X}, small {smallSize}px, big {bigSize}px, accent #{accent.R:X2}{accent.G:X2}{accent.B:X2}");
        Release(small);
        Release(big);
        small = newSmall;
        big = newBig;
    }

    public static void Release(IntPtr handle)
    {
        if (handle != IntPtr.Zero) DestroyIcon(handle);
    }

    public static IntPtr CreateIcon(int size, Windows.UI.Color accent, LogoStyle style)
    {
        try
        {
            using var bmp = Render(size, Color.FromArgb(accent.R, accent.G, accent.B), style);
            return bmp.GetHicon();
        }
        catch (Exception ex)
        {
            LogService.Warn($"Logo render: {ex.Message}");
            return IntPtr.Zero;
        }
    }

    public static Bitmap Render(int size, Color accent, LogoStyle style)
    {
        bool detail = size >= 32;
        float glyphScale = size <= 24 ? 0.90f : 0.80f;
        Color c0, c1, glyph;
        switch (style)
        {
            case LogoStyle.Factory:
                c0 = Color.FromArgb(70, 70, 78);
                c1 = Color.FromArgb(34, 34, 40);
                glyph = Color.White;
                break;
            case LogoStyle.Game:
                c0 = Color.White;
                c1 = Mix(Color.White, accent, 0.12f);
                glyph = Shade(accent, 0.95f);
                break;
            default:
                c0 = Mix(accent, Color.White, 0.12f);
                c1 = Shade(accent, 0.62f);
                glyph = Luminance(accent) > 0.62 ? Color.FromArgb(17, 17, 20) : Color.White;
                break;
        }

        var bmp = new Bitmap(size, size, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.Clear(Color.Transparent);

        float s = size;
        using var tile = RoundedRect(0, 0, s, s, s * 0.23f);
        using (var fill = new LinearGradientBrush(new RectangleF(0, 0, s, s), c0, c1, 62f, true))
            g.FillPath(fill, tile);

        if (detail && style != LogoStyle.Game)
        {
            var state = g.Save();
            g.SetClip(tile);
            using var gloss = new LinearGradientBrush(new RectangleF(0, 0, s, s * 0.6f), Color.FromArgb(40, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), 90f);
            g.FillRectangle(gloss, 0, 0, s, s * 0.6f);
            g.Restore(state);
        }

        if (detail)
        {
            using var shadow = new SolidBrush(Color.FromArgb(80, 0, 0, 0));
            FillGlyph(g, shadow, s, glyphScale, 0, s * 0.012f);
        }

        using var brush = new SolidBrush(glyph);
        FillGlyph(g, brush, s, glyphScale, 0, 0);
        return bmp;
    }

    private static void FillGlyph(Graphics g, Brush brush, float size, float scale, float dx, float dy)
    {
        using var body = new GraphicsPath(FillMode.Alternate);
        body.AddPolygon(Map(LogoGeometry.Body, size, scale, dx, dy));
        body.AddPolygon(Map(LogoGeometry.Counter, size, scale, dx, dy));
        g.FillPath(brush, body);
        using var leg = new GraphicsPath();
        leg.AddPolygon(Map(LogoGeometry.Leg, size, scale, dx, dy));
        g.FillPath(brush, leg);
    }

    private static PointF[] Map(float[] xy, float size, float scale, float dx, float dy)
    {
        var pts = new PointF[xy.Length / 2];
        for (int i = 0; i < pts.Length; i++)
        {
            pts[i] = new PointF((xy[i * 2] - 50f) * scale / 100f * size + size / 2f + dx, (xy[i * 2 + 1] - 50f) * scale / 100f * size + size / 2f + dy);
        }

        return pts;
    }

    private static GraphicsPath RoundedRect(float x, float y, float w, float h, float r)
    {
        float d = r * 2;
        var p = new GraphicsPath();
        p.AddArc(x, y, d, d, 180, 90);
        p.AddArc(x + w - d, y, d, d, 270, 90);
        p.AddArc(x + w - d, y + h - d, d, d, 0, 90);
        p.AddArc(x, y + h - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    private static double Luminance(Color c) => (0.2126 * c.R + 0.7152 * c.G + 0.0722 * c.B) / 255.0;

    private static Color Mix(Color a, Color b, float t) => Color.FromArgb(
        (int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));

    private static Color Shade(Color c, float f) => Color.FromArgb(
        Math.Clamp((int)(c.R * f), 0, 255), Math.Clamp((int)(c.G * f), 0, 255), Math.Clamp((int)(c.B * f), 0, 255));
}
