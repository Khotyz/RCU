using System.Runtime.InteropServices;
using Windows.UI;

namespace RedControlUtility.Services;

public sealed class MetricsOverlayService : IDisposable
{
    public const int ItemUsage = 1, ItemTemp = 2, ItemClock = 4, ItemPower = 8, ItemFan = 16, ItemVram = 32,
        ItemFps = 64, ItemFrametime = 128, ItemCpuUsage = 256, ItemCpuClock = 512, ItemRam = 1024,
        ItemProcCpu = 2048, ItemProcRam = 4096, ItemApi = 8192, ItemLow = 16384, ItemFrameGraph = 32768;

    public const int ItemCount = 16, AllItems = 0x3FFF, SelectableItems = 0xFFFF, FrameItems = ItemLow | ItemFrameGraph;
    private const int GpuMask = 0x3F, FpsMask = ItemFps | ItemFrametime, SysMask = ItemCpuUsage | ItemCpuClock | ItemRam, ProcMask = ItemProcCpu | ItemProcRam | ItemApi;
    private const int Capacity = 60;

    public const int LayoutPanel = 0, LayoutList = 1, LayoutLine = 2, LayoutGrid = 3;
    public const int PresetCustom = 6;
    public const int StyleTheme = 0, StyleBlack = 1, StyleOutline = 2, StyleBare = 3, StyleShadow = 4;
    public static readonly string[] Faces = { "Segoe UI", "Bahnschrift", "Consolas", "Cascadia Mono", "Arial" };

    public sealed record Preset(string NameKey, int Layout, int Columns, int Items);

    public static readonly Preset[] Presets =
    {
        new("Preset.Minimal", LayoutLine, 3, ItemFps | ItemFrametime),
        new("Preset.Gaming", LayoutLine, 3, ItemFps | ItemFrametime | ItemUsage | ItemTemp | ItemCpuUsage | ItemRam),
        new("Preset.Performance", LayoutPanel, 3, ItemFps | ItemFrametime | ItemUsage | ItemTemp | ItemPower | ItemCpuUsage | ItemRam),
        new("Preset.Thermals", LayoutList, 3, ItemUsage | ItemTemp | ItemClock | ItemPower | ItemFan),
        new("Preset.Full", LayoutGrid, 3, AllItems),
        new("Preset.Process", LayoutList, 3, ItemFps | ItemFrametime | ItemProcCpu | ItemProcRam | ItemApi),
    };

    private static readonly string[] LongKeys =
    {
        "Metric.Usage", "Metric.Temp", "Metric.Clock", "Metric.Power", "Metric.Fan", "Metric.Vram", "Metric.Fps",
        "Metric.Frametime", "Metric.CpuUsage", "Metric.CpuClock", "Metric.Ram", "Metric.ProcCpu", "Metric.ProcRam", "Metric.Api", "Metric.OnePercentLow", "Metric.FrameGraph"
    };

    private static readonly string[] ShortKeys =
    {
        "MetricShort.Usage", "MetricShort.Temp", "MetricShort.Clock", "MetricShort.Power", "MetricShort.Fan", "MetricShort.Vram", "MetricShort.Fps",
        "MetricShort.Frametime", "MetricShort.CpuUsage", "MetricShort.CpuClock", "MetricShort.Ram", "MetricShort.ProcCpu", "MetricShort.ProcRam", "MetricShort.Api", "MetricShort.OnePercentLow", "MetricShort.FrameGraph"
    };

    private static readonly string[] Samples =
    {
        "100%", "110 °C", "3000 MHz", "300 W", "5000 RPM", "99.9 GB", "999", "99.9 ms", "100%", "5000 MHz", "99.9 / 128 GB", "100%", "99.9 GB", "", "999 / 999", "99.9 ms"
    };

    private const string ClassName = "RcuMetricsWindow";
    private const uint WS_POPUP = 0x80000000;
    private const uint WS_EX_TOPMOST = 0x8, WS_EX_TRANSPARENT = 0x20, WS_EX_TOOLWINDOW = 0x80, WS_EX_LAYERED = 0x80000, WS_EX_NOACTIVATE = 0x08000000;
    private const uint WM_DESTROY = 2, WM_PAINT = 0xF, WM_ERASEBKGND = 0x14, WM_NCHITTEST = 0x84, WM_APP = 0x8000;
    private const uint LWA_ALPHA = 2, SWP_NOSIZE = 1, SWP_NOMOVE = 2, SWP_NOACTIVATE = 0x10, SWP_SHOWWINDOW = 0x40, SWP_NOZORDER = 4;
    private const uint DT_RIGHT = 2, DT_SINGLELINE = 0x20, DT_VCENTER = 4, DT_NOPREFIX = 0x800, DT_END_ELLIPSIS = 0x8000;
    private const uint SRCCOPY = 0x00CC0020;
    private const int SW_SHOWNOACTIVATE = 4;
    private const uint LWA_COLORKEY = 1, KeyColor = 0x010101;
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
    [StructLayout(LayoutKind.Sequential)] private struct SIZE { public int W, H; }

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
    [DllImport("user32.dll")] private static extern bool PostMessageW(IntPtr h, uint msg, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr h);
    [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr h, IntPtr dc);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr GetModuleHandleW(string? name);
    [DllImport("gdi32.dll")] private static extern bool RoundRect(IntPtr dc, int l, int t, int r, int b, int w, int h);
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
    [DllImport("gdi32.dll", CharSet = CharSet.Unicode)] private static extern bool GetTextExtentPoint32W(IntPtr dc, string s, int n, out SIZE size);

    private static bool _classRegistered;
    private static readonly WndProcDelegate Proc = WindowProc;
    private static MetricsOverlayService? _current;

    public static MetricsOverlayService Shared { get; } = new();

    private readonly double[] _val = Enumerable.Repeat(double.NaN, ItemCount).ToArray();
    private readonly float[][] _series = Enumerable.Range(0, ItemCount).Select(_ => new float[Capacity]).ToArray();
    private readonly object _gate = new();
    private int _count;
    private bool _hasSample;
    private string _ramText = "-";
    private double _ramTotal = 1;
    private string _apiText = string.Empty;
    private float[] _frames = new float[EtwFpsService.RingSize];
    private int _frameCount;
    private double _frameAvg = double.NaN, _low01 = double.NaN;
    private CancellationTokenSource? _cts;
    private bool _trackingFps;
    private bool _auto;
    private IntPtr _hwnd;
    private RECT _wa;
    private int _corner;
    private int _w, _h, _pad, _titleH, _rowH, _graphH, _gap, _cellW, _cellH, _cols, _lineH;
    private double _scale = 1;
    private IntPtr _fontTitle, _fontLabel, _fontValue;
    private int _items, _layout;
    private string _title = string.Empty;
    private int _style, _fanUnit, _alpha = 235;
    private bool _heat, _transparent, _square;
    private string _face = "Segoe UI";
    private double _fanPct = double.NaN;
    private bool _fanIsPct;
    private int _tempLimit = 110;
    private List<int> _order = new();

    private static uint Rgb(int r, int g, int b) => (uint)(r | (g << 8) | (b << 16));
    private static uint Of(Color c) => Rgb(c.R, c.G, c.B);
    private static Color Mix(Color a, Color b, double t) => Color.FromArgb(255,
        (byte)Math.Round(a.R + (b.R - a.R) * t),
        (byte)Math.Round(a.G + (b.G - a.G) * t),
        (byte)Math.Round(a.B + (b.B - a.B) * t));

    public bool IsShowing => _hwnd != IntPtr.Zero;

    public void Toggle()
    {
        _auto = false;
        if (IsShowing) Close();
        else Show();
    }

    public void ShowAuto()
    {
        if (IsShowing) return;
        _auto = true;
        Show();
    }

    public void CloseAuto()
    {
        if (_auto && IsShowing) Close();
        _auto = false;
    }

    public void Show()
    {
        if (IsShowing) return;
        lock (_gate)
        {
            _count = 0;
            _hasSample = false;
            foreach (var d in _series) Array.Clear(d);
            Array.Fill(_val, double.NaN);
            _apiText = string.Empty;
            _frames = new float[EtwFpsService.RingSize];
            _frameCount = 0;
            _frameAvg = _low01 = double.NaN;
        }

        SystemMetricsService.Shared.Reset();
        if (!CreateWindow()) return;
        StartSampling();
    }

    public void Reconfigure()
    {
        if (!IsShowing) return;
        StopSampling();
        DestroyWindow(_hwnd);
        _hwnd = IntPtr.Zero;
        FreeFonts();
        if (CreateWindow()) StartSampling();
    }

    public void Close()
    {
        StopSampling();
        if (_hwnd != IntPtr.Zero) DestroyWindow(_hwnd);
        _hwnd = IntPtr.Zero;
        FreeFonts();
        SystemMetricsService.Shared.Reset();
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
        CreateFontW(-(int)Math.Round(px * _scale), 0, 0, 0, weight, 0, 0, 0, 1, 0, 0, _transparent ? 4u : 5u, 0, _face);

    private void FreeFonts()
    {
        if (_fontTitle != IntPtr.Zero) DeleteObject(_fontTitle);
        if (_fontLabel != IntPtr.Zero) DeleteObject(_fontLabel);
        if (_fontValue != IntPtr.Zero) DeleteObject(_fontValue);
        _fontTitle = _fontLabel = _fontValue = IntPtr.Zero;
    }

    private int Measure(IntPtr font, string s)
    {
        IntPtr dc = GetDC(IntPtr.Zero);
        try
        {
            IntPtr old = SelectObject(dc, font);
            GetTextExtentPoint32W(dc, s, s.Length, out var sz);
            SelectObject(dc, old);
            return sz.W;
        }
        finally
        {
            ReleaseDC(IntPtr.Zero, dc);
        }
    }

    private bool Graphs => _layout == LayoutPanel;
    private bool HasGraph(int i) => i == 15 || (Graphs && i != 13);

    private string Sample(int i) => i switch
    {
        13 => _apiText.Length > 0 ? _apiText : "-",
        4 => _fanUnit switch { 1 => "100%", 2 => "5000 RPM (100%)", _ => Samples[4] },
        _ => Samples[i]
    };

    private void ComputeLayout()
    {
        _pad = (int)(12 * _scale);
        _gap = (int)(8 * _scale);
        _titleH = (int)(26 * _scale);
        _rowH = (int)((Graphs ? 20 : 22) * _scale);
        _graphH = (int)(30 * _scale);
        _lineH = (int)(20 * _scale);
        _cellH = (int)(38 * _scale);

        int n = _order.Count;
        switch (_layout)
        {
            case LayoutLine:
            {
                int w = _pad * 2;
                int sep = (int)(18 * _scale), inner = (int)(6 * _scale);
                for (int k = 0; k < n; k++)
                {
                    int i = _order[k];
                    w += Measure(_fontLabel, UiHelper.L(ShortKeys[i])) + inner + Measure(_fontValue, Sample(i));
                    if (k < n - 1) w += sep;
                }

                _w = w;
                _h = (int)(6 * _scale) * 2 + _lineH;
                break;
            }
            case LayoutGrid:
            {
                _cols = Math.Clamp(App.Settings.Current.MetricsColumns, 2, 4);
                int cw = 0;
                foreach (int i in _order) cw = Math.Max(cw, Math.Max(Measure(_fontLabel, UiHelper.L(ShortKeys[i])), Measure(_fontValue, Sample(i))));
                _cellW = cw;
                int cols = Math.Min(_cols, Math.Max(1, n));
                int rows = (n + cols - 1) / cols;
                int gx = (int)(18 * _scale), gy = (int)(6 * _scale);
                _w = _pad * 2 + cols * cw + (cols - 1) * gx;
                _h = (int)(6 * _scale) * 2 + rows * _cellH + (rows - 1) * gy;
                break;
            }
            default:
            {
                _w = (int)(250 * _scale);
                int rows = 0;
                foreach (int i in _order) rows += _rowH + (HasGraph(i) ? _graphH : 0);
                _h = _pad * 2 + _titleH + rows + Math.Max(0, n - 1) * (Graphs ? _gap : (int)(2 * _scale));
                break;
            }
        }
    }

    private void ComputePos(out int x, out int y)
    {
        int m = (int)(24 * _scale);
        x = _wa.L + m;
        y = _wa.T + m;
        if (_wa.R > _wa.L)
        {
            x = _corner switch { 1 or 3 => _wa.R - _w - m, 4 => _wa.L + (_wa.R - _wa.L - _w) / 2, _ => _wa.L + m };
            y = _corner switch { 2 or 3 => _wa.B - _h - m, _ => _wa.T + m };
        }
    }

    private int Radius() => _square ? 0 : Math.Min((int)(16 * _scale), _h);

    private bool CreateWindow()
    {
        var s = App.Settings.Current;
        _items = s.MetricsItems & SelectableItems;
        if (_items == 0) _items = ItemFps | ItemUsage;
        _layout = Math.Clamp(s.MetricsLayout, 0, 3);
        _corner = s.MetricsCorner;
        _title = App.Hardware.CurrentGpu.Name;
        _scale = Math.Max(1.0, GetDpiForSystem() / 96.0) * Math.Clamp(s.MetricsScale, 70, 200) / 100.0;
        _style = Math.Clamp(s.MetricsStyle, 0, 4);
        _transparent = _style is StyleOutline or StyleBare;
        _square = s.MetricsCorners == 1;
        _heat = s.MetricsHeat;
        _fanUnit = Math.Clamp(s.MetricsFanUnit, 0, 2);
        _face = Faces.Contains(s.MetricsFont) ? s.MetricsFont : Faces[0];
        _alpha = (int)Math.Round(Math.Clamp(s.MetricsOpacity, 30, 100) * 2.55);
        bool compact = _layout is LayoutLine or LayoutGrid;
        _order = Enumerable.Range(0, ItemCount).Where(i => (_items & (1 << i)) != 0 && !(compact && i == 15)).ToList();
        if (_order.Count == 0) _order = new List<int> { 6 };

        FreeFonts();
        _fontTitle = MakeFont(13, 700);
        _fontLabel = MakeFont(_layout is LayoutLine or LayoutGrid ? 11 : 12, 400);
        _fontValue = MakeFont(13, 600);
        ComputeLayout();

        EnsureClass();
        IntPtr mon = MonitorFromWindow(GetForegroundWindow(), 2);
        var mi = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
        _wa = default;
        if (GetMonitorInfoW(mon, ref mi)) _wa = mi.rcWork;
        ComputePos(out int x, out int y);

        _hwnd = CreateWindowExW(WS_EX_TOPMOST | WS_EX_TRANSPARENT | WS_EX_TOOLWINDOW | WS_EX_LAYERED | WS_EX_NOACTIVATE,
            ClassName, string.Empty, WS_POPUP, x, y, _w, _h, IntPtr.Zero, IntPtr.Zero, GetModuleHandleW(null), IntPtr.Zero);
        if (_hwnd == IntPtr.Zero) return false;

        _current = this;
        SetLayeredWindowAttributes(_hwnd, _transparent ? KeyColor : 0, (byte)_alpha, _transparent ? LWA_ALPHA | LWA_COLORKEY : LWA_ALPHA);
        if (!_transparent) SetWindowRgn(_hwnd, CreateRoundRectRgn(0, 0, _w + 1, _h + 1, Radius(), Radius()), true);
        ShowWindow(_hwnd, SW_SHOWNOACTIVATE);
        SetWindowPos(_hwnd, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE | SWP_SHOWWINDOW);
        return true;
    }

    private void Relayout()
    {
        if (_hwnd == IntPtr.Zero) return;
        ComputeLayout();
        ComputePos(out int x, out int y);
        SetWindowPos(_hwnd, HWND_TOPMOST, x, y, _w, _h, SWP_NOACTIVATE);
        if (!_transparent) SetWindowRgn(_hwnd, CreateRoundRectRgn(0, 0, _w + 1, _h + 1, Radius(), Radius()), true);
        InvalidateRect(_hwnd, IntPtr.Zero, false);
    }

    private void StartSampling()
    {
        StopSampling();
        _cts = new CancellationTokenSource();
        var token = _cts.Token;
        int items = _items;
        int fanUnit = _fanUnit;
        int interval = Math.Clamp(App.Settings.Current.SensorIntervalMs, 500, 2000);
        bool needFps = (items & FpsMask) != 0;
        bool needFrames = _order.Contains(14) || _order.Contains(15);
        if (needFps)
        {
            App.Hardware.SetFpsTracking(true);
            _trackingFps = true;
        }

        _ = Task.Run(async () =>
        {
            using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(interval));
            try
            {
                do
                {
                    var v = new double[ItemCount];
                    Array.Fill(v, double.NaN);
                    string ram = "-", api = string.Empty;
                    double fanPct = double.NaN;
                    bool fanIsPct = false;
                    int tempLimit = 110;
                    double ramTotal = 1;
                    bool sysSampled = false;
                    FrameStats? frameStats = null;

                    if ((items & GpuMask) != 0)
                    {
                        var g = App.Hardware.ReadMetrics();
                        if (g.Valid)
                        {
                            if (g.GpuUsage.HasValue) v[0] = g.GpuUsage.Value;
                            var temp = g.TempHotspotC ?? g.TempEdgeC;
                            if (temp.HasValue)
                            {
                                v[1] = temp.Value;
                                tempLimit = App.Hardware.TempLimit(g.TempHotspotC.HasValue);
                            }
                            if (g.GpuClockMhz.HasValue) v[2] = g.GpuClockMhz.Value;
                            var pw = g.BoardPowerW ?? g.PowerW;
                            if (pw.HasValue) v[3] = pw.Value;
                            if (g.FanDutyPercent.HasValue) fanPct = g.FanDutyPercent.Value;
                            if (fanUnit == 1 && g.FanDutyPercent.HasValue)
                            {
                                v[4] = g.FanDutyPercent.Value;
                                fanIsPct = true;
                            }
                            else if (g.FanRpm.HasValue)
                            {
                                v[4] = g.FanRpm.Value;
                            }
                            if (g.VramUsedMb.HasValue) v[5] = g.VramUsedMb.Value;
                        }
                    }

                    if (needFps)
                    {
                        int? fps = App.Hardware.ReadFps();
                        if (fps.HasValue)
                        {
                            v[6] = fps.Value;
                            if (fps.Value > 0) v[7] = 1000.0 / fps.Value;
                        }
                        else
                        {
                            if ((items & ProcMask) == 0)
                            {
                                SystemMetricsService.Shared.Sample(true, false);
                                sysSampled = true;
                            }

                            if (EtwFpsService.Shared.Start())
                            {
                                var ef = EtwFpsService.Shared.Read(SystemMetricsService.Shared.TargetPid);
                                if (ef.HasValue)
                                {
                                    v[6] = ef.Value.Fps;
                                    v[7] = ef.Value.FrametimeMs;
                                }
                            }
                        }
                    }

                    if (needFrames)
                    {
                        if ((items & ProcMask) == 0 && !sysSampled) SystemMetricsService.Shared.Sample(true, false);
                        if (EtwFpsService.Shared.Start())
                        {
                            frameStats = EtwFpsService.Shared.ReadFrames(SystemMetricsService.Shared.TargetPid);
                            if (frameStats != null && !double.IsNaN(frameStats.Low1Fps)) v[14] = frameStats.Low1Fps;
                        }
                    }

                    if ((items & (SysMask | ProcMask)) != 0)
                    {
                        var sys = SystemMetricsService.Shared.Sample((items & ProcMask) != 0, (items & ItemCpuClock) != 0);
                        if (sys.CpuUsage.HasValue) v[8] = sys.CpuUsage.Value;
                        if (sys.CpuClockMhz.HasValue) v[9] = sys.CpuClockMhz.Value;
                        if (sys.RamTotalGb > 0)
                        {
                            v[10] = sys.RamUsedGb;
                            ramTotal = sys.RamTotalGb;
                            ram = $"{sys.RamUsedGb:0.0} / {sys.RamTotalGb:0} GB";
                        }

                        if (sys.ProcCpu.HasValue) v[11] = sys.ProcCpu.Value;
                        if (sys.ProcRamMb.HasValue) v[12] = sys.ProcRamMb.Value;
                        api = sys.Api;
                    }

                    bool apiChanged;
                    lock (_gate)
                    {
                        for (int i = 0; i < ItemCount; i++)
                        {
                            var d = _series[i];
                            Array.Copy(d, 1, d, 0, Capacity - 1);
                            d[Capacity - 1] = double.IsNaN(v[i]) ? 0 : (float)v[i];
                            _val[i] = v[i];
                        }

                        if (_count < Capacity) _count++;
                        _frames = frameStats?.Frames ?? new float[EtwFpsService.RingSize];
                        _frameCount = frameStats?.Count ?? 0;
                        _frameAvg = frameStats?.AverageMs ?? double.NaN;
                        _low01 = frameStats?.Low01Fps ?? double.NaN;
                        _ramText = ram;
                        _ramTotal = ramTotal;
                        _fanPct = fanPct;
                        _fanIsPct = fanIsPct;
                        _tempLimit = tempLimit;
                        apiChanged = (items & ItemApi) != 0 && api != _apiText;
                        _apiText = api;
                        _hasSample = true;
                    }

                    IntPtr h = _hwnd;
                    if (h != IntPtr.Zero)
                    {
                        if (apiChanged && _layout is LayoutLine or LayoutGrid) PostMessageW(h, WM_APP, IntPtr.Zero, IntPtr.Zero);
                        else InvalidateRect(h, IntPtr.Zero, false);
                    }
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
        EtwFpsService.Shared.Stop();
        if (_trackingFps)
        {
            App.Hardware.SetFpsTracking(false);
            _trackingFps = false;
        }
    }

    private static string Mem(double mb) => mb >= 1024 ? $"{mb / 1024:0.0} GB" : $"{mb:0} MB";

    private string Fmt(int i, double v, string ram, string api)
    {
        if (i == 13) return api.Length > 0 ? api : "-";
        if (i == 10) return ram;
        if (double.IsNaN(v)) return "-";
        return i switch
        {
            0 or 8 or 11 => $"{v:0}%",
            1 => $"{v:0} °C",
            2 or 9 => $"{v:0} MHz",
            3 => $"{v:0} W",
            4 => $"{v:0} RPM",
            5 or 12 => Mem(v),
            6 => $"{v:0}",
            7 => $"{v:0.0} ms",
            _ => "-"
        };
    }

    private static (double Min, double Max) FrameRange(float[] d, int count)
    {
        var tail = new float[count];
        Array.Copy(d, d.Length - count, tail, 0, count);
        Array.Sort(tail);
        double p99 = tail[Math.Min(count - 1, (int)(count * 0.99))];
        return (0, Math.Max(20, p99 * 1.3));
    }

    private static string FanText(double rpm, double pct, bool isPct, int unit)
    {
        if (double.IsNaN(rpm)) return "-";
        if (isPct) return $"{rpm:0}%";
        if (unit == 2 && !double.IsNaN(pct)) return $"{rpm:0} RPM ({pct:0}%)";
        return $"{rpm:0} RPM";
    }

    private static uint HeatColor(int i, double v, uint fallback, int tempLimit)
    {
        if (double.IsNaN(v)) return fallback;
        double warn, hot;
        switch (i)
        {
            case 0:
            case 8:
                warn = 70;
                hot = 90;
                break;
            case 1:
                warn = tempLimit - 25;
                hot = tempLimit - 10;
                break;
            default:
                return fallback;
        }

        return v >= hot ? Rgb(236, 84, 72) : v >= warn ? Rgb(240, 190, 62) : Rgb(92, 204, 112);
    }

    private static (double Min, double Max) RangeOf(int i, float[] d, int count, double ramTotal, bool fanPct = false)
    {
        if (i == 4 && fanPct) return (0, 100);
        float max = 0;
        for (int k = Capacity - count; k < Capacity; k++) max = Math.Max(max, d[k]);
        return i switch
        {
            0 or 8 or 11 => (0, 100),
            1 => (0, Math.Max(100, max * 1.05)),
            2 or 9 => (0, Math.Max(500, max * 1.1)),
            3 => (0, Math.Max(50, max * 1.1)),
            4 => (0, Math.Max(1000, max * 1.1)),
            6 or 14 => (0, Math.Max(60, max * 1.1)),
            7 => (0, Math.Max(33, max * 1.1)),
            10 => (0, Math.Max(1, ramTotal)),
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

    private static void Fill(IntPtr dc, RECT r, uint color)
    {
        IntPtr b = CreateSolidBrush(color);
        FillRect(dc, ref r, b);
        DeleteObject(b);
    }

    private void Text(IntPtr dc, IntPtr font, uint color, string s, RECT r, uint flags)
    {
        SelectObject(dc, font);
        if (_transparent)
        {
            int o = Math.Max(1, (int)Math.Round(_scale));
            var sh = new RECT { L = r.L + o, T = r.T + o, R = r.R + o, B = r.B + o };
            SetTextColor(dc, 0);
            DrawTextW(dc, s, -1, ref sh, flags | DT_SINGLELINE | DT_NOPREFIX | DT_END_ELLIPSIS);
        }

        SetTextColor(dc, color);
        DrawTextW(dc, s, -1, ref r, flags | DT_SINGLELINE | DT_NOPREFIX | DT_END_ELLIPSIS);
    }

    private void Draw(IntPtr dc)
    {
        var c = ThemeService.Colors;
        uint bgC = Of(c.Surface), textC = Of(c.Text), mutedC = Of(c.Muted), accC = Of(c.AccentText), frameC = Of(c.ControlBorder), gridC = Of(c.Border);
        uint graphBg = Of(Mix(c.Surface, c.Window, 0.6));
        uint fillC = Of(Mix(c.Surface, c.AccentText, 0.32));
        bool frameOn = true;
        if (_style == StyleBlack)
        {
            bgC = Rgb(12, 12, 14);
            textC = Rgb(240, 240, 240);
            mutedC = Rgb(150, 150, 156);
            frameC = Rgb(56, 56, 62);
            gridC = Rgb(44, 44, 50);
            graphBg = Rgb(22, 22, 26);
            fillC = Of(Mix(Color.FromArgb(255, 12, 12, 14), c.AccentText, 0.32));
        }
        else if (_style == StyleShadow)
        {
            bgC = Rgb(0, 0, 0);
            textC = Rgb(246, 246, 246);
            mutedC = Rgb(200, 200, 206);
            gridC = Rgb(60, 60, 66);
            graphBg = Rgb(20, 20, 22);
            fillC = Of(Mix(Color.FromArgb(255, 0, 0, 0), c.AccentText, 0.32));
            frameOn = false;
        }
        else if (_transparent)
        {
            bgC = KeyColor;
            textC = Rgb(246, 246, 246);
            mutedC = Rgb(200, 200, 206);
            frameC = _style == StyleOutline ? accC : KeyColor;
            frameOn = _style == StyleOutline;
            gridC = Rgb(84, 84, 90);
            graphBg = Rgb(16, 16, 18);
            fillC = Of(Mix(Color.FromArgb(255, 16, 16, 18), c.AccentText, 0.32));
        }

        Fill(dc, new RECT { L = 0, T = 0, R = _w, B = _h }, bgC);
        if (frameOn)
        {
            IntPtr outerPen = CreatePen(0, _style == StyleOutline ? Math.Max(1, (int)Math.Round(_scale)) : 1, frameC);
            IntPtr oldOuterPen = SelectObject(dc, outerPen);
            IntPtr oldOuterBrush = SelectObject(dc, GetStockObject(5));
            int rr = Radius();
            RoundRect(dc, 0, 0, _w, _h, rr, rr);
            SelectObject(dc, oldOuterBrush);
            SelectObject(dc, oldOuterPen);
            DeleteObject(outerPen);
        }

        SetBkMode(dc, 1);
        IntPtr oldFont = SelectObject(dc, _fontLabel);

        double[] val;
        float[][] ser;
        int count;
        bool has;
        string ram, api;
        double ramTotal;
        float[] frames;
        int frameCount;
        double frameAvg, low01, fanPct;
        bool fanIsPct;
        int tempLimit;
        lock (_gate)
        {
            fanPct = _fanPct;
            fanIsPct = _fanIsPct;
            tempLimit = _tempLimit;
            frames = _frames;
            frameCount = _frameCount;
            frameAvg = _frameAvg;
            low01 = _low01;
            val = (double[])_val.Clone();
            ser = _series.Select(d => (float[])d.Clone()).ToArray();
            count = _count;
            has = _hasSample;
            ram = _ramText;
            api = _apiText;
            ramTotal = _ramTotal;
        }

        string F(int i)
        {
            if (!has) return "-";
            if (i == 14) return double.IsNaN(val[14]) ? "-" : double.IsNaN(low01) ? $"{val[14]:0}" : $"{val[14]:0} / {low01:0}";
            if (i == 15) return frameCount > 0 && !double.IsNaN(frameAvg) ? $"{frameAvg:0.0} ms" : "-";
            if (i == 4) return FanText(val[4], fanPct, fanIsPct, _fanUnit);
            return Fmt(i, val[i], ram, api);
        }

        uint Value(int i)
        {
            if (i == 6) return accC;
            return _heat && has ? HeatColor(i, val[i], textC, tempLimit) : textC;
        }

        if (_layout == LayoutLine)
        {
            int x = _pad;
            int top = (_h - _lineH) / 2;
            int inner = (int)(6 * _scale), sep = (int)(18 * _scale);
            for (int k = 0; k < _order.Count; k++)
            {
                int i = _order[k];
                string label = UiHelper.L(ShortKeys[i]);
                int lw = Measure(_fontLabel, label), vw = Measure(_fontValue, Sample(i));
                Text(dc, _fontLabel, mutedC, label, new RECT { L = x, T = top, R = x + lw + 2, B = top + _lineH }, DT_VCENTER);
                x += lw + inner;
                Text(dc, _fontValue, Value(i), F(i), new RECT { L = x, T = top, R = x + vw + 2, B = top + _lineH }, DT_VCENTER);
                x += vw;
                if (k < _order.Count - 1)
                {
                    int sx = x + sep / 2;
                    Fill(dc, new RECT { L = sx, T = top + (int)(3 * _scale), R = sx + 1, B = top + _lineH - (int)(3 * _scale) }, gridC);
                    x += sep;
                }
            }
        }
        else if (_layout == LayoutGrid)
        {
            int cols = Math.Min(_cols, Math.Max(1, _order.Count));
            int gx = (int)(18 * _scale), gy = (int)(6 * _scale);
            int baseY = (int)(6 * _scale);
            for (int k = 0; k < _order.Count; k++)
            {
                int i = _order[k];
                int col = k % cols, row = k / cols;
                int x = _pad + col * (_cellW + gx);
                int y = baseY + row * (_cellH + gy);
                Text(dc, _fontLabel, mutedC, UiHelper.L(ShortKeys[i]), new RECT { L = x, T = y, R = x + _cellW, B = y + _cellH / 2 }, DT_VCENTER);
                Text(dc, _fontValue, Value(i), F(i), new RECT { L = x, T = y + _cellH / 2 - (int)(2 * _scale), R = x + _cellW, B = y + _cellH - (int)(2 * _scale) }, DT_VCENTER);
            }
        }
        else
        {
            Text(dc, _fontTitle, textC, _title, new RECT { L = _pad, T = _pad - (int)(2 * _scale), R = _w - _pad, B = _pad + _titleH - (int)(2 * _scale) }, DT_VCENTER);
            int y = _pad + _titleH;
            int rowGap = Graphs ? _gap : (int)(2 * _scale);
            foreach (int i in _order)
            {
                Text(dc, _fontLabel, mutedC, UiHelper.L(LongKeys[i]), new RECT { L = _pad, T = y, R = _w * 11 / 20, B = y + _rowH }, DT_VCENTER);
                Text(dc, _fontValue, Value(i), F(i), new RECT { L = _w * 9 / 20, T = y, R = _w - _pad, B = y + _rowH }, DT_RIGHT | DT_VCENTER);

                if (HasGraph(i))
                {
                    int gx = _pad, gy = y + _rowH, gw = _w - _pad * 2, gh = _graphH;
                    var box = new RECT { L = gx, T = gy, R = gx + gw, B = gy + gh };
                    Fill(dc, box, graphBg);

                    IntPtr gridPen = CreatePen(0, 1, gridC);
                    IntPtr oldPen = SelectObject(dc, gridPen);
                    Polyline(dc, new[] { new POINT { X = gx, Y = gy + gh / 2 }, new POINT { X = gx + gw, Y = gy + gh / 2 } }, 2);
                    SelectObject(dc, oldPen);
                    DeleteObject(gridPen);

                    float[] data = i == 15 ? frames : ser[i];
                    int cnt = i == 15 ? frameCount : count;
                    int cap = i == 15 ? EtwFpsService.RingSize : Capacity;
                    if (cnt >= 2)
                    {
                        var (mn, mx) = i == 15 ? FrameRange(data, cnt) : RangeOf(i, data, cnt, ramTotal, fanIsPct);
                        var pts = new POINT[cnt];
                        for (int k = 0; k < cnt; k++)
                        {
                            int idx = cap - cnt + k;
                            double px = gx + (double)idx / (cap - 1) * (gw - 1);
                            double t = Math.Clamp((data[idx] - mn) / (mx - mn), 0, 1);
                            pts[k] = new POINT { X = (int)Math.Round(px), Y = gy + gh - 1 - (int)Math.Round(t * (gh - 3)) };
                        }

                        var poly = new POINT[cnt + 2];
                        Array.Copy(pts, poly, cnt);
                        poly[cnt] = new POINT { X = pts[cnt - 1].X, Y = gy + gh - 1 };
                        poly[cnt + 1] = new POINT { X = pts[0].X, Y = gy + gh - 1 };

                        IntPtr fb = CreateSolidBrush(fillC);
                        IntPtr oldB = SelectObject(dc, fb);
                        IntPtr oldP = SelectObject(dc, GetStockObject(8));
                        Polygon(dc, poly, poly.Length);
                        SelectObject(dc, oldP);
                        SelectObject(dc, oldB);
                        DeleteObject(fb);

                        IntPtr lp = CreatePen(0, Math.Max(1, (int)Math.Round(1.5 * _scale)), accC);
                        IntPtr oldLp = SelectObject(dc, lp);
                        Polyline(dc, pts, cnt);
                        SelectObject(dc, oldLp);
                        DeleteObject(lp);
                    }

                    IntPtr fr = CreateSolidBrush(frameC);
                    FrameRect(dc, ref box, fr);
                    DeleteObject(fr);
                    y += _graphH;
                }

                y += _rowH + rowGap;
            }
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
            case WM_APP:
                _current?.Relayout();
                return IntPtr.Zero;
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
