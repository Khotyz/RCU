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
        var geo = new StreamGeometry();
        using (var ctx = geo.Open())
        {
            for (int i = 0; i < _count; i++)
            {
                double x = left + (right - left) * i / (MetricsHistory.Capacity - 1);
                double y = bottom - (bottom - top) * _data[i] / max;
                if (i == 0) ctx.BeginFigure(new Point(x, y), false);
                else ctx.LineTo(new Point(x, y));
            }
        }

        context.DrawGeometry(null, new Pen(Skin.Accent, 1.6, lineJoin: PenLineJoin.Round), geo);
        var last = new FormattedText($"{_data[_count - 1]:0} {_unit}", System.Globalization.CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, Typeface.Default, 12, Skin.Text);
        context.DrawText(last, new Point(rect.Width - last.Width - 10, 6));
    }

    private static float Niceness(float v)
    {
        if (v <= 100) return 100;
        double p = Math.Pow(10, Math.Floor(Math.Log10(v)));
        return (float)(Math.Ceiling(v / p) * p);
    }
}
