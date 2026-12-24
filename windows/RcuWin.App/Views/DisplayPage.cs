using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Threading;
using RedControlUtility.Desktop.Services;
using RedControlUtility.Models;
using RedControlUtility.Services.Adlx;

namespace RedControlUtility.Desktop.Views;

public sealed class DisplayPage : PageBase
{
    private static readonly string[] ProfileKeys = { "Default", "Vivid", "Cooler", "Warmer", "FakeHdr", "FakeOledIps", "FakeOledVa", "Custom" };

    private static readonly Dictionary<string, (int Hue, int Sat, int Bri, int Con, int Temp)> DriverPresets = new()
    {
        ["Default"] = (0, 100, 0, 100, 6500),
        ["FakeHdr"] = (0, 118, 2, 112, 6500),
        ["FakeOledIps"] = (0, 112, -3, 118, 6400),
        ["FakeOledVa"] = (0, 108, 0, 110, 6500),
    };

    private List<DisplayInfo> _displays = new();
    private DisplayInfo? _display;
    private bool _loading = true;
    private bool _busy;
    private DispatcherTimer? _driverTimer, _gammaTimer, _vrrTimer;
    private bool _vrrChecking;

    private ComboBox _displayCombo = new();
    private ToggleSwitch _freeSync = new(), _autoVrr = new(), _freeSyncColor = new(), _vsr = new(), _gpuScaling = new(), _integerScaling = new();
    private TextBlock _freeSyncRange = new(), _pending = new();
    private ComboBox _scaling = new(), _driverPreset = new(), _colorProfile = new();
    private readonly Dictionary<string, (Slider Slider, TextBlock Value)> _sliders = new();
    private Button _apply = new();
    private Control? _footer;

    private static bool Instant => Backend.Settings.Current.GraphicsApplyMode == ApplyMode.Instant;

    private Control _freeSyncColorRow = new Border();

    public override Control? Footer => _footer;

    public override Control Build()
    {
        _loading = true;
        var root = Ui.Stack(10, Ui.PageTitle(UiHelper.L("Display.Title")));

        _displayCombo = new ComboBox { Width = 460, HorizontalAlignment = HorizontalAlignment.Left };
        _displayCombo.SelectionChanged += (_, _) =>
        {
            if (_loading || _displayCombo.SelectedIndex < 0 || _displayCombo.SelectedIndex >= _displays.Count) return;
            _loading = true;
            FillDisplay(_displays[_displayCombo.SelectedIndex]);
            _loading = false;
        };
        ToolTip.SetTip(_displayCombo, UiHelper.L("Display.SelectTip"));
        root.Children.Add(Ui.Row(UiHelper.L("Display.Select"), _displayCombo, null, 220));

        _freeSync = DriverToggle("Display.FreeSync");
        _freeSyncRange = new TextBlock { Foreground = Skin.Muted, FontSize = 12, IsVisible = false, TextWrapping = Avalonia.Media.TextWrapping.Wrap };
        _autoVrr = new ToggleSwitch { OnContent = UiHelper.L("Common.On"), OffContent = UiHelper.L("Common.Off") };
        _autoVrr.IsCheckedChanged += (_, _) =>
        {
            if (_loading) return;
            Backend.Settings.Current.AutoAdaptiveSync = _autoVrr.IsChecked == true;
            Backend.Settings.Save();
        };
        _freeSyncColor = DriverToggle("Display.FreeSyncColor");
        _vsr = DriverToggle("Display.Vsr");
        _gpuScaling = DriverToggle("Display.GpuScaling");
        _integerScaling = DriverToggle("Display.IntegerScaling");
        _scaling = new ComboBox { Width = 360, HorizontalAlignment = HorizontalAlignment.Left };
        _scaling.SelectionChanged += (_, _) => DriverChanged();

        _freeSyncColorRow = Ui.Row(UiHelper.L("Display.FreeSyncColor"), _freeSyncColor, UiHelper.L("Display.FreeSyncColorTip"));
        _freeSyncColorRow.IsVisible = false;
        var driver = Ui.Stack(8,
            Ui.Section(UiHelper.L("Display.GroupDriver")),
            Ui.Row(UiHelper.L("Display.FreeSync"), _freeSync, UiHelper.L("Display.FreeSyncTip")),
            _freeSyncRange,
            Ui.Row(UiHelper.L("Display.AutoVrr"), _autoVrr, UiHelper.L("Display.AutoVrrTip")),
            _freeSyncColorRow,
            Ui.Row(UiHelper.L("Display.Vsr"), _vsr, UiHelper.L("Display.VsrTip")),
            Ui.Row(UiHelper.L("Display.GpuScaling"), _gpuScaling, UiHelper.L("Display.GpuScalingTip")),
            Ui.Row(UiHelper.L("Display.IntegerScaling"), _integerScaling, UiHelper.L("Display.IntegerScalingTip")),
            Ui.Row(UiHelper.L("Display.ScalingMode"), _scaling, UiHelper.L("Display.ScalingModeTip")));
        root.Children.Add(Ui.Card(driver));

        _driverPreset = new ComboBox { Width = 300, HorizontalAlignment = HorizontalAlignment.Left, PlaceholderText = UiHelper.L("Display.DriverPresetPlaceholder") };
        _driverPreset.SelectionChanged += (_, _) => DriverPresetChanged();
        var color = Ui.Stack(8,
            Ui.Section(UiHelper.L("Display.GroupColor")),
            Ui.Row(UiHelper.L("Display.DriverPreset"), _driverPreset, UiHelper.L("Display.DriverPresetTip")),
            SliderLine("Hue", "Display.Hue", true),
            SliderLine("Sat", "Display.Saturation", true),
            SliderLine("Bri", "Display.Brightness", true),
            SliderLine("Con", "Display.Contrast", true),
            SliderLine("Temp", "Display.Temperature", true));
        root.Children.Add(Ui.Card(color));

        _colorProfile = new ComboBox { Width = 300, HorizontalAlignment = HorizontalAlignment.Left };
        _colorProfile.SelectionChanged += (_, _) => ColorProfileChanged();
        var gamma = Ui.Stack(8,
            Ui.Section(UiHelper.L("Display.GroupGamma")),
            Ui.Row(UiHelper.L("Display.ColorProfile"), _colorProfile, UiHelper.L("Display.ColorProfileTip")),
            SliderLine("Gamma", "Display.Gamma", false),
            SliderLine("Red", "Display.Red", false),
            SliderLine("Green", "Display.Green", false),
            SliderLine("Blue", "Display.Blue", false));
        root.Children.Add(Ui.Card(gamma));

        var video = ExtrasCards.Video(RedControlUtility.App.Hardware.ReadExtras());
        if (video != null) root.Children.Add(video);

        _pending = new TextBlock { Foreground = Skin.Muted, VerticalAlignment = VerticalAlignment.Center };
        _apply = Ui.Button(UiHelper.L("Common.Apply"), () => _ = ApplyAsync(), true, UiHelper.L("Common.ApplyTip"));
        var buttons = Ui.Horizontal(8, Ui.Button(UiHelper.L("Profiles.ResetColor"), ResetColor), Ui.Button(UiHelper.L("Common.ReloadFromDriver"), LoadAll, false, UiHelper.L("Common.ReloadFromDriverTip")), _apply);
        var bar = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        bar.Children.Add(_pending);
        Grid.SetColumn(buttons, 1);
        bar.Children.Add(buttons);
        _footer = bar;

        _driverTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(450) };
        _driverTimer.Tick += (_, _) =>
        {
            _driverTimer.Stop();
            _ = ApplyAsync();
        };
        _gammaTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(120) };
        _gammaTimer.Tick += (_, _) =>
        {
            _gammaTimer.Stop();
            ApplyGamma();
        };
        _vrrTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        _vrrTimer.Tick += async (_, _) => await VrrTick();
        _vrrTimer.Start();
        RedControlUtility.App.DisplayPersistence.Changed += OnDisplayStateChanged;

        LoadAll();
        return root;
    }

    private ToggleSwitch DriverToggle(string key)
    {
        var t = new ToggleSwitch { OnContent = UiHelper.L("Common.On"), OffContent = UiHelper.L("Common.Off") };
        t.IsCheckedChanged += (_, _) => DriverChanged();
        return t;
    }

    private Control SliderLine(string id, string key, bool driver)
    {
        var slider = new Slider { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) };
        var value = new TextBlock { Foreground = Skin.Text, VerticalAlignment = VerticalAlignment.Center, MinWidth = 60 };
        _sliders[id] = (slider, value);
        slider.ValueChanged += (_, _) =>
        {
            value.Text = driver ? ((int)slider.Value).ToString() : slider.Value.ToString("0.00");
            if (driver)
            {
                if (!_syncingPreset) SyncPreset();
                DriverChanged();
            }
            else GammaSliderChanged();
        };
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("220,*,Auto") };
        var label = Ui.Label(UiHelper.L(key));
        label.TextWrapping = Avalonia.Media.TextWrapping.Wrap;
        Grid.SetColumn(slider, 1);
        Grid.SetColumn(value, 2);
        grid.Children.Add(label);
        grid.Children.Add(slider);
        grid.Children.Add(value);
        ToolTip.SetTip(grid, UiHelper.L(key + "Tip"));
        return grid;
    }

    private static void ResetColor()
    {
        var p = RedControlUtility.App.CurrentProfile;
        p.ColorProfile = "Default";
        p.CustomGamma = p.CustomRed = p.CustomGreen = p.CustomBlue = 1.0;
        bool ok = RedControlUtility.App.DisplayColor.ApplyColorProfile("Default");
        MainWindow.Toast(UiHelper.L(ok ? "Profiles.ColorReset" : "Display.GammaFailed"), !ok);
    }

    private void LoadAll()
    {
        _loading = true;
        try
        {
            _apply.IsVisible = !Instant;
            _pending.Text = string.Empty;
            _scaling.ItemsSource = new[] { UiHelper.L("Scale.Preserve"), UiHelper.L("Scale.Full"), UiHelper.L("Scale.Centered") };
            _colorProfile.ItemsSource = ProfileKeys.Select(k => UiHelper.L($"ColorProfile.{k}")).ToList();
            _driverPreset.ItemsSource = DriverPresets.Keys.Select(k => UiHelper.L($"DriverPreset.{k}")).Append(UiHelper.L("ColorProfile.Custom")).ToList();
            _driverPreset.SelectedIndex = -1;

            _displays = RedControlUtility.App.Hardware.ReadDisplays();
            _displayCombo.ItemsSource = _displays.Select(d => d.Title).ToList();
            _displayCombo.IsEnabled = _displays.Count > 0;
            if (_displays.Count > 0)
            {
                int idx = Math.Clamp(_display?.Index ?? 0, 0, _displays.Count - 1);
                _displayCombo.SelectedIndex = idx;
                FillDisplay(_displays[idx]);
            }
            else
            {
                _display = null;
                FillDisplay(null);
                MainWindow.Toast(UiHelper.L("Display.NoneFound"));
            }

            _autoVrr.IsChecked = Backend.Settings.Current.AutoAdaptiveSync;
            var p = RedControlUtility.App.CurrentProfile;
            int pi = Array.IndexOf(ProfileKeys, p.ColorProfile);
            _colorProfile.SelectedIndex = pi < 0 ? 0 : pi;
            SetGammaSliders(p);
        }
        finally
        {
            _loading = false;
        }
    }

    private void FillDisplay(DisplayInfo? d)
    {
        _display = d;
        var c = d?.Caps ?? new DisplayCapabilities();
        var s = d?.Current ?? new DisplaySettings();
        _freeSync.IsVisible = d != null;
        _freeSync.IsEnabled = c.FreeSync;
        _freeSync.IsChecked = c.FreeSync && s.FreeSync == true;
        _freeSyncColorRow.IsVisible = c.FreeSyncColorAccuracy;
        _freeSyncColor.IsChecked = s.FreeSyncColorAccuracy == true;
        bool hasRange = c.FreeSync && c.FreeSyncMaxHz > 0;
        _freeSyncRange.IsVisible = hasRange;
        _freeSyncRange.Text = hasRange ? UiHelper.L("Display.FreeSyncRange", (int)Math.Round(c.FreeSyncMinHz), (int)Math.Round(c.FreeSyncMaxHz)) : string.Empty;
        _vsr.IsEnabled = c.Vsr;
        _vsr.IsChecked = s.Vsr == true;
        _gpuScaling.IsEnabled = c.GpuScaling;
        _gpuScaling.IsChecked = s.GpuScaling == true;
        _integerScaling.IsEnabled = c.IntegerScaling;
        _integerScaling.IsChecked = s.IntegerScaling == true;
        _scaling.IsEnabled = c.ScalingMode;
        _scaling.SelectedIndex = s.ScalingMode ?? -1;
        ColorSlider("Hue", c.Hue, c.HueRange, s.Hue);
        ColorSlider("Sat", c.Saturation, c.SaturationRange, s.Saturation);
        ColorSlider("Bri", c.Brightness, c.BrightnessRange, s.Brightness);
        ColorSlider("Con", c.Contrast, c.ContrastRange, s.Contrast);
        ColorSlider("Temp", c.Temperature, c.TemperatureRange, s.Temperature);
        _driverPreset.IsEnabled = c.Hue || c.Saturation || c.Brightness || c.Contrast || c.Temperature;
        SyncPreset();
    }

    private bool _syncingPreset;

    private void SyncPreset()
    {
        if (!_driverPreset.IsEnabled || _driverPreset.ItemsSource == null) return;
        int found = DriverPresets.Count;
        int i = 0;
        foreach (var p in DriverPresets.Values)
        {
            bool all = true;
            foreach (var (id, v) in new[] { ("Hue", p.Hue), ("Sat", p.Sat), ("Bri", p.Bri), ("Con", p.Con), ("Temp", p.Temp) })
            {
                var sl = _sliders[id].Slider;
                if (sl.IsEnabled && Math.Abs(sl.Value - Math.Clamp(v, sl.Minimum, sl.Maximum)) > 0.5) all = false;
            }

            if (all)
            {
                found = i;
                break;
            }

            i++;
        }

        _syncingPreset = true;
        _driverPreset.SelectedIndex = found;
        _syncingPreset = false;
    }

    private void ColorSlider(string id, bool supported, AdlxRange range, int? value)
    {
        var (sl, label) = _sliders[id];
        sl.IsEnabled = supported;
        sl.Minimum = range.IsValid ? range.Min : 0;
        sl.Maximum = range.IsValid ? range.Max : 100;
        sl.TickFrequency = Math.Max(1, range.Step);
        sl.IsSnapToTickEnabled = true;
        sl.Value = Math.Clamp(value ?? (sl.Minimum + sl.Maximum) / 2, sl.Minimum, sl.Maximum);
        label.Text = supported ? ((int)sl.Value).ToString() : "-";
    }

    private DisplaySettings Collect()
    {
        var c = _display?.Caps ?? new DisplayCapabilities();
        var s = new DisplaySettings();
        if (c.FreeSync) s.FreeSync = _freeSync.IsChecked == true;
        if (c.FreeSyncColorAccuracy) s.FreeSyncColorAccuracy = _freeSyncColor.IsChecked == true;
        if (c.Vsr) s.Vsr = _vsr.IsChecked == true;
        if (c.GpuScaling) s.GpuScaling = _gpuScaling.IsChecked == true;
        if (c.IntegerScaling) s.IntegerScaling = _integerScaling.IsChecked == true;
        if (c.ScalingMode && _scaling.SelectedIndex >= 0) s.ScalingMode = _scaling.SelectedIndex;
        if (c.Hue) s.Hue = (int)_sliders["Hue"].Slider.Value;
        if (c.Saturation) s.Saturation = (int)_sliders["Sat"].Slider.Value;
        if (c.Brightness) s.Brightness = (int)_sliders["Bri"].Slider.Value;
        if (c.Contrast) s.Contrast = (int)_sliders["Con"].Slider.Value;
        if (c.Temperature) s.Temperature = (int)_sliders["Temp"].Slider.Value;
        return s;
    }

    private static bool Ne<T>(T? cur, T? want) where T : struct => want.HasValue && !EqualityComparer<T>.Default.Equals(cur ?? default(T), want.Value);

    private static DisplaySettings Diff(DisplaySettings c, DisplaySettings d)
    {
        var r = new DisplaySettings();
        if (Ne(c.FreeSync, d.FreeSync)) r.FreeSync = d.FreeSync;
        if (Ne(c.FreeSyncColorAccuracy, d.FreeSyncColorAccuracy)) r.FreeSyncColorAccuracy = d.FreeSyncColorAccuracy;
        if (Ne(c.Vsr, d.Vsr)) r.Vsr = d.Vsr;
        if (Ne(c.GpuScaling, d.GpuScaling)) r.GpuScaling = d.GpuScaling;
        if (Ne(c.IntegerScaling, d.IntegerScaling)) r.IntegerScaling = d.IntegerScaling;
        if (Ne(c.ScalingMode, d.ScalingMode)) r.ScalingMode = d.ScalingMode;
        if (Ne(c.Hue, d.Hue)) r.Hue = d.Hue;
        if (Ne(c.Saturation, d.Saturation)) r.Saturation = d.Saturation;
        if (Ne(c.Brightness, d.Brightness)) r.Brightness = d.Brightness;
        if (Ne(c.Contrast, d.Contrast)) r.Contrast = d.Contrast;
        if (Ne(c.Temperature, d.Temperature)) r.Temperature = d.Temperature;
        return r;
    }

    private static bool IsEmpty(DisplaySettings s) =>
        s.FreeSync == null && s.FreeSyncColorAccuracy == null && s.Vsr == null && s.GpuScaling == null && s.IntegerScaling == null && s.ScalingMode == null &&
        s.Hue == null && s.Saturation == null && s.Brightness == null && s.Contrast == null && s.Temperature == null;

    private void DriverChanged()
    {
        if (_loading || _display == null) return;
        if (Instant)
        {
            _driverTimer?.Stop();
            _driverTimer?.Start();
        }
        else
        {
            _pending.Text = IsEmpty(Diff(_display.Current, Collect())) ? string.Empty : UiHelper.L("Common.PendingChanges");
        }
    }

    private void DriverPresetChanged()
    {
        if (_loading || _syncingPreset || _driverPreset.SelectedIndex < 0 || _driverPreset.SelectedIndex >= DriverPresets.Count) return;
        var key = DriverPresets.Keys.ElementAt(_driverPreset.SelectedIndex);
        var p = DriverPresets[key];
        _syncingPreset = true;
        SetIfEnabled("Hue", p.Hue);
        SetIfEnabled("Sat", p.Sat);
        SetIfEnabled("Bri", p.Bri);
        SetIfEnabled("Con", p.Con);
        SetIfEnabled("Temp", p.Temp);
        _syncingPreset = false;
    }

    private void SetIfEnabled(string id, int value)
    {
        var s = _sliders[id].Slider;
        if (s.IsEnabled) s.Value = Math.Clamp(value, s.Minimum, s.Maximum);
    }

    private void SetGammaSliders(UtilityProfile p)
    {
        var (g, _) = _sliders["Gamma"];
        g.Minimum = 0.5;
        g.Maximum = 2.0;
        g.Value = p.CustomGamma;
        foreach (var id in new[] { "Red", "Green", "Blue" })
        {
            _sliders[id].Slider.Minimum = 0.5;
            _sliders[id].Slider.Maximum = 1.2;
        }

        _sliders["Red"].Slider.Value = p.CustomRed;
        _sliders["Green"].Slider.Value = p.CustomGreen;
        _sliders["Blue"].Slider.Value = p.CustomBlue;
        foreach (var id in new[] { "Gamma", "Red", "Green", "Blue" })
        {
            _sliders[id].Value.Text = _sliders[id].Slider.Value.ToString("0.00");
            _sliders[id].Slider.IsEnabled = p.ColorProfile == "Custom";
        }
    }

    private void ColorProfileChanged()
    {
        if (_loading || _colorProfile.SelectedIndex < 0) return;
        var name = ProfileKeys[_colorProfile.SelectedIndex];
        RedControlUtility.App.CurrentProfile.ColorProfile = name;
        foreach (var id in new[] { "Gamma", "Red", "Green", "Blue" }) _sliders[id].Slider.IsEnabled = name == "Custom";
        _gammaTimer?.Stop();
        _gammaTimer?.Start();
    }

    private void GammaSliderChanged()
    {
        if (_loading) return;
        var p = RedControlUtility.App.CurrentProfile;
        p.CustomGamma = _sliders["Gamma"].Slider.Value;
        p.CustomRed = _sliders["Red"].Slider.Value;
        p.CustomGreen = _sliders["Green"].Slider.Value;
        p.CustomBlue = _sliders["Blue"].Slider.Value;
        _gammaTimer?.Stop();
        _gammaTimer?.Start();
    }

    private void ApplyGamma()
    {
        var p = RedControlUtility.App.CurrentProfile;
        bool ok = p.ColorProfile == "Custom"
            ? RedControlUtility.App.DisplayColor.ApplyCustomColor(p.CustomGamma, p.CustomRed, p.CustomGreen, p.CustomBlue)
            : RedControlUtility.App.DisplayColor.ApplyColorProfile(p.ColorProfile);
        if (!ok) MainWindow.Toast(UiHelper.L("Display.GammaFailed"), true);
        RedControlUtility.App.SaveCurrentProfile();
    }

    private static string VrrSignature(DisplayInfo d) => $"{d.Caps.FreeSync}:{d.Current.FreeSync}:{d.Caps.FreeSyncMaxHz:0}";

    private async Task VrrTick()
    {
        if (_loading || _busy || _vrrChecking || _display == null || !string.IsNullOrEmpty(_pending.Text)) return;
        _vrrChecking = true;
        try
        {
            int index = _display.Index;
            string before = VrrSignature(_display);
            var list = await Task.Run(() => RedControlUtility.App.Hardware.ReadDisplays(true, true));
            if (_loading || _busy || !string.IsNullOrEmpty(_pending.Text) || _display == null || _display.Index != index) return;
            var now = list.FirstOrDefault(d => d.Index == index);
            if (now != null && VrrSignature(now) != before) RefreshDisplayState();
        }
        finally
        {
            _vrrChecking = false;
        }
    }

    private void OnDisplayStateChanged() => Dispatcher.UIThread.Post(() =>
    {
        if (!_loading && !_busy && string.IsNullOrEmpty(_pending.Text)) RefreshDisplayState();
    });

    private void RefreshDisplayState()
    {
        int keep = _display?.Index ?? 0;
        _loading = true;
        try
        {
            _displays = RedControlUtility.App.Hardware.ReadDisplays();
            if (_displays.Count == 0) return;
            keep = Math.Clamp(keep, 0, _displays.Count - 1);
            FillDisplay(_displays[keep]);
            _pending.Text = string.Empty;
        }
        finally
        {
            _loading = false;
        }
    }

    private async Task ApplyAsync()
    {
        if (_busy || _loading || _display == null) return;
        var diff = Diff(_display.Current, Collect());
        if (IsEmpty(diff))
        {
            MainWindow.Toast(UiHelper.L("Msg.NothingToApply"));
            return;
        }

        _busy = true;
        try
        {
            int idx = _display.Index;
            var report = await Task.Run(() => RedControlUtility.App.Hardware.ApplyDisplay(idx, diff));
            MainWindow.Toast(report.Summary, !report.AnyOk);
            if (report.AnyOk) RedControlUtility.App.DisplayPersistence.Remember(_display, diff);
            RefreshDisplayState();
        }
        finally
        {
            _busy = false;
        }
    }

    public override void Stop()
    {
        _driverTimer?.Stop();
        _gammaTimer?.Stop();
        _vrrTimer?.Stop();
        RedControlUtility.App.DisplayPersistence.Changed -= OnDisplayStateChanged;
    }
}
