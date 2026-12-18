using System.Text.RegularExpressions;
using RedControlUtility.Services;

namespace RedControlUtility.Linux.App.Services;

public sealed record SteamGame(string Name, string AppId, string InstallDir, string LibraryRoot);

public static class SteamLibrary
{
    private static readonly string[] Skip = { "Proton", "Steam Linux Runtime", "Steamworks", "Steam Controller" };
    private static readonly string[] ExeSkip = { "unins", "crash", "redist", "vcredist", "vc_redist", "dxsetup", "setup", "launcher_helper", "dotnet", "easyanticheat" };

    public static IEnumerable<string> SteamRoots()
    {
        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        foreach (string r in new[]
        {
            Path.Combine(home, ".steam", "steam"),
            Path.Combine(home, ".local", "share", "Steam"),
            Path.Combine(home, ".var", "app", "com.valvesoftware.Steam", ".local", "share", "Steam"),
            Path.Combine(home, "snap", "steam", "common", ".local", "share", "Steam")
        })
        {
            string real = r;
            try
            {
                if (Directory.Exists(r)) real = Path.GetFullPath(new DirectoryInfo(r).ResolveLinkTarget(true)?.FullName ?? r);
            }
            catch (Exception) { }

            if (Directory.Exists(Path.Combine(real, "steamapps"))) yield return real;
        }
    }

    public static IReadOnlyList<string> Libraries()
    {
        var set = new List<string>();
        foreach (string root in SteamRoots().Distinct())
        {
            if (!set.Contains(root)) set.Add(root);
            string vdf = Path.Combine(root, "steamapps", "libraryfolders.vdf");
            try
            {
                if (!File.Exists(vdf)) continue;
                foreach (Match m in Regex.Matches(File.ReadAllText(vdf), "\"path\"\\s+\"([^\"]+)\""))
                {
                    string path = m.Groups[1].Value.Replace("\\\\", "\\");
                    if (Directory.Exists(Path.Combine(path, "steamapps")) && !set.Contains(path)) set.Add(path);
                }
            }
            catch (Exception ex)
            {
                LogService.Warn($"Steam library file: {ex.Message}");
            }
        }

        return set;
    }

    public static List<SteamGame> Games()
    {
        var games = new List<SteamGame>();
        var seen = new HashSet<string>();
        foreach (string lib in Libraries())
        {
            string apps = Path.Combine(lib, "steamapps");
            try
            {
                foreach (string file in Directory.GetFiles(apps, "appmanifest_*.acf"))
                {
                    string text = File.ReadAllText(file);
                    string? id = Field(text, "appid");
                    string? name = Field(text, "name");
                    string? dir = Field(text, "installdir");
                    if (id == null || name == null || dir == null) continue;
                    if (Skip.Any(s => name.Contains(s, StringComparison.OrdinalIgnoreCase))) continue;
                    string full = Path.Combine(apps, "common", dir);
                    if (!Directory.Exists(full) || !seen.Add(id)) continue;
                    games.Add(new SteamGame(name, id, full, lib));
                }
            }
            catch (Exception ex)
            {
                LogService.Warn($"Steam scan: {ex.Message}");
            }
        }

        return games.OrderBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    private static string? Field(string text, string key)
    {
        var m = Regex.Match(text, "\"" + key + "\"\\s+\"([^\"]*)\"", RegexOptions.IgnoreCase);
        return m.Success ? m.Groups[1].Value : null;
    }

    public static string? FindExecutable(string installDir)
    {
        try
        {
            var files = new List<FileInfo>();
            Collect(new DirectoryInfo(installDir), 0, files);
            var exes = files.Where(f => f.Extension.Equals(".exe", StringComparison.OrdinalIgnoreCase) && !ExeSkip.Any(s => f.Name.Contains(s, StringComparison.OrdinalIgnoreCase))).OrderByDescending(f => f.Length).ToList();
            if (exes.Count > 0) return exes[0].FullName;
            var native = files.Where(f => f.Extension is ".x86_64" or "" && !ExeSkip.Any(s => f.Name.Contains(s, StringComparison.OrdinalIgnoreCase)) && IsExecutable(f.FullName)).OrderByDescending(f => f.Length).ToList();
            return native.Count > 0 ? native[0].FullName : null;
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static void Collect(DirectoryInfo dir, int depth, List<FileInfo> files)
    {
        foreach (var f in dir.EnumerateFiles()) files.Add(f);
        if (depth >= 2) return;
        foreach (var d in dir.EnumerateDirectories()) Collect(d, depth + 1, files);
    }

    private static bool IsExecutable(string path)
    {
        try
        {
            return (File.GetUnixFileMode(path) & UnixFileMode.UserExecute) != 0;
        }
        catch (Exception)
        {
            return false;
        }
    }

    public static string SourceFor(string appId) => "Steam:" + appId;
}
