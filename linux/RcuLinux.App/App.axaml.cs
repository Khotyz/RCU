using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using RedControlUtility.Linux.App.Services;
using RedControlUtility.Linux.App.Views;
using RedControlUtility.Services;

namespace RedControlUtility.Linux.App;

public sealed class App : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        try
        {
            Backend.Start();
            Skin.Apply(Backend.Settings.Current.Theme);
            if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            {
                desktop.ShutdownMode = Avalonia.Controls.ShutdownMode.OnExplicitShutdown;
                var window = new MainWindow();
                desktop.MainWindow = window;
                Tray.Setup(this, window, desktop);
                if (Backend.Settings.Current.StartMinimized && Backend.Settings.Current.MinimizeToTray && Tray.Available)
                {
                    window.ShowInTaskbar = false;
                    window.WindowState = Avalonia.Controls.WindowState.Minimized;
                    window.Hide();
                }
            }
        }
        catch (Exception ex)
        {
            LogService.Error($"Startup: {ex}");
            throw;
        }

        base.OnFrameworkInitializationCompleted();
    }
}
