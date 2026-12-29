using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using RedControlUtility.Linux.App.Services;
using RedControlUtility.Models;
using RedControlUtility.Services;

namespace RedControlUtility.Linux.App.Views;

public sealed class DashboardPage : PageBase
{
    private sealed record TileDef(string TitleKey, string Unit, Func<MetricsSnapshot, double?> Value, double Max, string Format = "0");

    private static readonly TileDef[] Defs =
    {
        new("Stat.GpuUsage", "%", m => m.GpuUsage, 100),
        new("Stat.GpuClock", "MHz", m => m.GpuClockMhz, 3500),
        new("Stat.VramClock", "MHz", m => m.VramClockMhz, 2500),
        new("Stat.TempEdge", "°C", m => m.TempEdgeC, 110),
        new("Stat.TempHotspot", "°C", m => m.TempHotspotC, 110),
        new("Stat.TempMemory", "°C", m => m.TempMemoryC, 110),
        new("Stat.Power", "W", m => m.PowerW, 400),
        new("Stat.Fan", "RPM", m => m.FanRpm, 4000),
        new("Stat.FanDuty", "%", m => m.FanDutyPercent, 100),
        new("Stat.VramUsed", "MB", m => m.VramUsedMb, Math.Max(1, Backend.Gpu?.Info.VramMb ?? 16384)),
        new("Stat.Voltage", "mV", m => m.VoltageMv, 1300)
    };

    private readonly List<(TileDef Def, TextBlock Value, ProgressBar Bar, Border Card)> _tiles = new();
    private readonly List<SparkChart> _charts = new();
    private TextBlock? _active;

    public override Control Build()
    {
        var root = Ui.Stack(8, Ui.PageTitle(UiHelper.L("Dashboard.Title")));
        if (!Backend.HelperOnline) root.Children.Add(Ui.Banner(Backend.DescribeHelperError(Backend.LastHelperError), false));
        root.Children.Add(InfoCard());
        root.Children.Add(PresetCard());
        root.Children.Add(Ui.Section(UiHelper.L("Dashboard.LiveStats")));
        var wrap = new WrapPanel();
        foreach (var def in Defs)
        {
            var value = new TextBlock { Text = "—", FontSize = 22, FontWeight = FontWeight.SemiBold, Foreground = Skin.Text };
            var unit = new TextBlock { Text = def.Unit, Foreground = Skin.Muted, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 4) };
            var bar = new ProgressBar { Maximum = 100, Height = 4, Foreground = Skin.Accent };
            var card = Ui.Card(Ui.Stack(4, new TextBlock { Text = UiHelper.L(def.TitleKey), FontSize = 12, Foreground = Skin.Muted }, Ui.Horizontal(4, value, unit), bar));
            card.Width = 168;
            card.Padding = new Thickness(10, 8);
            card.Margin = new Thickness(0, 0, 8, 8);
            wrap.Children.Add(card);
            _tiles.Add((def, value, bar, card));
        }

        root.Children.Add(wrap);
        root.Children.Add(Charts());
        _active = new TextBlock { Foreground = Skin.Muted, TextWrapping = TextWrapping.Wrap };
        root.Children.Add(Ui.Card(Ui.Stack(4, Ui.Section(UiHelper.L("Dashboard.ActiveApp")), _active)));
        Sensors.Updated += OnUpdated;
        Backend.Watcher.Changed += OnWatcher;
        OnUpdated(Sensors.Latest);
        OnWatcher();
        return root;
    }

    private static Control InfoCard()
    {
        var gpu = Backend.Gpu;
        if (gpu == null) return Ui.Banner(UiHelper.L("Linux.Gpu.None"), true);
        var info = gpu.Info;
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*") };
        var rows = new List<(string, string)>
        {
            (UiHelper.L("Info.Vram"), info.VramMb > 0 ? $"{info.VramMb} MB {info.VramType}".Trim() : "—"),
            (UiHelper.L("Info.Type"), UiHelper.L(info.IsDiscrete ? "Info.Discrete" : "Info.Integrated")),
            (UiHelper.L("Info.DeviceId"), $"{info.VendorId}:{info.DeviceId}"),
            (UiHelper.L("Info.Driver"), string.IsNullOrEmpty(info.DriverVersion) ? "amdgpu" : info.DriverVersion),
            (UiHelper.L("Linux.Kernel"), Sysfs.Read("/proc/sys/kernel/osrelease") ?? "—"),
            (UiHelper.L("Info.Backend"), "amdgpu / sysfs")
        };
        for (int i = 0; i < rows.Count; i++)
        {
            grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            var k = Ui.Muted(rows[i].Item1);
            var v = Ui.Label(rows[i].Item2);
            k.Margin = new Thickness(0, 0, 24, 4);
            v.Margin = new Thickness(0, 0, 0, 4);
            Grid.SetRow(k, i);
            Grid.SetRow(v, i);
            Grid.SetColumn(v, 1);
            grid.Children.Add(k);
            grid.Children.Add(v);
        }

        string arch = info.Architecture == GpuArchitecture.Unknown ? UiHelper.L("Dashboard.ArchUnknown") : info.ArchitectureText;
        return Ui.Card(Ui.Stack(10,
            new TextBlock { Text = info.Name, FontSize = 18, FontWeight = FontWeight.SemiBold, Foreground = Skin.Text, TextWrapping = TextWrapping.Wrap },
            new TextBlock { Text = arch, FontSize = 15, Foreground = Skin.Colors.AccentText.ToBrush() },
            grid));
    }

    private static Control PresetCard()
    {
        var caps = Backend.Caps;
        if (!caps.AnyTuning) return Ui.Card(Ui.Stack(4, Ui.Section(UiHelper.L("Presets.Title")), Ui.Muted(UiHelper.L("Presets.Unsupported"))));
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
        var caps = Backend.Caps;
        ApplyReport report;
        if (key == "Balanced")
        {
            report = await Backend.ResetAsync();
            if (report.AllOk || report.AnyOk)
            {
                Backend.Store.Current.Tuning = new TuningSettings();
                Backend.Store.SaveCurrent();
            }
        }
        else
        {
            int offset = key switch { "SafeUndervolt" => -25, "Quiet" => -40, _ => 0 };
            int? power = key switch { "Quiet" => -10, "Performance" => caps.PowerRange.IsValid ? caps.PowerRange.Max : null, _ => 0 };
            var t = new TuningSettings();
            if (caps.VoltageRange.IsValid && offset != 0) t.VoltageOffsetMv = caps.VoltageRange.Clamp(offset);
            if (caps.PowerSupported && power != null) t.PowerLimitPercent = caps.PowerRange.Clamp(power.Value);
            if (!t.HasValues())
            {
                MainWindow.Toast(UiHelper.L("Presets.Unsupported"), true);
                return;
            }

            report = await Backend.ApplyAsync(t);
            if (report.AllOk)
            {
                Backend.Store.Current.Tuning = t;
                Backend.Store.SaveCurrent();
            }
        }

        MainWindow.Toast(report.Summary, !report.AnyOk);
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
            var chart = new SparkChart(defs[i].Series, UiHelper.L(defs[i].Key), defs[i].Unit);
            chart.Margin = new Thickness(i % 2 == 0 ? 0 : 8, i / 2 == 0 ? 0 : 5, i % 2 == 0 ? 8 : 0, i / 2 == 0 ? 5 : 0);
            Grid.SetRow(chart, i / 2);
            Grid.SetColumn(chart, i % 2);
            grid.Children.Add(chart);
            _charts.Add(chart);
        }

        return Ui.Card(Ui.Stack(8, Ui.Section(UiHelper.L("History.Title")), grid));
    }

    private void OnUpdated(MetricsSnapshot m)
    {
        Dispatcher.UIThread.Post(() =>
        {
            foreach (var (def, value, bar, card) in _tiles)
            {
                double? v = m.Valid ? def.Value(m) : null;
                card.IsVisible = v != null || def.TitleKey is "Stat.GpuUsage" or "Stat.GpuClock" or "Stat.TempEdge" or "Stat.Power";
                value.Text = v == null ? "—" : v.Value.ToString(def.Format);
                bar.Value = v == null ? 0 : Math.Clamp(v.Value / def.Max * 100, 0, 100);
                double? limit = def.TitleKey switch
                {
                    "Stat.TempEdge" => m.TempEdgeLimitC ?? 100,
                    "Stat.TempHotspot" => m.TempHotspotLimitC ?? 110,
                    "Stat.TempMemory" => m.TempMemoryLimitC ?? 100,
                    _ => null
                };
                if (limit != null)
                {
                    IBrush heat = v == null ? Skin.Text : v >= limit - 10 ? Skin.Bad : v >= limit - 25 ? Skin.Warn : Skin.Text;
                    value.Foreground = heat;
                    bar.Foreground = v != null && v >= limit - 25 ? heat : Skin.Accent;
                }
            }

            foreach (var c in _charts) c.Refresh();
        });
    }

    private void OnWatcher()
    {
        Dispatcher.UIThread.Post(() =>
        {
            if (_active == null) return;
            var s = Backend.Settings.Current;
            var app = Backend.Watcher.Active;
            _active.Text = !s.PerAppProfilesEnabled ? UiHelper.L("Dashboard.ActiveAppDisabled")
                : app != null ? UiHelper.L("Dashboard.ActiveAppOn", app.Name) : UiHelper.L("Dashboard.ActiveAppNone");
        });
    }

    public override void Stop()
    {
        Sensors.Updated -= OnUpdated;
        Backend.Watcher.Changed -= OnWatcher;
    }
}

public static class ColorExt
{
    public static IBrush ToBrush(this Color c) => new SolidColorBrush(c);
}
