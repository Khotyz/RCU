using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using RedControlUtility.Models;
using RedControlUtility.Services.Adlx;

namespace RedControlUtility.Linux.App.Views;

public sealed class FanCurveEditor : Control
{
    private readonly List<FanCurvePoint> _points;
    private readonly AdlxRange _temp;
    private readonly AdlxRange _speed;
    private int _drag = -1;

    public event Action? Edited;

    public FanCurveEditor(List<FanCurvePoint> points, AdlxRange temp, AdlxRange speed)
    {
        _points = points;
        _temp = temp.IsValid ? temp : new AdlxRange(25, 100, 1);
        _speed = speed.IsValid ? speed : new AdlxRange(0, 100, 1);
        Height = 240;
        MinWidth = 320;
        Cursor = new Cursor(StandardCursorType.Hand);
    }

    public IReadOnlyList<FanCurvePoint> Points => _points;

    private Rect Plot => new(40, 10, Math.Max(10, Bounds.Width - 56), Math.Max(10, Bounds.Height - 36));

    private Point ToScreen(FanCurvePoint p)
    {
        var r = Plot;
        double x = r.X + r.Width * (p.TemperatureC - _temp.Min) / (double)(_temp.Max - _temp.Min);
        double y = r.Bottom - r.Height * (p.FanSpeedPercent - _speed.Min) / (double)(_speed.Max - _speed.Min);
        return new Point(x, y);
    }

    public override void Render(DrawingContext context)
    {
        var r = Plot;
        context.DrawRectangle(Theme.Surface, new Pen(Theme.Border, 1), r, 4, 4);
        var grid = new Pen(Theme.Border, 1);
        for (int i = 1; i < 5; i++)
        {
            double y = r.Y + r.Height * i / 5;
            context.DrawLine(grid, new Point(r.X, y), new Point(r.Right, y));
            double x = r.X + r.Width * i / 5;
            context.DrawLine(grid, new Point(x, r.Y), new Point(x, r.Bottom));
        }

        for (int i = 0; i <= 5; i++)
        {
            int sp = _speed.Min + (_speed.Max - _speed.Min) * i / 5;
            int t = _temp.Min + (_temp.Max - _temp.Min) * i / 5;
            var yl = new FormattedText($"{sp}%", System.Globalization.CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, Typeface.Default, 11, Theme.Muted);
            context.DrawText(yl, new Point(4, r.Bottom - r.Height * i / 5 - 7));
            var xl = new FormattedText($"{t}°", System.Globalization.CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, Typeface.Default, 11, Theme.Muted);
            context.DrawText(xl, new Point(r.X + r.Width * i / 5 - 8, r.Bottom + 4));
        }

        if (_points.Count == 0) return;
        var geo = new StreamGeometry();
        using (var ctx = geo.Open())
        {
            for (int i = 0; i < _points.Count; i++)
            {
                var p = ToScreen(_points[i]);
                if (i == 0) ctx.BeginFigure(p, false);
                else ctx.LineTo(p);
            }
        }

        context.DrawGeometry(null, new Pen(Theme.Accent, 2, lineJoin: PenLineJoin.Round), geo);
        for (int i = 0; i < _points.Count; i++)
        {
            var p = ToScreen(_points[i]);
            context.DrawEllipse(i == _drag ? Theme.Accent : Theme.Window, new Pen(Theme.Accent, 2), p, 6, 6);
        }
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        var pos = e.GetPosition(this);
        double best = 14;
        _drag = -1;
        for (int i = 0; i < _points.Count; i++)
        {
            var p = ToScreen(_points[i]);
            double d = Math.Sqrt((p.X - pos.X) * (p.X - pos.X) + (p.Y - pos.Y) * (p.Y - pos.Y));
            if (d < best)
            {
                best = d;
                _drag = i;
            }
        }

        e.Pointer.Capture(this);
        InvalidateVisual();
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        if (_drag < 0) return;
        var r = Plot;
        var pos = e.GetPosition(this);
        int t = (int)Math.Round(_temp.Min + (pos.X - r.X) / r.Width * (_temp.Max - _temp.Min));
        int s = (int)Math.Round(_speed.Min + (r.Bottom - pos.Y) / r.Height * (_speed.Max - _speed.Min));
        int lo = _drag > 0 ? _points[_drag - 1].TemperatureC : _temp.Min;
        int hi = _drag < _points.Count - 1 ? _points[_drag + 1].TemperatureC : _temp.Max;
        _points[_drag].TemperatureC = Math.Clamp(t, lo, hi);
        _points[_drag].FanSpeedPercent = Math.Clamp(s, _speed.Min, _speed.Max);
        for (int i = 1; i < _points.Count; i++)
        {
            if (_points[i].FanSpeedPercent < _points[i - 1].FanSpeedPercent && i > _drag) _points[i].FanSpeedPercent = _points[i - 1].FanSpeedPercent;
        }

        InvalidateVisual();
        Edited?.Invoke();
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        _drag = -1;
        e.Pointer.Capture(null);
        InvalidateVisual();
    }
}
