using System.Collections.ObjectModel;
using System.Diagnostics;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Navigation;
using RedControlUtility.Models;
using RedControlUtility.Services;
using RedControlUtility.Services.Adlx;
using static RedControlUtility.UiHelper;

namespace RedControlUtility.Views;

public sealed partial class DashboardPage : Page
{
    private readonly List<StatTile> _all = new()
    {
        new StatTile { TitleKey = "Stat.GpuUsage", TipKey = "StatTip.GpuUsage", Unit = "%" },
        new StatTile { TitleKey = "Stat.GpuClock", TipKey = "StatTip.GpuClock", Unit = "MHz" },
        new StatTile { TitleKey = "Stat.VramClock", TipKey = "StatTip.VramClock", Unit = "MHz", Optional = true },
        new StatTile { TitleKey = "Stat.TempEdge", TipKey = "StatTip.TempEdge", Unit = "°C", Optional = true },
        new StatTile { TitleKey = "Stat.TempHotspot", TipKey = "StatTip.TempHotspot", Unit = "°C", Optional = true },
        new StatTile { TitleKey = "Stat.TempMemory", TipKey = "StatTip.TempMemory", Unit = "°C", Optional = true },
        new StatTile { TitleKey = "Stat.Power", TipKey = "StatTip.Power", Unit = "W", Optional = true },
        new StatTile { TitleKey = "Stat.Fan", TipKey = "StatTip.Fan", Unit = "RPM", Optional = true },
        new StatTile { TitleKey = "Stat.VramUsed", TipKey = "StatTip.VramUsed", Unit = "MB", Optional = true },
        new StatTile { TitleKey = "Stat.Voltage", TipKey = "StatTip.Voltage", Unit = "mV" },
        new StatTile { TitleKey = "Stat.FanDuty", TipKey = "StatTip.FanDuty", Unit = "%", Optional = true },
    };

    private readonly ObservableCollection<StatTile> _tiles = new();

    public DashboardPage()
    {
        InitializeComponent();
        foreach (var t in _all) _tiles.Add(t);
        TilesView.ItemsSource = _tiles;
    }

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        MetricsHistory.Clear();
        App.Sensors.Updated += OnSensors;
        App.Sensors.Start(App.Settings.Current.SensorIntervalMs);
        App.Engine.ActiveChanged += OnActiveChanged;
        App.Localization.LanguageChanged += RefreshAll;
        ThemeService.Changed += OnThemeChanged;
        SensorRecorderService.StateChanged += OnRecorderChanged;
        RefreshAll();
        UpdateTiles(App.Sensors.Latest);
        UpdateRecordButton();
        StartVrrWatch();
    }

    protected override void OnNavigatedFrom(NavigationEventArgs e)
    {
        base.OnNavigatedFrom(e);
        StopVrrWatch();
        App.Sensors.Updated -= OnSensors;
        App.Sensors.Stop();
        App.Engine.ActiveChanged -= OnActiveChanged;
        App.Localization.LanguageChanged -= RefreshAll;
        ThemeService.Changed -= OnThemeChanged;
        SensorRecorderService.StateChanged -= OnRecorderChanged;
    }

    private void OnThemeChanged() => DispatcherQueue.TryEnqueue(FillSystemCheck);

    private void OnRecorderChanged() => DispatcherQueue.TryEnqueue(UpdateRecordButton);

    private void UpdateRecordButton()
    {
        RecordButton.Content = L(SensorRecorderService.IsRecording ? "History.StopRecord" : "History.Record");
    }

    private void Record_Click(object sender, RoutedEventArgs e)
    {
        if (SensorRecorderService.IsRecording)
        {
            long rows = SensorRecorderService.Rows;
            SensorRecorderService.Stop();
            Show(StatusBar, InfoBarSeverity.Success, L("History.Saved", rows));
            return;
        }

        IntPtr hwnd = App.MainWindowInstance != null ? WinRT.Interop.WindowNative.GetWindowHandle(App.MainWindowInstance) : IntPtr.Zero;
        string? path = NativeFileDialog.ShowSaveDialog(hwnd, $"{L("History.FileFilter")}\0*.csv\0", "csv", $"RCU-sensors-{DateTime.Now:yyyyMMdd-HHmm}.csv", L("History.Record"));
        if (path == null) return;
        if (!SensorRecorderService.Start(path))
        {
            Show(StatusBar, InfoBarSeverity.Error, L("History.RecordFailed"));
            return;
        }

        Show(StatusBar, InfoBarSeverity.Informational, L("History.Recording", path));
    }

    private void StatTip_Opened(object sender, RoutedEventArgs e) => UiHelper.PaintTip((ToolTip)sender);

    private void OnSensors(MetricsSnapshot s) => DispatcherQueue.TryEnqueue(() => UpdateTiles(s));
    private void OnActiveChanged(AppProfile? p) => DispatcherQueue.TryEnqueue(UpdateActive);

    private void RefreshAll()
    {
        UpdateRecordButton();
        var hw = App.Hardware;
        var gpu = hw.CurrentGpu;

        GpuNameText.Text = gpu.Name;
        GpuArchText.Text = gpu.Architecture == GpuArchitecture.Unknown ? L("Dashboard.ArchUnknown") : gpu.ArchitectureText;

        InfoGrid.Children.Clear();
        InfoGrid.RowDefinitions.Clear();
        int row = 0;
        void Add(string key, string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return;
            InfoGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var k = new TextBlock { Text = L(key), Opacity = 0.7 };
            var v = new TextBlock { Text = value, IsTextSelectionEnabled = true, TextWrapping = TextWrapping.Wrap };
            UiHelper.SetTip(k, L(key.Replace("Info.", "InfoTip.")));
            UiHelper.SetTip(v, L(key.Replace("Info.", "InfoTip.")));
            Grid.SetRow(k, row); Grid.SetColumn(k, 0);
            Grid.SetRow(v, row); Grid.SetColumn(v, 1);
            InfoGrid.Children.Add(k);
            InfoGrid.Children.Add(v);
            row++;
        }

        Add("Info.DeviceId", string.IsNullOrEmpty(gpu.DeviceId) ? string.Empty : $"{gpu.VendorId}:{gpu.DeviceId}" + (string.IsNullOrEmpty(gpu.RevisionId) ? string.Empty : $" (rev {gpu.RevisionId})"));
        Add("Info.Vram", gpu.VramMb > 0 ? $"{gpu.VramMb} MB {gpu.VramType}".Trim() : string.Empty);
        Add("Info.Type", gpu.FromAdlx ? (gpu.IsDiscrete ? L("Info.Discrete") : L("Info.Integrated")) : string.Empty);
        Add("Info.Driver", gpu.DriverVersion);
        Add("Info.Bios", gpu.BiosVersion);
        Add("Info.Subsystem", string.IsNullOrEmpty(gpu.SubSystemId) ? string.Empty : $"{gpu.SubSystemVendorId}:{gpu.SubSystemId}");
        Add("Info.Pcie", PcieLinkService.Read(gpu.DeviceId));
        Add("Info.Backend", hw.AdlxAvailable ? $"{hw.BackendName}  (ADLX {hw.AdlxVersion})" : hw.BackendName);

        FillSystemCheck();

        if (!hw.AdlxAvailable)
        {
            Show(StatusBar, InfoBarSeverity.Warning, L("Dashboard.NoAdlxTitle"), L("Dashboard.NoAdlxMsg"));
        }
        else
        {
            StatusBar.IsOpen = false;
        }

        PresetCard.Visibility = hw.Caps.Tuning.AnyTuning ? Visibility.Visible : Visibility.Collapsed;
        foreach (var t in _all) { t.Title = L(t.TitleKey); t.Tip = L(t.TipKey); }
        UsageChart.Title = L("History.Usage");
        TempChart.Title = L("History.Temp");
        PowerChart.Title = L("History.Power");
        FanChart.Title = L("History.Fan");
        HistoryWindowText.Text = L("History.Window", MetricsHistory.Capacity * App.Settings.Current.SensorIntervalMs / 1000);
        UpdateActive();
    }

    private int _checkVersion;
    private string _vrrSignature = string.Empty;
    private DispatcherQueueTimer? _vrrTimer;

    private void FillSystemCheck()
    {
        SystemCheckPanel.Children.Clear();
        AppendSystemRows(SystemCheckPanel, SystemCheckService.Read());
        _vrrSignature = string.Empty;
        _ = FillAdaptiveSyncAsync(++_checkVersion);
    }

    private async Task FillAdaptiveSyncAsync(int version)
    {
        var rows = await Task.Run(SystemCheckService.ReadAdaptiveSync);
        if (version != _checkVersion) return;
        string signature = string.Join("|", rows.Select(r => $"{r.Name}:{r.Status}:{r.State}"));
        if (signature == _vrrSignature) return;
        _vrrSignature = signature;
        SystemCheckVrrPanel.Children.Clear();
        AppendSystemRows(SystemCheckVrrPanel, rows);
    }

    private void StartVrrWatch()
    {
        _vrrTimer ??= DispatcherQueue.CreateTimer();
        _vrrTimer.Interval = TimeSpan.FromSeconds(3);
        _vrrTimer.Tick -= VrrTick;
        _vrrTimer.Tick += VrrTick;
        _vrrTimer.Start();
        App.DisplayPersistence.Changed += OnDisplayStateChanged;
    }

    private void StopVrrWatch()
    {
        _vrrTimer?.Stop();
        App.DisplayPersistence.Changed -= OnDisplayStateChanged;
    }

    private void VrrTick(DispatcherQueueTimer sender, object args) => _ = FillAdaptiveSyncAsync(++_checkVersion);

    private void OnDisplayStateChanged() => DispatcherQueue.TryEnqueue(() => _ = FillAdaptiveSyncAsync(++_checkVersion));

    private void AppendSystemRows(StackPanel panel, List<SystemCheckRow> rows)
    {
        var colors = ThemeService.Colors;
        foreach (var row in rows)
        {
            bool on = row.State == SystemCheckState.Active;
            var dotColor = on ? colors.Accent : colors.Muted;
            var dot = new Grid { Width = 16, Height = 16, VerticalAlignment = VerticalAlignment.Center };
            if (on)
            {
                var glowColor = dotColor;
                glowColor.A = 70;
                dot.Children.Add(new Microsoft.UI.Xaml.Shapes.Ellipse { Width = 16, Height = 16, Fill = new SolidColorBrush(glowColor) });
            }

            dot.Children.Add(new Microsoft.UI.Xaml.Shapes.Ellipse
            {
                Width = 9,
                Height = 9,
                Fill = new SolidColorBrush(dotColor),
                Opacity = on ? 1 : 0.5,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            });

            var line = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
            line.Children.Add(dot);
            line.Children.Add(new TextBlock { Text = row.Name, VerticalAlignment = VerticalAlignment.Center });
            line.Children.Add(new TextBlock { Text = row.Status, Opacity = 0.7, VerticalAlignment = VerticalAlignment.Center });
            UiHelper.SetTip(line, row.Tip);
            if (row.Note.Length == 0)
            {
                panel.Children.Add(line);
                continue;
            }

            var block = new StackPanel { Spacing = 2 };
            block.Children.Add(line);
            block.Children.Add(new TextBlock { Text = row.Note, Opacity = 0.6, FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(26, 0, 0, 0) });
            panel.Children.Add(block);
        }

        SystemCheckCard.Visibility = SystemCheckPanel.Children.Count + SystemCheckVrrPanel.Children.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void UpdateActive()
    {
        var a = App.Engine.Active;
        ActiveAppText.Text = a != null
            ? L("Dashboard.ActiveAppOn", a.Name)
            : (App.Settings.Current.PerAppProfilesEnabled ? L("Dashboard.ActiveAppNone") : L("Dashboard.ActiveAppDisabled"));
    }

    private void UpdateHistory()
    {
        UsageChart.Refresh();
        TempChart.Refresh();
        PowerChart.Refresh();
        FanChart.Refresh();
    }

    private int? _lastVolt;
    private readonly bool[] _seen = new bool[16];

    private void UpdateTiles(MetricsSnapshot s)
    {
        static string N(double? v, string f = "0") => v.HasValue ? v.Value.ToString(f) : "—";
        static string I(int? v) => v.HasValue ? v.Value.ToString() : "—";
        static double F(double? v, double max) => v.HasValue ? Math.Clamp(v.Value / max * 100, 0, 100) : 0;

        void Set(int i, string value, double fraction)
        {
            _all[i].Value = value;
            _all[i].Fraction = fraction;
        }

        double? Pos(double? v) => v.HasValue && v.Value > 0 ? v : null;
        int? PosI(int? v) => v.HasValue && v.Value > 0 ? v : null;
        double? mem = Pos(s.TempMemoryC), hot = Pos(s.TempHotspotC), edge = Pos(s.TempEdgeC);
        double? pw = Pos(s.BoardPowerW ?? s.PowerW);
        int? voltNow = PosI(s.VoltageMv);
        if (voltNow.HasValue) _lastVolt = voltNow;
        int? fan = s.FanRpm, vclk = PosI(s.VramClockMhz), volt = voltNow ?? _lastVolt, vused = s.VramUsedMb;

        Set(0, N(s.GpuUsage), F(s.GpuUsage, 100));
        Set(1, I(s.GpuClockMhz), F(s.GpuClockMhz, 3500));
        Set(2, I(vclk), F(vclk, 2500));
        Set(3, N(edge), F(edge, 110));
        Set(4, N(hot), F(hot, 110));
        Set(5, N(mem), F(mem, 110));
        Set(6, N(pw), F(pw, 400));
        Set(7, I(fan), F(fan, 4000));
        Set(8, I(vused), F(vused, Math.Max(1, App.Hardware.CurrentGpu.VramMb)));
        Set(9, I(volt), F(volt, 1300));
        int? duty = s.FanDutyPercent;
        Set(10, I(duty), F(duty, 100));
        UpdateHistory();

        bool real = s.GpuUsage.HasValue || s.GpuClockMhz.HasValue || s.TempEdgeC.HasValue;
        if (!real) return;
        bool[] has = { true, true, vclk.HasValue, edge.HasValue, hot.HasValue, mem.HasValue, pw.HasValue, fan.HasValue, vused.HasValue, volt.HasValue, duty.HasValue };
        for (int i = 0; i < _all.Count; i++)
        {
            _seen[i] |= has[i];
            _all[i].HasValue = _seen[i];
        }

        var want = _all.Where(t => !t.Optional || t.HasValue).ToList();
        if (!want.SequenceEqual(_tiles))
        {
            _tiles.Clear();
            foreach (var t in want) _tiles.Add(t);
        }
    }

    private async void Preset_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string key }) return;
        var hw = App.Hardware;
        try
        {
            if (key == "Balanced")
            {
                var r = await Task.Run(() => hw.ResetTuningToFactory());
                if (r.Succeeded())
                {
                    TuningPersistenceService.Forget();
                    Show(StatusBar, InfoBarSeverity.Success, L("Tuning.FactoryDone"));
                }
                else
                {
                    Show(StatusBar, InfoBarSeverity.Error, L("Msg.ApplyFailed"), r.Describe());
                    if (hw.LastResetFailed && await OfferRestoreBaselineAsync(XamlRoot) is { } restored) ShowReport(StatusBar, restored);
                }
                return;
            }

            var current = await Task.Run(() => hw.ReadTuning());
            var settings = PresetService.Build(key, hw.Caps.Tuning, current, hw.TuningBaseline);
            if (settings == null)
            {
                Show(StatusBar, InfoBarSeverity.Warning, L("Presets.Unsupported"));
                return;
            }

            var (report, kept) = await ApplyTuningSafeAsync(XamlRoot, settings);
            if (!kept) Show(StatusBar, InfoBarSeverity.Warning, L("Safe.Reverted"));
            else ShowReport(StatusBar, report);
        }
        catch (Exception ex)
        {
            LogService.Error($"Preset {key}: {ex.Message}");
            Show(StatusBar, InfoBarSeverity.Error, L("Msg.ApplyFailed"), ex.Message);
        }
    }

}
