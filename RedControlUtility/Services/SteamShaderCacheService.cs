using System.Text.RegularExpressions;

namespace RedControlUtility.Services;

public static class SteamShaderCacheService
{
    private static readonly Regex Field = new("\"(?<k>appid|installdir)\"\\s+\"(?<v>[^\"]*)\"", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public static string? FindCacheDirectory(string exePath)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(exePath)) return null;
            string full = Path.GetFullPath(exePath);
            string marker = Path.DirectorySeparatorChar + "steamapps" + Path.DirectorySeparatorChar + "common" + Path.DirectorySeparatorChar;
            int idx = full.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
            if (idx < 0) return null;

            string steamApps = full.Substring(0, idx + 1 + "steamapps".Length);
            string rest = full.Substring(idx + marker.Length);
            int sep = rest.IndexOf(Path.DirectorySeparatorChar);
            string installDir = sep < 0 ? rest : rest.Substring(0, sep);
            if (installDir.Length == 0) return null;

            foreach (string manifest in Directory.EnumerateFiles(steamApps, "appmanifest_*.acf"))
            {
                string? appId = null;
                string? dir = null;
                foreach (Match m in Field.Matches(File.ReadAllText(manifest)))
                {
                    string key = m.Groups["k"].Value.ToLowerInvariant();
                    if (key == "appid" && appId == null) appId = m.Groups["v"].Value;
                    else if (key == "installdir" && dir == null) dir = m.Groups["v"].Value;
                }

                if (appId == null || dir == null) continue;
                if (!appId.All(char.IsDigit)) continue;
                if (!string.Equals(dir, installDir, StringComparison.OrdinalIgnoreCase)) continue;

                string cache = Path.Combine(steamApps, "shadercache", appId);
                return Directory.Exists(cache) ? cache : null;
            }
        }
        catch (Exception ex)
        {
            LogService.Warn($"Steam shader cache lookup: {ex.Message}");
        }

        return null;
    }

    public static long SizeBytes(string exePath)
    {
        string? dir = FindCacheDirectory(exePath);
        if (dir == null) return 0;
        long total = 0;
        try
        {
            foreach (string f in Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories))
            {
                try
                {
                    total += new FileInfo(f).Length;
                }
                catch
                {
                }
            }
        }
        catch
        {
        }

        return total;
    }

    public static (int Files, long Bytes) Clear(string exePath)
    {
        string? dir = FindCacheDirectory(exePath);
        if (dir == null) return (0, 0);
        int files = 0;
        long bytes = 0;
        try
        {
            foreach (string f in Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories))
            {
                try
                {
                    var info = new FileInfo(f);
                    long len = info.Length;
                    info.Delete();
                    files++;
                    bytes += len;
                }
                catch
                {
                }
            }
        }
        catch (Exception ex)
        {
            LogService.Warn($"Steam shader cache clear: {ex.Message}");
        }

        LogService.Info($"Steam shader cache cleared: {files} files ({dir})");
        return (files, bytes);
    }
}
