using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using RedControlUtility.Services;

namespace RedControlUtility.Desktop.Views;

public sealed class SparkChart : Control
{
    private readonly int _series;
    private readonly float[] _data = new float[MetricsHistory.Capacity];
    private readonly string _title;
    private readonly string _unit;
    private int _count;

    public float FixedMax { get; set; }

    public SparkChart(int series, string title, string unit)
    {
        _series = series;
        _title = title;
        _unit = unit;
        Height = 110;
        MinWidth = 160;
    }

    public void Refresh()
    {
        _count = MetricsHistory.Copy(_series, _data);
        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        var rect = new Rect(Bounds.Size);
        context.DrawRectangle(Skin.Surface, new Pen(Skin.Border, 1), rect, 6, 6);
        var text = new FormattedText(_title, System.Globalization.CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, Typeface.Default, 12, Skin.Muted);
        context.DrawText(text, new Point(10, 6));
        if (_count < 2) return;
        float max = 1;
        for (int i = 0; i < _count; i++) max = Math.Max(max, _data[i]);
        max = FixedMax > 0 ? FixedMax : Niceness(max);
        double left = 10, right = rect.Width - 10, top = 28, bottom = rect.Height - 10;
        var pts = new List<Point>(_count);
        for (int i = 0; i < _count; i++)
        {
            double x = left + (right - left) * i / (MetricsHistory.Capacity - 1);
            double y = bottom - (bottom - top) * Math.Clamp(_data[i] / max, 0, 1);
            pts.Add(new Point(x, y));
        }

        var accent = Skin.Colors.Accent;
        var fill = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
            GradientStops = { new GradientStop(Color.FromArgb(70, accent.R, accent.G, accent.B), 0), new GradientStop(Color.FromArgb(0, accent.R, accent.G, accent.B), 1) }
        };
        using (context.PushClip(new Rect(1, 1, Math.Max(0, rect.Width - 2), Math.Max(0, rect.Height - 2))))
        {
            context.DrawGeometry(fill, null, Curve(pts, true, bottom));
            context.DrawGeometry(null, new Pen(Skin.Accent, 1.8, lineJoin: PenLineJoin.Round, lineCap: PenLineCap.Round), Curve(pts, false, bottom));
        }

        var last = new FormattedText($"{_data[_count - 1]:0} {_unit}", System.Globalization.CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, Typeface.Default, 12, Skin.Text);
        context.DrawText(last, new Point(rect.Width - last.Width - 10, 6));
    }

    private static StreamGeometry Curve(List<Point> pts, bool close, double baseline)
    {
        var geo = new StreamGeometry();
        using var ctx = geo.Open();
        ctx.BeginFigure(close ? new Point(pts[0].X, baseline) : pts[0], close);
        if (close) ctx.LineTo(pts[0]);
        for (int i = 0; i < pts.Count - 1; i++)
        {
            var p0 = pts[Math.Max(0, i - 1)];
            var p1 = pts[i];
            var p2 = pts[i + 1];
            var p3 = pts[Math.Min(pts.Count - 1, i + 2)];
            double lo = Math.Min(p1.Y, p2.Y), hi = Math.Max(p1.Y, p2.Y);
            var c1 = new Point(p1.X + (p2.X - p0.X) / 6, Math.Clamp(p1.Y + (p2.Y - p0.Y) / 6, lo, hi));
            var c2 = new Point(p2.X - (p3.X - p1.X) / 6, Math.Clamp(p2.Y - (p3.Y - p1.Y) / 6, lo, hi));
            ctx.CubicBezierTo(c1, c2, p2);
        }

        if (close)
        {
            ctx.LineTo(new Point(pts[^1].X, baseline));
            ctx.EndFigure(true);
        }
        else ctx.EndFigure(false);
        return geo;
    }

    private static float Niceness(float v)
    {
        if (v <= 100) return 100;
        double p = Math.Pow(10, Math.Floor(Math.Log10(v)));
        return (float)(Math.Ceiling(v / p) * p);
    }
}
