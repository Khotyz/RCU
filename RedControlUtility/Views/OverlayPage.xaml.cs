using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using RedControlUtility.Models;
using RedControlUtility.Services;
using static RedControlUtility.UiHelper;

namespace RedControlUtility.Views;

public sealed partial class OverlayPage : Page
{
    private bool _loading = true;

    public OverlayPage()
    {
        InitializeComponent();
        HotkeyPick.Changed += () => Hotkey_Changed(this, new RoutedEventArgs());
        MetricsHotkeyPick.Changed += () => Metrics_Changed(this, new RoutedEventArgs());
    }

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        App.Localization.LanguageChanged += Load;
        Load();
    }

    protected override void OnNavigatedFrom(NavigationEventArgs e)
    {
        base.OnNavigatedFrom(e);
        App.Localization.LanguageChanged -= Load;
        App.Settings.Save();
    }

    private static AppSettings S => App.Settings.Current;

    private void Load()
    {
        _loading = true;
        try
        {
            NotifyToggle.IsOn = S.NotifyOnProfile;
            OverlaySecondsBox.Value = Math.Clamp(S.OverlaySeconds, 1, 30);
            OverlayCornerCombo.Items.Clear();
            string[] corners = { "Corner.TopLeft", "Corner.TopRight", "Corner.BottomLeft", "Corner.BottomRight", "Corner.TopCenter" };
            for (int i = 0; i < corners.Length; i++) OverlayCornerCombo.Items.Add(Item(L(corners[i]), i));
            OverlayCornerCombo.SelectedIndex = Math.Clamp(S.OverlayCorner, 0, corners.Length - 1);
            HotkeyToggle.IsOn = S.OverlayHotkeyEnabled;
            HotkeyPick.Set(S.OverlayHotkeyMods, S.OverlayHotkeyKey);
            HotkeyPick.IsEnabled = S.OverlayHotkeyEnabled;
            MetricsHotkeyToggle.IsOn = S.MetricsHotkeyEnabled;
            MetricsHotkeyPick.Set(S.MetricsHotkeyMods, S.MetricsHotkeyKey);
            MetricsHotkeyPick.IsEnabled = S.MetricsHotkeyEnabled;
            MetricsCornerCombo.Items.Clear();
            for (int i = 0; i < corners.Length; i++) MetricsCornerCombo.Items.Add(Item(L(corners[i]), i));
            MetricsCornerCombo.SelectedIndex = Math.Clamp(S.MetricsCorner, 0, corners.Length - 1);
            MetricsPresetCombo.Items.Clear();
            foreach (var pr in MetricsOverlayService.Presets) MetricsPresetCombo.Items.Add(Item(L(pr.NameKey), MetricsPresetCombo.Items.Count));
            MetricsPresetCombo.Items.Add(Item(L("Preset.Custom"), MetricsOverlayService.PresetCustom));
            MetricsLayoutCombo.Items.Clear();
            string[] layouts = { "Layout.Panel", "Layout.List", "Layout.Line", "Layout.Grid" };
            for (int i = 0; i < layouts.Length; i++) MetricsLayoutCombo.Items.Add(Item(L(layouts[i]), i));
            MetricsColumnsCombo.Items.Clear();
            for (int i = 2; i <= 4; i++) MetricsColumnsCombo.Items.Add(Item(i.ToString(), i));
            RefreshMetricsControls();
        }
        catch (Exception ex)
        {
            LogService.Error($"Overlay page: {ex}");
        }
        finally
        {
            _loading = false;
        }
    }

    private void Notify_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        S.NotifyOnProfile = NotifyToggle.IsOn;
        App.Settings.Save();
    }

    private void OverlaySeconds_Changed(NumberBox sender, NumberBoxValueChangedEventArgs args)
    {
        if (_loading) return;
        if (double.IsNaN(sender.Value)) { sender.Value = 3; return; }
        S.OverlaySeconds = Math.Clamp(sender.Value, 1, 30);
        App.Settings.Save();
    }

    private void OverlayCorner_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || OverlayCornerCombo.SelectedItem is not ComboBoxItem { Tag: int c }) return;
        S.OverlayCorner = c;
        App.Settings.Save();
        ShowOverlayPreview();
    }

    private void Hotkey_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        S.OverlayHotkeyMods = HotkeyPick.Mods;
        S.OverlayHotkeyKey = HotkeyPick.Key;
        S.OverlayHotkeyEnabled = HotkeyToggle.IsOn;
        HotkeyPick.IsEnabled = HotkeyToggle.IsOn;
        bool ok = HotkeyService.Shared.Apply(HotkeyService.SlotProfile, S.OverlayHotkeyEnabled, S.OverlayHotkeyMods, S.OverlayHotkeyKey);
        App.Settings.Save();
        if (!ok && S.OverlayHotkeyEnabled) Show(StatusBar, InfoBarSeverity.Warning, L("Settings.OverlayHotkeyFailed"));
    }

    private (CheckBox Box, int Bit)[] MetricBoxes() => new[]
    {
        (MetricUsageBox, MetricsOverlayService.ItemUsage), (MetricTempBox, MetricsOverlayService.ItemTemp), (MetricClockBox, MetricsOverlayService.ItemClock),
        (MetricPowerBox, MetricsOverlayService.ItemPower), (MetricFanBox, MetricsOverlayService.ItemFan), (MetricVramBox, MetricsOverlayService.ItemVram),
        (MetricFpsBox, MetricsOverlayService.ItemFps), (MetricFrametimeBox, MetricsOverlayService.ItemFrametime), (MetricProcCpuBox, MetricsOverlayService.ItemProcCpu),
        (MetricProcRamBox, MetricsOverlayService.ItemProcRam), (MetricApiBox, MetricsOverlayService.ItemApi),
        (MetricLowBox, MetricsOverlayService.ItemLow), (MetricFrameGraphBox, MetricsOverlayService.ItemFrameGraph),
        (MetricCpuUsageBox, MetricsOverlayService.ItemCpuUsage), (MetricCpuClockBox, MetricsOverlayService.ItemCpuClock), (MetricRamBox, MetricsOverlayService.ItemRam),
    };

    private void RefreshMetricsControls()
    {
        bool was = _loading;
        _loading = true;
        try
        {
            foreach (var (box, bit) in MetricBoxes()) box.IsChecked = (S.MetricsItems & bit) != 0;
            MetricsLayoutCombo.SelectedIndex = Math.Clamp(S.MetricsLayout, 0, 3);
            MetricsColumnsCombo.SelectedIndex = Math.Clamp(S.MetricsColumns, 2, 4) - 2;
            MetricsColumnsCombo.Visibility = S.MetricsLayout == MetricsOverlayService.LayoutGrid ? Visibility.Visible : Visibility.Collapsed;
            MetricsPresetCombo.SelectedIndex = Math.Clamp(S.MetricsPreset, 0, MetricsOverlayService.PresetCustom);
            MetricsAutoOpenToggle.IsOn = S.MetricsAutoOpen;
        }
        finally
        {
            _loading = was;
        }
    }

    private void MetricsPreset_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || MetricsPresetCombo.SelectedItem is not ComboBoxItem { Tag: int idx }) return;
        S.MetricsPreset = idx;
        if (idx < MetricsOverlayService.Presets.Length)
        {
            var pr = MetricsOverlayService.Presets[idx];
            S.MetricsLayout = pr.Layout;
            S.MetricsColumns = pr.Columns;
            S.MetricsItems = pr.Items;
        }

        RefreshMetricsControls();
        App.Settings.Save();
        MetricsOverlayService.Shared.Reconfigure();
    }

    private void MetricsCombo_Changed(object sender, SelectionChangedEventArgs e) => Metrics_Changed(sender, e);

    private void Metrics_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        S.MetricsHotkeyMods = MetricsHotkeyPick.Mods;
        S.MetricsHotkeyKey = MetricsHotkeyPick.Key;
        if (MetricsCornerCombo.SelectedItem is ComboBoxItem { Tag: int c }) S.MetricsCorner = c;
        if (MetricsLayoutCombo.SelectedItem is ComboBoxItem { Tag: int l }) S.MetricsLayout = l;
        if (MetricsColumnsCombo.SelectedItem is ComboBoxItem { Tag: int cols }) S.MetricsColumns = cols;
        S.MetricsHotkeyEnabled = MetricsHotkeyToggle.IsOn;
        S.MetricsAutoOpen = MetricsAutoOpenToggle.IsOn;
        MetricsHotkeyPick.IsEnabled = MetricsHotkeyToggle.IsOn;

        int items = 0;
        foreach (var (box, bit) in MetricBoxes()) if (box.IsChecked == true) items |= bit;
        if (items == 0) items = MetricsOverlayService.ItemFps;
        bool changedLook = items != S.MetricsItems || ReferenceEquals(sender, MetricsLayoutCombo) || ReferenceEquals(sender, MetricsColumnsCombo);
        S.MetricsItems = items;
        if (changedLook) S.MetricsPreset = MetricsOverlayService.PresetCustom;
        RefreshMetricsControls();

        bool ok = HotkeyService.Shared.Apply(HotkeyService.SlotMetrics, S.MetricsHotkeyEnabled, S.MetricsHotkeyMods, S.MetricsHotkeyKey);
        App.Settings.Save();
        MetricsOverlayService.Shared.Reconfigure();
        if (!ok && S.MetricsHotkeyEnabled) Show(StatusBar, InfoBarSeverity.Warning, L("Settings.OverlayHotkeyFailed"));
    }

    private void MetricsToggle_Click(object sender, RoutedEventArgs e) => MetricsOverlayService.Shared.Toggle();

    private void OverlayTest_Click(object sender, RoutedEventArgs e) => ShowOverlayPreview();

    private static void ShowOverlayPreview()
    {
        var items = new List<OverlayItem>
        {
            new("Anti-Lag", L("Common.On"), true),
            new("AFMF", L("Common.On"), true),
            new("FRTC", "120 fps", true),
            new("Radeon Chill", L("Common.Off"), false),
        };
        OverlayService.Shared.Show(L("Notify.Title", "Red Control Utility"), items, S.OverlaySeconds, S.OverlayCorner);
    }
}
