using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Windowing;
using RedControlUtility.Models;
using RedControlUtility.Services;
using RedControlUtility.Views;

namespace RedControlUtility;

public sealed partial class MainWindow : Window
{
    private readonly TrayService _tray = new();
    private bool _exiting;
    private Type? _lastPage;

    public FrameworkElement RootElement => RootGrid;

    public Microsoft.UI.Xaml.Controls.Panel RootPanel => RootGrid;

    private void Nav_PaneClosing(NavigationView sender, NavigationViewPaneClosingEventArgs args)
    {
        App.Settings.Current.NavPaneOpen = false;
        App.Settings.Save();
    }

    private void Nav_PaneOpening(NavigationView sender, object args)
    {
        App.Settings.Current.NavPaneOpen = true;
        App.Settings.Save();
    }

    public MainWindow()
    {
        InitializeComponent();
        Activated += (_, a) =>
        {
            if (a.WindowActivationState != WindowActivationState.Deactivated) App.DisplayPersistence.CheckSoon();
        };
        NavView.IsPaneOpen = App.Settings.Current.NavPaneOpen;
        UiHelper.HookEnter(RootGrid);
        ContentFrame.NavigationFailed += (_, e) =>
        {
            LogService.Error($"Navigation failed ({e.SourcePageType?.Name}): {e.Exception}");
            e.Handled = true;
        };
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(AppTitleBar);
        SizeToScreen();
        Title = "Red Control Utility";
        NavView.SelectedItem = NavDashboardItem;
        UpdateNavMode();
        App.ModeChanged += () => DispatcherQueue.TryEnqueue(UpdateNavMode);
        App.TuningPersistence.DriftDetected += OnDriftDetected;
        TuningPersistenceService.StateChanged += OnTuningStateChanged;
        ProcessElevation.Requested += OnNeedsAdmin;
        AppWindow.Changed += AppWindow_Changed;
        UpdateService.Found += info => DispatcherQueue.TryEnqueue(() => ShowUpdateAvailable(info));
        SetupTray();
        DriverCheckService.Found += info => DispatcherQueue.TryEnqueue(() => ShowDriverUpdate(info));
        App.ArchResolved += () => DispatcherQueue.TryEnqueue(() => ArchBanner.Visibility = Visibility.Collapsed);
        if (App.SafeMode)
        {
            NavView.SelectedItem = NavSettingsItem;
            SafeBar.Title = UiHelper.L("SafeMode.Banner");
            SafeBar.IsOpen = true;
        }

        if (App.ArchMismatchPending)
        {
            ArchMessage.Text = UiHelper.L("Arch.Message", App.LoadedArchitecture.DisplayName(), App.Hardware.CurrentGpu.Architecture.DisplayName());
            ArchBanner.Visibility = Visibility.Visible;
        }

        NavView.Loaded += async (_, _) =>
        {
            if (App.RecoveredFromCrash)
            {
                await UiHelper.ConfirmAsync(NavView.XamlRoot, UiHelper.L("Recovery.Title"), UiHelper.L("Recovery.Text"), string.Empty, UiHelper.L("Common.Ok"));
            }

            ThemeService.Refresh();
            QueueNavIndicatorPaint();
            if (App.Settings.Current.AutoSyncGames && !App.SafeMode) GameSyncService.Run(DispatcherQueue);
        };
    }

    private const int MinWidthDip = 760;
    private const int MinHeightDip = 500;
    private int _minWidthPx;
    private int _minHeightPx;

    private bool _applyingSize;

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr hwnd);

    private uint CurrentDpi()
    {
        try
        {
            IntPtr hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
            uint dpi = GetDpiForWindow(hwnd);
            if (dpi >= 96) return dpi;
        }
        catch
        {
        }

        return 96;
    }

    private void ComputeMinSize(uint dpi)
    {
        double scale = dpi / 96.0;
        _minWidthPx = (int)Math.Round(MinWidthDip * scale);
        _minHeightPx = (int)Math.Round(MinHeightDip * scale);
        try
        {
            var work = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Primary).WorkArea;
            _minWidthPx = Math.Min(_minWidthPx, work.Width);
            _minHeightPx = Math.Min(_minHeightPx, work.Height);
        }
        catch
        {
        }
    }

    private Microsoft.UI.Dispatching.DispatcherQueueTimer? _geometryTimer;

    private bool RestoreSavedGeometry()
    {
        var s = App.Settings.Current;
        if (s.WindowW <= 0 || s.WindowH <= 0) return false;
        var saved = new Windows.Graphics.RectInt32(s.WindowX, s.WindowY, s.WindowW, s.WindowH);
        var area = DisplayArea.GetFromRect(saved, DisplayAreaFallback.None);
        if (area == null) return false;
        var wa = area.WorkArea;
        int overlapW = Math.Min(saved.X + saved.Width, wa.X + wa.Width) - Math.Max(saved.X, wa.X);
        int overlapH = Math.Min(saved.Y + saved.Height, wa.Y + wa.Height) - Math.Max(saved.Y, wa.Y);
        if (overlapW < 200 || overlapH < 100) return false;
        int w = Math.Clamp(saved.Width, Math.Min(_minWidthPx, wa.Width), wa.Width);
        int h = Math.Clamp(saved.Height, Math.Min(_minHeightPx, wa.Height), wa.Height);
        int x = Math.Clamp(saved.X, wa.X, wa.X + wa.Width - w);
        int y = Math.Clamp(saved.Y, wa.Y, wa.Y + wa.Height - h);
        _applyingSize = true;
        try
        {
            AppWindow.MoveAndResize(new Windows.Graphics.RectInt32(x, y, w, h));
        }
        finally
        {
            _applyingSize = false;
        }

        return true;
    }

    private void ScheduleGeometrySave()
    {
        if (_applyingSize || !AppWindow.IsVisible) return;
        if (_geometryTimer == null)
        {
            _geometryTimer = DispatcherQueue.CreateTimer();
            _geometryTimer.Interval = TimeSpan.FromMilliseconds(800);
            _geometryTimer.IsRepeating = false;
            _geometryTimer.Tick += (_, _) => SaveGeometry();
        }

        _geometryTimer.Stop();
        _geometryTimer.Start();
    }

    private void SaveGeometry()
    {
        try
        {
            if (!AppWindow.IsVisible || AppWindow.Presenter is not OverlappedPresenter { State: OverlappedPresenterState.Restored }) return;
            var pos = AppWindow.Position;
            var size = AppWindow.Size;
            var s = App.Settings.Current;
            if (s.WindowX == pos.X && s.WindowY == pos.Y && s.WindowW == size.Width && s.WindowH == size.Height) return;
            s.WindowX = pos.X;
            s.WindowY = pos.Y;
            s.WindowW = size.Width;
            s.WindowH = size.Height;
            App.Settings.Save();
        }
        catch
        {
        }
    }

    private void SizeToScreen()
    {
        try
        {
            uint dpi = CurrentDpi();
            ComputeMinSize(dpi);
            if (RestoreSavedGeometry()) return;
            var work = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Primary).WorkArea;
            double scale = dpi / 96.0;
            int w = Math.Min(work.Width, Math.Max(_minWidthPx, (int)Math.Round(1040 * scale)));
            int h = Math.Min(work.Height, Math.Max(_minHeightPx, (int)Math.Round(700 * scale)));
            _applyingSize = true;
            try
            {
                AppWindow.MoveAndResize(new Windows.Graphics.RectInt32(work.X + (work.Width - w) / 2, work.Y + (work.Height - h) / 2, w, h));
            }
            finally
            {
                _applyingSize = false;
            }
        }
        catch
        {
        }
    }

    private void ClampMinSize()
    {
        if (_applyingSize) return;
        try
        {
            ComputeMinSize(CurrentDpi());
            var size = AppWindow.Size;
            int w = Math.Max(size.Width, _minWidthPx);
            int h = Math.Max(size.Height, _minHeightPx);
            if (w == size.Width && h == size.Height) return;

            _applyingSize = true;
            try
            {
                AppWindow.Resize(new Windows.Graphics.SizeInt32(w, h));
            }
            finally
            {
                _applyingSize = false;
            }
        }
        catch
        {
        }
    }

    private void OnWindowSizeChanged()
    {
        if (_applyingSize) return;
        ClampMinSize();
    }

    private void UpdateNavMode()
    {
        var vis = App.Settings.Current.AdvancedMode ? Visibility.Visible : Visibility.Collapsed;
        NavDisplayItem.Visibility = vis;
        NavProfilesItem.Visibility = vis;
        if (vis == Visibility.Collapsed && NavView.SelectedItem is NavigationViewItem { Tag: "Display" or "Profiles" })
        {
            NavView.SelectedItem = NavDashboardItem;
        }
    }

    private IntPtr _windowIconSmall;
    private IntPtr _windowIconBig;

    private void OnThemeIconChanged()
    {
        _tray.RefreshIcons();
        ApplyThemedWindowIcon();
        QueueNavIndicatorPaint();
    }

    private void QueueNavIndicatorPaint()
    {
        DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, PaintNavIndicators);
    }

    private void PaintNavIndicators()
    {
        try
        {
            var stack = new Stack<DependencyObject>();
            stack.Push(NavView);
            var brush = new Microsoft.UI.Xaml.Media.SolidColorBrush(ThemeService.Colors.Accent);
            while (stack.Count > 0)
            {
                var cur = stack.Pop();
                int n = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChildrenCount(cur);
                for (int i = 0; i < n; i++)
                {
                    var child = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChild(cur, i);
                    if (child is Microsoft.UI.Xaml.Shapes.Rectangle { Name: "SelectionIndicator" } r) r.Fill = brush;
                    stack.Push(child);
                }
            }
        }
        catch (Exception ex)
        {
            LogService.Warn($"Nav indicator: {ex.Message}");
        }
    }

    private void ApplyThemedWindowIcon()
    {
        try
        {
            IntPtr hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
            LogoRenderer.SetWindowIcons(hwnd, ThemeService.Colors.Accent, ref _windowIconSmall, ref _windowIconBig);
            TaskbarIdentity.Apply(hwnd, ThemeService.Colors.Accent);
        }
        catch (Exception ex)
        {
            LogService.Warn($"Window icon: {ex.Message}");
        }
    }

    private void SetupTray()
    {
        try
        {
            string iconPath = System.IO.Path.Combine(AppContext.BaseDirectory, "AppIcon.ico");
            IntPtr hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
            IntPtr hIcon = TrayService.LoadIcon(iconPath);
            _tray.Initialize(hwnd, hIcon, "Red Control Utility");
            ApplyThemedWindowIcon();
            ThemeService.Changed += OnThemeIconChanged;
            _tray.OpenRequested += RestoreFromTray;
            _tray.Minimized += () => DispatcherQueue.TryEnqueue(() => { if (App.Settings.Current.MinimizeToTray) HideToTray(); });
            AppWindow.Closing += (_, e) =>
            {
                if (_exiting || !App.Settings.Current.MinimizeToTray) return;
                e.Cancel = true;
                HideToTray();
            };
            _tray.ExitRequested += ExitApp;
            _tray.ProfileRequested += id => DispatcherQueue.TryEnqueue(() => SwitchProfile(id));
            Closed += (_, _) =>
            {
                UndervoltTestService.Shared.CancelAndWait(12000);
                App.Engine.ActiveChanged -= OnEngineActiveChanged;
                App.TuningPersistence.DriftDetected -= OnDriftDetected;
                TuningPersistenceService.StateChanged -= OnTuningStateChanged;
                ProcessElevation.Requested -= OnNeedsAdmin;
                ThemeService.Changed -= OnThemeIconChanged;
                _tray.Dispose();
                HotkeyService.Shared.Dispose();
                MetricsOverlayService.Shared.Dispose();
                OverlayService.Shared.Dispose();
            };

            _tray.Show();
            UpdateTrayState();

            HotkeyService.Shared.Initialize(hwnd);
            HotkeyService.Shared.Pressed += slot => DispatcherQueue.TryEnqueue(() =>
            {
                if (slot == HotkeyService.SlotMetrics) MetricsOverlayService.Shared.Toggle();
                else if (slot == HotkeyService.SlotNextProfile) CycleProfile();
                else ToggleOverlayFromHotkey();
            });
            HotkeyService.Shared.Apply(HotkeyService.SlotProfile, App.Settings.Current.OverlayHotkeyEnabled, App.Settings.Current.OverlayHotkeyMods, App.Settings.Current.OverlayHotkeyKey);
            HotkeyService.Shared.Apply(HotkeyService.SlotMetrics, App.Settings.Current.MetricsHotkeyEnabled, App.Settings.Current.MetricsHotkeyMods, App.Settings.Current.MetricsHotkeyKey);
            HotkeyService.Shared.Apply(HotkeyService.SlotNextProfile, App.Settings.Current.ProfileHotkeyEnabled, App.Settings.Current.ProfileHotkeyMods, App.Settings.Current.ProfileHotkeyKey);

            App.Engine.ActiveChanged += OnEngineActiveChanged;
        }
        catch (Exception ex)
        {
            LogService.Error($"Tray: {ex.Message}");
        }
    }

    private async void SwitchProfile(string id)
    {
        try
        {
            var entry = App.Library.Find(id);
            if (entry == null) return;
            var now = App.Hardware.CurrentGpu.Architecture;
            var arch = entry.Profile.Architecture;
            if (arch != GpuArchitecture.Unknown && now != GpuArchitecture.Unknown && arch != now)
            {
                _tray.Notify(UiHelper.L("Arch.Title"), UiHelper.L("Arch.Message", arch.DisplayName(), now.DisplayName()));
                return;
            }

            string name = entry.Profile.ProfileName;
            await App.SwitchProfileAsync(id);
            _tray.Notify(UiHelper.L("Tray.ProfileSwitched"), name);
        }
        catch (Exception ex)
        {
            LogService.Error($"Switch profile: {ex.Message}");
        }
    }

    private void CycleProfile()
    {
        var all = App.Library.List().OrderBy(e => e.Profile.ProfileName, StringComparer.CurrentCultureIgnoreCase).ToList();
        if (all.Count < 2) return;
        int current = all.FindIndex(e => e.Active);
        SwitchProfile(all[(current + 1) % all.Count].Id);
    }

    public void RestartSelf()
    {
        try
        {
            string? exe = PackageService.ExecutablePath;
            if (!string.IsNullOrEmpty(exe)) System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(exe) { UseShellExecute = true, Arguments = "--restarted" });
        }
        catch (Exception ex)
        {
            LogService.Error($"Restart: {ex.Message}");
            return;
        }

        ExitApp();
    }

    private void ExitApp()
    {
        _exiting = true;
        _tray.Dispose();
        Close();
    }

    private void UpdateTrayState()
    {
        try
        {
            var state = App.Engine?.Active != null ? TrayState.GameProfileActive
                : App.CurrentProfile.Tuning.HasValues() ? TrayState.TuningApplied : TrayState.Factory;
            _tray.SetState(state);
        }
        catch (Exception ex)
        {
            LogService.Error($"Tray state: {ex.Message}");
        }
    }

    private void OnTuningStateChanged() => DispatcherQueue.TryEnqueue(UpdateTrayState);

    private void OnDriftDetected(string names) => DispatcherQueue.TryEnqueue(() =>
        UiHelper.Show(DriftBar, InfoBarSeverity.Warning, UiHelper.L("Drift.Title"), UiHelper.L("Drift.Message", names), 15));

    private void OnNeedsAdmin() => DispatcherQueue.TryEnqueue(() =>
    {
        if (App.Settings.Current.HideAdminNotice || ProcessElevation.IsElevated()) return;
        AdminBanner.Visibility = Visibility.Visible;
    });

    private void AdminRestart_Click(object sender, RoutedEventArgs e)
    {
        if (ProcessElevation.RestartElevated()) ExitApp();
        else UiHelper.Show(DriftBar, InfoBarSeverity.Error, UiHelper.L("Admin.Failed"));
    }

    private void AdminLater_Click(object sender, RoutedEventArgs e)
    {
        App.Settings.Current.HideAdminNotice = true;
        App.Settings.Save();
        AdminBanner.Visibility = Visibility.Collapsed;
    }

    private void OnEngineActiveChanged(AppProfile? p)
    {
        DispatcherQueue.TryEnqueue(() =>
        {
            UpdateTrayState();
            if (App.Settings.Current.MetricsAutoOpen)
            {
                if (p != null) MetricsOverlayService.Shared.ShowAuto();
                else MetricsOverlayService.Shared.CloseAuto();
            }

            if (p == null || !App.Settings.Current.NotifyOnProfile) return;
            try
            {
                var items = ProfileSummary.Build(p, App.Hardware.Caps.Graphics,
                    App.Hardware.CurrentGpu.Architecture.SupportsFsr4() && (App.Hardware.Caps.Graphics.Fsr || Services.Adl.DriverFsrService.IsSupported()));
                OverlayService.Shared.Show(UiHelper.L("Notify.Title", string.IsNullOrWhiteSpace(p.Name) ? p.ExeName : p.Name), items, App.Settings.Current.OverlaySeconds, App.Settings.Current.OverlayCorner);
            }
            catch (Exception ex) { LogService.Error($"Overlay: {ex.Message}"); }
        });
    }

    private void ToggleOverlayFromHotkey()
    {
        if (OverlayService.Shared.IsShowing)
        {
            OverlayService.Shared.Close();
            return;
        }

        try
        {
            var p = App.Engine.Active;
            if (p == null)
            {
                OverlayService.Shared.Show("Red Control Utility", new List<OverlayItem> { new(UiHelper.L("Dashboard.ActiveAppNone"), string.Empty, false) }, 0, App.Settings.Current.OverlayCorner);
                return;
            }

            var items = ProfileSummary.Build(p, App.Hardware.Caps.Graphics,
                App.Hardware.CurrentGpu.Architecture.SupportsFsr4() && (App.Hardware.Caps.Graphics.Fsr || Services.Adl.DriverFsrService.IsSupported()));
            OverlayService.Shared.Show(UiHelper.L("Notify.Title", string.IsNullOrWhiteSpace(p.Name) ? p.ExeName : p.Name), items, 0, App.Settings.Current.OverlayCorner);
        }
        catch (Exception ex) { LogService.Error($"Overlay: {ex.Message}"); }
    }

    private Microsoft.UI.Dispatching.DispatcherQueueTimer? _trimTimer;

    private int _trimTicks;

    private void TrimTimer_Tick(Microsoft.UI.Dispatching.DispatcherQueueTimer sender, object args)
    {
        if (AppWindow.IsVisible)
        {
            sender.Stop();
            return;
        }

        if (++_trimTicks % 5 == 0) MemoryService.Trim();
        else MemoryService.TrimLight();
    }

    public void BringToFront() => RestoreFromTray();

    private void RestoreFromTray()
    {
        _trimTimer?.Stop();
        AppWindow.Show();
        if (AppWindow.Presenter is OverlappedPresenter p) p.Restore();
        if (ContentFrame.Content == null) ContentFrame.Navigate(_lastPage ?? typeof(DashboardPage));
        Activate();
        if (ContentFrame.Content is DashboardPage && !App.Sensors.Running) App.Sensors.Start(App.Settings.Current.SensorIntervalMs);
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hwnd, int cmd);

    public void StartHidden() => HideToTray();

    public void StartMinimized() => ShowWindow(WinRT.Interop.WindowNative.GetWindowHandle(this), 7);

    private void HideToTray()
    {
        if (_exiting) return;
        _tray.Show();
        AppWindow.Hide();
        App.Sensors.Stop();

        _lastPage = ContentFrame.CurrentSourcePageType ?? _lastPage;
        ContentFrame.Content = null;
        ContentFrame.BackStack.Clear();
        var t = DispatcherQueue.CreateTimer();
        t.Interval = TimeSpan.FromSeconds(2);
        t.IsRepeating = false;
        t.Tick += (_, _) => MemoryService.Trim();
        t.Start();
        _trimTimer ??= DispatcherQueue.CreateTimer();
        _trimTimer.Interval = TimeSpan.FromMinutes(1);
        _trimTimer.IsRepeating = true;
        _trimTimer.Tick -= TrimTimer_Tick;
        _trimTimer.Tick += TrimTimer_Tick;
        _trimTimer.Start();
    }

    private void AppWindow_Changed(AppWindow sender, AppWindowChangedEventArgs args)
    {
        if (args.DidSizeChange)
        {
            OnWindowSizeChanged();
        }

        if (args.DidSizeChange || args.DidPositionChange) ScheduleGeometrySave();

        if (args.DidVisibilityChange && sender.IsVisible && ContentFrame.Content is DashboardPage && !App.Sensors.Running)
        {
            App.Sensors.Start(App.Settings.Current.SensorIntervalMs);
        }
    }

    private void ShowUpdateAvailable(UpdateInfo info)
    {
        try
        {
            UpdateTitle.Text = UiHelper.L("Update.Available", info.Version.ToString(3));
            UpdateMessage.Text = UiHelper.L("Update.Message", UpdateService.CurrentText);
            UpdateBanner.Visibility = Visibility.Visible;
        }
        catch
        {
        }
    }

    public async Task<bool> AskWhenReadyAsync(string title, string message, string primary, string close)
    {
        BringToFront();
        if (!NavView.IsLoaded || NavView.XamlRoot == null)
        {
            var ready = new TaskCompletionSource();
            RoutedEventHandler handler = null!;
            handler = (_, _) =>
            {
                NavView.Loaded -= handler;
                ready.TrySetResult();
            };
            NavView.Loaded += handler;
            if (NavView.IsLoaded && NavView.XamlRoot != null) ready.TrySetResult();
            await ready.Task;
        }

        var answer = await UiHelper.ConfirmAsync(NavView.XamlRoot!, title, message, primary, close);
        return answer == ContentDialogResult.Primary;
    }

    private void ShowDriverUpdate(DriverUpdateInfo info)
    {
        DriverTitle.Text = UiHelper.L("Driver.Banner", info.Latest, info.Installed);
        DriverBanner.Visibility = Visibility.Visible;
    }

    private void DriverOpen_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            string url = DriverCheckService.Available?.PageUrl ?? string.Empty;
            if (url.Length > 0) System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            LogService.Warn($"Open AMD page: {ex.Message}");
        }
    }

    private void DriverDismiss_Click(object sender, RoutedEventArgs e)
    {
        if (DriverCheckService.Available is { } info)
        {
            App.Settings.Current.DismissedDriverVersion = info.Latest;
            App.Settings.Save();
        }

        DriverBanner.Visibility = Visibility.Collapsed;
    }

    private void ArchKeep_Click(object sender, RoutedEventArgs e)
    {
        string name = $"profile.{App.LoadedArchitecture.ToString().ToLowerInvariant()}.json";
        App.ResolveArchitecture("keep");
        UiHelper.Show(DriftBar, InfoBarSeverity.Success, UiHelper.L("Arch.Kept", name), string.Empty, 10);
    }

    private void ArchReset_Click(object sender, RoutedEventArgs e) => App.ResolveArchitecture("reset");

    private void ArchApply_Click(object sender, RoutedEventArgs e) => App.ResolveArchitecture("apply");

    private void UpdateLater_Click(object sender, RoutedEventArgs e) => UpdateBanner.Visibility = Visibility.Collapsed;

    private async void Update_Click(object sender, RoutedEventArgs e)
    {
        var info = UpdateService.Available;
        if (info == null)
        {
            UpdateBanner.Visibility = Visibility.Collapsed;
            return;
        }

        UpdateButton.IsEnabled = false;
        try
        {
            UpdateBanner.Visibility = Visibility.Collapsed;
            await UiHelper.RunUpdateAsync(NavView.XamlRoot, info);
            UpdateBanner.Visibility = Visibility.Visible;
        }
        finally
        {
            UpdateButton.IsEnabled = true;
        }
    }

    private void NavView_SelectionChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
    {
        QueueNavIndicatorPaint();
        if (args.SelectedItemContainer is NavigationViewItem item && item.Tag is string tag)
        {
            Type pageType = tag switch
            {
                "Dashboard" => typeof(DashboardPage),
                "Display" => typeof(DisplayPage),
                "Apps" => typeof(AppsPage),
                "Overlay" => typeof(OverlayPage),
                "Tuning" => typeof(TuningPage),
                "Profiles" => typeof(ProfilesPage),
                "Settings" => typeof(SettingsPage),
                _ => typeof(DashboardPage)
            };
            try
            {
                ContentFrame.Navigate(pageType);
            }
            catch (Exception ex)
            {
                LogService.Error($"Navigation to {tag}: {ex}");
            }
        }
    }
}
