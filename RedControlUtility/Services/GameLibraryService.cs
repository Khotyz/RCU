using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace RedControlUtility.Services;

public sealed class GameEntry
{
    public string Name { get; set; } = string.Empty;
    public string ExecutablePath { get; set; } = string.Empty;
    public string Launcher { get; set; } = string.Empty;
    public string? IconPath { get; set; }
    public string InstallDir { get; set; } = string.Empty;
}

public static class GameLibraryService
{
    private static readonly string[] IgnoredExe =
    {
        "unins", "uninst", "crash", "unitycrash", "vc_redist", "vcredist", "dxsetup", "dotnet", "directx", "setup", "installer",
        "redist", "launcher_helper", "benchmark", "ue4prereq", "easyanticheat", "eac", "battleye", "beservice", "cefsharp", "webhelper",
        "crashpad", "report", "updater", "notification_helper", "oalinst", "physx"
    };

    private static readonly string[] HeavyPenalty = { "server", "helper", "service", "handler", "agent", "subprocess", "bootstrap", "diagnos", "telemetry", "config", "editor", "benchmark" };

    private static readonly Regex VdfPath = new("\"path\"\\s+\"([^\"]+)\"", RegexOptions.IgnoreCase);

    private static readonly string[] IgnoredNames = { "steamworks", "redistributable", "steam linux runtime", "proton", "wallpaper engine", "soundtrack" };

    public static List<GameEntry> Scan()
    {
        var all = new List<GameEntry>();
        Safe(() => all.AddRange(ScanSteam()), "Steam");
        Safe(() => all.AddRange(ScanEpic()), "Epic");
        Safe(() => all.AddRange(ScanGog()), "GOG");
        Safe(() => all.AddRange(ScanBattleNet()), "Battle.net");
        Safe(() => all.AddRange(ScanEa()), "EA App");
        Safe(() => all.AddRange(ScanUbisoft()), "Ubisoft Connect");
        return all
            .Where(g => !string.IsNullOrEmpty(g.ExecutablePath) && File.Exists(g.ExecutablePath))
            .GroupBy(g => g.ExecutablePath, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.First())
            .OrderBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    private static void Safe(Action a, string what)
    {
        try { a(); }
        catch (Exception ex) { LogService.Warn($"Game scan ({what}): {ex.Message}"); }
    }

    private static IEnumerable<GameEntry> ScanSteam()
    {
        string? root = null;
        foreach (var (hive, view, key, name) in new[]
        {
            (RegistryHive.CurrentUser, RegistryView.Registry64, @"Software\Valve\Steam", "SteamPath"),
            (RegistryHive.LocalMachine, RegistryView.Registry32, @"SOFTWARE\Valve\Steam", "InstallPath"),
            (RegistryHive.LocalMachine, RegistryView.Registry64, @"SOFTWARE\Valve\Steam", "InstallPath")
        })
        {
            using var b = RegistryKey.OpenBaseKey(hive, view);
            using var k = b.OpenSubKey(key);
            if (k?.GetValue(name) is string s && Directory.Exists(s)) { root = s.Replace('/', '\\'); break; }
        }

        if (root == null) yield break;

        var libraries = new List<string> { root };
        string vdf = Path.Combine(root, "steamapps", "libraryfolders.vdf");
        if (File.Exists(vdf))
        {
            foreach (Match m in VdfPath.Matches(File.ReadAllText(vdf)))
            {
                string p = m.Groups[1].Value.Replace(@"\\", @"\");
                if (Directory.Exists(p) && !libraries.Contains(p, StringComparer.OrdinalIgnoreCase)) libraries.Add(p);
            }
        }

        foreach (string lib in libraries)
        {
            string apps = Path.Combine(lib, "steamapps");
            if (!Directory.Exists(apps)) continue;
            foreach (string acf in Directory.EnumerateFiles(apps, "appmanifest_*.acf"))
            {
                string text;
                try { text = File.ReadAllText(acf); } catch { continue; }
                string? name = VdfValue(text, "name"), dir = VdfValue(text, "installdir");
                if (string.IsNullOrEmpty(name) || string.IsNullOrEmpty(dir)) continue;
                if (IgnoredNames.Any(n => name.Contains(n, StringComparison.OrdinalIgnoreCase))) continue;
                string install = Path.Combine(apps, "common", dir);
                string? exe = FindMainExecutable(install, null, name, dir);
                if (exe != null) yield return new GameEntry { Name = name, ExecutablePath = exe, Launcher = "Steam", InstallDir = install };
            }
        }
    }

    private static IEnumerable<GameEntry> ScanEpic()
    {
        string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Epic", "EpicGamesLauncher", "Data", "Manifests");
        if (!Directory.Exists(dir)) yield break;
        foreach (string file in Directory.EnumerateFiles(dir, "*.item"))
        {
            GameEntry? entry = null;
            try
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(file));
                var r = doc.RootElement;
                if (r.TryGetProperty("AppCategories", out var cats) && cats.ValueKind == JsonValueKind.Array &&
                    !cats.EnumerateArray().Any(c => string.Equals(c.GetString(), "games", StringComparison.OrdinalIgnoreCase))) continue;
                string name = r.TryGetProperty("DisplayName", out var n) ? n.GetString() ?? string.Empty : string.Empty;
                string install = r.TryGetProperty("InstallLocation", out var i) ? i.GetString() ?? string.Empty : string.Empty;
                string launch = r.TryGetProperty("LaunchExecutable", out var l) ? l.GetString() ?? string.Empty : string.Empty;
                if (string.IsNullOrEmpty(name) || !Directory.Exists(install)) continue;
                string? exe = FindMainExecutable(install, launch, name, Path.GetFileNameWithoutExtension(launch));
                if (exe != null) entry = new GameEntry { Name = name, ExecutablePath = exe, Launcher = "Epic Games", InstallDir = install };
            }
            catch (Exception ex)
            {
                LogService.Warn($"Epic manifest '{Path.GetFileName(file)}': {ex.Message}");
            }

            if (entry != null) yield return entry;
        }
    }

    private static IEnumerable<GameEntry> ScanGog()
    {
        using var b = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry32);
        using var games = b.OpenSubKey(@"SOFTWARE\GOG.com\Games");
        if (games == null) yield break;
        foreach (string id in games.GetSubKeyNames())
        {
            using var k = games.OpenSubKey(id);
            string? name = k?.GetValue("gameName") as string;
            string? path = k?.GetValue("path") as string;
            string? exe = k?.GetValue("exe") as string;
            if (string.IsNullOrEmpty(name)) continue;
            if (string.IsNullOrEmpty(exe) || !File.Exists(exe)) exe = !string.IsNullOrEmpty(path) ? FindMainExecutable(path, null, name, null) : null;
            if (exe != null) yield return new GameEntry { Name = name, ExecutablePath = exe, Launcher = "GOG", InstallDir = path ?? string.Empty };
        }
    }

    private static readonly string[] StrictSkip = { "unins", "uninstall", "crash", "report", "helper", "service" };

    private static readonly string[] LauncherExe = { "battle.net launcher", "battle.net", "ea", "eadesktop", "eabackgroundservice", "ubisoftconnect", "uplaywebcore", "upc", "galaxyclient", "origin", "agent" };

    private static IEnumerable<GameEntry> FromRoots(IEnumerable<string> roots, string launcher)
    {
        foreach (string root in roots.Where(r => !string.IsNullOrWhiteSpace(r)).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (!Directory.Exists(root)) continue;
            string folder = Path.GetFileName(root.TrimEnd('\\', '/'));
            string? exe = FindMainExecutable(root, null, folder, folder, 1, true);
            if (exe != null) yield return new GameEntry { Name = folder, ExecutablePath = exe, Launcher = launcher, InstallDir = root };
        }
    }

    private static IEnumerable<string> SubDirs(string dir)
    {
        if (!Directory.Exists(dir)) return Array.Empty<string>();
        try { return Directory.EnumerateDirectories(dir).ToList(); }
        catch { return Array.Empty<string>(); }
    }

    private static IEnumerable<GameEntry> ScanBattleNet()
    {
        var roots = new List<string>();
        string x86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        roots.AddRange(SubDirs(Path.Combine(x86, "Battle.net", "Games")));
        foreach (var view in new[] { RegistryView.Registry32, RegistryView.Registry64 })
        {
            using var b = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view);
            using var un = b.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall");
            if (un == null) continue;
            foreach (string id in un.GetSubKeyNames())
            {
                using var k = un.OpenSubKey(id);
                if (k?.GetValue("Publisher") is string pub && pub.Contains("Blizzard", StringComparison.OrdinalIgnoreCase) &&
                    k.GetValue("InstallLocation") is string loc && loc.Length > 0 &&
                    !Path.GetFileName(loc.TrimEnd('\\', '/')).Equals("Battle.net", StringComparison.OrdinalIgnoreCase))
                    roots.Add(loc);
            }
        }

        return FromRoots(roots, "Battle.net");
    }

    private static IEnumerable<GameEntry> ScanEa()
    {
        var roots = new List<string>();
        string data = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
        roots.AddRange(SubDirs(Path.Combine(data, "EA Desktop", "Content")));
        roots.AddRange(SubDirs(Path.Combine(data, "Origin", "LocalContent")));
        foreach (var hive in new[] { RegistryHive.CurrentUser, RegistryHive.LocalMachine })
        {
            foreach (var view in new[] { RegistryView.Registry32, RegistryView.Registry64 })
            {
                using var b = RegistryKey.OpenBaseKey(hive, view);
                using var ea = b.OpenSubKey(@"Software\EA Games") ?? b.OpenSubKey(@"SOFTWARE\EA Games");
                if (ea == null) continue;
                foreach (string id in ea.GetSubKeyNames())
                {
                    using var k = ea.OpenSubKey(id);
                    if (k?.GetValue("Install Dir") is string dir) roots.Add(dir);
                }
            }
        }

        return FromRoots(roots, "EA App");
    }

    private static IEnumerable<GameEntry> ScanUbisoft()
    {
        var roots = new List<string>();
        foreach (var view in new[] { RegistryView.Registry32, RegistryView.Registry64 })
        {
            using var b = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view);
            using var installs = b.OpenSubKey(@"SOFTWARE\Ubisoft\Launcher\Installs");
            if (installs == null) continue;
            foreach (string id in installs.GetSubKeyNames())
            {
                using var k = installs.OpenSubKey(id);
                if (k?.GetValue("InstallDir") is string dir) roots.Add(dir.Replace('/', '\\'));
            }
        }

        string x86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        roots.AddRange(SubDirs(Path.Combine(x86, "Ubisoft", "Ubisoft Game Launcher", "games")));
        return FromRoots(roots, "Ubisoft Connect");
    }

    private static string Normalize(string? text) => new string((text ?? string.Empty).Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant();

    private static string? FindMainExecutable(string root, string? launchRelative, string? gameName, string? folderName, int maxDepth = 4, bool strict = false)
    {
        if (!Directory.Exists(root)) return null;
        string launchPath = string.IsNullOrEmpty(launchRelative) ? string.Empty : Path.GetFullPath(Path.Combine(root, launchRelative));
        string[] hints = new[] { Normalize(gameName), Normalize(folderName) }.Where(h => h.Length >= 3).Distinct().ToArray();
        var options = new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = maxDepth, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint };
        string? bestPath = null;
        double bestScore = double.MinValue;
        foreach (string f in Directory.EnumerateFiles(root, "*.exe", options))
        {
            string stem = Path.GetFileNameWithoutExtension(f);
            if (IgnoredExe.Any(i => stem.Contains(i, StringComparison.OrdinalIgnoreCase))) continue;
            string norm = Normalize(stem);
            if (strict && (StrictSkip.Any(i => stem.Contains(i, StringComparison.OrdinalIgnoreCase)) || LauncherExe.Contains(stem.ToLowerInvariant()))) continue;
            double score = 0;
            foreach (string h in hints)
            {
                if (norm == h) score = Math.Max(score, 1500);
                else if (norm.Length >= 4 && (norm.Contains(h) || h.Contains(norm))) score = Math.Max(score, 900);
            }

            if (norm.EndsWith("shipping", StringComparison.Ordinal)) score += score >= 900 ? 800 : 100;
            if (launchPath.Length > 0 && string.Equals(Path.GetFullPath(f), launchPath, StringComparison.OrdinalIgnoreCase)) score += 100;
            if (norm.Contains("launcher")) score -= 400;
            if (HeavyPenalty.Any(w => norm.Contains(w))) score -= 800;
            long length = 0;
            try
            {
                length = new FileInfo(f).Length;
            }
            catch
            {
            }

            score += Math.Log10(length + 1) * 40;
            int depth = Path.GetRelativePath(root, f).Count(c => c == Path.DirectorySeparatorChar);
            score -= depth * 15;
            if (score > bestScore)
            {
                bestScore = score;
                bestPath = f;
            }
        }

        return bestPath;
    }

    private static string? VdfValue(string text, string key)
    {
        var m = Regex.Match(text, "\"" + Regex.Escape(key) + "\"\\s+\"([^\"]*)\"", RegexOptions.IgnoreCase);
        return m.Success ? m.Groups[1].Value : null;
    }

}
