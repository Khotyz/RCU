using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using AvPath = Avalonia.Controls.Shapes.Path;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Microsoft.UI.Dispatching;
using RedControlUtility.Desktop.Services;
using RedControlUtility.Models;
using RedControlUtility.Services;

namespace RedControlUtility.Desktop.Views;

public sealed class MainWindow : Window
{
    private const int PaneOpenWidth = 190;
    private const int PaneCompactWidth = 46;

    private static MainWindow? _instance;

    private static readonly (string Key, string Icon, Func<PageBase> Factory)[] Nav =
    {
        ("Nav.Dashboard", "M3 3h8v8H3z M13 3h8v8h-8z M3 13h8v8H3z M13 13h8v8h-8z", () => new DashboardPage()),
        ("Nav.Display", "M2 4h20v13H2z M8 20h8", () => new DisplayPage()),
        ("Nav.Apps", "M4 4h6v6H4z M14 4h6v6h-6z M4 14h6v6H4z M17 14l3 3-3 3-3-3z", () => new AppsPage()),
        ("Nav.Overlay", "M12 3l9 5-9 5-9-5z M3 12l9 5 9-5 M3 16l9 5 9-5", () => new OverlayPage()),
        ("Nav.Tuning", "M4 7h16 M4 17h16 M9 4v6 M15 14v6", () => new TuningPage()),
        ("Nav.Profiles", "M4 6h16 M4 12h16 M4 18h10", () => new ProfilesPage()),
        ("Nav.Settings", "M10.37 4.58 L10.82 2.07 L13.18 2.07 L13.63 4.58 L16.10 5.60 L18.19 4.15 L19.85 5.81 L18.40 7.90 L19.42 10.37 L21.93 10.82 L21.93 13.18 L19.42 13.63 L18.40 16.10 L19.85 18.19 L18.19 19.85 L16.10 18.40 L13.63 19.42 L13.18 21.93 L10.82 21.93 L10.37 19.42 L7.90 18.40 L5.81 19.85 L4.15 18.19 L5.60 16.10 L4.58 13.63 L2.07 13.18 L2.07 10.82 L4.58 10.37 L5.60 7.90 L4.15 5.81 L5.81 4.15 L7.90 5.60 Z M12 9a3 3 0 1 0 0.01 0", () => new SettingsPage())
    };

    private readonly Grid _root = new();
    private readonly Grid _frame = new() { RowDefinitions = new RowDefinitions("36,*") };
    private readonly Border _chrome = new();
    private readonly ContentControl _host = new() { HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly Border _toast = new();
    private readonly VStack _banners = new() { Spacing = 6 };
    private readonly ScrollViewer _scroll = new() { HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled, Padding = new Thickness(16, 8, 14, 0) };
    private readonly Grid _content = new() { RowDefinitions = new RowDefinitions("Auto,*,Auto") };
    private readonly Border _footer = new() { IsVisible = false };
    private readonly TextBlock _toastText = new();
    private readonly DispatcherTimer _toastTimer = new() { Interval = TimeSpan.FromSeconds(5) };
    private readonly DispatcherTimer _trimTimer = new() { Interval = TimeSpan.FromMinutes(1) };
    private readonly DispatcherTimer _saveTimer = new() { Interval = TimeSpan.FromMilliseconds(600) };
    private PageBase? _page;
    private int _index;
    private int _lastIndex;
    private int _trimTicks;
    private bool _hiddenToTray;
    private bool _restoring;
    private bool _paneOpen;
    private bool _showUpdate = true;
    private bool _showDriver;
    private bool _showAdmin;
    private bool _showFps;
    private bool _whatsNewPending;
    private string _drift = string.Empty;
    private DispatcherTimer? _driftTimer;
    private bool _opened;

    public event Action? TrayStateChanged;

    public MainWindow()
    {
        _instance = this;
        Title = "Red Control Utility";
        var s = Backend.Settings.Current;
        Width = Math.Max(760, s.WindowW);
        Height = Math.Max(500, s.WindowH);
        MinWidth = 760;
        MinHeight = 500;
        _paneOpen = s.NavPaneOpen;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;

        var column = new VStack { HorizontalAlignment = HorizontalAlignment.Left };
        var tail = new Border { Height = 96 };
        column.Children.Add(_host);
        column.Children.Add(tail);
        _scroll.SizeChanged += (_, e) => column.Width = Math.Max(320, Math.Min(1100, e.NewSize.Width - _scroll.Padding.Left - _scroll.Padding.Right));
        _scroll.Content = column;
        Grid.SetRow(_banners, 0);
        Grid.SetRow(_scroll, 1);
        Grid.SetRow(_footer, 2);
        _content.Children.Add(_banners);
        _content.Children.Add(_scroll);
        _content.Children.Add(_footer);
        Grid.SetColumn(_content, 1);
        ExtendClientAreaToDecorationsHint = true;
        ExtendClientAreaChromeHints = Avalonia.Platform.ExtendClientAreaChromeHints.PreferSystemChrome;
        ExtendClientAreaTitleBarHeightHint = 36;
        Grid.SetRow(_chrome, 0);
        Grid.SetRow(_root, 1);
        _frame.Children.Add(_chrome);
        _frame.Children.Add(_root);
        Content = _frame;
        _chrome.PointerPressed += (_, e) =>
        {
            if (e.GetCurrentPoint(_chrome).Properties.IsLeftButtonPressed && e.ClickCount == 1) BeginMoveDrag(e);
        };
        _chrome.DoubleTapped += (_, _) => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
        PropertyChanged += (_, e) =>
        {
            if (e.Property == OffScreenMarginProperty) _frame.Margin = OffScreenMargin;
            if (e.Property == BoundsProperty || e.Property == WindowStateProperty) ScheduleSave();
            if (e.Property == WindowStateProperty && WindowState == WindowState.Minimized && Backend.Settings.Current.MinimizeToTray && !_hiddenToTray && !_restoring) Dispatcher.UIThread.Post(HideToTray);
            if (e.Property == IsActiveProperty && IsActive) RedControlUtility.App.DisplayPersistence.CheckSoon();
        };
        PositionChanged += (_, _) => ScheduleSave();
        _saveTimer.Tick += (_, _) =>
        {
            _saveTimer.Stop();
            SaveGeometry();
        };
        _toastTimer.Tick += (_, _) =>
        {
            _toastTimer.Stop();
            _toast.IsVisible = false;
        };
        _trimTimer.Tick += (_, _) =>
        {
            if (IsVisible)
            {
                _trimTimer.Stop();
                return;
            }

            if (++_trimTicks % 5 == 0) MemoryService.Trim();
            else MemoryService.TrimLight();
        };
        Skin.Changed += () => Dispatcher.UIThread.Post(Rebuild);
        UiHelper.Localization.LanguageChanged += () => Dispatcher.UIThread.Post(Rebuild);
        Backend.StateChanged += () => Dispatcher.UIThread.Post(() => { if (_index == 0 && IsVisible) Navigate(0); });
        ProfileActions.Changed += () => Dispatcher.UIThread.Post(() => { if (_index == 5 && IsVisible) Navigate(5); TrayStateChanged?.Invoke(); });
        TuningPersistenceService.StateChanged += () => Dispatcher.UIThread.Post(() => TrayStateChanged?.Invoke());
        RedControlUtility.App.ModeChanged += () => Dispatcher.UIThread.Post(Rebuild);
        RedControlUtility.App.ArchResolved += () => Dispatcher.UIThread.Post(RefreshBanners);
        RedControlUtility.App.TuningPersistence.DriftDetected += names => Dispatcher.UIThread.Post(() => ShowDrift(names));
        ProcessElevation.Requested += () => Dispatcher.UIThread.Post(() =>
        {
            if (Backend.Settings.Current.HideAdminNotice || ProcessElevation.IsElevated()) return;
            _showAdmin = true;
            RefreshBanners();
        });
        FpsAccess.Changed += () => Dispatcher.UIThread.Post(RefreshBanners);
        ProcessElevation.FpsRequested += () => Dispatcher.UIThread.Post(() =>
        {
            if (Backend.Settings.Current.HideAdminNotice && !ProcessElevation.PendingSignOut) return;
            _showFps = true;
            RefreshBanners();
        });
        UpdateService.Found += _ => Dispatcher.UIThread.Post(() => { _showUpdate = true; RefreshBanners(); });
        DriverCheckService.Found += _ => Dispatcher.UIThread.Post(() => { _showDriver = true; RefreshBanners(); });
        SessionRecorderService.Attach();
        RedControlUtility.App.Engine.ActiveChanged += p => Dispatcher.UIThread.Post(() => OnEngineActiveChanged(p));
        HotkeyService.Shared.Pressed += slot => Dispatcher.UIThread.Post(() =>
        {
            if (slot == HotkeyService.SlotMetrics) MetricsOverlayService.Shared.Toggle();
            else if (slot == HotkeyService.SlotNextProfile) CycleProfile();
            else ToggleOverlayFromHotkey();
        });
        Closing += OnClosing;
        Opened += OnOpened;
        RedControlUtility.App.AskWhenReady = AskWhenReadyAsync;
        if (RedControlUtility.App.SafeMode) _index = 6;
        PrepareWhatsNew();
        Rebuild();
    }

    private void PrepareWhatsNew()
    {
        var s = Backend.Settings.Current;
        string current = UpdateService.CurrentText;
        if (s.WhatsNewSeen == current || Environment.GetEnvironmentVariable("RCU_DEMO") == "1") return;
        if (Backend.Settings.FreshInstall && s.WhatsNewSeen.Length == 0)
        {
            s.WhatsNewSeen = current;
            Backend.Settings.Save();
            return;
        }

        _whatsNewPending = true;
    }

    private async void TryShowWhatsNew()
    {
        if (!_whatsNewPending || !IsVisible || _hiddenToTray) return;
        _whatsNewPending = false;
        try
        {
            Backend.Settings.Current.WhatsNewSeen = UpdateService.CurrentText;
            Backend.Settings.Save();
            await Dialogs.WhatsNewAsync();
        }
        catch (Exception ex)
        {
            LogService.Error($"Whats new: {ex.Message}");
        }
    }

    private async void OnOpened(object? sender, EventArgs e)
    {
        if (_opened) return;
        _opened = true;
        RestoreGeometry();
        try
        {
            var handle = TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;
            if (handle == IntPtr.Zero && !IsVisible)
            {
                _opened = false;
                return;
            }

            if (handle != IntPtr.Zero)
            {
                HotkeyService.Shared.Initialize(handle);
                var s = Backend.Settings.Current;
                HotkeyService.Shared.Apply(HotkeyService.SlotProfile, s.OverlayHotkeyEnabled, s.OverlayHotkeyMods, s.OverlayHotkeyKey);
                HotkeyService.Shared.Apply(HotkeyService.SlotMetrics, s.MetricsHotkeyEnabled, s.MetricsHotkeyMods, s.MetricsHotkeyKey);
                HotkeyService.Shared.Apply(HotkeyService.SlotNextProfile, s.ProfileHotkeyEnabled, s.ProfileHotkeyMods, s.ProfileHotkeyKey);
            }
        }
        catch (Exception ex)
        {
            LogService.Error($"Hotkeys: {ex.Message}");
        }

        if (RedControlUtility.App.RecoveredFromCrash)
        {
            try { await Dialogs.MessageAsync(UiHelper.L("Recovery.Title"), UiHelper.L("Recovery.Text")); }
            catch (Exception ex) { LogService.Error($"Recovery dialog: {ex.Message}"); }
        }

        if (Backend.Settings.Current.AutoSyncGames && !RedControlUtility.App.SafeMode) GameSyncService.Run(new DispatcherQueue());
        TryShowWhatsNew();
    }

    public void StartHidden()
    {
        ShowInTaskbar = false;
        _hiddenToTray = true;
        ReleasePage();
        Dispatcher.UIThread.Post(() => OnOpened(this, EventArgs.Empty));
    }

    public void StartMinimized()
    {
        ShowActivated = false;
        WindowState = WindowState.Minimized;
    }

    private void ScheduleSave()
    {
        if (!_opened) return;
        _saveTimer.Stop();
        _saveTimer.Start();
    }

    private void SaveGeometry()
    {
        var s = Backend.Settings.Current;
        if (WindowState != WindowState.Normal || !IsVisible) return;
        s.WindowW = (int)Width;
        s.WindowH = (int)Height;
        s.WindowX = Position.X;
        s.WindowY = Position.Y;
        Backend.Settings.Save();
    }

    private void RestoreGeometry()
    {
        var s = Backend.Settings.Current;
        if (s.WindowX == 0 && s.WindowY == 0) return;
        var p = new PixelPoint(s.WindowX, s.WindowY);
        if (Screens.All.Any(sc => sc.WorkingArea.Contains(new PixelPoint(p.X + 80, p.Y + 20)))) Position = p;
    }

    private void Rebuild()
    {
        _root.Children.Clear();
        _root.ColumnDefinitions.Clear();
        Background = Skin.Window;
        _frame.Background = Skin.Window;
        _root.Background = Skin.Window;
        RefreshIcon();
        var titleIcon = Logo.Glyph(16, Skin.Colors.Accent);
        titleIcon.Margin = new Thickness(12, 0, 8, 0);
        titleIcon.VerticalAlignment = VerticalAlignment.Center;
        var titleText = new TextBlock { Text = "Red Control Utility", FontSize = 12, FontWeight = FontWeight.SemiBold, Foreground = Skin.Muted, VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false };
        var titleRow = new StackPanel { Orientation = Orientation.Horizontal, IsHitTestVisible = false };
        titleRow.Children.Add(titleIcon);
        titleRow.Children.Add(titleText);
        _chrome.Background = Skin.Panel;
        _chrome.BorderBrush = Skin.Border;
        _chrome.BorderThickness = new Thickness(0, 0, 0, 1);
        _chrome.Child = titleRow;
        _root.ColumnDefinitions.Add(new ColumnDefinition(_paneOpen ? PaneOpenWidth : PaneCompactWidth, GridUnitType.Pixel));
        _root.ColumnDefinitions.Add(new ColumnDefinition(1, GridUnitType.Star));
        _root.SetValue(TextBlock.ForegroundProperty, Skin.Text);
        _root.Children.Add(BuildPane());
        _root.Children.Add(_content);

        _toast.Background = Skin.Panel;
        _toast.BorderBrush = Skin.Accent;
        _toast.BorderThickness = new Thickness(2);
        _toast.CornerRadius = new CornerRadius(8);
        _toast.Padding = new Thickness(14, 8);
        _toast.HorizontalAlignment = HorizontalAlignment.Center;
        _toast.VerticalAlignment = VerticalAlignment.Bottom;
        _toast.Margin = new Thickness(0, 0, 0, 20);
        _toast.MaxWidth = 640;
        _toast.IsVisible = false;
        _toastText.Foreground = Skin.Text;
        _toastText.TextWrapping = TextWrapping.Wrap;
        _toast.Child = _toastText;
        Grid.SetColumn(_toast, 1);
        _root.Children.Add(_toast);

        RefreshBanners();
        if (IsVisible || !_hiddenToTray) Navigate(_index);
        TrayStateChanged?.Invoke();
    }

    private Control BuildPane()
    {
        var hamburger = new Border
        {
            Height = 40,
            Background = Brushes.Transparent,
            Cursor = new Cursor(StandardCursorType.Hand),
            Child = new AvPath
            {
                Data = Geometry.Parse("M3 6h18 M3 12h18 M3 18h18"),
                Stroke = Skin.Text,
                StrokeThickness = 1.6,
                StrokeLineCap = PenLineCap.Round,
                Width = 18,
                Height = 18,
                Stretch = Stretch.Uniform,
                HorizontalAlignment = _paneOpen ? HorizontalAlignment.Left : HorizontalAlignment.Center,
                Margin = new Thickness(_paneOpen ? 15 : 0, 0, 0, 0)
            }
        };
        hamburger.PointerPressed += (_, _) =>
        {
            _paneOpen = !_paneOpen;
            if (hamburger.Child is AvPath hp)
            {
                hp.HorizontalAlignment = _paneOpen ? HorizontalAlignment.Left : HorizontalAlignment.Center;
                hp.Margin = new Thickness(_paneOpen ? 15 : 0, 0, 0, 0);
            }

            Backend.Settings.Current.NavPaneOpen = _paneOpen;
            Backend.Settings.Save();
            _root.ColumnDefinitions[0] = new ColumnDefinition(_paneOpen ? PaneOpenWidth : PaneCompactWidth, GridUnitType.Pixel);
            RefreshNav();
        };
        var nav = new StackPanel { Spacing = 2, Margin = new Thickness(4, 0, 4, 8) };
        var stack = new StackPanel { Margin = new Thickness(0, 6, 0, 0) };
        stack.Children.Add(hamburger);
        stack.Children.Add(nav);
        _navPanel = nav;
        RefreshNav();
        return new Border { Background = Skin.Panel, BorderBrush = Skin.Border, BorderThickness = new Thickness(0, 0, 1, 0), Child = stack };
    }

    private StackPanel? _navPanel;

    private static bool NavAllowed(int i) => Backend.Settings.Current.AdvancedMode || (i != 1 && i != 5);

    private void RefreshNav()
    {
        if (_navPanel == null) return;
        _navPanel.Children.Clear();
        for (int i = 0; i < Nav.Length; i++)
        {
            if (!NavAllowed(i)) continue;
            _navPanel.Children.Add(NavItem(i));
        }
    }

    private void RefreshIcon()
    {
        try
        {
            Icon = Logo.Icon(32, Skin.Colors.Accent, LogoStyle.Tuned);
        }
        catch (Exception ex)
        {
            LogService.Warn($"Window icon: {ex.Message}");
        }
    }

    private static Border BannerBox(string title, string? message, params (string Text, Action Click, bool Accent)[] buttons)
    {
        var texts = new VStack { Spacing = 2 };
        texts.Children.Add(new TextBlock { Text = title, FontSize = 15, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap, Foreground = Skin.Text });
        if (!string.IsNullOrEmpty(message)) texts.Children.Add(new TextBlock { Text = message, FontSize = 13, TextWrapping = TextWrapping.Wrap, Foreground = Skin.Muted });
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        row.Children.Add(texts);
        if (buttons.Length > 0)
        {
            var wrap = new WrapPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) };
            foreach (var (text, click, accent) in buttons)
            {
                var b = Ui.Button(text, click, accent);
                b.Margin = new Thickness(0, 2, 8, 2);
                wrap.Children.Add(b);
            }

            Grid.SetColumn(wrap, 1);
            row.Children.Add(wrap);
        }

        return new Border
        {
            Background = Skin.Panel,
            BorderBrush = Skin.Accent,
            BorderThickness = new Thickness(2),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(14, 10),
            Child = row
        };
    }

    private void RefreshBanners()
    {
        _banners.Children.Clear();
        _banners.Margin = new Thickness(16, 8, 14, 0);
        if (RedControlUtility.App.SafeMode) _banners.Children.Add(BannerBox(UiHelper.L("SafeMode.Banner"), null));
        if (RedControlUtility.App.ArchMismatchPending)
        {
            var b = BannerBox(UiHelper.L("Arch.Title"), UiHelper.L("Arch.Message", RedControlUtility.App.LoadedArchitecture.DisplayName(), RedControlUtility.App.Hardware.CurrentGpu.Architecture.DisplayName()),
                (UiHelper.L("Arch.Keep"), () =>
                {
                    string name = $"profile.{RedControlUtility.App.LoadedArchitecture.ToString().ToLowerInvariant()}.json";
                    RedControlUtility.App.ResolveArchitecture("keep");
                    ShowDrift(UiHelper.L("Arch.Kept", name), true);
                }, false),
                (UiHelper.L("Arch.Reset"), () => RedControlUtility.App.ResolveArchitecture("reset"), false),
                (UiHelper.L("Arch.Apply"), () => RedControlUtility.App.ResolveArchitecture("apply"), true));
            _banners.Children.Add(b);
        }

        var update = UpdateService.Available;
        if (_showUpdate && update != null && !PackageService.IsPackaged)
        {
            _banners.Children.Add(BannerBox(UiHelper.L("Update.Available", update.Version.ToString(3)), UiHelper.L("Update.Message", UpdateService.CurrentText),
                (UiHelper.L("Update.Install"), () => _ = InstallUpdateAsync(), true),
                (UiHelper.L("Update.Later"), () => { _showUpdate = false; RefreshBanners(); }, false)));
        }

        var driver = DriverCheckService.Available;
        if (_showDriver && driver != null && driver.Latest != Backend.Settings.Current.DismissedDriverVersion)
        {
            _banners.Children.Add(BannerBox(UiHelper.L("Driver.Banner", driver.Latest, driver.Installed), null,
                (UiHelper.L("Driver.Open"), () =>
                {
                    try
                    {
                        if (driver.PageUrl.Length > 0) System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(driver.PageUrl) { UseShellExecute = true });
                    }
                    catch (Exception ex)
                    {
                        LogService.Warn($"Open AMD page: {ex.Message}");
                    }
                }, true),
                (UiHelper.L("Driver.Dismiss"), () =>
                {
                    Backend.Settings.Current.DismissedDriverVersion = driver.Latest;
                    Backend.Settings.Save();
                    _showDriver = false;
                    RefreshBanners();
                }, false)));
        }

        if (_showAdmin)
        {
            _banners.Children.Add(BannerBox(UiHelper.L("Admin.Title"), UiHelper.L("Admin.Message"),
                (UiHelper.L("Admin.Restart"), () =>
                {
                    if (ProcessElevation.RestartElevated()) ExitApp();
                    else ShowDrift(UiHelper.L("Admin.Failed"), true);
                }, true),
                (UiHelper.L("Admin.Later"), () =>
                {
                    Backend.Settings.Current.HideAdminNotice = true;
                    Backend.Settings.Save();
                    _showAdmin = false;
                    RefreshBanners();
                }, false)));
        }

        if (_showFps)
        {
            if (ProcessElevation.PendingSignOut)
            {
                _banners.Children.Add(BannerBox(UiHelper.L("Fps.SignOutTitle"), UiHelper.L("Fps.SignOutMessage"),
                    (UiHelper.L("Fps.SignOut"), ProcessElevation.SignOut, true),
                    (UiHelper.L("Fps.Later"), () =>
                    {
                        _showFps = false;
                        RefreshBanners();
                    }, false)));
            }
            else
            {
                var buttons = new List<(string, Action, bool)>
                {
                    (UiHelper.L("Fps.Allow"), () => _ = FpsAccess.RunAsync(), true)
                };
                if (!PackageService.IsPackaged)
                    buttons.Add((UiHelper.L("Admin.Restart"), () =>
                    {
                        if (ProcessElevation.RestartElevated()) ExitApp();
                        else ShowDrift(UiHelper.L("Admin.Failed"), true);
                    }, false));
                buttons.Add((UiHelper.L("Admin.Later"), () =>
                {
                    Backend.Settings.Current.HideAdminNotice = true;
                    Backend.Settings.Save();
                    _showFps = false;
                    RefreshBanners();
                }, false));
                _banners.Children.Add(BannerBox(UiHelper.L("Fps.Title"), UiHelper.L("Fps.Message"), buttons.ToArray()));
            }
        }

        if (_drift.Length > 0) _banners.Children.Add(BannerBox(_drift, null));
        if (_banners.Children.Count == 0) _banners.Margin = new Thickness(0);
    }

    private void ShowDrift(string text, bool plain = false)
    {
        _drift = plain ? text : UiHelper.L("Drift.Title") + ": " + UiHelper.L("Drift.Message", text);
        RefreshBanners();
        _driftTimer?.Stop();
        _driftTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(15) };
        _driftTimer.Tick += (_, _) =>
        {
            _driftTimer?.Stop();
            _drift = string.Empty;
            RefreshBanners();
        };
        _driftTimer.Start();
    }

    private async Task InstallUpdateAsync()
    {
        var info = UpdateService.Available;
        if (info == null) return;
        _showUpdate = false;
        RefreshBanners();
        var progress = new Progress<UpdateProgress>(p => Toast(UpdateService.StageText(p)));
        var (ok, message) = await UpdateService.InstallAsync(info, progress);
        Toast(ok ? UiHelper.L("Update.Started") : UiHelper.L("Update.Failed") + " " + message, !ok);
        if (!ok)
        {
            _showUpdate = true;
            RefreshBanners();
        }
    }

    private Control NavItem(int i)
    {
        bool selected = i == _index;
        var path = new AvPath
        {
            Data = Geometry.Parse(Nav[i].Icon),
            Stroke = selected ? Skin.Accent : Skin.Muted,
            StrokeThickness = 1.6,
            StrokeLineCap = PenLineCap.Round,
            StrokeJoin = PenLineJoin.Round,
            Width = 18,
            Height = 18,
            Stretch = Stretch.Uniform
        };
        var bar = new Border { Width = 3, Height = 16, CornerRadius = new CornerRadius(2), Background = selected ? Skin.Accent : Brushes.Transparent, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center };
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, HorizontalAlignment = _paneOpen ? HorizontalAlignment.Left : HorizontalAlignment.Center, Margin = new Thickness(_paneOpen ? 11 : 0, 0, 0, 0) };
        row.Children.Add(path);
        if (_paneOpen) row.Children.Add(new TextBlock { Text = UiHelper.L(Nav[i].Key), Foreground = Skin.Text, VerticalAlignment = VerticalAlignment.Center, FontWeight = selected ? FontWeight.SemiBold : FontWeight.Normal, TextTrimming = TextTrimming.CharacterEllipsis });
        var cell = new Grid();
        cell.Children.Add(row);
        cell.Children.Add(bar);
        var item = new Border
        {
            Child = cell,
            Padding = new Thickness(4, 9),
            CornerRadius = new CornerRadius(6),
            Background = selected ? Skin.Surface : Brushes.Transparent,
            Cursor = new Cursor(StandardCursorType.Hand)
        };
        if (!_paneOpen) ToolTip.SetTip(item, UiHelper.L(Nav[i].Key));
        int index = i;
        item.PointerPressed += (_, _) => Navigate(index);
        item.PointerEntered += (_, _) => { if (index != _index) item.Background = Skin.Surface; };
        item.PointerExited += (_, _) => { if (index != _index) item.Background = Brushes.Transparent; };
        return item;
    }

    public void Navigate(int index)
    {
        _page?.Stop();
        index = Math.Clamp(index, 0, Nav.Length - 1);
        if (!NavAllowed(index)) index = 0;
        _index = index;
        _lastIndex = _index;
        _page = Nav[_index].Factory();
        try
        {
            _host.Content = _page.Build();
            var footer = _page.Footer;
            _footer.Child = footer;
            _footer.IsVisible = footer != null;
            _footer.Background = Skin.Panel;
            _footer.BorderBrush = Skin.Border;
            _footer.BorderThickness = new Thickness(0, 1, 0, 0);
            _footer.Padding = new Thickness(16, 10);
        }
        catch (Exception ex)
        {
            LogService.Error($"Page {_index}: {ex}");
            _host.Content = Ui.Banner(ex.Message, true);
        }

        RefreshNav();
        _scroll.Offset = default;
    }

    public static void Toast(string text, bool error = false)
    {
        Dispatcher.UIThread.Post(() =>
        {
            var w = _instance;
            if (w == null) return;
            w._toastText.Text = text;
            w._toast.BorderBrush = error ? new SolidColorBrush(Color.Parse("#E5252A")) : Skin.Accent;
            w._toast.IsVisible = true;
            w._toastTimer.Stop();
            w._toastTimer.Start();
        });
    }

    public async Task<bool> AskWhenReadyAsync(string title, string message, string primary, string close)
    {
        return await Dispatcher.UIThread.InvokeAsync(async () =>
        {
            BringToFront();
            await Task.Delay(300);
            return await Dialogs.ConfirmAsync(title, message, primary);
        });
    }

    public void ReleasePage()
    {
        _page?.Stop();
        _page = null;
        _host.Content = null;
        _footer.Child = null;
        _footer.IsVisible = false;
    }

    private void HideToTray()
    {
        if (_hiddenToTray && !IsVisible) return;
        SaveGeometry();
        _hiddenToTray = true;
        ShowInTaskbar = false;
        Hide();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        RedControlUtility.App.Sensors.Stop();
        ReleasePage();
        _trimTicks = 0;
        _trimTimer.Start();
        DispatcherTimer.RunOnce(() => MemoryService.Trim(), TimeSpan.FromSeconds(2));
    }

    private void OnClosing(object? sender, WindowClosingEventArgs e)
    {
        var s = Backend.Settings.Current;
        bool byUser = e.CloseReason is WindowCloseReason.WindowClosing or WindowCloseReason.Undefined;
        if (s.MinimizeToTray && byUser && !RcuApplication.Quitting)
        {
            e.Cancel = true;
            HideToTray();
            return;
        }

        try
        {
            SaveGeometry();
            UndervoltTestService.Shared.CancelAndWait(12000);
            HotkeyService.Shared.Dispose();
            MetricsOverlayService.Shared.Dispose();
            OverlayService.Shared.Dispose();
        }
        catch (Exception ex)
        {
            LogService.Error($"Close: {ex.Message}");
        }

        RedControlUtility.App.Shutdown();
    }

    public void BringToFront()
    {
        _trimTimer.Stop();
        _hiddenToTray = false;
        ShowInTaskbar = true;
        Opacity = 1;
        if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime lifetime && lifetime.MainWindow == null) lifetime.MainWindow = this;
        _restoring = true;
        try
        {
            if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
            if (!IsVisible) Show();
            if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        }
        finally
        {
            DispatcherTimer.RunOnce(() => _restoring = false, TimeSpan.FromMilliseconds(600));
        }

        if (_page == null) Navigate(_lastIndex);
        Activate();
        if (_index == 0 && !RedControlUtility.App.Sensors.Running) RedControlUtility.App.Sensors.Start(Backend.Settings.Current.SensorIntervalMs);
        Dispatcher.UIThread.Post(TryShowWhatsNew);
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

    public void ExitApp()
    {
        RcuApplication.RequestQuit();
        Close();
        if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime lifetime) Dispatcher.UIThread.Post(() => lifetime.Shutdown());
    }

    public async void SwitchProfile(string id)
    {
        try
        {
            var entry = RedControlUtility.App.Library.Find(id);
            if (entry == null) return;
            var now = RedControlUtility.App.Hardware.CurrentGpu.Architecture;
            var arch = entry.Profile.Architecture;
            if (arch != GpuArchitecture.Unknown && now != GpuArchitecture.Unknown && arch != now)
            {
                Notify(UiHelper.L("Arch.Title"), UiHelper.L("Arch.Message", arch.DisplayName(), now.DisplayName()), false);
                return;
            }

            string name = entry.Profile.ProfileName;
            await ProfileActions.ActivateAsync(id);
            Notify(UiHelper.L("Tray.ProfileSwitched"), name, true);
        }
        catch (Exception ex)
        {
            LogService.Error($"Switch profile: {ex.Message}");
        }
    }

    private void Notify(string title, string text, bool ok)
    {
        try
        {
            OverlayService.Shared.Show(title, new List<OverlayItem> { new(text, string.Empty, ok) }, Backend.Settings.Current.OverlaySeconds, Backend.Settings.Current.OverlayCorner);
        }
        catch (Exception ex)
        {
            LogService.Warn($"Notify: {ex.Message}");
        }
    }

    private void CycleProfile()
    {
        var all = RedControlUtility.App.Library.List().OrderBy(e => e.Profile.ProfileName, StringComparer.CurrentCultureIgnoreCase).ToList();
        if (all.Count < 2) return;
        int current = all.FindIndex(e => e.Active);
        SwitchProfile(all[(current + 1) % all.Count].Id);
    }

    private static bool FsrSupported() =>
        RedControlUtility.App.Hardware.CurrentGpu.Architecture.SupportsFsr4() && (RedControlUtility.App.Hardware.Caps.Graphics.Fsr || RedControlUtility.Services.Adl.DriverFsrService.IsSupported());

    private void OnEngineActiveChanged(AppProfile? p)
    {
        TrayStateChanged?.Invoke();
        var s = Backend.Settings.Current;
        if (s.MetricsAutoOpen)
        {
            if (p != null) MetricsOverlayService.Shared.ShowAuto();
            else MetricsOverlayService.Shared.CloseAuto();
        }

        if (p == null || !s.NotifyOnProfile) return;
        try
        {
            var items = ProfileSummary.Build(p, RedControlUtility.App.Hardware.Caps.Graphics, FsrSupported());
            OverlayService.Shared.Show(UiHelper.L("Notify.Title", string.IsNullOrWhiteSpace(p.Name) ? p.ExeName : p.Name), items, s.OverlaySeconds, s.OverlayCorner);
        }
        catch (Exception ex)
        {
            LogService.Error($"Overlay: {ex.Message}");
        }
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
            var s = Backend.Settings.Current;
            var p = RedControlUtility.App.Engine.Active;
            if (p == null)
            {
                OverlayService.Shared.Show("Red Control Utility", new List<OverlayItem> { new(UiHelper.L("Dashboard.ActiveAppNone"), string.Empty, false) }, 0, s.OverlayCorner);
                return;
            }

            var items = ProfileSummary.Build(p, RedControlUtility.App.Hardware.Caps.Graphics, FsrSupported());
            OverlayService.Shared.Show(UiHelper.L("Notify.Title", string.IsNullOrWhiteSpace(p.Name) ? p.ExeName : p.Name), items, 0, s.OverlayCorner);
        }
        catch (Exception ex)
        {
            LogService.Error($"Overlay: {ex.Message}");
        }
    }
}

