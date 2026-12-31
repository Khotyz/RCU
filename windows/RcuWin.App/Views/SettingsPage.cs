using System.Diagnostics;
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

public sealed class SettingsPage : PageBase
{
    private static readonly int[] Intervals = SettingsService.IntervalPresets;

    private bool _loading = true;
    private bool _checkingUpdate;
    private TextBlock _shaderSize = new(), _versionText = new(), _hagsStatus = new(), _mpoStatus = new(), _uvPhase = new(), _tdrSummary = new(), _overheatValue = new(), _overheatSecondsValue = new();
    private TextBox _diagBox = new(), _historyBox = new();
    private VStack _tdrList = new() { Spacing = 2 };
    private ToggleSwitch _overheatAuto = new();
    private ToggleSwitch _hags = new(), _mpo = new(), _overheat = new(), _overheatAlways = new(), _battery = new(), _liveUv = new();
    private Slider _overheatSlider = new(), _overheatSecondsSlider = new();
    private StackPanel _overheatOptions = new VStack { Spacing = 8 };
    private ComboBox _batteryCombo = new();
    private Control _batteryRow = new Border();
    private Control _batteryProfileRow = new Border();
    private Button _uvStart = new(), _uvStop = new(), _checkUpdate = new();
    private Meter _uvBar = new();
    private Border _uvResult = new() { IsVisible = false };

    private static AppSettings S => Backend.Settings.Current;

    private static void Save() => Backend.Settings.Save();

    public override Control Build()
    {
        _loading = true;
        var root = Ui.Stack(8, Ui.PageTitle(UiHelper.L("Settings.Title")));
        try
        {
            root.Children.Add(GeneralCard());
            root.Children.Add(AppsCard());
            root.Children.Add(StartupCard());
            root.Children.Add(HardwareCard());
            root.Children.Add(AdvancedCard());
            root.Children.Add(UpdatesCard());
            root.Children.Add(DiagnosticsCard());
            root.Children.Add(HistoryCard());
        }
        catch (Exception ex)
        {
            LogService.Error($"Settings page: {ex}");
        }

        UndervoltTestService.Shared.Progress += OnUvProgress;
        UndervoltTestService.Shared.Finished += OnUvFinished;
        RefreshOverheatUi();
        RefreshUv();
        _ = RefreshShaderSizeAsync();
        LoadDiagnosticsAsync();
        LoadTdrAsync();
        LoadHistory();
        _loading = false;
        return root;
    }

    public override void Stop()
    {
        UndervoltTestService.Shared.Progress -= OnUvProgress;
        UndervoltTestService.Shared.Finished -= OnUvFinished;
        Save();
    }

    private static Control Tip(Control c, string key)
    {
        ToolTip.SetTip(c, UiHelper.L(key));
        return c;
    }

    private Control Wrap(params Control[] items)
    {
        var p = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
        foreach (var c in items)
        {
            c.Margin = new Thickness(0, 2, 8, 2);
            c.VerticalAlignment = VerticalAlignment.Center;
            p.Children.Add(c);
        }

        return p;
    }

    private Control GeneralCard()
    {
        var langs = LocalizationService.Supported.ToList();
        int li = Math.Max(0, langs.FindIndex(l => l.Code == RedControlUtility.App.Localization.Language));
        var language = Ui.Combo(langs.Select(l => l.Name), li, i =>
        {
            if (_loading) return;
            string code = langs[i].Code;
            S.Language = code;
            Save();
            Dispatcher.UIThread.Post(() => RedControlUtility.App.Localization.LoadLanguage(code));
        }, 300);

        var themes = Skin.Names.ToList();
        var theme = Ui.Combo(themes.Select(n => UiHelper.L(n.Key)), Math.Max(0, themes.FindIndex(n => n.Id == S.Theme)), i =>
        {
            if (_loading) return;
            S.Theme = themes[i].Id;
            Save();
            Dispatcher.UIThread.Post(() => Skin.Apply(S.Theme));
        }, 300);

        var applyMode = Ui.Combo(new[] { UiHelper.L("Settings.ModeInstant"), UiHelper.L("Settings.ModeManual") }, S.GraphicsApplyMode == ApplyMode.Instant ? 0 : 1, i =>
        {
            if (_loading) return;
            S.GraphicsApplyMode = i == 0 ? ApplyMode.Instant : ApplyMode.Manual;
            Save();
        }, 420);
        applyMode.IsEnabled = S.AdvancedMode;

        var advanced = Ui.Toggle(S.AdvancedMode, v =>
        {
            if (_loading) return;
            S.AdvancedMode = v;
            Save();
            RedControlUtility.App.RestartEngine();
            RedControlUtility.App.RaiseModeChanged();
        }, UiHelper.L("Settings.AdvancedTip"));
        var autoReset = Ui.Toggle(S.AutoResetOnInstability, v => Commit(() => S.AutoResetOnInstability = v), UiHelper.L("Settings.AutoResetTip"));
        _overheat = Ui.Toggle(S.OverheatWarn, v =>
        {
            Commit(() => S.OverheatWarn = v);
            RefreshOverheatUi();
        }, UiHelper.L("Settings.OverheatTip"));

        _overheatSlider = new Slider { Minimum = 50, Maximum = 110, TickFrequency = 1, IsSnapToTickEnabled = true, Value = Math.Clamp(S.OverheatTempC, 50, 110), MaxWidth = 360, HorizontalAlignment = HorizontalAlignment.Stretch };
        _overheatSecondsSlider = new Slider { Minimum = 3, Maximum = 60, TickFrequency = 1, IsSnapToTickEnabled = true, Value = Math.Clamp(S.OverheatSeconds, 3, 60), MaxWidth = 360, HorizontalAlignment = HorizontalAlignment.Stretch };
        _overheatSlider.ValueChanged += (_, _) => OverheatChanged();
        _overheatSecondsSlider.ValueChanged += (_, _) => OverheatChanged();
        _overheatValue = new TextBlock { Foreground = Skin.Text, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center, MinWidth = 64, TextAlignment = TextAlignment.End };
        _overheatSecondsValue = new TextBlock { Foreground = Skin.Text, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center, MinWidth = 64, TextAlignment = TextAlignment.End };
        _overheatAlways = Ui.Toggle(S.OverheatAlwaysOn, v =>
        {
            Commit(() => S.OverheatAlwaysOn = v);
            RefreshOverheatUi();
        }, UiHelper.L("Settings.OverheatAlwaysTip"));
        _overheatAuto = Ui.Toggle(S.OverheatAuto, v =>
        {
            Commit(() => S.OverheatAuto = v);
            RefreshOverheatUi();
        }, UiHelper.L("Settings.OverheatAutoTip"));
        _overheatOptions = Ui.Stack(8,
            Ui.Row(UiHelper.L("Settings.OverheatAuto"), _overheatAuto, UiHelper.L("Settings.OverheatAutoTip")),
            SliderLine(UiHelper.L("Settings.OverheatTemp"), _overheatSlider, _overheatValue),
            Ui.Row(UiHelper.L("Settings.OverheatAlways"), _overheatAlways, UiHelper.L("Settings.OverheatAlwaysTip")),
            SliderLine(UiHelper.L("Settings.OverheatSeconds"), _overheatSecondsSlider, _overheatSecondsValue));
        _overheatOptions.Margin = new Thickness(0, 0, 0, 4);

        var autoRevert = Ui.Toggle(S.AutoRevertTuning, v => Commit(() => S.AutoRevertTuning = v), UiHelper.L("Settings.AutoRevertTip"));
        _liveUv = Ui.Toggle(S.LiveApplyUndervolt, _ => { }, UiHelper.L("Settings.LiveUndervoltTip"));
        _liveUv.IsCheckedChanged += async (_, _) =>
        {
            if (_loading) return;
            bool on = _liveUv.IsChecked == true;
            if (on && !S.LiveApplyUndervolt && !await ConfirmLiveUndervoltAsync())
            {
                _loading = true;
                _liveUv.IsChecked = false;
                _loading = false;
                return;
            }

            Commit(() => S.LiveApplyUndervolt = on);
        };

        var export = Ui.Button(UiHelper.L("Settings.ExportAll"), () => _ = ExportAllAsync(), false, UiHelper.L("Settings.ExportAllTip"));
        var factory = Ui.Button(UiHelper.L("Settings.FactoryReset"), () => _ = FactoryResetAsync(), false, UiHelper.L("Settings.FactoryResetTip"));
        var import = Ui.Button(UiHelper.L("Settings.ImportAll"), () => _ = ImportAllAsync(), false, UiHelper.L("Settings.ImportAllTip"));

        return Ui.Card(Ui.Stack(8,
            Ui.Section(UiHelper.L("Settings.GroupGeneral")),
            Ui.Row(UiHelper.L("Settings.Language"), language, UiHelper.L("Settings.LanguageTip")),
            Ui.Row(UiHelper.L("Settings.Theme"), theme, UiHelper.L("Settings.ThemeTip")),
            Ui.Row(UiHelper.L("Settings.ApplyMode"), applyMode, UiHelper.L("Settings.ApplyModeTip")),
            Ui.Row(UiHelper.L("Settings.Advanced"), advanced, UiHelper.L("Settings.AdvancedTip")),
            Ui.Row(UiHelper.L("Settings.AutoReset"), autoReset, UiHelper.L("Settings.AutoResetTip")),
            Ui.Row(UiHelper.L("Settings.Overheat"), _overheat, UiHelper.L("Settings.OverheatTip")),
            _overheatOptions,
            Ui.Row(UiHelper.L("Settings.AutoRevert"), autoRevert, UiHelper.L("Settings.AutoRevertTip")),
            Ui.Row(UiHelper.L("Settings.LiveUndervolt"), _liveUv, UiHelper.L("Settings.LiveUndervoltTip")),
            Ui.Banner(UiHelper.L("Settings.LiveWarnTitle") + ". " + UiHelper.L("Settings.LiveWarnBanner")),
            Wrap(export, import, factory)));
    }

    private static Control SliderLine(string label, Slider slider, TextBlock value)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("220,*,Auto") };
        var text = Ui.Label(label);
        text.TextWrapping = TextWrapping.Wrap;
        slider.Margin = new Thickness(0, 0, 12, 0);
        slider.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(slider, 1);
        Grid.SetColumn(value, 2);
        grid.Children.Add(text);
        grid.Children.Add(slider);
        grid.Children.Add(value);
        return grid;
    }

    private void Commit(Action change)
    {
        if (_loading) return;
        change();
        Save();
        RedControlUtility.App.RestartEngine();
    }

    private void OverheatChanged()
    {
        if (_loading) return;
        S.OverheatTempC = (int)_overheatSlider.Value;
        S.OverheatSeconds = (int)_overheatSecondsSlider.Value;
        RefreshOverheatUi();
        Save();
    }

    private void RefreshOverheatUi()
    {
        _overheatValue.Text = $"{(int)_overheatSlider.Value} °C";
        _overheatSecondsValue.Text = $"{(int)_overheatSecondsSlider.Value} s";
        bool on = _overheat.IsChecked == true;
        _overheatOptions.Opacity = on ? 1 : 0.5;
        _overheatAuto.IsEnabled = on;
        _overheatSlider.IsEnabled = on && _overheatAuto.IsChecked != true;
        _overheatAlways.IsEnabled = on;
        _overheatSecondsSlider.IsEnabled = on && _overheatAlways.IsChecked != true;
    }

    private async Task<bool> ConfirmLiveUndervoltAsync()
    {
        var owner = Dialogs.Owner;
        if (owner == null) return false;
        var red = Skin.Bad;
        bool result = false;
        var dlg = new Window
        {
            Title = UiHelper.L("Settings.LiveWarnTitle"),
            Width = 600,
            SizeToContent = SizeToContent.Height,
            CanResize = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Background = Skin.Window
        };
        var ack = new CheckBox { Content = UiHelper.L("Settings.LiveWarnAck"), Foreground = Skin.Text };
        var enable = Ui.Button(UiHelper.L("Settings.LiveWarnEnable"), () => { result = true; dlg.Close(); }, true);
        enable.IsEnabled = false;
        var cancel = Ui.Button(UiHelper.L("Common.Cancel"), () => dlg.Close());
        ack.IsCheckedChanged += (_, _) => enable.IsEnabled = ack.IsChecked == true;
        var buttons = Ui.Horizontal(8, enable, cancel);
        buttons.HorizontalAlignment = HorizontalAlignment.Right;
        var title = new TextBlock { Text = UiHelper.L("Settings.LiveWarnTitle"), FontSize = 24, FontWeight = FontWeight.Bold, Foreground = red, TextWrapping = TextWrapping.Wrap };
        var body = new TextBlock { Text = UiHelper.L("Settings.LiveWarnBody"), TextWrapping = TextWrapping.Wrap, FontSize = 15, Foreground = Skin.Text };
        dlg.Content = new Border { Padding = new Thickness(24), Child = Ui.Stack(16, title, body, ack, buttons) };
        await Dialogs.ShowThemed(dlg, owner);
        return result;
    }

    private Control AppsCard()
    {
        var perApp = Ui.Toggle(S.PerAppProfilesEnabled, v => Commit(() => S.PerAppProfilesEnabled = v), UiHelper.L("Settings.PerAppTip"));
        var profiles = RedControlUtility.App.Library.List().Select(e => e.Profile.ProfileName).ToList();
        int sel = profiles.FindIndex(n => string.Equals(n, S.BatteryProfileName, StringComparison.CurrentCultureIgnoreCase));
        _batteryCombo = Ui.Combo(profiles, sel, i =>
        {
            if (_loading) return;
            S.BatteryProfileName = profiles[i];
            Save();
            RedControlUtility.App.PowerSource.Apply();
        }, 300);
        bool laptop = PowerSourceService.HasBattery;
        _battery = Ui.Toggle(S.BatteryProfileEnabled, v =>
        {
            _batteryProfileRow.IsVisible = v;
            if (_loading) return;
            S.BatteryProfileEnabled = v;
            Save();
            RedControlUtility.App.PowerSource.Apply();
        }, UiHelper.L("Settings.BatteryTip"));
        _batteryRow = Ui.Row(UiHelper.L("Settings.Battery"), _battery, UiHelper.L("Settings.BatteryTip"));
        _batteryProfileRow = Ui.Row(UiHelper.L("Settings.BatteryProfile"), _batteryCombo, UiHelper.L("Settings.BatteryTip"));
        _batteryRow.IsVisible = laptop;
        _batteryProfileRow.IsVisible = laptop && S.BatteryProfileEnabled;
        return Ui.Card(Ui.Stack(8,
            Ui.Section(UiHelper.L("Settings.GroupApps")),
            Ui.Row(UiHelper.L("Settings.PerApp"), perApp, UiHelper.L("Settings.PerAppTip")),
            _batteryRow,
            _batteryProfileRow));
    }

    private Control StartupCard()
    {
        bool startWithWindows = StartupService.IsEnabled();
        ToggleSwitch? withWindows = null, minimized = null;
        withWindows = Ui.Toggle(startWithWindows, _ => StartupChanged(withWindows!, minimized!), UiHelper.L("Settings.StartWithWindowsTip"));
        minimized = Ui.Toggle(S.StartMinimized, _ => StartupChanged(withWindows!, minimized!), UiHelper.L("Settings.StartMinimizedTip"));
        var tray = Ui.Toggle(S.MinimizeToTray, v => Commit(() => S.MinimizeToTray = v), UiHelper.L("Settings.MinimizeToTrayTip"));
        return Ui.Card(Ui.Stack(8,
            Ui.Section(UiHelper.L("Settings.GroupStartup")),
            Ui.Row(UiHelper.L("Settings.StartWithWindows"), withWindows, UiHelper.L("Settings.StartWithWindowsTip")),
            Ui.Row(UiHelper.L("Settings.StartMinimized"), minimized, UiHelper.L("Settings.StartMinimizedTip")),
            Ui.Row(UiHelper.L("Settings.MinimizeToTray"), tray, UiHelper.L("Settings.MinimizeToTrayTip"))));
    }

    private void StartupChanged(ToggleSwitch withWindows, ToggleSwitch minimized)
    {
        if (_loading) return;
        bool wantWindows = withWindows.IsChecked == true;
        S.StartMinimized = minimized.IsChecked == true;
        bool ok = StartupService.SetEnabled(wantWindows, S.StartMinimized);
        if (!ok && wantWindows) MainWindow.Toast(UiHelper.L("Settings.StartupFailed"), true);
        S.StartWithWindows = wantWindows;
        Save();
    }

    private Control HardwareCard()
    {
        var hw = RedControlUtility.App.Hardware;
        var backend = Ui.Combo(new[] { UiHelper.L("Settings.BackendAuto"), UiHelper.L("Settings.BackendAmd"), UiHelper.L("Settings.BackendHelper") }, (int)S.Backend, i =>
        {
            if (_loading) return;
            S.Backend = (AdlxBackendKind)i;
            Save();
            MainWindow.Toast(UiHelper.L("Settings.BackendChanged"));
        }, 420);
        backend.IsEnabled = S.AdvancedMode;

        var gpus = hw.AllGpus.ToList();
        var gpu = Ui.Combo(gpus.Select(g => $"[{g.Index}] {g.Name}"), Math.Clamp(hw.CurrentGpu.Index, 0, Math.Max(0, gpus.Count - 1)), i =>
        {
            if (_loading) return;
            int idx = gpus[i].Index;
            S.GpuIndex = idx;
            Save();
            Backend.SelectGpu(idx);
            LoadDiagnosticsAsync();
            MainWindow.Toast(UiHelper.L("Settings.GpuChanged"));
        }, 420);
        gpu.IsEnabled = gpus.Count > 1 && hw.AdlxAvailable;
        gpu.Opacity = gpu.IsEnabled ? 1 : 0.5;

        string[] names = { "Interval.Low", "Interval.Balanced", "Interval.Saver" };
        int idxInterval = Array.IndexOf(Intervals, S.SensorIntervalMs);
        var interval = Ui.Combo(Intervals.Select((_, i) => UiHelper.L(names[i])), idxInterval < 0 ? 1 : idxInterval, i =>
        {
            if (_loading) return;
            S.SensorIntervalMs = Intervals[i];
            Save();
        }, 300);

        _shaderSize = new TextBlock { Foreground = Skin.Muted, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };
        var buttons = Wrap(
            Ui.Button(UiHelper.L("Settings.Reinit"), () => _ = ReinitAsync(), false, UiHelper.L("Settings.ReinitTip")),
            Ui.Button(UiHelper.L("Settings.ClearShader"), () => _ = ClearShaderAsync(), false, UiHelper.L("Settings.ClearShaderTip")),
            _shaderSize);

        return Ui.Card(Ui.Stack(8,
            Ui.Section(UiHelper.L("Settings.GroupHardware")),
            Ui.Row(UiHelper.L("Settings.Backend"), backend, UiHelper.L("Settings.BackendTip")),
            Ui.Row(UiHelper.L("Settings.Gpu"), gpu, UiHelper.L("Settings.GpuTip")),
            Ui.Row(UiHelper.L("Settings.SensorInterval"), interval, UiHelper.L("Settings.SensorIntervalTip")),
            buttons));
    }

    private async Task ReinitAsync()
    {
        var hw = RedControlUtility.App.Hardware;
        RedControlUtility.App.Engine.Stop();
        FaultStore.Clear();
        await Task.Run(() => hw.Initialize(S.Backend, S.GpuIndex));
        RedControlUtility.App.RestartEngine();
        Backend.Refresh();
        MainWindow.Toast(hw.AdlxAvailable ? UiHelper.L("Settings.ReinitOk") : UiHelper.L("Settings.ReinitFail"), !hw.AdlxAvailable);
        if (Dialogs.Owner is MainWindow w) w.Navigate(6);
    }

    private async Task ClearShaderAsync()
    {
        int n = await Task.Run(ShaderCacheService.ClearShaderCaches);
        var r = await Task.Run(() => RedControlUtility.App.Hardware.ResetDriverShaderCache());
        MainWindow.Toast(UiHelper.L("Settings.ShaderCleared", n, r.Succeeded() ? UiHelper.L("Common.Yes") : UiHelper.L("Common.No")));
        await RefreshShaderSizeAsync();
    }

    private async Task RefreshShaderSizeAsync()
    {
        long bytes = await Task.Run(ShaderCacheService.SizeBytes);
        double gb = bytes / 1073741824.0;
        _shaderSize.Text = UiHelper.L("Settings.ShaderSize", gb >= 1 ? $"{gb:0.0} GB" : $"{bytes / 1048576.0:0} MB");
    }

    private Control AdvancedCard()
    {
        _hags = new ToggleSwitch { OnContent = UiHelper.L("Common.On"), OffContent = UiHelper.L("Common.Off") };
        _mpo = new ToggleSwitch { OnContent = UiHelper.L("Common.On"), OffContent = UiHelper.L("Common.Off") };
        _hags.IsCheckedChanged += async (_, _) => await SystemToggleAsync(_hags, SystemSettingKind.Hags);
        _mpo.IsCheckedChanged += async (_, _) => await SystemToggleAsync(_mpo, SystemSettingKind.Mpo);
        _hagsStatus = new TextBlock { Foreground = Skin.Muted, TextWrapping = TextWrapping.Wrap };
        _mpoStatus = new TextBlock { Foreground = Skin.Muted, TextWrapping = TextWrapping.Wrap };
        RefreshSystemSettings();

        _uvStart = Ui.Button(UiHelper.L("Uv.Start"), () => _ = UvStartAsync(), false, UiHelper.L("Uv.StartTip"));
        _uvStop = Ui.Button(UiHelper.L("Uv.Stop"), () =>
        {
            _uvStop.IsEnabled = false;
            UndervoltTestService.Shared.Cancel();
        });
        _uvStop.IsVisible = false;
        _uvBar = new Meter { IsVisible = false };
        _uvPhase = new TextBlock { Foreground = Skin.Text, TextWrapping = TextWrapping.Wrap, IsVisible = false };

        var uvTitle = new TextBlock { Text = UiHelper.L("Uv.Title"), FontWeight = FontWeight.SemiBold, Foreground = Skin.Text, Margin = new Thickness(0, 10, 0, 0) };
        return Ui.Card(Ui.Stack(6,
            Ui.Section(UiHelper.L("Settings.GroupAdvanced")),
            Ui.Row(UiHelper.L("System.Hags"), _hags, UiHelper.L("System.HagsTip")),
            _hagsStatus,
            Ui.Row(UiHelper.L("System.Mpo"), _mpo, UiHelper.L("System.MpoTip")),
            _mpoStatus,
            Ui.Muted(UiHelper.L("System.MpoNote")),
            uvTitle,
            Ui.Muted(UiHelper.L("Uv.Description")),
            Wrap(_uvStart, _uvStop),
            _uvBar,
            _uvPhase,
            _uvResult));
    }

    private void ShowUvResult(string text, bool error)
    {
        _uvResult.Child = Ui.Banner(text, error);
        _uvResult.IsVisible = true;
    }

    private static string Clock(TimeSpan t) => $"{(int)Math.Max(0, t.TotalMinutes)}:{Math.Max(0, t.Seconds):00}";

    private void RefreshUv()
    {
        var svc = UndervoltTestService.Shared;
        SetUvRunning(svc.IsRunning);
        if (svc.IsRunning && svc.LastProgress != null) ShowUvProgress(svc.LastProgress);
        if (!svc.IsRunning && UndervoltTestService.TakeInterrupted() is int offset) ShowUvResult(UiHelper.L("Uv.Interrupted", offset), true);
        _uvStart.IsEnabled = !svc.IsRunning && RedControlUtility.App.Hardware.Caps.Tuning.AnyTuning && !RedControlUtility.App.SafeMode;
    }

    private void SetUvRunning(bool running)
    {
        _uvStart.IsVisible = !running;
        _uvStop.IsVisible = running;
        _uvStop.IsEnabled = running;
        _uvBar.IsVisible = running;
        _uvPhase.IsVisible = running;
        if (!running)
        {
            _uvBar.Value = 0;
            _uvPhase.Text = string.Empty;
        }
    }

    private void ShowUvProgress(UvProgress p)
    {
        string phase = p.Phase switch { UvPhase.Idle => UiHelper.L("Uv.PhaseIdle"), UvPhase.Light => UiHelper.L("Uv.PhaseLight"), _ => UiHelper.L("Uv.PhaseHeavy") };
        _uvBar.Value = p.Percent;
        _uvPhase.Text = UiHelper.L("Uv.Progress", p.OffsetMv, phase, Clock(p.PhaseRemaining), Clock(p.TotalRemaining));
    }

    private void OnUvProgress(UvProgress p) => Dispatcher.UIThread.Post(() => ShowUvProgress(p));

    private void OnUvFinished(UvResult r) => Dispatcher.UIThread.Post(async () =>
    {
        SetUvRunning(false);
        _uvStart.IsEnabled = RedControlUtility.App.Hardware.Caps.Tuning.AnyTuning && !RedControlUtility.App.SafeMode;
        bool warn = r.Outcome is UvOutcome.Unstable or UvOutcome.Blocked or UvOutcome.Failed;
        ShowUvResult(r.Detail, warn);
        if (r.Outcome == UvOutcome.Stable && r.Tested != null)
        {
            bool yes = await Dialogs.ConfirmAsync(UiHelper.L("Uv.Title"), UiHelper.L("Uv.ApplyAsk", r.OffsetMv), UiHelper.L("Uv.ApplyNow", r.OffsetMv));
            if (yes)
            {
                var (report, kept) = await Safety.ApplyTuningSafeAsync(r.Tested);
                bool ok = kept && report.AnyOk;
                ShowUvResult(ok ? UiHelper.L("Uv.Applied", r.OffsetMv) : UiHelper.L("Uv.NotApplied"), !ok);
            }
        }
    });

    private async Task UvStartAsync()
    {
        var svc = UndervoltTestService.Shared;
        if (svc.IsRunning) return;
        var before = await Task.Run(() => RedControlUtility.App.Hardware.ReadTuning());
        var plan = UndervoltTestService.BuildTest(before);
        if (plan.Test == null)
        {
            ShowUvResult(plan.Error, true);
            return;
        }

        bool yes = await Dialogs.ConfirmAsync(UiHelper.L("Uv.Title"), UiHelper.L("Uv.Confirm", plan.Offset), UiHelper.L("Uv.Start"));
        if (!yes) return;
        _uvResult.IsVisible = false;
        SetUvRunning(true);
        _uvBar.Value = 0;
        _uvPhase.Text = UiHelper.L("Uv.Preparing");
        _ = svc.RunAsync();
    }

    private void RefreshSystemSettings()
    {
        bool was = _loading;
        _loading = true;
        var hags = GraphicsSystemService.Read(SystemSettingKind.Hags);
        _hags.IsChecked = hags.On;
        _hags.IsEnabled = hags.Available;
        _hagsStatus.Text = SystemStatus(SystemSettingKind.Hags);
        var mpo = GraphicsSystemService.Read(SystemSettingKind.Mpo);
        _mpo.IsChecked = mpo.On;
        _mpo.IsEnabled = mpo.Available;
        _mpoStatus.Text = SystemStatus(SystemSettingKind.Mpo);
        _loading = was;
    }

    private static string SystemStatus(SystemSettingKind kind)
    {
        string text = GraphicsSystemService.Describe(kind);
        if (GraphicsSystemService.Read(kind).Available && !ProcessElevation.IsElevated()) text += ". " + UiHelper.L("System.NeedsAdmin");
        return text;
    }

    private async Task SystemToggleAsync(ToggleSwitch toggle, SystemSettingKind kind)
    {
        if (_loading) return;
        bool want = toggle.IsChecked == true;
        var result = await Task.Run(() => GraphicsSystemService.Write(kind, want));
        if (result != SystemWriteResult.Ok)
        {
            _loading = true;
            toggle.IsChecked = !want;
            _loading = false;
            if (result == SystemWriteResult.NeedsAdmin)
            {
                ProcessElevation.Request();
                MainWindow.Toast(UiHelper.L("System.NeedsAdmin"), true);
            }
            else if (result == SystemWriteResult.Unavailable)
            {
                MainWindow.Toast(UiHelper.L("System.Unavailable"), true);
            }
            else
            {
                MainWindow.Toast(UiHelper.L("System.WriteFailed"), true);
            }

            return;
        }

        RefreshSystemSettings();
        bool restart = await Dialogs.ConfirmAsync(UiHelper.L("System.RebootTitle"), UiHelper.L("System.RebootText"), UiHelper.L("System.RestartNow"));
        if (restart) GraphicsSystemService.Restart();
        else MainWindow.Toast(UiHelper.L("System.RebootTitle") + ". " + UiHelper.L("System.RebootText"));
        LoadDiagnosticsAsync();
    }

    private Control UpdatesCard()
    {
        bool packaged = PackageService.IsPackaged;
        var autoUpdate = Ui.Toggle(S.CheckForUpdates, v => Commit(() => S.CheckForUpdates = v), UiHelper.L("Settings.UpdateAutoTip"));
        var driverCheck = Ui.Toggle(S.CheckDriverUpdates, v => Commit(() => S.CheckDriverUpdates = v), UiHelper.L("Settings.DriverAutoTip"));
        _checkUpdate = Ui.Button(UiHelper.L("Settings.UpdateCheck"), () => _ = CheckUpdateAsync());
        _checkUpdate.IsVisible = !packaged;
        var whatsNew = Ui.Button(UiHelper.L("WhatsNew.Open"), () => _ = Dialogs.WhatsNewAsync());
        var checkDriver = Ui.Button(UiHelper.L("Settings.CheckDriver"), () => { }, false, UiHelper.L("Settings.CheckDriverTip"));
        checkDriver.Click += async (_, _) => await CheckDriverAsync(checkDriver);
        _versionText = new TextBlock { Text = UiHelper.L("Settings.UpdateVersion", UpdateService.CurrentText), Foreground = Skin.Muted, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };
        var autoRow = Ui.Row(UiHelper.L("Settings.UpdateAuto"), autoUpdate, UiHelper.L("Settings.UpdateAutoTip"));
        autoRow.IsVisible = !packaged;
        var disclaimer = Ui.Muted(UiHelper.L("Settings.Disclaimer"));
        disclaimer.Margin = new Thickness(0, 6, 0, 0);
        return Ui.Card(Ui.Stack(8,
            Ui.Section(UiHelper.L("Settings.GroupUpdates")),
            autoRow,
            Ui.Row(UiHelper.L("Settings.DriverAuto"), driverCheck, UiHelper.L("Settings.DriverAutoTip")),
            Wrap(_checkUpdate, checkDriver, whatsNew, _versionText),
            disclaimer));
    }

    private async Task CheckDriverAsync(Button b)
    {
        b.IsEnabled = false;
        try
        {
            S.DismissedDriverVersion = string.Empty;
            await DriverCheckService.CheckAsync(true);
            string status = DriverCheckService.LastStatus;
            if (status.StartsWith("update", StringComparison.Ordinal))
                MainWindow.Toast(UiHelper.L("Driver.Banner", DriverCheckService.LastLatest, DriverCheckService.InstalledVersion()));
            else if (status.StartsWith("up to date", StringComparison.Ordinal))
                MainWindow.Toast(UiHelper.L("Driver.UpToDate", DriverCheckService.InstalledVersion()));
            else
                MainWindow.Toast(UiHelper.L("Driver.CheckFailed") + " " + status, true);
        }
        finally
        {
            b.IsEnabled = true;
        }
    }

    private async Task CheckUpdateAsync()
    {
        if (_checkingUpdate) return;
        _checkingUpdate = true;
        _checkUpdate.IsEnabled = false;
        _versionText.Text = UiHelper.L("Settings.UpdateChecking");
        try
        {
            var (info, error) = await UpdateService.CheckAsync();
            if (info == null)
            {
                _versionText.Text = UiHelper.L("Settings.UpdateVersion", UpdateService.CurrentText);
                MainWindow.Toast(UiHelper.L("Settings.UpdateFailed") + " " + (error ?? string.Empty), true);
                return;
            }

            if (UpdateService.Available is not { } newer)
            {
                _versionText.Text = UiHelper.L("Settings.UpdateLatest", UpdateService.CurrentText);
                return;
            }

            string v = newer.Version.ToString(3);
            _versionText.Text = UiHelper.L("Settings.UpdateFound", v);
            bool yes = await Dialogs.ConfirmAsync(UiHelper.L("Update.Available", v), UiHelper.L("Update.Confirm", v), UiHelper.L("Update.Download"));
            if (!yes) return;
            var progress = new Progress<UpdateProgress>(p => MainWindow.Toast(UpdateService.StageText(p)));
            var (ok, message) = await UpdateService.InstallAsync(newer, progress);
            MainWindow.Toast(ok ? UiHelper.L("Update.Started") : UiHelper.L("Update.Failed") + " " + message, !ok);
        }
        finally
        {
            _checkingUpdate = false;
            _checkUpdate.IsEnabled = true;
        }
    }

    private static TextBox MonoBox(double minHeight, double maxHeight) => new()
    {
        IsReadOnly = true,
        AcceptsReturn = true,
        TextWrapping = TextWrapping.NoWrap,
        MinHeight = minHeight,
        MaxHeight = maxHeight,
        FontFamily = new FontFamily("Consolas"),
        HorizontalAlignment = HorizontalAlignment.Stretch
    };

    private Control DiagnosticsCard()
    {
        _tdrSummary = new TextBlock { FontWeight = FontWeight.SemiBold, Foreground = Skin.Text, TextWrapping = TextWrapping.Wrap };
        _tdrList = new VStack { Spacing = 2, Margin = new Thickness(0, 0, 0, 6) };
        _diagBox = MonoBox(200, 380);
        ScrollViewer.SetHorizontalScrollBarVisibility(_diagBox, Avalonia.Controls.Primitives.ScrollBarVisibility.Auto);
        ScrollViewer.SetVerticalScrollBarVisibility(_diagBox, Avalonia.Controls.Primitives.ScrollBarVisibility.Auto);
        var expander = new Expander
        {
            Header = Ui.Section(UiHelper.L("Settings.GroupDiag")),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Content = Ui.Stack(4, _tdrSummary, _tdrList, _diagBox)
        };
        var buttons = Wrap(
            Ui.Button(UiHelper.L("Settings.CopyDiag"), () => _ = CopyDiagAsync(), false, UiHelper.L("Settings.CopyDiagTip")),
            Ui.Button(UiHelper.L("Settings.OpenLogs"), OpenLogs, false, UiHelper.L("Settings.OpenLogsTip")),
            Ui.Button(UiHelper.L("Settings.Report"), () => _ = ReportAsync(), false, UiHelper.L("Settings.ReportTip")));
        var sessions = Ui.Toggle(S.RecordSessions, v => Commit(() => S.RecordSessions = v), UiHelper.L("Settings.RecordSessionsTip"));
        return Ui.Card(Ui.Stack(8, expander, Ui.Row(UiHelper.L("Settings.RecordSessions"), sessions, UiHelper.L("Settings.RecordSessionsTip")), buttons));
    }

    private Control HistoryCard()
    {
        _historyBox = MonoBox(120, 300);
        ScrollViewer.SetHorizontalScrollBarVisibility(_historyBox, Avalonia.Controls.Primitives.ScrollBarVisibility.Auto);
        ScrollViewer.SetVerticalScrollBarVisibility(_historyBox, Avalonia.Controls.Primitives.ScrollBarVisibility.Auto);
        return Ui.Card(new Expander
        {
            Header = Ui.Section(UiHelper.L("Settings.GroupHistory")),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Content = _historyBox
        });
    }

    private async void LoadDiagnosticsAsync()
    {
        try
        {
            string text = await Task.Run(() => RedControlUtility.App.Hardware.BuildDiagnostics());
            _diagBox.Text = text;
        }
        catch (Exception ex)
        {
            LogService.Error($"Diagnostics: {ex}");
            _diagBox.Text = ex.Message;
        }
    }

    private async void LoadTdrAsync()
    {
        try
        {
            var history = await Task.Run(TdrHistoryService.Read);
            _tdrList.Children.Clear();
            if (!history.Available)
            {
                _tdrSummary.Text = UiHelper.L("Tdr.Unavailable");
                return;
            }

            _tdrSummary.Text = UiHelper.L("Tdr.Summary", history.Count);
            foreach (var ev in history.Recent)
            {
                _tdrList.Children.Add(new TextBlock { Text = $"{ev.Time:g}   {ev.Tuning}", FontFamily = new FontFamily("Consolas"), Foreground = Skin.Text, Opacity = 0.85, TextWrapping = TextWrapping.Wrap });
            }
        }
        catch (Exception ex)
        {
            LogService.Error($"TDR section: {ex.Message}");
        }
    }

    private void LoadHistory()
    {
        try
        {
            var lines = AppliesLogService.ReadLastLines(20);
            _historyBox.Text = lines.Length == 0 ? UiHelper.L("History.Empty") : string.Join(Environment.NewLine, lines);
        }
        catch (Exception ex)
        {
            LogService.Error($"History section: {ex.Message}");
        }
    }

    private async Task CopyDiagAsync()
    {
        string text;
        try { text = await Task.Run(() => RedControlUtility.App.Hardware.BuildDiagnostics()); }
        catch (Exception ex) { text = ex.Message; }
        var clipboard = Dialogs.Owner?.Clipboard;
        if (clipboard != null) await clipboard.SetTextAsync(text);
        MainWindow.Toast(UiHelper.L("Settings.Copied"));
    }

    private static void OpenLogs()
    {
        try
        {
            Process.Start(new ProcessStartInfo { FileName = AppPaths.LogDir, UseShellExecute = true });
        }
        catch (Exception ex)
        {
            MainWindow.Toast(UiHelper.L("Settings.OpenLogsFailed") + " " + ex.Message, true);
        }
    }

    private static async Task ReportAsync()
    {
        try
        {
            string path = await Task.Run(() => ReportService.Create(RedControlUtility.App.Hardware.BuildDiagnostics()));
            Process.Start(new ProcessStartInfo { FileName = "explorer.exe", Arguments = $"/select,\"{path}\"", UseShellExecute = true });
            MainWindow.Toast(UiHelper.L("Settings.ReportDone") + " " + path);
            Process.Start(new ProcessStartInfo { FileName = "https://github.com/Khotyz/RCU/issues/new?template=bug_report.yml", UseShellExecute = true });
        }
        catch (Exception ex)
        {
            LogService.Error($"Report: {ex.Message}");
            MainWindow.Toast(UiHelper.L("Settings.ReportFailed") + " " + ex.Message, true);
        }
    }

    private static async Task ExportAllAsync()
    {
        try
        {
            string? path = await Dialogs.SaveFileAsync(UiHelper.L("Settings.ExportAll"), $"RCU-backup-{DateTime.Now:yyyyMMdd}.zip", "zip");
            if (string.IsNullOrWhiteSpace(path)) return;
            BackupService.Export(path);
            AppliesLogService.Record("export all", Path.GetFileName(path), "ok");
            MainWindow.Toast(UiHelper.L("Backup.Exported") + " " + path);
        }
        catch (Exception ex)
        {
            LogService.Error($"Export all: {ex.Message}");
            MainWindow.Toast(UiHelper.L("Backup.ExportFailed") + " " + ex.Message, true);
        }
    }

    private static async Task FactoryResetAsync()
    {
        try
        {
            bool yes = await Dialogs.ConfirmAsync(UiHelper.L("Settings.FactoryReset"), UiHelper.L("Settings.FactoryResetConfirm"), UiHelper.L("Settings.FactoryResetAction"));
            if (!yes) return;
            await Task.Run(FactoryResetService.Run);
            if (Dialogs.Owner is MainWindow w) w.RestartSelf();
            else MainWindow.Toast(UiHelper.L("Settings.FactoryResetDone"));
        }
        catch (Exception ex)
        {
            LogService.Error($"Factory reset: {ex.Message}");
            MainWindow.Toast(UiHelper.L("Settings.FactoryResetFailed") + " " + ex.Message, true);
        }
    }

    private static async Task ImportAllAsync()
    {
        try
        {
            string? path = await Dialogs.PickFileAsync(UiHelper.L("Settings.ImportAll"), "*.zip");
            if (string.IsNullOrWhiteSpace(path)) return;
            if (!BackupService.IsValid(path))
            {
                MainWindow.Toast(UiHelper.L("Backup.Invalid"), true);
                return;
            }

            bool yes = await Dialogs.ConfirmAsync(UiHelper.L("Settings.ImportAll"), UiHelper.L("Backup.ImportConfirm"), UiHelper.L("Backup.Overwrite"));
            if (!yes) return;

            SettingsService.Frozen = true;
            try
            {
                await Task.Run(() => BackupService.Import(path));
            }
            catch
            {
                SettingsService.Frozen = false;
                throw;
            }

            AppliesLogService.Record("import all", Path.GetFileName(path), "ok");
            bool restart = await Dialogs.ConfirmAsync(UiHelper.L("Backup.Imported"), UiHelper.L("Backup.RestartText"), UiHelper.L("Backup.RestartNow"));
            if (restart && Dialogs.Owner is MainWindow w) w.RestartSelf();
            else MainWindow.Toast(UiHelper.L("Backup.Imported") + ". " + UiHelper.L("Backup.RestartText"));
        }
        catch (Exception ex)
        {
            LogService.Error($"Import all: {ex.Message}");
            MainWindow.Toast(UiHelper.L("Backup.ImportFailed") + " " + ex.Message, true);
        }
    }
}
