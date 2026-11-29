using System.Runtime.InteropServices;
using Windows.UI;

namespace RedControlUtility.Services;

public sealed class MetricsOverlayService : IDisposable
{
    public const int ItemUsage = 1, ItemTemp = 2, ItemClock = 4, ItemPower = 8, ItemFan = 16, ItemVram = 32;
    private const int Capacity = 60;
    private const int SeriesCount = 6;

    private const string ClassName = "RcuMetricsWindow";
    private const uint WS_POPUP = 0x80000000;
    private const uint WS_EX_TOPMOST = 0x8, WS_EX_TRANSPARENT = 0x20, WS_EX_TOOLWINDOW = 0x80, WS_EX_LAYERED = 0x80000, WS_EX_NOACTIVATE = 0x08000000;
    private const uint WM_DESTROY = 2, WM_PAINT = 0xF, WM_ERASEBKGND = 0x14, WM_NCHITTEST = 0x84;
    private const uint LWA_ALPHA = 2, SWP_NOSIZE = 1, SWP_NOMOVE = 2, SWP_NOACTIVATE = 0x10, SWP_SHOWWINDOW = 0x40;
    private const uint DT_RIGHT = 2, DT_SINGLELINE = 0x20, DT_VCENTER = 4, DT_NOPREFIX = 0x800, DT_END_ELLIPSIS = 0x8000;
    private const uint SRCCOPY = 0x00CC0020;
    private const int SW_SHOWNOACTIVATE = 4;
    private static readonly IntPtr HWND_TOPMOST = new(-1);

    private delegate IntPtr WndProcDelegate(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential)]
    private struct WNDCLASSEXW
    {
        public uint cbSize, style;
        public IntPtr lpfnWndProc;
        public int cbClsExtra, cbWndExtra;
        public IntPtr hInstance, hIcon, hCursor, hbrBackground, lpszMenuName, lpszClassName, hIconSm;
    }

    [StructLayout(LayoutKind.Sequential)] private struct RECT { public int L, T, R, B; }
    [StructLayout(LayoutKind.Sequential)] private struct POINT { public int X, Y; }

    [StructLayout(LayoutKind.Sequential)]
    private struct PAINTSTRUCT
    {
        public IntPtr hdc;
        public int fErase;
        public RECT rcPaint;
        public int fRestore, fIncUpdate;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 32)] public byte[] rgb;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MONITORINFO { public int cbSize; public RECT rcMonitor, rcWork; public uint dwFlags; }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern ushort RegisterClassExW(ref WNDCLASSEXW c);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr CreateWindowExW(uint ex, string cls, string name, uint style, int x, int y, int w, int h, IntPtr parent, IntPtr menu, IntPtr inst, IntPtr param);
    [DllImport("user32.dll")] private static extern IntPtr DefWindowProcW(IntPtr h, uint m, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] private static extern bool DestroyWindow(IntPtr h);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr h, int cmd);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int cx, uint flags);
    [DllImport("user32.dll")] private static extern bool SetLayeredWindowAttributes(IntPtr h, uint key, byte alpha, uint flags);
    [DllImport("user32.dll")] private static extern int SetWindowRgn(IntPtr h, IntPtr rgn, bool redraw);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr h, uint flags);
    [DllImport("user32.dll")] private static extern bool GetMonitorInfoW(IntPtr mon, ref MONITORINFO mi);
    [DllImport("user32.dll")] private static extern uint GetDpiForSystem();
    [DllImport("user32.dll")] private static extern IntPtr BeginPaint(IntPtr h, out PAINTSTRUCT ps);
    [DllImport("user32.dll")] private static extern bool EndPaint(IntPtr h, ref PAINTSTRUCT ps);
    [DllImport("user32.dll")] private static extern int FillRect(IntPtr dc, ref RECT r, IntPtr brush);
    [DllImport("user32.dll")] private static extern int FrameRect(IntPtr dc, ref RECT r, IntPtr brush);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int DrawTextW(IntPtr dc, string s, int n, ref RECT r, uint format);
    [DllImport("user32.dll")] private static extern bool InvalidateRect(IntPtr h, IntPtr r, bool erase);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr GetModuleHandleW(string? name);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateSolidBrush(uint color);
    [DllImport("gdi32.dll")] private static extern IntPtr CreatePen(int style, int width, uint color);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateRoundRectRgn(int l, int t, int r, int b, int w, int h);
    [DllImport("gdi32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr CreateFontW(int h, int w, int esc, int ori, int weight, uint italic, uint underline, uint strike, uint charset, uint outPrec, uint clipPrec, uint quality, uint pitch, string face);
    [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr obj);
    [DllImport("gdi32.dll")] private static extern int SetBkMode(IntPtr dc, int mode);
    [DllImport("gdi32.dll")] private static extern uint SetTextColor(IntPtr dc, uint color);
    [DllImport("gdi32.dll")] private static extern bool Polyline(IntPtr dc, POINT[] pts, int n);
    [DllImport("gdi32.dll")] private static extern bool Polygon(IntPtr dc, POINT[] pts, int n);
    [DllImport("gdi32.dll")] private static extern IntPtr GetStockObject(int i);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleBitmap(IntPtr dc, int w, int h);
    [DllImport("gdi32.dll")] private static extern bool BitBlt(IntPtr dst, int x, int y, int w, int h, IntPtr src, int sx, int sy, uint rop);
    [DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr dc);

    private static bool _classRegistered;
    private static readonly WndProcDelegate Proc = WindowProc;
    private static MetricsOverlayService? _current;

    public static MetricsOverlayService Shared { get; } = new();

    private readonly float[][] _data = Enumerable.Range(0, SeriesCount).Select(_ => new float[Capacity]).ToArray();
    private readonly object _gate = new();
    private int _count;
    private bool _hasSample;
    private string[] _last = new string[SeriesCount];
    private CancellationTokenSource? _cts;
    private IntPtr _hwnd;
    private int _w, _h, _pad, _titleH, _rowH, _graphH, _gap;
    private double _scale = 1;
    private IntPtr _fontTitle, _fontLabel, _fontValue;
    private int _items;
    private bool _graphs;
    private string _title = string.Empty;

    private static uint Rgb(int r, int g, int b) => (uint)(r | (g << 8) | (b << 16));
    private static uint Of(Color c) => Rgb(c.R, c.G, c.B);
    private static Color Mix(Color a, Color b, double t) => Color.FromArgb(255,
        (byte)Math.Round(a.R + (b.R - a.R) * t),
        (byte)Math.Round(a.G + (b.G - a.G) * t),
        (byte)Math.Round(a.B + (b.B - a.B) * t));

    public bool IsShowing => _hwnd != IntPtr.Zero;

    public void Toggle()
    {
        if (IsShowing) Close();
        else Show();
    }

    public void Show()
    {
        if (IsShowing) return;
        lock (_gate)
        {
            _count = 0;
            _hasSample = false;
            foreach (var d in _data) Array.Clear(d);
        }

        if (!CreateWindow()) return;
        StartSampling();
    }

    public void Reconfigure()
    {
        if (!IsShowing) return;
        DestroyWindow(_hwnd);
        _hwnd = IntPtr.Zero;
        FreeFonts();
        CreateWindow();
    }

    public void Close()
    {
        StopSampling();
        if (_hwnd != IntPtr.Zero) DestroyWindow(_hwnd);
        _hwnd = IntPtr.Zero;
        FreeFonts();
    }

    public void Dispose() => Close();

    private static void EnsureClass()
    {
        if (_classRegistered) return;
        var wc = new WNDCLASSEXW
        {
            cbSize = (uint)Marshal.SizeOf<WNDCLASSEXW>(),
            lpfnWndProc = Marshal.GetFunctionPointerForDelegate(Proc),
            hInstance = GetModuleHandleW(null),
            lpszClassName = Marshal.StringToHGlobalUni(ClassName)
        };
        RegisterClassExW(ref wc);
        _classRegistered = true;
    }

    private IntPtr MakeFont(int px, int weight) =>
        CreateFontW(-(int)Math.Round(px * _scale), 0, 0, 0, weight, 0, 0, 0, 1, 0, 0, 5, 0, "Segoe UI");

    private void FreeFonts()
    {
        if (_fontTitle != IntPtr.Zero) DeleteObject(_fontTitle);
        if (_fontLabel != IntPtr.Zero) DeleteObject(_fontLabel);
        if (_fontValue != IntPtr.Zero) DeleteObject(_fontValue);
        _fontTitle = _fontLabel = _fontValue = IntPtr.Zero;
    }

    private static string LabelOf(int bit) => bit switch
    {
        ItemUsage => UiHelper.L("Metric.Usage"),
        ItemTemp => UiHelper.L("Metric.Temp"),
        ItemClock => UiHelper.L("Metric.Clock"),
        ItemPower => UiHelper.L("Metric.Power"),
        ItemFan => UiHelper.L("Metric.Fan"),
        _ => UiHelper.L("Metric.Vram")
    };

    private bool CreateWindow()
    {
        var s = App.Settings.Current;
        _items = s.MetricsItems & 0x3F;
        _graphs = s.MetricsGraphs;
        if (_items == 0) _items = ItemUsage | ItemTemp;
        _title = App.Hardware.CurrentGpu.Name;
        _scale = Math.Max(1.0, GetDpiForSystem() / 96.0);

        FreeFonts();
        _fontTitle = MakeFont(13, 700);
        _fontLabel = MakeFont(12, 400);
        _fontValue = MakeFont(13, 600);
        _pad = (int)(12 * _scale);
        _titleH = (int)(26 * _scale);
        _rowH = (int)(20 * _scale);
        _graphH = _graphs ? (int)(30 * _scale) : 0;
        _gap = (int)(8 * _scale);
        _w = (int)(250 * _scale);
        int n = Enumerable.Range(0, SeriesCount).Count(i => (_items & (1 << i)) != 0);
        _h = _pad * 2 + _titleH + n * (_rowH + _graphH + _gap) - _gap;

        EnsureClass();
        IntPtr mon = MonitorFromWindow(GetForegroundWindow(), 2);
        var mi = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
        int x = 24, y = 24, m = (int)(24 * _scale);
        if (GetMonitorInfoW(mon, ref mi))
        {
            var wa = mi.rcWork;
            int corner = s.MetricsCorner;
            x = corner switch { 1 or 3 => wa.R - _w - m, 4 => wa.L + (wa.R - wa.L - _w) / 2, _ => wa.L + m };
            y = corner switch { 2 or 3 => wa.B - _h - m, _ => wa.T + m };
        }

        _hwnd = CreateWindowExW(WS_EX_TOPMOST | WS_EX_TRANSPARENT | WS_EX_TOOLWINDOW | WS_EX_LAYERED | WS_EX_NOACTIVATE,
            ClassName, string.Empty, WS_POPUP, x, y, _w, _h, IntPtr.Zero, IntPtr.Zero, GetModuleHandleW(null), IntPtr.Zero);
        if (_hwnd == IntPtr.Zero) return false;

        _current = this;
        SetLayeredWindowAttributes(_hwnd, 0, 235, LWA_ALPHA);
        SetWindowRgn(_hwnd, CreateRoundRectRgn(0, 0, _w + 1, _h + 1, (int)(14 * _scale), (int)(14 * _scale)), true);
        ShowWindow(_hwnd, SW_SHOWNOACTIVATE);
        SetWindowPos(_hwnd, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE | SWP_SHOWWINDOW);
        return true;
    }

    private void StartSampling()
    {
        StopSampling();
        _cts = new CancellationTokenSource();
        var token = _cts.Token;
        int interval = Math.Clamp(App.Settings.Current.SensorIntervalMs, 500, 2000);
        _ = Task.Run(async () =>
        {
            using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(interval));
            try
            {
                do
                {
                    var snap = App.Hardware.ReadMetrics();
                    if (snap.Valid) Add(snap);
                    IntPtr h = _hwnd;
                    if (h != IntPtr.Zero) InvalidateRect(h, IntPtr.Zero, false);
                }
                while (await timer.WaitForNextTickAsync(token));
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception ex)
            {
                LogService.Error($"MetricsOverlay: {ex.Message}");
            }
        }, token);
    }

    private void StopSampling()
    {
        try
        {
            _cts?.Cancel();
            _cts?.Dispose();
        }
        catch
        {
        }

        _cts = null;
    }

    private void Add(Models.MetricsSnapshot s)
    {
        float[] v =
        {
            (float)(s.GpuUsage ?? 0),
            (float)(s.TempHotspotC ?? s.TempEdgeC ?? 0),
            s.GpuClockMhz ?? 0,
            (float)(s.BoardPowerW ?? s.PowerW ?? 0),
            s.FanRpm ?? 0,
            s.VramUsedMb ?? 0
        };
        string[] t =
        {
            s.GpuUsage.HasValue ? $"{s.GpuUsage.Value:0}%" : "-",
            (s.TempHotspotC ?? s.TempEdgeC).HasValue ? $"{(s.TempHotspotC ?? s.TempEdgeC)!.Value:0} °C" : "-",
            s.GpuClockMhz.HasValue ? $"{s.GpuClockMhz.Value} MHz" : "-",
            (s.BoardPowerW ?? s.PowerW).HasValue ? $"{(s.BoardPowerW ?? s.PowerW)!.Value:0} W" : "-",
            s.FanRpm.HasValue ? $"{s.FanRpm.Value} RPM" : "-",
            s.VramUsedMb.HasValue ? $"{s.VramUsedMb.Value} MB" : "-"
        };
        lock (_gate)
        {
            for (int i = 0; i < SeriesCount; i++)
            {
                var d = _data[i];
                Array.Copy(d, 1, d, 0, Capacity - 1);
                d[Capacity - 1] = v[i];
            }

            if (_count < Capacity) _count++;
            _last = t;
            _hasSample = true;
        }
    }

    private static (double Min, double Max) RangeOf(int series, float[] d, int count)
    {
        float max = 0;
        for (int i = Capacity - count; i < Capacity; i++) max = Math.Max(max, d[i]);
        return series switch
        {
            0 => (0, 100),
            1 => (0, Math.Max(100, max * 1.05)),
            2 => (0, Math.Max(500, max * 1.1)),
            3 => (0, Math.Max(50, max * 1.1)),
            4 => (0, Math.Max(1000, max * 1.1)),
            _ => (0, Math.Max(1024, max * 1.1))
        };
    }

    private void Paint(IntPtr hdc)
    {
        IntPtr mem = CreateCompatibleDC(hdc);
        IntPtr bmp = CreateCompatibleBitmap(hdc, _w, _h);
        IntPtr oldBmp = SelectObject(mem, bmp);
        try
        {
            Draw(mem);
            BitBlt(hdc, 0, 0, _w, _h, mem, 0, 0, SRCCOPY);
        }
        finally
        {
            SelectObject(mem, oldBmp);
            DeleteObject(bmp);
            DeleteDC(mem);
        }
    }

    private void Draw(IntPtr dc)
    {
        var c = ThemeService.Colors;
        uint bgC = Of(c.Surface), textC = Of(c.Text), mutedC = Of(c.Muted), accC = Of(c.AccentText), frameC = Of(c.ControlBorder), gridC = Of(c.Border);
        uint graphBg = Of(Mix(c.Surface, c.Window, 0.6));
        uint fillC = Of(Mix(c.Surface, c.AccentText, 0.32));

        var all = new RECT { L = 0, T = 0, R = _w, B = _h };
        IntPtr bg = CreateSolidBrush(bgC);
        FillRect(dc, ref all, bg);
        DeleteObject(bg);

        var bar = new RECT { L = 0, T = 0, R = _w, B = Math.Max(2, (int)(3 * _scale)) };
        IntPtr ab = CreateSolidBrush(accC);
        FillRect(dc, ref bar, ab);
        DeleteObject(ab);

        SetBkMode(dc, 1);
        IntPtr oldFont = SelectObject(dc, _fontTitle);
        SetTextColor(dc, textC);
        var tr = new RECT { L = _pad, T = _pad - (int)(2 * _scale), R = _w - _pad, B = _pad + _titleH - (int)(2 * _scale) };
        DrawTextW(dc, _title, -1, ref tr, DT_SINGLELINE | DT_VCENTER | DT_NOPREFIX | DT_END_ELLIPSIS);

        float[][] snap;
        string[] last;
        int count;
        bool has;
        lock (_gate)
        {
            snap = _data.Select(d => (float[])d.Clone()).ToArray();
            last = (string[])_last.Clone();
            count = _count;
            has = _hasSample;
        }

        int y = _pad + _titleH;
        for (int i = 0; i < SeriesCount; i++)
        {
            if ((_items & (1 << i)) == 0) continue;

            SelectObject(dc, _fontLabel);
            SetTextColor(dc, mutedC);
            var lr = new RECT { L = _pad, T = y, R = _w / 2, B = y + _rowH };
            DrawTextW(dc, LabelOf(1 << i), -1, ref lr, DT_SINGLELINE | DT_VCENTER | DT_NOPREFIX | DT_END_ELLIPSIS);

            SelectObject(dc, _fontValue);
            SetTextColor(dc, textC);
            var vr = new RECT { L = _w / 2, T = y, R = _w - _pad, B = y + _rowH };
            DrawTextW(dc, has ? last[i] : "-", -1, ref vr, DT_RIGHT | DT_SINGLELINE | DT_VCENTER | DT_NOPREFIX);

            if (_graphs)
            {
                int gx = _pad, gy = y + _rowH, gw = _w - _pad * 2, gh = _graphH;
                var box = new RECT { L = gx, T = gy, R = gx + gw, B = gy + gh };
                IntPtr gb = CreateSolidBrush(graphBg);
                FillRect(dc, ref box, gb);
                DeleteObject(gb);

                IntPtr gridPen = CreatePen(0, 1, gridC);
                IntPtr oldPen = SelectObject(dc, gridPen);
                Polyline(dc, new[] { new POINT { X = gx, Y = gy + gh / 2 }, new POINT { X = gx + gw, Y = gy + gh / 2 } }, 2);
                SelectObject(dc, oldPen);
                DeleteObject(gridPen);

                if (count >= 2)
                {
                    var (mn, mx) = RangeOf(i, snap[i], count);
                    var pts = new POINT[count];
                    for (int k = 0; k < count; k++)
                    {
                        int idx = Capacity - count + k;
                        double px = gx + (double)(Capacity - count + k) / (Capacity - 1) * (gw - 1);
                        double t = Math.Clamp((snap[i][idx] - mn) / (mx - mn), 0, 1);
                        pts[k] = new POINT { X = (int)Math.Round(px), Y = gy + gh - 1 - (int)Math.Round(t * (gh - 3)) };
                    }

                    var poly = new POINT[count + 2];
                    Array.Copy(pts, poly, count);
                    poly[count] = new POINT { X = pts[count - 1].X, Y = gy + gh - 1 };
                    poly[count + 1] = new POINT { X = pts[0].X, Y = gy + gh - 1 };

                    IntPtr fb = CreateSolidBrush(fillC);
                    IntPtr oldB = SelectObject(dc, fb);
                    IntPtr nullPen = GetStockObject(8);
                    IntPtr oldP = SelectObject(dc, nullPen);
                    Polygon(dc, poly, poly.Length);
                    SelectObject(dc, oldP);
                    SelectObject(dc, oldB);
                    DeleteObject(fb);

                    IntPtr lp = CreatePen(0, Math.Max(1, (int)Math.Round(1.5 * _scale)), accC);
                    IntPtr oldLp = SelectObject(dc, lp);
                    Polyline(dc, pts, count);
                    SelectObject(dc, oldLp);
                    DeleteObject(lp);
                }

                IntPtr fr = CreateSolidBrush(frameC);
                FrameRect(dc, ref box, fr);
                DeleteObject(fr);
            }

            y += _rowH + _graphH + _gap;
        }

        SelectObject(dc, oldFont);
    }

    private static IntPtr WindowProc(IntPtr h, uint msg, IntPtr w, IntPtr l)
    {
        switch (msg)
        {
            case WM_PAINT:
            {
                IntPtr hdc = BeginPaint(h, out var ps);
                try { _current?.Paint(hdc); }
                catch (Exception ex) { LogService.Error($"MetricsOverlay paint: {ex.Message}"); }
                EndPaint(h, ref ps);
                return IntPtr.Zero;
            }
            case WM_ERASEBKGND:
                return new IntPtr(1);
            case WM_NCHITTEST:
                return new IntPtr(-1);
            case WM_DESTROY:
                return IntPtr.Zero;
        }

        return DefWindowProcW(h, msg, w, l);
    }
}
