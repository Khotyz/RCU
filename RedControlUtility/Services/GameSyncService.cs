using Microsoft.UI.Dispatching;
using RedControlUtility.Models;

namespace RedControlUtility.Services;

public static class GameSyncService
{
    private static readonly string[] Launchers = { "Steam", "Epic Games", "GOG", "Battle.net", "EA App", "Ubisoft Connect" };
    private static int _running;

    public static event Action<int, int, int>? Completed;

    public static void Run(DispatcherQueue dispatcher)
    {
        if (Interlocked.Exchange(ref _running, 1) == 1) return;
        _ = Task.Run(() =>
        {
            try
            {
                var found = GameLibraryService.Scan();
                dispatcher.TryEnqueue(() => Apply(found));
            }
            catch (Exception ex)
            {
                LogService.Warn($"Game sync: {ex.Message}");
                Interlocked.Exchange(ref _running, 0);
            }
        });
    }

    private static bool Managed(AppProfile app) => Launchers.Contains(app.Source, StringComparer.OrdinalIgnoreCase);

    private static void Apply(List<GameEntry> found)
    {
        try
        {
            var apps = App.CurrentProfile.Apps;
            var ignored = App.Settings.Current.GameSyncIgnored;
            int added = 0, removed = 0, fixedCount = 0;
            if (found.Count > 0)
            {
                foreach (var app in apps.Where(Managed).ToList())
                {
                    var match = found.FirstOrDefault(g => string.Equals(g.Name, app.Name, StringComparison.OrdinalIgnoreCase) && string.Equals(g.Launcher, app.Source, StringComparison.OrdinalIgnoreCase));
                    bool exists = File.Exists(app.ExecutablePath);
                    if (match != null && !string.Equals(match.ExecutablePath, app.ExecutablePath, StringComparison.OrdinalIgnoreCase)
                        && !apps.Any(a => string.Equals(a.ExecutablePath, match.ExecutablePath, StringComparison.OrdinalIgnoreCase))
                        && (!exists || InsideInstall(app.ExecutablePath, match.InstallDir)))
                    {
                        LogService.Info($"Game sync: '{app.Name}' executable corrected to {match.ExecutablePath}");
                        app.ExecutablePath = match.ExecutablePath;
                        app.IconBase64 = string.Empty;
                        fixedCount++;
                    }
                    else if (!exists && match == null && DriveAvailable(app.ExecutablePath))
                    {
                        LogService.Info($"Game sync: '{app.Name}' removed, executable no longer exists");
                        apps.Remove(app);
                        removed++;
                    }
                }

                foreach (var g in found)
                {
                    if (apps.Any(a => string.Equals(a.ExecutablePath, g.ExecutablePath, StringComparison.OrdinalIgnoreCase))) continue;
                    if (ignored.Contains(g.ExecutablePath, StringComparer.OrdinalIgnoreCase)) continue;
                    apps.Add(new AppProfile { Name = g.Name, ExecutablePath = g.ExecutablePath, Source = g.Launcher, UseGlobal = true });
                    added++;
                }
            }

            if (added + removed + fixedCount > 0)
            {
                App.SaveCurrentProfile();
                App.RestartEngine();
                LogService.Info($"Game sync: {added} added, {removed} removed, {fixedCount} corrected");
            }

            Completed?.Invoke(added, removed, fixedCount);
        }
        catch (Exception ex)
        {
            LogService.Warn($"Game sync: {ex.Message}");
        }
        finally
        {
            Interlocked.Exchange(ref _running, 0);
        }
    }

    private static bool InsideInstall(string exe, string installDir)
    {
        if (string.IsNullOrEmpty(installDir)) return false;
        string dir = installDir.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        return exe.StartsWith(dir, StringComparison.OrdinalIgnoreCase);
    }

    private static bool DriveAvailable(string path)
    {
        try
        {
            string? root = Path.GetPathRoot(path);
            return !string.IsNullOrEmpty(root) && Directory.Exists(root);
        }
        catch
        {
            return false;
        }
    }
}
