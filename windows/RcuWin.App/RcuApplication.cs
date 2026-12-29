using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Platform;
using Avalonia.Threading;
using RedControlUtility.Desktop.Services;
using RedControlUtility.Desktop.Views;
using RedControlUtility.Services;

namespace RedControlUtility.Desktop;

public sealed class RcuApplication : Application
{
    public static bool Quitting { get; private set; }

    public static void RequestQuit() => Quitting = true;

    private TrayIcon? _tray;

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        try
        {
            Backend.Start();
            Skin.Apply(Backend.Settings.Current.Theme);
            if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            {
                desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;
                var window = new MainWindow();
                var s = Backend.Settings.Current;
                string[] cmd = Environment.GetCommandLineArgs();
                bool minimized = !RedControlUtility.App.SafeMode && (cmd.Any(a => string.Equals(a, "--minimized", StringComparison.OrdinalIgnoreCase)) ||
                    s.StartMinimized && (cmd.Any(a => string.Equals(a, "--startup", StringComparison.OrdinalIgnoreCase)) || PackageService.StartedByStartupTask()));
                bool hidden = minimized && !RedControlUtility.App.RecoveredFromCrash && s.MinimizeToTray;
                if (!hidden) desktop.MainWindow = window;
                var host = new MainWindowHost();
                host.AppWindow.VisibleProbe = () => window.IsVisible;
                UiQueue.Post = a => Dispatcher.UIThread.Post(a);
                RedControlUtility.App.MainWindowInstance = host;
                SingleInstance.Listen(() => Dispatcher.UIThread.Post(window.BringToFront));
                SetupTray(window, desktop);
                window.Closed += (_, _) => desktop.Shutdown();
                if (hidden) window.StartHidden();
                else if (minimized && !RedControlUtility.App.RecoveredFromCrash) window.StartMinimized();
            }
        }
        catch (Exception ex)
        {
            LogService.Error($"Startup: {ex}");
            throw;
        }

        base.OnFrameworkInitializationCompleted();
    }

    private static WindowIcon TrayIconFor()
    {
        var style = Backend.Watcher.Active != null ? LogoStyle.Game : Backend.Store.Current.Tuning.HasValues() ? LogoStyle.Tuned : LogoStyle.Factory;
        return Logo.Icon(32, Skin.Colors.Accent, style);
    }

    private void SetupTray(MainWindow window, IClassicDesktopStyleApplicationLifetime desktop)
    {
        try
        {
            _tray = new TrayIcon { Icon = TrayIconFor(), ToolTipText = "Red Control Utility", IsVisible = true };
            _tray.Clicked += (_, _) => window.BringToFront();
            TrayIcon.SetIcons(this, new TrayIcons { _tray });
            RefreshTray(window);
            Skin.Changed += () => Dispatcher.UIThread.Post(() => RefreshTray(window));
            window.TrayStateChanged += () => Dispatcher.UIThread.Post(() => RefreshTray(window));
            UiHelper.Localization.LanguageChanged += () => Dispatcher.UIThread.Post(() => RefreshTray(window));
        }
        catch (Exception ex)
        {
            LogService.Warn($"Tray: {ex.Message}");
        }
    }

    private void RefreshTray(MainWindow window)
    {
        if (_tray == null) return;
        try
        {
            _tray.Icon = TrayIconFor();
            var state = Backend.Watcher.Active != null ? "Tray.State.Game" : Backend.Store.Current.Tuning.HasValues() ? "Tray.State.Tuned" : "Tray.State.Factory";
            _tray.ToolTipText = "Red Control Utility: " + UiHelper.L(state);
            var menu = new NativeMenu();
            var open = new NativeMenuItem(UiHelper.L("Tray.Open"));
            open.Click += (_, _) => window.BringToFront();
            menu.Items.Add(open);
            var profiles = RedControlUtility.App.Library.List().OrderBy(e => e.Profile.ProfileName, StringComparer.CurrentCultureIgnoreCase).ToList();
            if (profiles.Count > 1)
            {
                menu.Items.Add(new NativeMenuItemSeparator());
                var sub = new NativeMenu();
                foreach (var e in profiles)
                {
                    string id = e.Id;
                    var item = new NativeMenuItem((e.Active ? "\u2713  " : "\u2003  ") + e.Profile.ProfileName);
                    item.Click += (_, _) => window.SwitchProfile(id);
                    sub.Items.Add(item);
                }

                menu.Items.Add(new NativeMenuItem(UiHelper.L("Nav.Profiles")) { Menu = sub });
            }

            menu.Items.Add(new NativeMenuItemSeparator());
            var quit = new NativeMenuItem(UiHelper.L("Tray.Exit"));
            quit.Click += (_, _) => window.ExitApp();
            menu.Items.Add(quit);
            _tray.Menu = menu;
        }
        catch (Exception ex)
        {
            LogService.Warn($"Tray: {ex.Message}");
        }
    }
}
