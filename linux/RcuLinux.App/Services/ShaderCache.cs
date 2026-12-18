using RedControlUtility.Services;

namespace RedControlUtility.Linux.App.Services;

public static class ShaderCache
{
    public static IEnumerable<string> GlobalDirs()
    {
        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        string cache = Environment.GetEnvironmentVariable("XDG_CACHE_HOME") ?? Path.Combine(home, ".cache");
        yield return Path.Combine(cache, "mesa_shader_cache");
        yield return Path.Combine(cache, "mesa_shader_cache_db");
        yield return Path.Combine(cache, "radv_builtin_shaders");
    }

    public static IEnumerable<string> GameDirs(string source)
    {
        if (!source.StartsWith("Steam:", StringComparison.Ordinal)) yield break;
        string id = source[6..];
        foreach (string lib in SteamLibrary.Libraries())
        {
            yield return Path.Combine(lib, "steamapps", "shadercache", id);
        }
    }

    public static (int Files, long Bytes) Measure(IEnumerable<string> dirs)
    {
        int files = 0;
        long bytes = 0;
        foreach (string d in dirs)
        {
            try
            {
                if (!Directory.Exists(d)) continue;
                foreach (var f in new DirectoryInfo(d).EnumerateFiles("*", SearchOption.AllDirectories))
                {
                    files++;
                    bytes += f.Length;
                }
            }
            catch (Exception) { }
        }

        return (files, bytes);
    }

    public static (int Files, long Bytes) Clear(IEnumerable<string> dirs)
    {
        int files = 0;
        long bytes = 0;
        foreach (string d in dirs)
        {
            try
            {
                if (!Directory.Exists(d)) continue;
                foreach (var f in new DirectoryInfo(d).EnumerateFiles("*", SearchOption.AllDirectories))
                {
                    try
                    {
                        long len = f.Length;
                        f.Delete();
                        files++;
                        bytes += len;
                    }
                    catch (Exception) { }
                }
            }
            catch (Exception ex)
            {
                LogService.Warn($"Shader cache: {ex.Message}");
            }
        }

        return (files, bytes);
    }

    public static string Size(long bytes) => bytes switch
    {
        >= 1L << 30 => $"{bytes / (double)(1L << 30):0.0} GB",
        >= 1L << 20 => $"{bytes / (double)(1L << 20):0.0} MB",
        >= 1L << 10 => $"{bytes / (double)(1L << 10):0.0} KB",
        _ => $"{bytes} B"
    };
}
