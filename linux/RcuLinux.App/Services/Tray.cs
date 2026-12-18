using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Platform;
using RedControlUtility.Linux.App.Views;
using RedControlUtility.Services;

namespace RedControlUtility.Linux.App.Services;

public static class Tray
{
    private static TrayIcon? _icon;
    private static MainWindow? _window;
    private static IClassicDesktopStyleApplicationLifetime? _lifetime;

    public static bool Available => _icon != null;

    public static void Setup(Application app, MainWindow window, IClassicDesktopStyleApplicationLifetime lifetime)
    {
        _window = window;
        _lifetime = lifetime;
        try
        {
            using var stream = AssetLoader.Open(new Uri("avares://rcu/Assets/AppIcon.png"));
            _icon = new TrayIcon { Icon = new WindowIcon(stream), ToolTipText = "Red Control Utility" };
            _icon.Clicked += (_, _) => Show();
            Rebuild();
            TrayIcon.SetIcons(app, new TrayIcons { _icon });
            UiHelper.Localization.LanguageChanged += Rebuild;
        }
        catch (Exception ex)
        {
            LogService.Warn($"Tray: {ex.Message}");
            _icon = null;
        }
    }

    public static void Rebuild()
    {
        if (_icon == null) return;
        var menu = new NativeMenu();
        var open = new NativeMenuItem(UiHelper.L("Tray.Open"));
        open.Click += (_, _) => Show();
        menu.Add(open);
        var profiles = Backend.Store.List();
        if (profiles.Count > 1)
        {
            menu.Add(new NativeMenuItemSeparator());
            foreach (var entry in profiles)
            {
                var item = new NativeMenuItem(entry.Profile.ProfileName) { ToggleType = NativeMenuItemToggleType.Radio, IsChecked = entry.Active };
                string id = entry.Id;
                item.Click += async (_, _) => await ProfileActions.ActivateAsync(id);
                menu.Add(item);
            }
        }

        menu.Add(new NativeMenuItemSeparator());
        var exit = new NativeMenuItem(UiHelper.L("Tray.Exit"));
        exit.Click += (_, _) => Quit();
        menu.Add(exit);
        _icon.Menu = menu;
    }

    public static void Show()
    {
        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            if (_window == null) return;
            _window.ShowInTaskbar = true;
            _window.Show();
            if (_window.WindowState == WindowState.Minimized) _window.WindowState = WindowState.Normal;
            _window.Activate();
        });
    }

    public static void Quit()
    {
        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            Backend.Watcher.Stop();
            Backend.Settings.Save();
            _icon?.Dispose();
            _lifetime?.Shutdown();
        });
    }
}
