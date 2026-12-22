using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;

namespace RedControlUtility.Desktop.Views;

public sealed class CurveChart : Control
{
    private const double PadL = 54, PadR = 18, PadT = 14, PadB = 30;

    private readonly List<(double X, double Y)> _points = new();
    private List<(double X, double Y)>? _ghost;
    private readonly HashSet<int> _sel = new();
    private double _xMin, _xMax = 100, _yMin, _yMax = 100;
    private string _xUnit = string.Empty, _yUnit = string.Empty;
    private bool _zeroOn;
    private string _zeroLabel = string.Empty;
    private int _dragIndex = -1;
    private int _freeIndex = -1;
    private bool _moving, _marquee;
    private Point _mqStart, _mqEnd;
    private double _lastY, _accum;

    public bool Selectable { get; set; }

    public bool Draggable { get; set; }

    public double Step { get; set; } = 5;

    public Func<int, bool>? CanMoveFreely { get; set; }

    public event Action<IReadOnlyList<int>, double>? SelectionShifted;

    public event Action<int, double, double>? PointMoved;

    public event Action<int, double, double>? PointDragged;

    public CurveChart()
    {
        Height = 260;
        MinWidth = 280;
        Focusable = true;
        ClipToBounds = true;
        HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch;
    }

    private double Pw => Math.Max(10, Bounds.Width - PadL - PadR);

    private double Ph => Math.Max(10, Bounds.Height - PadT - PadB);

    private Point ToScreen(double x, double y) => new(PadL + (x - _xMin) / (_xMax - _xMin) * Pw, PadT + Ph - (y - _yMin) / (_yMax - _yMin) * Ph);

    private Point ToScreenClamped(double x, double y)
    {
        var p = ToScreen(x, y);
        return new Point(Math.Clamp(p.X, PadL, PadL + Pw), Math.Clamp(p.Y, PadT, PadT + Ph));
    }

    private (double X, double Y) FromScreen(Point p) => (
        Math.Clamp(_xMin + (p.X - PadL) / Pw * (_xMax - _xMin), _xMin, _xMax),
        Math.Clamp(_yMin + (PadT + Ph - p.Y) / Ph * (_yMax - _yMin), _yMin, _yMax));

    public void SetAxes(double xMin, double xMax, double yMin, double yMax, string xUnit, string yUnit)
    {
        _xMin = xMin;
        _xMax = Math.Max(xMax, xMin + 1);
        _yMin = yMin;
        _yMax = Math.Max(yMax, yMin + 1);
        _xUnit = xUnit;
        _yUnit = yUnit;
        InvalidateVisual();
    }

    public void SetPoints(IEnumerable<(double X, double Y)> points)
    {
        _points.Clear();
        _points.AddRange(points);
        _sel.RemoveWhere(i => i >= _points.Count);
        InvalidateVisual();
    }

    public void SetGhost(IEnumerable<(double X, double Y)>? points)
    {
        _ghost = points?.ToList();
        InvalidateVisual();
    }

    public void SetZeroZone(bool on, string label)
    {
        _zeroOn = on;
        _zeroLabel = label;
        InvalidateVisual();
    }

    public void SelectAll()
    {
        _sel.Clear();
        for (int i = 0; i < _points.Count; i++) _sel.Add(i);
        InvalidateVisual();
    }

    private static FormattedText Text(string s, double size, IBrush brush) =>
        new(s, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, Typeface.Default, size, brush);

    public override void Render(DrawingContext context)
    {
        double w = Bounds.Width, h = Bounds.Height;
        context.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, h));
        if (w < 100 || h < 80) return;
        double pw = Pw, ph = Ph;
        var plot = new Rect(PadL, PadT, pw, ph);
        context.DrawRectangle(Skin.Surface, new Pen(Skin.Border, 1), plot, 4, 4);

        var gridPen = new Pen(Skin.Border, 1);
        for (int i = 0; i <= 4; i++)
        {
            double y = PadT + ph * i / 4.0;
            double x = PadL + pw * i / 4.0;
            if (i > 0 && i < 4)
            {
                context.DrawLine(gridPen, new Point(PadL, y), new Point(PadL + pw, y));
                context.DrawLine(gridPen, new Point(x, PadT), new Point(x, PadT + ph));
            }

            double yv = _yMax - (_yMax - _yMin) * i / 4.0;
            double xv = _xMin + (_xMax - _xMin) * i / 4.0;
            var yl = Text($"{yv:0}{_yUnit}", 11, Skin.Muted);
            context.DrawText(yl, new Point(PadL - 8 - yl.Width, y - yl.Height / 2));
            var xl = Text($"{xv:0}{_xUnit}", 11, Skin.Muted);
            double tx = Math.Clamp(x - xl.Width / 2, 0, w - xl.Width);
            context.DrawText(xl, new Point(tx, PadT + ph + 8));
        }

        if (_zeroOn && _points.Count > 0)
        {
            double edge = Math.Clamp(ToScreen(_points.Min(q => q.X), _yMin).X, PadL, PadL + pw);
            double zw = edge - PadL;
            if (zw > 2)
            {
                var ac = Skin.Colors.Accent;
                var fill = new SolidColorBrush(Color.FromArgb(46, ac.R, ac.G, ac.B));
                context.DrawRectangle(fill, null, new Rect(PadL, PadT, zw, ph));
                context.DrawLine(new Pen(Skin.Accent, 3), new Point(PadL, PadT + ph - 1.5), new Point(edge, PadT + ph - 1.5));
                context.DrawLine(new Pen(Skin.Accent, 1.5, new DashStyle(new double[] { 3, 3 }, 0)), new Point(edge, PadT), new Point(edge, PadT + ph));
                if (zw > 52) context.DrawText(Text(_zeroLabel, 11, Skin.Accent), new Point(PadL + 6, PadT + ph - 24));
            }
        }

        if (_ghost is { Count: > 1 })
        {
            var gg = new StreamGeometry();
            using (var ctx = gg.Open())
            {
                Smooth(ctx, _ghost.Select(g => ToScreenClamped(g.X, g.Y)).ToList());
            }

            context.DrawGeometry(null, new Pen(Skin.Muted, 2, new DashStyle(new double[] { 4, 4 }, 0), lineJoin: PenLineJoin.Round), gg);
        }

        if (_points.Count == 0) return;
        if (_points.Count > 1)
        {
            var geo = new StreamGeometry();
            using (var ctx = geo.Open())
            {
                Smooth(ctx, _points.Select(q => ToScreenClamped(q.X, q.Y)).ToList());
            }

            context.DrawGeometry(null, new Pen(Skin.Accent, 2.5, lineJoin: PenLineJoin.Round), geo);
        }

        for (int i = 0; i < _points.Count; i++)
        {
            var p = ToScreenClamped(_points[i].X, _points[i].Y);
            bool on = _sel.Contains(i) || i == _dragIndex;
            context.DrawEllipse(on ? Skin.Accent : Skin.Window, new Pen(Skin.Accent, 2), p, on ? 6.5 : 5, on ? 6.5 : 5);
        }

        if (_marquee)
        {
            var r = new Rect(Math.Min(_mqStart.X, _mqEnd.X), Math.Min(_mqStart.Y, _mqEnd.Y), Math.Abs(_mqEnd.X - _mqStart.X), Math.Abs(_mqEnd.Y - _mqStart.Y));
            var ac = Skin.Colors.Accent;
            context.DrawRectangle(new SolidColorBrush(Color.FromArgb(40, ac.R, ac.G, ac.B)), new Pen(Skin.Accent, 1), r);
        }
    }

    private static void Smooth(StreamGeometryContext ctx, List<Point> pts)
    {
        if (pts.Count == 0) return;
        ctx.BeginFigure(pts[0], false);
        for (int i = 0; i < pts.Count - 1; i++)
        {
            var p0 = pts[Math.Max(i - 1, 0)];
            var p1 = pts[i];
            var p2 = pts[i + 1];
            var p3 = pts[Math.Min(i + 2, pts.Count - 1)];
            double lo = Math.Min(p1.Y, p2.Y), hi = Math.Max(p1.Y, p2.Y);
            var c1 = new Point(p1.X + (p2.X - p0.X) / 6, Math.Clamp(p1.Y + (p2.Y - p0.Y) / 6, lo, hi));
            var c2 = new Point(p2.X - (p3.X - p1.X) / 6, Math.Clamp(p2.Y - (p3.Y - p1.Y) / 6, lo, hi));
            ctx.CubicBezierTo(c1, c2, p2);
        }
    }

    private int HitTest(Point pos)
    {
        int best = -1;
        double bestD = 26 * 26;
        for (int i = 0; i < _points.Count; i++)
        {
            var p = ToScreen(_points[i].X, _points[i].Y);
            double d = (p.X - pos.X) * (p.X - pos.X) + (p.Y - pos.Y) * (p.Y - pos.Y);
            if (d < bestD)
            {
                bestD = d;
                best = i;
            }
        }

        return best;
    }

    private void Shift(double dy)
    {
        if (_sel.Count == 0 || dy == 0) return;
        SelectionShifted?.Invoke(_sel.OrderBy(i => i).ToList(), dy);
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        if (_points.Count == 0 || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        var pos = e.GetPosition(this);
        int best = HitTest(pos);
        bool ctrl = e.KeyModifiers.HasFlag(KeyModifiers.Control);
        if (Selectable)
        {
            Focus();
            if (best >= 0)
            {
                if (_sel.Contains(best) && ctrl)
                {
                    _sel.Remove(best);
                    InvalidateVisual();
                    e.Handled = true;
                    return;
                }

                if (!_sel.Contains(best))
                {
                    if (!ctrl) _sel.Clear();
                    _sel.Add(best);
                }

                _moving = true;
                _lastY = pos.Y;
                _accum = 0;
                _freeIndex = _sel.Count == 1 && (CanMoveFreely?.Invoke(best) ?? false) ? best : -1;
            }
            else
            {
                if (!ctrl) _sel.Clear();
                _marquee = true;
                _mqStart = _mqEnd = pos;
            }

            e.Pointer.Capture(this);
            InvalidateVisual();
            e.Handled = true;
            return;
        }

        if (!Draggable || best < 0) return;
        _dragIndex = best;
        e.Pointer.Capture(this);
        InvalidateVisual();
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        var pos = e.GetPosition(this);
        if (Selectable)
        {
            if (_moving && _freeIndex >= 0)
            {
                var v = FromScreen(pos);
                PointMoved?.Invoke(_freeIndex, v.X, v.Y);
            }
            else if (_moving)
            {
                _accum += (_lastY - pos.Y) / Ph * (_yMax - _yMin);
                _lastY = pos.Y;
                double whole = Math.Truncate(_accum);
                if (whole != 0)
                {
                    _accum -= whole;
                    Shift(whole);
                }
            }
            else if (_marquee)
            {
                _mqEnd = pos;
                double l = Math.Min(_mqStart.X, pos.X), t = Math.Min(_mqStart.Y, pos.Y);
                double rw = Math.Abs(pos.X - _mqStart.X), rh = Math.Abs(pos.Y - _mqStart.Y);
                if (!e.KeyModifiers.HasFlag(KeyModifiers.Control)) _sel.Clear();
                for (int i = 0; i < _points.Count; i++)
                {
                    var p = ToScreen(_points[i].X, _points[i].Y);
                    if (p.X >= l && p.X <= l + rw && p.Y >= t && p.Y <= t + rh) _sel.Add(i);
                }

                InvalidateVisual();
            }

            return;
        }

        if (_dragIndex < 0) return;
        var d = FromScreen(pos);
        PointDragged?.Invoke(_dragIndex, d.X, d.Y);
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        _moving = false;
        _marquee = false;
        _freeIndex = -1;
        _dragIndex = -1;
        _accum = 0;
        e.Pointer.Capture(null);
        InvalidateVisual();
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        if (!Selectable || _sel.Count == 0 || e.Delta.Y == 0) return;
        Shift(Math.Sign(e.Delta.Y) * (e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? 1 : Step));
        e.Handled = true;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (!Selectable) return;
        bool shift = e.KeyModifiers.HasFlag(KeyModifiers.Shift);
        switch (e.Key)
        {
            case Key.Up:
                Shift(shift ? 1 : Step);
                e.Handled = true;
                break;
            case Key.Down:
                Shift(-(shift ? 1 : Step));
                e.Handled = true;
                break;
            case Key.Escape:
                _sel.Clear();
                InvalidateVisual();
                e.Handled = true;
                break;
            case Key.A when e.KeyModifiers.HasFlag(KeyModifiers.Control):
                SelectAll();
                e.Handled = true;
                break;
        }
    }
}
