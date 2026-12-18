using System.Diagnostics;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using RedControlUtility.Models;
using RedControlUtility.Services;
using RedControlUtility.Services.Adlx;
using static RedControlUtility.UiHelper;

namespace RedControlUtility.Views;

public sealed partial class SettingsPage : Page
{
    private bool _loading = true;
    private bool _checkingUpdate;
    private static readonly int[] Intervals = SettingsService.IntervalPresets;

    public SettingsPage()
    {
        InitializeComponent();
    }

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        App.Localization.LanguageChanged += Load;
        UndervoltTestService.Shared.Progress += OnUvProgress;
        UndervoltTestService.Shared.Finished += OnUvFinished;
        Load();
        RefreshUv();
        _ = RefreshShaderSizeAsync();
    }

    private async Task RefreshShaderSizeAsync()
    {
        long bytes = await Task.Run(ShaderCacheService.SizeBytes);
        double gb = bytes / 1073741824.0;
        ShaderSizeText.Text = L("Settings.ShaderSize", gb >= 1 ? $"{gb:0.0} GB" : $"{bytes / 1048576.0:0} MB");
    }

    protected override void OnNavigatedFrom(NavigationEventArgs e)
    {
        base.OnNavigatedFrom(e);
        App.Localization.LanguageChanged -= Load;
        UndervoltTestService.Shared.Progress -= OnUvProgress;
        UndervoltTestService.Shared.Finished -= OnUvFinished;
        App.Settings.Save();
    }

    private static AppSettings S => App.Settings.Current;

    private void Load()
    {
        _loading = true;
        try
        {
            if (LanguageCombo.Items.Count == 0)
            {
                foreach (var (code, name) in LocalizationService.Supported)
                    LanguageCombo.Items.Add(Item(name, code));
            }

            LanguageCombo.SelectedItem = LanguageCombo.Items.OfType<ComboBoxItem>()
                .FirstOrDefault(item => Equals(item.Tag, App.Localization.Language));

            ThemeCombo.Items.Clear();
            ThemeCombo.Items.Add(Item(L("Theme.System"), AppTheme.System));
            ThemeCombo.Items.Add(Item(L("Theme.Dark"), AppTheme.Dark));
            ThemeCombo.Items.Add(Item(L("Theme.Light"), AppTheme.Light));
            ThemeCombo.Items.Add(Item(L("Theme.Dracula"), AppTheme.Dracula));
            ThemeCombo.Items.Add(Item(L("Theme.CyberGreen"), AppTheme.CyberGreen));
            ThemeCombo.Items.Add(Item(L("Theme.CrimsonCarbon"), AppTheme.CrimsonCarbon));
            ThemeCombo.Items.Add(Item(L("Theme.ArcCobalt"), AppTheme.ArcCobalt));
            ThemeCombo.SelectedItem = ThemeCombo.Items.OfType<ComboBoxItem>().FirstOrDefault(i => Equals(i.Tag, (AppTheme)S.Theme));

            ApplyModeCombo.Items.Clear();
            ApplyModeCombo.Items.Add(Item(L("Settings.ModeInstant"), ApplyMode.Instant));
            ApplyModeCombo.Items.Add(Item(L("Settings.ModeManual"), ApplyMode.Manual));
            ApplyModeCombo.SelectedIndex = S.GraphicsApplyMode == ApplyMode.Instant ? 0 : 1;

            AdvancedToggle.IsOn = S.AdvancedMode;
            AutoRevertToggle.IsOn = S.AutoRevertTuning;
            LiveUndervoltToggle.IsOn = S.LiveApplyUndervolt;
            MinimizeToTrayToggle.IsOn = S.MinimizeToTray;
            PerAppToggle.IsOn = S.PerAppProfilesEnabled;
            BatteryToggle.IsOn = S.BatteryProfileEnabled;
            FillBatteryCombo();
            AutoResetToggle.IsOn = S.AutoResetOnInstability;
            OverheatToggle.IsOn = S.OverheatWarn;
            OverheatSlider.Value = Math.Clamp(S.OverheatTempC, 50, 110);
            OverheatSecondsSlider.Value = Math.Clamp(S.OverheatSeconds, 3, 60);
            OverheatAlwaysToggle.IsOn = S.OverheatAlwaysOn;
            RefreshOverheatUi();
            StartWithWindowsToggle.IsOn = StartupService.IsEnabled();
            StartMinimizedToggle.IsOn = S.StartMinimized;

            BackendCombo.Items.Clear();
            BackendCombo.Items.Add(Item(L("Settings.BackendAuto"), AdlxBackendKind.Auto));
            BackendCombo.Items.Add(Item(L("Settings.BackendAmd"), AdlxBackendKind.AmdDll));
            BackendCombo.Items.Add(Item(L("Settings.BackendHelper"), AdlxBackendKind.HelperDll));
            BackendCombo.SelectedIndex = (int)S.Backend;

            GpuCombo.Items.Clear();
            foreach (var g in App.Hardware.AllGpus) GpuCombo.Items.Add(Item($"[{g.Index}] {g.Name}", g.Index));
            GpuCombo.IsEnabled = App.Hardware.AllGpus.Count > 1 && App.Hardware.AdlxAvailable;
            GpuCombo.Opacity = GpuCombo.IsEnabled ? 1 : 0.5;
            BackendCombo.IsEnabled = S.AdvancedMode;
            ApplyModeCombo.IsEnabled = S.AdvancedMode;
            GpuCombo.SelectedIndex = Math.Clamp(App.Hardware.CurrentGpu.Index, 0, Math.Max(0, GpuCombo.Items.Count - 1));

            IntervalCombo.Items.Clear();
            string[] intervalNames = { "Interval.Low", "Interval.Balanced", "Interval.Saver" };
            for (int i = 0; i < Intervals.Length; i++) IntervalCombo.Items.Add(Item(L(intervalNames[i]), Intervals[i]));
            int idx = Array.IndexOf(Intervals, S.SensorIntervalMs);
            IntervalCombo.SelectedIndex = idx < 0 ? 1 : idx;

            AutoUpdateToggle.IsOn = S.CheckForUpdates;
            DriverCheckToggle.IsOn = S.CheckDriverUpdates;
            VersionText.Text = L("Settings.UpdateVersion", UpdateService.CurrentText);
            CheckUpdateButton.Visibility = PackageService.IsPackaged ? Visibility.Collapsed : Visibility.Visible;
            AutoUpdateToggle.Visibility = PackageService.IsPackaged ? Visibility.Collapsed : Visibility.Visible;

            LiveWarnBar.Title = L("Settings.LiveWarnTitle");
            LiveWarnBar.Message = L("Settings.LiveWarnBanner");
            RefreshSystemSettings();
            LoadDiagnosticsAsync();
            LoadTdrAsync();
            LoadHistory();
        }
        catch (Exception ex)
        {
            LogService.Error($"Settings page: {ex}");
        }
        finally
        {
            _loading = false;
        }
    }

    private async void LoadDiagnosticsAsync()
    {
        try
        {
            DiagBox.Text = await Task.Run(() => App.Hardware.BuildDiagnostics());
        }
        catch (Exception ex)
        {
            LogService.Error($"Diagnostics: {ex}");
            DiagBox.Text = ex.Message;
        }
    }

    private static IntPtr Hwnd => App.MainWindowInstance != null ? WinRT.Interop.WindowNative.GetWindowHandle(App.MainWindowInstance) : IntPtr.Zero;

    private async void LoadTdrAsync()
    {
        try
        {
            var history = await Task.Run(TdrHistoryService.Read);
            TdrList.Children.Clear();
            if (!history.Available)
            {
                TdrSummary.Text = L("Tdr.Unavailable");
                return;
            }

            TdrSummary.Text = L("Tdr.Summary", history.Count);
            foreach (var ev in history.Recent)
            {
                TdrList.Children.Add(new TextBlock
                {
                    Text = $"{ev.Time:g}   {ev.Tuning}",
                    FontFamily = new Microsoft.UI.Xaml.Media.FontFamily("Consolas"),
                    Opacity = 0.85
                });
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
            HistoryBox.Text = lines.Length == 0 ? L("History.Empty") : string.Join(Environment.NewLine, lines);
        }
        catch (Exception ex)
        {
            LogService.Error($"History section: {ex.Message}");
        }
    }

    private static string Clock(TimeSpan t) => $"{(int)Math.Max(0, t.TotalMinutes)}:{Math.Max(0, t.Seconds):00}";

    private void RefreshUv()
    {
        var svc = UndervoltTestService.Shared;
        SetUvRunning(svc.IsRunning);
        if (svc.IsRunning && svc.LastProgress != null) ShowUvProgress(svc.LastProgress);
        if (!svc.IsRunning && UndervoltTestService.TakeInterrupted() is int offset)
            Show(UvResultBar, InfoBarSeverity.Warning, L("Uv.Interrupted", offset));
        UvStartButton.IsEnabled = !svc.IsRunning && App.Hardware.Caps.Tuning.AnyTuning && !App.SafeMode;
    }

    private void SetUvRunning(bool running)
    {
        UvStartButton.Visibility = running ? Visibility.Collapsed : Visibility.Visible;
        UvStopButton.Visibility = running ? Visibility.Visible : Visibility.Collapsed;
        UvStopButton.IsEnabled = running;
        UvBar.Visibility = running ? Visibility.Visible : Visibility.Collapsed;
        UvPhaseText.Visibility = running ? Visibility.Visible : Visibility.Collapsed;
        if (!running)
        {
            UvBar.Value = 0;
            UvPhaseText.Text = string.Empty;
        }
    }

    private void ShowUvProgress(UvProgress p)
    {
        string phase = p.Phase switch { UvPhase.Idle => L("Uv.PhaseIdle"), UvPhase.Light => L("Uv.PhaseLight"), _ => L("Uv.PhaseHeavy") };
        UvBar.Value = p.Percent;
        UvPhaseText.Text = L("Uv.Progress", p.OffsetMv, phase, Clock(p.PhaseRemaining), Clock(p.TotalRemaining));
    }

    private void OnUvProgress(UvProgress p) => DispatcherQueue.TryEnqueue(() => ShowUvProgress(p));

    private void OnUvFinished(UvResult r) => DispatcherQueue.TryEnqueue(async () =>
    {
        SetUvRunning(false);
        UvStartButton.IsEnabled = App.Hardware.Caps.Tuning.AnyTuning && !App.SafeMode;
        var severity = r.Outcome switch
        {
            UvOutcome.Stable => InfoBarSeverity.Success,
            UvOutcome.Unstable => InfoBarSeverity.Warning,
            UvOutcome.Cancelled => InfoBarSeverity.Informational,
            UvOutcome.Blocked => InfoBarSeverity.Warning,
            _ => InfoBarSeverity.Error
        };
        Show(UvResultBar, severity, r.Detail);
        if (r.Outcome == UvOutcome.Stable && r.Tested != null)
        {
            var answer = await ConfirmAsync(XamlRoot, L("Uv.Title"), L("Uv.ApplyAsk", r.OffsetMv), L("Uv.ApplyNow", r.OffsetMv), L("Common.Later"));
            if (answer == ContentDialogResult.Primary)
            {
                var (report, kept) = await ApplyTuningSafeAsync(XamlRoot, r.Tested);
                Show(UvResultBar, kept && report.AnyOk ? InfoBarSeverity.Success : InfoBarSeverity.Warning, kept && report.AnyOk ? L("Uv.Applied", r.OffsetMv) : L("Uv.NotApplied"));
            }
        }
    });

    private async void UvStart_Click(object sender, RoutedEventArgs e)
    {
        var svc = UndervoltTestService.Shared;
        if (svc.IsRunning) return;
        var before = await Task.Run(() => App.Hardware.ReadTuning());
        var plan = UndervoltTestService.BuildTest(before);
        if (plan.Test == null)
        {
            Show(UvResultBar, InfoBarSeverity.Warning, plan.Error);
            return;
        }

        var answer = await ConfirmAsync(XamlRoot, L("Uv.Title"), L("Uv.Confirm", plan.Offset), L("Uv.Start"), L("Common.Cancel"));
        if (answer != ContentDialogResult.Primary) return;
        UvResultBar.IsOpen = false;
        SetUvRunning(true);
        UvBar.Value = 0;
        UvPhaseText.Text = L("Uv.Preparing");
        _ = svc.RunAsync();
    }

    private void UvStop_Click(object sender, RoutedEventArgs e)
    {
        UvStopButton.IsEnabled = false;
        UndervoltTestService.Shared.Cancel();
    }

    private void RefreshSystemSettings()
    {
        var hags = GraphicsSystemService.Read(SystemSettingKind.Hags);
        HagsToggle.IsOn = hags.On;
        HagsToggle.IsEnabled = hags.Available;
        HagsStatus.Text = SystemStatus(SystemSettingKind.Hags);
        var mpo = GraphicsSystemService.Read(SystemSettingKind.Mpo);
        MpoToggle.IsOn = mpo.On;
        MpoToggle.IsEnabled = mpo.Available;
        MpoStatus.Text = SystemStatus(SystemSettingKind.Mpo);
    }

    private static string SystemStatus(SystemSettingKind kind)
    {
        string text = GraphicsSystemService.Describe(kind);
        if (GraphicsSystemService.Read(kind).Available && !ProcessElevation.IsElevated()) text += ". " + L("System.NeedsAdmin");
        return text;
    }

    private async void SystemToggle_Toggled(object sender, RoutedEventArgs e)
    {
        if (_loading || sender is not ToggleSwitch toggle) return;
        var kind = ReferenceEquals(toggle, HagsToggle) ? SystemSettingKind.Hags : SystemSettingKind.Mpo;
        bool want = toggle.IsOn;
        var result = await Task.Run(() => GraphicsSystemService.Write(kind, want));
        if (result != SystemWriteResult.Ok)
        {
            _loading = true;
            toggle.IsOn = !want;
            _loading = false;
            if (result == SystemWriteResult.NeedsAdmin)
            {
                ProcessElevation.Request();
                Show(StatusBar, InfoBarSeverity.Warning, L("System.NeedsAdmin"));
            }
            else if (result == SystemWriteResult.Unavailable) Show(StatusBar, InfoBarSeverity.Warning, L("System.Unavailable"));
            else Show(StatusBar, InfoBarSeverity.Error, L("System.WriteFailed"));
            return;
        }

        RefreshSystemSettings();
        var answer = await ConfirmAsync(XamlRoot, L("System.RebootTitle"), L("System.RebootText"), L("System.RestartNow"), L("Common.Later"));
        if (answer == ContentDialogResult.Primary) GraphicsSystemService.Restart();
        else Show(StatusBar, InfoBarSeverity.Informational, L("System.RebootTitle"), L("System.RebootText"));
        LoadDiagnosticsAsync();
    }

    private void ExportAll_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            string? path = NativeFileDialog.ShowSaveDialog(Hwnd, $"{L("Backup.FileFilter")}\0*.zip\0", "zip", $"RCU-backup-{DateTime.Now:yyyyMMdd}.zip", L("Settings.ExportAll"));
            if (string.IsNullOrWhiteSpace(path)) return;
            BackupService.Export(path);
            AppliesLogService.Record("export all", Path.GetFileName(path), "ok");
            Show(StatusBar, InfoBarSeverity.Success, L("Backup.Exported"), path);
        }
        catch (Exception ex)
        {
            LogService.Error($"Export all: {ex.Message}");
            Show(StatusBar, InfoBarSeverity.Error, L("Backup.ExportFailed"), ex.Message);
        }
    }

    private async void CheckDriver_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button b) b.IsEnabled = false;
        try
        {
            App.Settings.Current.DismissedDriverVersion = string.Empty;
            await DriverCheckService.CheckAsync(true);
            string status = DriverCheckService.LastStatus;
            if (status.StartsWith("update", StringComparison.Ordinal))
                Show(StatusBar, InfoBarSeverity.Warning, L("Driver.Banner", DriverCheckService.LastLatest, DriverCheckService.InstalledVersion()));
            else if (status.StartsWith("up to date", StringComparison.Ordinal))
                Show(StatusBar, InfoBarSeverity.Success, L("Driver.UpToDate", DriverCheckService.InstalledVersion()));
            else
                Show(StatusBar, InfoBarSeverity.Error, L("Driver.CheckFailed"), status);
        }
        finally
        {
            if (sender is Button b2) b2.IsEnabled = true;
        }
    }

    private async void ImportAll_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            string? path = NativeFileDialog.ShowOpenDialog(Hwnd, $"{L("Backup.FileFilter")}\0*.zip\0", L("Settings.ImportAll"));
            if (string.IsNullOrWhiteSpace(path)) return;
            if (!BackupService.IsValid(path))
            {
                Show(StatusBar, InfoBarSeverity.Error, L("Backup.Invalid"));
                return;
            }

            var answer = await ConfirmAsync(XamlRoot, L("Settings.ImportAll"), L("Backup.ImportConfirm"), L("Backup.Overwrite"), L("Common.Cancel"));
            if (answer != ContentDialogResult.Primary) return;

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
            var restart = await ConfirmAsync(XamlRoot, L("Backup.Imported"), L("Backup.RestartText"), L("Backup.RestartNow"), L("Common.Later"));
            if (restart == ContentDialogResult.Primary && App.MainWindowInstance is MainWindow w) w.RestartSelf();
            else Show(StatusBar, InfoBarSeverity.Success, L("Backup.Imported"), L("Backup.RestartText"));
        }
        catch (Exception ex)
        {
            LogService.Error($"Import all: {ex.Message}");
            Show(StatusBar, InfoBarSeverity.Error, L("Backup.ImportFailed"), ex.Message);
        }
    }

    private async void LiveUndervolt_Toggled(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        if (LiveUndervoltToggle.IsOn && !S.LiveApplyUndervolt && !await ConfirmLiveUndervoltAsync())
        {
            _loading = true;
            try { LiveUndervoltToggle.IsOn = false; }
            finally { _loading = false; }
            return;
        }

        Toggle_Changed(sender, e);
    }

    private async Task<bool> ConfirmLiveUndervoltAsync()
    {
        var red = new Microsoft.UI.Xaml.Media.SolidColorBrush(Windows.UI.Color.FromArgb(255, 0xE8, 0x4A, 0x4A));
        var title = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12 };
        title.Children.Add(new FontIcon { Glyph = "\uE7BA", FontSize = 34, Foreground = red });
        title.Children.Add(new TextBlock
        {
            Text = L("Settings.LiveWarnTitle"),
            FontSize = 28,
            FontWeight = Microsoft.UI.Text.FontWeights.Bold,
            Foreground = red,
            VerticalAlignment = VerticalAlignment.Center
        });

        var ack = new CheckBox { Content = L("Settings.LiveWarnAck") };
        var body = new StackPanel { Spacing = 16, MaxWidth = 540 };
        body.Children.Add(new TextBlock { Text = L("Settings.LiveWarnBody"), TextWrapping = TextWrapping.Wrap, FontSize = 15 });
        body.Children.Add(ack);

        var dlg = new ContentDialog
        { RequestedTheme = ThemeService.Element,
            XamlRoot = XamlRoot,
            Title = title,
            Content = body,
            PrimaryButtonText = L("Settings.LiveWarnEnable"),
            CloseButtonText = L("Common.Cancel"),
            DefaultButton = ContentDialogButton.Close,
            IsPrimaryButtonEnabled = false
        };
        ack.Checked += (_, _) => dlg.IsPrimaryButtonEnabled = true;
        ack.Unchecked += (_, _) => dlg.IsPrimaryButtonEnabled = false;
        return await ThemeService.ShowAsync(dlg) == ContentDialogResult.Primary;
    }

    private void Language_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || LanguageCombo.SelectedItem is not ComboBoxItem { Tag: string lang }) return;
        S.Language = lang;
        App.Settings.Save();
        DispatcherQueue.TryEnqueue(() => App.Localization.LoadLanguage(lang));
    }

    private void Theme_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || ThemeCombo.SelectedItem is not ComboBoxItem { Tag: AppTheme theme }) return;
        S.Theme = (int)theme;
        App.Settings.Save();
        ThemeService.Refresh();
    }

    private void ApplyMode_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || ApplyModeCombo.SelectedItem is not ComboBoxItem { Tag: ApplyMode m }) return;
        S.GraphicsApplyMode = m;
        App.Settings.Save();
    }

    private void Overheat_Changed(object sender, Microsoft.UI.Xaml.Controls.Primitives.RangeBaseValueChangedEventArgs e)
    {
        if (_loading) return;
        S.OverheatTempC = (int)OverheatSlider.Value;
        S.OverheatSeconds = (int)OverheatSecondsSlider.Value;
        RefreshOverheatUi();
        App.Settings.Save();
    }

    private void RefreshOverheatUi()
    {
        OverheatValueText.Text = $"{(int)OverheatSlider.Value} °C";
        OverheatSecondsText.Text = $"{(int)OverheatSecondsSlider.Value} s";
        OverheatOptions.Opacity = OverheatToggle.IsOn ? 1 : 0.5;
        OverheatSlider.IsEnabled = OverheatAlwaysToggle.IsEnabled = OverheatToggle.IsOn;
        OverheatSecondsSlider.IsEnabled = OverheatToggle.IsOn && !OverheatAlwaysToggle.IsOn;
    }

    private void FillBatteryCombo()
    {
        BatteryCombo.Items.Clear();
        foreach (var entry in App.Library.List())
        {
            string name = entry.Profile.ProfileName;
            BatteryCombo.Items.Add(new ComboBoxItem { Content = name, Tag = name });
        }

        BatteryCombo.SelectedItem = BatteryCombo.Items.OfType<ComboBoxItem>()
            .FirstOrDefault(i => string.Equals(i.Tag as string, S.BatteryProfileName, StringComparison.CurrentCultureIgnoreCase));
        bool laptop = PowerSourceService.HasBattery;
        BatteryToggle.Visibility = laptop ? Visibility.Visible : Visibility.Collapsed;
        BatteryCombo.Visibility = laptop && BatteryToggle.IsOn ? Visibility.Visible : Visibility.Collapsed;
    }

    private void Battery_Changed(object sender, RoutedEventArgs e)
    {
        BatteryCombo.Visibility = BatteryToggle.IsOn ? Visibility.Visible : Visibility.Collapsed;
        if (_loading) return;
        S.BatteryProfileEnabled = BatteryToggle.IsOn;
        App.Settings.Save();
        App.PowerSource.Apply();
    }

    private void BatteryProfile_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || BatteryCombo.SelectedItem is not ComboBoxItem { Tag: string name }) return;
        S.BatteryProfileName = name;
        App.Settings.Save();
        App.PowerSource.Apply();
    }

    private void Toggle_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        bool modeChanged = S.AdvancedMode != AdvancedToggle.IsOn;
        S.AdvancedMode = AdvancedToggle.IsOn;
        S.AutoRevertTuning = AutoRevertToggle.IsOn;
        S.LiveApplyUndervolt = LiveUndervoltToggle.IsOn;
        S.MinimizeToTray = MinimizeToTrayToggle.IsOn;
        S.PerAppProfilesEnabled = PerAppToggle.IsOn;
        S.AutoResetOnInstability = AutoResetToggle.IsOn;
        S.OverheatWarn = OverheatToggle.IsOn;
        S.OverheatAlwaysOn = OverheatAlwaysToggle.IsOn;
        RefreshOverheatUi();
        S.CheckForUpdates = AutoUpdateToggle.IsOn;
        S.CheckDriverUpdates = DriverCheckToggle.IsOn;
        S.StartMinimized = StartMinimizedToggle.IsOn;

        if (ReferenceEquals(sender, StartWithWindowsToggle) || ReferenceEquals(sender, StartMinimizedToggle))
        {
            bool ok = StartupService.SetEnabled(StartWithWindowsToggle.IsOn, StartMinimizedToggle.IsOn);
            if (!ok && StartWithWindowsToggle.IsOn) Show(StatusBar, InfoBarSeverity.Warning, L("Settings.StartupFailed"));
        }

        S.StartWithWindows = StartWithWindowsToggle.IsOn;
        App.Settings.Save();
        App.RestartEngine();
        if (modeChanged) App.RaiseModeChanged();
    }

    private void Backend_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || BackendCombo.SelectedItem is not ComboBoxItem { Tag: AdlxBackendKind k }) return;
        S.Backend = k;
        App.Settings.Save();
        Show(StatusBar, InfoBarSeverity.Informational, L("Settings.BackendChanged"));
    }

    private void Gpu_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || GpuCombo.SelectedItem is not ComboBoxItem { Tag: int idx }) return;
        S.GpuIndex = idx;
        App.Settings.Save();
        App.Hardware.SelectGpu(idx);
        LoadDiagnosticsAsync();
        Show(StatusBar, InfoBarSeverity.Success, L("Settings.GpuChanged"));
    }

    private void Interval_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || IntervalCombo.SelectedItem is not ComboBoxItem { Tag: int ms }) return;
        S.SensorIntervalMs = ms;
        App.Settings.Save();
    }

    private async void Reinit_Click(object sender, RoutedEventArgs e)
    {
        App.Engine.Stop();
        FaultStore.Clear();
        await Task.Run(() => App.Hardware.Initialize(S.Backend, S.GpuIndex));
        App.RestartEngine();
        Load();
        Show(StatusBar, App.Hardware.AdlxAvailable ? InfoBarSeverity.Success : InfoBarSeverity.Warning,
            App.Hardware.AdlxAvailable ? L("Settings.ReinitOk") : L("Settings.ReinitFail"));
    }

    private async void CheckUpdate_Click(object sender, RoutedEventArgs e)
    {
        if (_checkingUpdate) return;
        _checkingUpdate = true;
        CheckUpdateButton.IsEnabled = false;
        VersionText.Text = L("Settings.UpdateChecking");
        try
        {
            var (info, error) = await UpdateService.CheckAsync();
            if (info == null)
            {
                VersionText.Text = L("Settings.UpdateVersion", UpdateService.CurrentText);
                Show(StatusBar, InfoBarSeverity.Warning, L("Settings.UpdateFailed"), error ?? string.Empty);
                return;
            }

            if (UpdateService.Available is not { } newer)
            {
                VersionText.Text = L("Settings.UpdateLatest", UpdateService.CurrentText);
                return;
            }

            string v = newer.Version.ToString(3);
            VersionText.Text = L("Settings.UpdateFound", v);
            var answer = await ConfirmAsync(XamlRoot, L("Update.Available", v), L("Update.Confirm", v), L("Update.Download"), L("Common.Cancel"));
            if (answer != ContentDialogResult.Primary) return;

            await RunUpdateAsync(XamlRoot, newer);
        }
        finally
        {
            _checkingUpdate = false;
            CheckUpdateButton.IsEnabled = true;
        }
    }

    private async void ClearShader_Click(object sender, RoutedEventArgs e)
    {
        int n = await Task.Run(ShaderCacheService.ClearShaderCaches);
        var r = await Task.Run(() => App.Hardware.ResetDriverShaderCache());
        Show(StatusBar, InfoBarSeverity.Success, L("Settings.ShaderCleared", n, r.Succeeded() ? L("Common.Yes") : L("Common.No")));
        await RefreshShaderSizeAsync();
    }

    private async void CopyDiag_Click(object sender, RoutedEventArgs e)
    {
        string text;
        try { text = await Task.Run(() => App.Hardware.BuildDiagnostics()); }
        catch (Exception ex) { text = ex.Message; }
        var dp = new Windows.ApplicationModel.DataTransfer.DataPackage();
        dp.SetText(text);
        Windows.ApplicationModel.DataTransfer.Clipboard.SetContent(dp);
        Show(StatusBar, InfoBarSeverity.Success, L("Settings.Copied"));
    }

    private async void Report_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            string path = await Task.Run(() => ReportService.Create(App.Hardware.BuildDiagnostics()));
            Process.Start(new ProcessStartInfo { FileName = "explorer.exe", Arguments = $"/select,\"{path}\"", UseShellExecute = true });
            Show(StatusBar, InfoBarSeverity.Success, L("Settings.ReportDone"), path);
        }
        catch (Exception ex)
        {
            LogService.Error($"Report: {ex.Message}");
            Show(StatusBar, InfoBarSeverity.Error, L("Settings.ReportFailed"), ex.Message);
        }
    }

    private void OpenLogs_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo { FileName = AppPaths.LogDir, UseShellExecute = true });
        }
        catch (Exception ex)
        {
            Show(StatusBar, InfoBarSeverity.Error, L("Settings.OpenLogsFailed"), ex.Message);
        }
    }
}
