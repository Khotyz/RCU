using System.Diagnostics;
using Avalonia;
using Avalonia.Headless;
using Avalonia.Threading;
using RedControlUtility.Desktop;
using RedControlUtility.Desktop.Views;
using RedControlUtility.Models;

namespace RedControlUtility.Desktop.Shots;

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
        (AppTheme.ArcCobalt, "cobalt"),
        (AppTheme.Legacy, "legacy")
    };

    public static int Main(string[] args)
    {
        string outDir = args.Length > 0 ? args[0] : DefaultOutput();
        Directory.CreateDirectory(outDir);

        Environment.SetEnvironmentVariable("RCU_DEMO", "1");
        AppBuilder.Configure<RcuApplication>()
            .UseSkia()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
            .WithInterFont()
            .SetupWithoutStarting();

        var settings = RedControlUtility.App.Settings.Current;
        settings.AdvancedMode = true;
        settings.Language = "en-US";
        RedControlUtility.App.Localization.LoadLanguage("en-US");
        Skin.Apply((int)AppTheme.Dark);

        var window = new MainWindow { Width = 1180, Height = 760 };
        window.Show();
        Pump(2500);

        int saved = 0;
        foreach (var (theme, themeName) in Themes)
        {
            Skin.Apply((int)theme);
            Pump(400);
            for (int i = 0; i < Pages.Length; i++)
            {
                if (theme != AppTheme.Dark && i != 0 && i != 4) continue;
                window.Navigate(i);
                Pump(1200);
                var frame = window.CaptureRenderedFrame();
                if (frame == null) continue;
                frame.Save(Path.Combine(outDir, $"win-{themeName}-{Pages[i]}.png"));
                saved++;
            }
        }

        Skin.Apply((int)AppTheme.Dark);
        Pump(400);
        foreach (var (code, _) in RedControlUtility.Services.LocalizationService.Supported)
        {
            if (code == "en-US") continue;
            settings.Language = code;
            RedControlUtility.App.Localization.LoadLanguage(code);
            Pump(800);
            string langDir = Path.Combine(outDir, code);
            Directory.CreateDirectory(langDir);
            for (int i = 0; i < Pages.Length; i++)
            {
                window.Navigate(i);
                Pump(1200);
                var frame = window.CaptureRenderedFrame();
                if (frame == null) continue;
                frame.Save(Path.Combine(langDir, $"win-dark-{Pages[i]}.png"));
                saved++;
            }
        }

        Console.WriteLine($"Saved {saved} screenshots to {Path.GetFullPath(outDir)}");
        return saved > 0 ? 0 : 1;
    }

    private static string DefaultOutput()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "RedControlUtility.sln"))) dir = dir.Parent;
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
