using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using RedControlUtility.Desktop.Services;
using RedControlUtility.Models;
using RedControlUtility.Services;
using RedControlUtility.Services.Adlx;

namespace RedControlUtility.Desktop.Views;

public sealed class DashboardPage : PageBase
{
    private sealed record TileDef(string Id, string TitleKey, string TipKey, string Unit, double Max, bool Optional);

    private static readonly TileDef[] Defs =
    {
        new("usage", "Stat.GpuUsage", "StatTip.GpuUsage", "%", 100, false),
        new("clock", "Stat.GpuClock", "StatTip.GpuClock", "MHz", 3500, false),
        new("vclk", "Stat.VramClock", "StatTip.VramClock", "MHz", 2500, true),
        new("edge", "Stat.TempEdge", "StatTip.TempEdge", "°C", 110, true),
        new("hot", "Stat.TempHotspot", "StatTip.TempHotspot", "°C", 110, true),
        new("mem", "Stat.TempMemory", "StatTip.TempMemory", "°C", 110, true),
        new("power", "Stat.Power", "StatTip.Power", "W", 400, true),
        new("fan", "Stat.Fan", "StatTip.Fan", "RPM", 4000, true),
        new("vused", "Stat.VramUsed", "StatTip.VramUsed", "MB", 16384, true),
        new("volt", "Stat.Voltage", "StatTip.Voltage", "mV", 1300, false),
        new("duty", "Stat.FanDuty", "StatTip.FanDuty", "%", 100, true)
    };

    private readonly Dictionary<string, (TextBlock Value, Meter Bar, Border Card, TileDef Def)> _tiles = new();
    private readonly List<SparkChart> _charts = new();
    private readonly HashSet<string> _seen = new();
    private TextBlock? _active;
    private VStack _checkPanel = new() { Spacing = 6 };
    private VStack _vrrPanel = new() { Spacing = 6 };
    private Border _checkCard = new();
    private Button _record = new();
    private Button _lastSession = new();
    private TextBlock _window = new();
    private DispatcherTimer? _vrrTimer;
    private string _vrrSignature = string.Empty;
    private int _checkVersion;
    private int? _lastVolt;

    public override Control Build()
    {
        MetricsHistory.Clear();
        var root = Ui.Stack(8, Ui.PageTitle(UiHelper.L("Dashboard.Title")));
        root.Children.Add(InfoCard());
        if (!RedControlUtility.App.Hardware.AdlxAvailable) root.Children.Add(Ui.Banner(UiHelper.L("Dashboard.NoAdlxTitle") + ". " + UiHelper.L("Dashboard.NoAdlxMsg")));

        _checkCard = Ui.Card(Ui.Stack(8, Ui.Section(UiHelper.L("Check.Title")), _checkPanel, _vrrPanel));
        root.Children.Add(_checkCard);
        if (Backend.Caps.AnyTuning) root.Children.Add(PresetCard());

        root.Children.Add(Ui.Section(UiHelper.L("Dashboard.LiveStats")));
        var wrap = new WrapPanel();
        foreach (var def in Defs)
        {
            var value = new TextBlock { Text = "—", FontSize = 22, FontWeight = FontWeight.SemiBold, Foreground = Skin.Text };
            var unit = new TextBlock { Text = def.Unit, Foreground = Skin.Muted, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 4) };
            var bar = new Meter();
            var card = Ui.Card(Ui.Stack(4, new TextBlock { Text = UiHelper.L(def.TitleKey), FontSize = 12, Foreground = Skin.Muted }, Ui.Horizontal(4, value, unit), bar));
            card.Width = 168;
            card.Padding = new Thickness(10, 8);
            card.Margin = new Thickness(0, 0, 8, 8);
            card.IsVisible = !def.Optional;
            ToolTip.SetTip(card, UiHelper.L(def.TipKey));
            wrap.Children.Add(card);
            _tiles[def.Id] = (value, bar, card, def);
        }

        root.Children.Add(wrap);
        root.Children.Add(Charts());
        _active = new TextBlock { Foreground = Skin.Text, TextWrapping = TextWrapping.Wrap };
        root.Children.Add(Ui.Card(Ui.Stack(4, Ui.Section(UiHelper.L("Dashboard.ActiveApp")), _active)));

        RedControlUtility.App.Sensors.Updated += OnUpdated;
        RedControlUtility.App.Sensors.Start(Backend.Settings.Current.SensorIntervalMs);
        Backend.Watcher.Changed += OnWatcher;
        SensorRecorderService.StateChanged += OnRecorderChanged;
        RedControlUtility.App.DisplayPersistence.Changed += OnDisplayChanged;
        Skin.Changed += OnSkin;
        FillSystemCheck();
        _vrrTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        _vrrTimer.Tick += (_, _) => _ = FillAdaptiveSyncAsync(++_checkVersion);
        _vrrTimer.Start();
        OnUpdated(RedControlUtility.App.Sensors.Latest);
        OnWatcher();
        UpdateRecordButton();
        return root;
    }

    private static Control InfoCard()
    {
        var gpu = Backend.Gpu;
        if (gpu == null) return Ui.Banner(UiHelper.L("Linux.Gpu.None"), true);
        var info = gpu.Info;
        var hw = RedControlUtility.App.Hardware;
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*") };
        var rows = new List<(string Key, string Value)>
        {
            ("Info.DeviceId", string.IsNullOrEmpty(info.DeviceId) ? string.Empty : $"{info.VendorId}:{info.DeviceId}" + (string.IsNullOrEmpty(info.RevisionId) ? string.Empty : $" (rev {info.RevisionId})")),
            ("Info.Vram", info.VramMb > 0 ? $"{info.VramMb} MB {info.VramType}".Trim() : string.Empty),
            ("Info.Type", info.FromAdlx ? UiHelper.L(info.IsDiscrete ? "Info.Discrete" : "Info.Integrated") : string.Empty),
            ("Info.Driver", info.DriverVersion),
            ("Info.Bios", info.BiosVersion),
            ("Info.Subsystem", string.IsNullOrEmpty(info.SubSystemId) ? string.Empty : $"{info.SubSystemVendorId}:{info.SubSystemId}"),
            ("Info.Pcie", PcieLinkService.Read(info.DeviceId)),
            ("Info.Backend", hw.AdlxAvailable ? $"{hw.BackendName}  (ADLX {hw.AdlxVersion})" : hw.BackendName)
        };
        int row = 0;
        foreach (var (key, value) in rows)
        {
            if (string.IsNullOrWhiteSpace(value)) continue;
            grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            var k = Ui.Muted(UiHelper.L(key));
            k.FontSize = 14;
            var v = new SelectableTextBlock { Text = value, Foreground = Skin.Text, TextWrapping = TextWrapping.Wrap };
            k.Margin = new Thickness(0, 0, 24, 4);
            v.Margin = new Thickness(0, 0, 0, 4);
            string tip = UiHelper.L(key.Replace("Info.", "InfoTip."));
            ToolTip.SetTip(k, tip);
            ToolTip.SetTip(v, tip);
            Grid.SetRow(k, row);
            Grid.SetRow(v, row);
            Grid.SetColumn(v, 1);
            grid.Children.Add(k);
            grid.Children.Add(v);
            row++;
        }

        string arch = info.Architecture == GpuArchitecture.Unknown ? UiHelper.L("Dashboard.ArchUnknown") : info.ArchitectureText;
        return Ui.Card(Ui.Stack(10,
            new TextBlock { Text = info.Name, FontSize = 18, FontWeight = FontWeight.SemiBold, Foreground = Skin.Text, TextWrapping = TextWrapping.Wrap },
            new TextBlock { Text = arch, FontSize = 15, Foreground = Skin.AccentText },
            grid));
    }

    private static Control PresetCard()
    {
        var buttons = new List<Control>();
        foreach (string key in new[] { "SafeUndervolt", "Quiet", "Balanced", "Performance" })
        {
            string k = key;
            buttons.Add(Ui.Button(UiHelper.L("Presets." + key), () => _ = RunPresetAsync(k)));
        }

        return Ui.Card(Ui.Stack(4, Ui.Section(UiHelper.L("Presets.Title")), Ui.Wrap(buttons.ToArray())));
    }

    private static async Task RunPresetAsync(string key)
    {
        var hw = RedControlUtility.App.Hardware;
        try
        {
            if (key == "Balanced")
            {
                var r = await Task.Run(() => hw.ResetTuningToFactory());
                if (r.Succeeded())
                {
                    TuningPersistenceService.Forget();
                    Backend.Store.Current.Tuning = new TuningSettings();
                    Backend.Store.SaveCurrent();
                    MainWindow.Toast(UiHelper.L("Tuning.FactoryDone"));
                }
                else
                {
                    MainWindow.Toast(UiHelper.L("Msg.ApplyFailed") + " " + r.Describe(), true);
                    if (hw.LastResetFailed && await Safety.OfferRestoreBaselineAsync() is { } restored) Safety.Report(restored);
                }

                return;
            }

            var current = await Task.Run(() => hw.ReadTuning());
            var settings = PresetService.Build(key, hw.Caps.Tuning, current, hw.TuningBaseline);
            if (settings == null)
            {
                MainWindow.Toast(UiHelper.L("Presets.Unsupported"), true);
                return;
            }

            var (report, kept) = await Safety.ApplyTuningSafeAsync(settings);
            if (!kept) MainWindow.Toast(UiHelper.L("Safe.Reverted"), true);
            else Safety.Report(report);
            Backend.Refresh();
        }
        catch (Exception ex)
        {
            LogService.Error($"Preset {key}: {ex.Message}");
            MainWindow.Toast(UiHelper.L("Msg.ApplyFailed") + " " + ex.Message, true);
        }
    }

    private Control Charts()
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*"), RowDefinitions = new RowDefinitions("Auto,Auto") };
        var defs = new (int Series, string Key, string Unit)[]
        {
            (MetricsHistory.Usage, "History.Usage", "%"), (MetricsHistory.Temperature, "History.Temp", "°C"),
            (MetricsHistory.Power, "History.Power", "W"), (MetricsHistory.Fan, "History.Fan", "RPM")
        };
        for (int i = 0; i < defs.Length; i++)
        {
            var chart = new SparkChart(defs[i].Series, UiHelper.L(defs[i].Key), defs[i].Unit) { FixedMax = i == 0 ? 100 : 0 };
            chart.Margin = new Thickness(i % 2 == 0 ? 0 : 8, i / 2 == 0 ? 0 : 5, i % 2 == 0 ? 8 : 0, i / 2 == 0 ? 5 : 0);
            Grid.SetRow(chart, i / 2);
            Grid.SetColumn(chart, i % 2);
            grid.Children.Add(chart);
            _charts.Add(chart);
        }

        _window = new TextBlock { Text = UiHelper.L("History.Window", MetricsHistory.Capacity * Backend.Settings.Current.SensorIntervalMs / 1000), Foreground = Skin.Muted, FontSize = 12, VerticalAlignment = VerticalAlignment.Center };
        _record = new Button { FontSize = 12, Padding = new Thickness(10, 2) };
        _record.Click += async (_, _) => await RecordAsync();
        ToolTip.SetTip(_record, UiHelper.L("History.RecordTip"));
        var header = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        header.Children.Add(Ui.Section(UiHelper.L("History.Title")));
        _lastSession = new Button { FontSize = 12, Padding = new Thickness(10, 2), Content = UiHelper.L("History.LastSession") };
        _lastSession.Click += (_, _) => OpenLastSession();
        ToolTip.SetTip(_lastSession, UiHelper.L("History.LastSessionTip"));
        _lastSession.IsVisible = SessionRecorderService.LatestReport() != null;
        var right = Ui.Horizontal(12, _window, _lastSession, _record);
        Grid.SetColumn(right, 1);
        header.Children.Add(right);
        return Ui.Card(Ui.Stack(8, header, grid));
    }

    private void OpenLastSession()
    {
        string? report = SessionRecorderService.LatestReport();
        if (report == null)
        {
            _lastSession.IsVisible = false;
            return;
        }

        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(report) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            LogService.Warn($"Open session report: {ex.Message}");
        }
    }

    private void UpdateRecordButton() => _record.Content = UiHelper.L(SensorRecorderService.IsRecording ? "History.StopRecord" : "History.Record");

    private void OnRecorderChanged() => Dispatcher.UIThread.Post(() =>
    {
        UpdateRecordButton();
        _lastSession.IsVisible = SessionRecorderService.LatestReport() != null;
    });

    private async Task RecordAsync()
    {
        if (SensorRecorderService.IsRecording)
        {
            long rows = SensorRecorderService.Rows;
            SensorRecorderService.Stop();
            string? report = SensorRecorderService.LastReportPath;
            if (report == null)
            {
                MainWindow.Toast(UiHelper.L("History.Saved", rows));
                return;
            }

            MainWindow.Toast(UiHelper.L("History.SavedReport", rows));
            try
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(report) { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                LogService.Warn($"Open report: {ex.Message}");
            }

            return;
        }

        string? path = await Dialogs.SaveFileAsync(UiHelper.L("History.Record"), $"RCU-sensors-{DateTime.Now:yyyyMMdd-HHmm}.csv", "csv");
        if (path == null) return;
        if (!SensorRecorderService.Start(path))
        {
            MainWindow.Toast(UiHelper.L("History.RecordFailed"), true);
            return;
        }

        MainWindow.Toast(UiHelper.L("History.Recording", path));
    }

    private void OnSkin() => Dispatcher.UIThread.Post(FillSystemCheck);

    private void OnDisplayChanged() => Dispatcher.UIThread.Post(() => _ = FillAdaptiveSyncAsync(++_checkVersion));

    private void FillSystemCheck()
    {
        _checkPanel.Children.Clear();
        AppendRows(_checkPanel, SystemCheckService.Read());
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
        _vrrPanel.Children.Clear();
        AppendRows(_vrrPanel, rows);
    }

    private void AppendRows(VStack panel, List<SystemCheckRow> rows)
    {
        foreach (var row in rows)
        {
            bool on = row.State == SystemCheckState.Active;
            var dotColor = on ? Skin.Colors.Accent : Skin.Colors.Muted;
            var dot = new Grid { Width = 16, Height = 16, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
            if (on) dot.Children.Add(new Avalonia.Controls.Shapes.Ellipse { Width = 16, Height = 16, Fill = new SolidColorBrush(dotColor, 0.28), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center });
            dot.Children.Add(new Avalonia.Controls.Shapes.Ellipse
            {
                Width = 8,
                Height = 8,
                Fill = new SolidColorBrush(dotColor),
                Opacity = on ? 1 : 0.5,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            });
            var line = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
            line.Children.Add(dot);
            line.Children.Add(new TextBlock { Text = row.Name, VerticalAlignment = VerticalAlignment.Center, Foreground = Skin.Text });
            line.Children.Add(new TextBlock { Text = row.Status, VerticalAlignment = VerticalAlignment.Center, Foreground = Skin.Muted });
            ToolTip.SetTip(line, row.Tip);
            if (row.Note.Length == 0)
            {
                panel.Children.Add(line);
                continue;
            }

            var block = new VStack { Spacing = 2 };
            block.Children.Add(line);
            block.Children.Add(new TextBlock { Text = row.Note, Foreground = Skin.Muted, FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(26, 0, 0, 0) });
            panel.Children.Add(block);
        }

        _checkCard.IsVisible = _checkPanel.Children.Count + _vrrPanel.Children.Count > 0;
    }

    private void OnUpdated(MetricsSnapshot s) => Dispatcher.UIThread.Post(() => UpdateTiles(s));

    private void UpdateTiles(MetricsSnapshot s)
    {
        static double? Pos(double? v) => v.HasValue && v.Value > 0 ? v : null;
        static int? PosI(int? v) => v.HasValue && v.Value > 0 ? v : null;
        double? mem = Pos(s.TempMemoryC), hot = Pos(s.TempHotspotC), edge = Pos(s.TempEdgeC);
        double? pw = Pos(s.BoardPowerW ?? s.PowerW);
        int? voltNow = PosI(s.VoltageMv);
        if (voltNow.HasValue) _lastVolt = voltNow;
        int? vclk = PosI(s.VramClockMhz), volt = voltNow ?? _lastVolt;
        long vramMax = Math.Max(1, RedControlUtility.App.Hardware.CurrentGpu.VramMb);

        void Set(string id, double? value, double max, string format = "0")
        {
            var (text, bar, card, def) = _tiles[id];
            text.Text = value.HasValue ? value.Value.ToString(format) : "—";
            bar.Value = value.HasValue ? Math.Clamp(value.Value / max * 100, 0, 100) : 0;
        }

        Set("usage", s.GpuUsage, 100);
        Set("clock", s.GpuClockMhz, 3500);
        Set("vclk", vclk, 2500);
        Set("edge", edge, 110);
        Set("hot", hot, 110);
        Set("mem", mem, 110);
        Set("power", pw, 400);
        Set("fan", s.FanRpm, 4000);
        Set("vused", s.VramUsedMb, vramMax);
        Set("volt", volt, 1300);
        Set("duty", s.FanDutyPercent, 100);
        foreach (var c in _charts) c.Refresh();

        bool real = s.GpuUsage.HasValue || s.GpuClockMhz.HasValue || s.TempEdgeC.HasValue;
        if (!real) return;
        var has = new Dictionary<string, bool>
        {
            ["vclk"] = vclk.HasValue, ["edge"] = edge.HasValue, ["hot"] = hot.HasValue, ["mem"] = mem.HasValue, ["power"] = pw.HasValue,
            ["fan"] = s.FanRpm.HasValue, ["vused"] = s.VramUsedMb.HasValue, ["duty"] = s.FanDutyPercent.HasValue
        };
        foreach (var (id, present) in has)
        {
            if (present) _seen.Add(id);
            _tiles[id].Card.IsVisible = _seen.Contains(id);
        }
    }

    private void OnWatcher()
    {
        Dispatcher.UIThread.Post(() =>
        {
            if (_active == null) return;
            var s = Backend.Settings.Current;
            var app = Backend.Watcher.Active;
            _active.Text = app != null ? UiHelper.L("Dashboard.ActiveAppOn", app.Name)
                : s.PerAppProfilesEnabled ? UiHelper.L("Dashboard.ActiveAppNone") : UiHelper.L("Dashboard.ActiveAppDisabled");
        });
    }

    public override void Stop()
    {
        _vrrTimer?.Stop();
        RedControlUtility.App.Sensors.Updated -= OnUpdated;
        RedControlUtility.App.Sensors.Stop();
        Backend.Watcher.Changed -= OnWatcher;
        SensorRecorderService.StateChanged -= OnRecorderChanged;
        RedControlUtility.App.DisplayPersistence.Changed -= OnDisplayChanged;
        Skin.Changed -= OnSkin;
    }
}
