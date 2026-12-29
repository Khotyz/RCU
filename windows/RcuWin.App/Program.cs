using Avalonia;
using RedControlUtility.Services;

namespace RedControlUtility.Desktop;

public static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        AppDomain.CurrentDomain.UnhandledException += (_, e) => LogService.Error($"Fatal exception: {e.ExceptionObject}");
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            LogService.Error($"Task exception: {e.Exception}");
            e.SetObserved();
        };
        try
        {
            if (CliService.IsCli(args))
            {
                RedControlUtility.App.Initialize(args);
                int code = CliService.RunAsync(args).GetAwaiter().GetResult();
                RedControlUtility.App.Hardware.Dispose();
                return code;
            }

            bool oneShot = args.Any(a => string.Equals(a, "--apply", StringComparison.OrdinalIgnoreCase) || string.Equals(a, "--launch", StringComparison.OrdinalIgnoreCase));
            bool restarted = args.Any(a => string.Equals(a, "--restarted", StringComparison.OrdinalIgnoreCase));
            if (!oneShot && !SingleInstance.Acquire(restarted ? 10000 : 1500))
            {
                SingleInstance.NotifyExisting();
                return 0;
            }

            if (oneShot)
            {
                RedControlUtility.App.Initialize(args);
                return RedControlUtility.App.RunOneShotAsync(args).GetAwaiter().GetResult() is var r && r >= 0 ? r : 0;
            }

            RedControlUtility.App.Prewarm(args);
            return BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
        }
        catch (Exception ex)
        {
            LogService.Error($"Fatal: {ex}");
            return 1;
        }
    }

    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<RcuApplication>().UsePlatformDetect().WithInterFont().LogToTrace();
}
