using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using RedControlUtility.Desktop.Services;
using RedControlUtility.Models;
using RedControlUtility.Services;

namespace RedControlUtility.Desktop.Views;

public sealed class OverlayPage : PageBase
{
    private static readonly string[] Corners = { "Corner.TopLeft", "Corner.TopRight", "Corner.BottomLeft", "Corner.BottomRight", "Corner.TopCenter" };
    private static readonly string[] Layouts = { "Layout.Panel", "Layout.List", "Layout.Line", "Layout.Grid" };

    private bool _loading = true;
    private HotkeyPicker _hotkey = new(), _metricsHotkey = new();
    private ToggleSwitch _hotkeyToggle = new(), _metricsHotkeyToggle = new(), _autoOpen = new();
    private ComboBox _metricsCorner = new(), _preset = new(), _layout = new(), _columns = new();
    private Control _columnsRow = new Border();
    private readonly List<(CheckBox Box, int Bit)> _boxes = new();

    private static AppSettings S => Backend.Settings.Current;

    private static void Save() => Backend.Settings.Save();

    public override Control Build()
    {
        _loading = true;
        var root = Ui.Stack(10, Ui.PageTitle(UiHelper.L("Overlay.Title")));

        var notify = Ui.Toggle(S.NotifyOnProfile, v => { S.NotifyOnProfile = v; Save(); }, UiHelper.L("Settings.NotifyOnProfileTip"));
        _hotkeyToggle = Ui.Toggle(S.OverlayHotkeyEnabled, _ => ProfileHotkeyChanged(), UiHelper.L("Settings.OverlayHotkeyTip"));
        _hotkey = new HotkeyPicker { IsEnabled = S.OverlayHotkeyEnabled };
        _hotkey.Set(S.OverlayHotkeyMods, S.OverlayHotkeyKey);
        _hotkey.Changed += ProfileHotkeyChanged;
        ToolTip.SetTip(_hotkey, UiHelper.L("Settings.OverlayHotkeyKeysTip"));
        var corner = Ui.Combo(Corners.Select(UiHelper.L), Math.Clamp(S.OverlayCorner, 0, Corners.Length - 1), i =>
        {
            if (_loading) return;
            S.OverlayCorner = i;
            Save();
            ShowPreview();
        }, 220);
        var seconds = new NumericUpDown { Minimum = 1, Maximum = 30, Increment = 1, Value = (decimal)Math.Clamp(S.OverlaySeconds, 1, 30), Width = 160, FormatString = "0" };
        seconds.ValueChanged += (_, _) =>
        {
            if (_loading) return;
            S.OverlaySeconds = (double)(seconds.Value ?? 3);
            Save();
        };
        var secondsRow = Ui.Horizontal(12, seconds, Ui.Button(UiHelper.L("Settings.OverlayTest"), ShowPreview, false, UiHelper.L("Settings.OverlayTestTip")));
        var profileCard = Ui.Stack(8,
            Ui.Section(UiHelper.L("Overlay.GroupProfile")),
            Ui.Row(UiHelper.L("Settings.NotifyOnProfile"), notify),
            Ui.Row(UiHelper.L("Settings.OverlayHotkey"), _hotkeyToggle),
            Ui.Row(UiHelper.L("Settings.OverlayHotkeyKeys"), _hotkey),
            Ui.Row(UiHelper.L("Settings.OverlayCorner"), corner, UiHelper.L("Settings.OverlayCornerTip")),
            Ui.Row(UiHelper.L("Settings.OverlaySeconds"), secondsRow, UiHelper.L("Settings.OverlaySecondsTip")));
        root.Children.Add(Ui.Card(profileCard));

        _metricsHotkeyToggle = Ui.Toggle(S.MetricsHotkeyEnabled, _ => MetricsChanged(null), UiHelper.L("Settings.MetricsHotkeyTip"));
        _metricsHotkey = new HotkeyPicker { IsEnabled = S.MetricsHotkeyEnabled };
        _metricsHotkey.Set(S.MetricsHotkeyMods, S.MetricsHotkeyKey);
        _metricsHotkey.Changed += () => MetricsChanged(null);
        ToolTip.SetTip(_metricsHotkey, UiHelper.L("Settings.OverlayHotkeyKeysTip"));
        _metricsCorner = Ui.Combo(Corners.Select(UiHelper.L), Math.Clamp(S.MetricsCorner, 0, Corners.Length - 1), _ => MetricsChanged(null), 220);
        _autoOpen = Ui.Toggle(S.MetricsAutoOpen, _ => MetricsChanged(null), UiHelper.L("Settings.MetricsAutoOpenTip"));
        var presetNames = MetricsOverlayService.Presets.Select(p => UiHelper.L(p.NameKey)).Append(UiHelper.L("Preset.Custom")).ToList();
        _preset = new ComboBox { ItemsSource = presetNames, Width = 260, HorizontalAlignment = HorizontalAlignment.Left };
        _preset.SelectionChanged += (_, _) => PresetChanged();
        _layout = new ComboBox { ItemsSource = Layouts.Select(UiHelper.L).ToList(), Width = 260, HorizontalAlignment = HorizontalAlignment.Left };
        _layout.SelectionChanged += (_, _) => MetricsChanged(_layout);
        _columns = new ComboBox { ItemsSource = new[] { "2", "3", "4" }, Width = 260, HorizontalAlignment = HorizontalAlignment.Left };
        _columns.SelectionChanged += (_, _) => MetricsChanged(_columns);
        _columnsRow = Ui.Row(UiHelper.L("Settings.MetricsColumns"), _columns, UiHelper.L("Settings.MetricsColumnsTip"));

        _boxes.Clear();
        var gpu = Group("Settings.MetricsGroupGpu", ("Metric.Usage", MetricsOverlayService.ItemUsage), ("Metric.Temp", MetricsOverlayService.ItemTemp), ("Metric.Clock", MetricsOverlayService.ItemClock),
            ("Metric.Power", MetricsOverlayService.ItemPower), ("Metric.Fan", MetricsOverlayService.ItemFan), ("Metric.Vram", MetricsOverlayService.ItemVram));
        var game = Group("Settings.MetricsGroupGame", ("Metric.Fps", MetricsOverlayService.ItemFps), ("Metric.Frametime", MetricsOverlayService.ItemFrametime),
            ("Metric.OnePercentLow", MetricsOverlayService.ItemLow), ("Metric.FrameGraph", MetricsOverlayService.ItemFrameGraph), ("Metric.ProcCpu", MetricsOverlayService.ItemProcCpu),
            ("Metric.ProcRam", MetricsOverlayService.ItemProcRam), ("Metric.Api", MetricsOverlayService.ItemApi));
        var sys = Group("Settings.MetricsGroupSystem", ("Metric.CpuUsage", MetricsOverlayService.ItemCpuUsage), ("Metric.CpuClock", MetricsOverlayService.ItemCpuClock), ("Metric.Ram", MetricsOverlayService.ItemRam));
        var groups = new WrapPanel { Orientation = Orientation.Horizontal };
        foreach (var g in new[] { gpu, game, sys })
        {
            g.Margin = new Thickness(0, 0, 32, 8);
            groups.Children.Add(g);
        }

        var metricsCard = Ui.Stack(8,
            Ui.Section(UiHelper.L("Settings.GroupMetrics")),
            Ui.Row(UiHelper.L("Settings.MetricsHotkey"), _metricsHotkeyToggle),
            Ui.Row(UiHelper.L("Settings.OverlayHotkeyKeys"), _metricsHotkey),
            Ui.Row(UiHelper.L("Settings.MetricsCorner"), _metricsCorner, UiHelper.L("Settings.MetricsCornerTip")),
            Ui.Row(UiHelper.L("Settings.MetricsAutoOpen"), _autoOpen),
            Ui.Row(UiHelper.L("Settings.MetricsPreset"), _preset, UiHelper.L("Settings.MetricsPresetTip")),
            Ui.Row(UiHelper.L("Settings.MetricsLayout"), _layout, UiHelper.L("Settings.MetricsLayoutTip")),
            _columnsRow,
            Ui.Label(UiHelper.L("Settings.MetricsItems")),
            groups,
            Ui.Muted(UiHelper.L("Overlay.FpsNote")),
            Ui.Horizontal(8, Ui.Button(UiHelper.L("Settings.MetricsToggle"), () => MetricsOverlayService.Shared.Toggle(), false, UiHelper.L("Settings.MetricsToggleTip"))));
        root.Children.Add(Ui.Card(metricsCard));

        RefreshMetricsControls();
        _loading = false;
        return root;
    }

    private Control Group(string titleKey, params (string Key, int Bit)[] items)
    {
        var panel = new StackPanel { Spacing = 2 };
        panel.Children.Add(new TextBlock { Text = UiHelper.L(titleKey), FontSize = 12, Foreground = Skin.Muted });
        foreach (var (key, bit) in items)
        {
            var box = new CheckBox { Content = UiHelper.L(key) };
            if (key is "Metric.OnePercentLow" or "Metric.FrameGraph") ToolTip.SetTip(box, UiHelper.L(key + "Tip"));
            box.IsCheckedChanged += (_, _) => MetricsChanged(box);
            _boxes.Add((box, bit));
            panel.Children.Add(box);
        }

        return panel;
    }

    private void ProfileHotkeyChanged()
    {
        if (_loading) return;
        S.OverlayHotkeyMods = _hotkey.Mods;
        S.OverlayHotkeyKey = _hotkey.Key;
        S.OverlayHotkeyEnabled = _hotkeyToggle.IsChecked == true;
        _hotkey.IsEnabled = S.OverlayHotkeyEnabled;
        bool ok = HotkeyService.Shared.Apply(HotkeyService.SlotProfile, S.OverlayHotkeyEnabled, S.OverlayHotkeyMods, S.OverlayHotkeyKey);
        Save();
        if (!ok && S.OverlayHotkeyEnabled) MainWindow.Toast(UiHelper.L("Settings.OverlayHotkeyFailed"), true);
    }

    private void RefreshMetricsControls()
    {
        bool was = _loading;
        _loading = true;
        try
        {
            foreach (var (box, bit) in _boxes) box.IsChecked = (S.MetricsItems & bit) != 0;
            _layout.SelectedIndex = Math.Clamp(S.MetricsLayout, 0, 3);
            _columns.SelectedIndex = Math.Clamp(S.MetricsColumns, 2, 4) - 2;
            _columnsRow.IsVisible = S.MetricsLayout == MetricsOverlayService.LayoutGrid;
            _preset.SelectedIndex = Math.Clamp(S.MetricsPreset, 0, MetricsOverlayService.PresetCustom);
        }
        finally
        {
            _loading = was;
        }
    }

    private void PresetChanged()
    {
        if (_loading || _preset.SelectedIndex < 0) return;
        int idx = _preset.SelectedIndex;
        S.MetricsPreset = idx;
        if (idx < MetricsOverlayService.Presets.Length)
        {
            var pr = MetricsOverlayService.Presets[idx];
            S.MetricsLayout = pr.Layout;
            S.MetricsColumns = pr.Columns;
            S.MetricsItems = pr.Items;
        }

        RefreshMetricsControls();
        Save();
        MetricsOverlayService.Shared.Reconfigure();
    }

    private void MetricsChanged(Control? sender)
    {
        if (_loading) return;
        S.MetricsHotkeyMods = _metricsHotkey.Mods;
        S.MetricsHotkeyKey = _metricsHotkey.Key;
        if (_metricsCorner.SelectedIndex >= 0) S.MetricsCorner = _metricsCorner.SelectedIndex;
        if (_layout.SelectedIndex >= 0) S.MetricsLayout = _layout.SelectedIndex;
        if (_columns.SelectedIndex >= 0) S.MetricsColumns = _columns.SelectedIndex + 2;
        S.MetricsHotkeyEnabled = _metricsHotkeyToggle.IsChecked == true;
        S.MetricsAutoOpen = _autoOpen.IsChecked == true;
        _metricsHotkey.IsEnabled = S.MetricsHotkeyEnabled;

        int items = 0;
        foreach (var (box, bit) in _boxes) if (box.IsChecked == true) items |= bit;
        if (items == 0) items = MetricsOverlayService.ItemFps;
        bool look = items != S.MetricsItems || ReferenceEquals(sender, _layout) || ReferenceEquals(sender, _columns);
        S.MetricsItems = items;
        if (look) S.MetricsPreset = MetricsOverlayService.PresetCustom;
        RefreshMetricsControls();

        bool ok = HotkeyService.Shared.Apply(HotkeyService.SlotMetrics, S.MetricsHotkeyEnabled, S.MetricsHotkeyMods, S.MetricsHotkeyKey);
        Save();
        MetricsOverlayService.Shared.Reconfigure();
        if (!ok && S.MetricsHotkeyEnabled) MainWindow.Toast(UiHelper.L("Settings.OverlayHotkeyFailed"), true);
    }

    private static void ShowPreview()
    {
        var items = new List<OverlayItem>
        {
            new("Anti-Lag", UiHelper.L("Common.On"), true),
            new("AFMF", UiHelper.L("Common.On"), true),
            new("FRTC", "120 fps", true),
            new("Radeon Chill", UiHelper.L("Common.Off"), false),
        };
        OverlayService.Shared.Show(UiHelper.L("Notify.Title", "Red Control Utility"), items, S.OverlaySeconds, S.OverlayCorner);
    }
}
