using System.Diagnostics;
using Avalonia;
using Avalonia.Headless;
using Avalonia.Threading;
using RedControlUtility.Linux.App.Services;
using RedControlUtility.Linux.App.Views;
using AppClass = RedControlUtility.Linux.App.App;
using AppTheme = RedControlUtility.Linux.App.AppTheme;
using ThemeClass = RedControlUtility.Linux.App.Skin;

namespace RedControlUtility.Linux.Shots;

public static class Program
{
    private static readonly string[] Pages = { "dashboard", "display", "apps", "overlay", "tuning", "profiles", "settings" };

    private static readonly (AppTheme Theme, string Name)[] Themes =
    {
        (AppTheme.Dark, "dark"),
        (AppTheme.Light, "light"),
        (AppTheme.Dracula, "dracula"),
        (AppTheme.CyberGreen, "cybergreen"),
        (AppTheme.CrimsonCarbon, "crimson"),
        (AppTheme.ArcCobalt, "cobalt")
    };

    public static int Main(string[] args)
    {
        string outDir = args.Length > 0 ? args[0] : DefaultOutput();
        Directory.CreateDirectory(outDir);

        Demo.Start();
        AppBuilder.Configure<AppClass>()
            .UseSkia()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
            .WithInterFont()
            .SetupWithoutStarting();

        var window = new MainWindow { Width = 1180, Height = 760 };
        window.Show();
        Pump(2500);

        int saved = 0;
        foreach (var (theme, themeName) in Themes)
        {
            ThemeClass.Apply((int)theme);
            Pump(400);
            for (int i = 0; i < Pages.Length; i++)
            {
                if (theme != AppTheme.Dark && i != 0 && i != 4) continue;
                window.Navigate(i);
                Pump(1200);
                var frame = window.CaptureRenderedFrame();
                if (frame == null) continue;
                frame.Save(Path.Combine(outDir, $"linux-{themeName}-{Pages[i]}.png"));
                saved++;
            }
        }

        string full = Path.GetFullPath(outDir);
        Console.WriteLine($"Saved {saved} screenshots to {full}");
        if (saved > 0 && OperatingSystem.IsWindows() && args.Length == 0) Process.Start(new ProcessStartInfo("explorer.exe", full) { UseShellExecute = true });
        return saved > 0 ? 0 : 1;
    }

    private static string DefaultOutput()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "RcuLinux.sln"))) dir = dir.Parent;
        return Path.Combine(dir?.FullName ?? Directory.GetCurrentDirectory(), "shots");
    }

    private static void Pump(int milliseconds)
    {
        var watch = Stopwatch.StartNew();
        while (watch.ElapsedMilliseconds < milliseconds)
        {
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            Dispatcher.UIThread.RunJobs();
            Thread.Sleep(40);
        }
    }
}
