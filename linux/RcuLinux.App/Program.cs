using Avalonia;
using RedControlUtility.Linux.App.Services;
using RedControlUtility.Services;

namespace RedControlUtility.Linux.App;

public static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        try
        {
            if (args.Contains("--demo")) Demo.Start();
            if (Cli.IsCommand(args)) return Cli.Run(args);
            if (!args.Contains("--demo") && !SingleInstance.Acquire()) return 0;
            return BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
        }
        catch (Exception ex)
        {
            LogService.Error($"Fatal: {ex}");
            Console.Error.WriteLine(ex.Message);
            return 1;
        }
    }

    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>().UsePlatformDetect().WithInterFont().LogToTrace();
}
