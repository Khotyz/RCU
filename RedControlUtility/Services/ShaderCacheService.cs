using System.Text;
using Microsoft.Win32;

namespace RedControlUtility.Services;

public static class ShaderCacheService
{
    private static readonly string[] AmdFolders = { "DX9Cache", "DxCache", "DxcCache", "OglpCache", "GLCache", "VkCache" };

    private static string[] Directories()
    {
        string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        string localLow = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "AppData", "LocalLow");
        var list = new List<string>();
        foreach (string root in new[] { local, localLow })
            foreach (string name in AmdFolders)
                list.Add(Path.Combine(root, "AMD", name));
        list.Add(Path.Combine(local, "D3DSCache"));
        return list.Where(Directory.Exists).ToArray();
    }

    public static IEnumerable<string> Files()
    {
        foreach (string dir in Directories())
        {
            List<string> all;
            try
            {
                all = Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories).ToList();
            }
            catch
            {
                continue;
            }

            foreach (string path in all) yield return path;
        }
    }

    public static string KeyOf(string path)
    {
        string name = Path.GetFileNameWithoutExtension(path);
        int cut = name.IndexOfAny(new[] { '.', '_' });
        return (cut > 0 ? name.Substring(0, cut) : name).ToLowerInvariant();
    }

    public static (int Files, long Bytes) DeleteWhere(Func<FileInfo, bool> match)
    {
        int files = 0;
        long bytes = 0;
        foreach (string dir in Directories())
        {
            List<string> all;
            try
            {
                all = Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories).ToList();
            }
            catch
            {
                continue;
            }

            foreach (string path in all)
            {
                try
                {
                    var info = new FileInfo(path);
                    if (!match(info)) continue;
                    long size = info.Length;
                    info.Delete();
                    files++;
                    bytes += size;
                }
                catch
                {
                }
            }
        }

        return (files, bytes);
    }

    public static long SizeWhere(Func<FileInfo, bool> match)
    {
        long total = 0;
        foreach (string path in Files())
        {
            try
            {
                var info = new FileInfo(path);
                if (match(info)) total += info.Length;
            }
            catch
            {
            }
        }

        return total;
    }

    public static long SizeBytes()
    {
        long total = 0;
        foreach (string dir in Directories())
        {
            if (!Directory.Exists(dir)) continue;
            try
            {
                foreach (string file in Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories))
                {
                    try
                    {
                        total += new FileInfo(file).Length;
                    }
                    catch
                    {
                    }
                }
            }
            catch
            {
            }
        }

        return total;
    }

    public static int ClearShaderCaches() => DeleteWhere(_ => true).Files;

    public static string DriverReport()
    {
        var sb = new StringBuilder();
        sb.AppendLine($"Cache size: {SizeBytes() / 1048576} MB in {Directories().Length} folder(s)");
        try
        {
            using var cls = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}");
            if (cls == null) return sb.ToString();
            foreach (string name in cls.GetSubKeyNames())
            {
                if (name.Length != 4 || !name.All(char.IsDigit)) continue;
                using var adapter = cls.OpenSubKey(name);
                string provider = adapter?.GetValue("ProviderName") as string ?? string.Empty;
                string desc = adapter?.GetValue("DriverDesc") as string ?? string.Empty;
                if (!provider.Contains("Advanced Micro Devices", StringComparison.OrdinalIgnoreCase) && !desc.Contains("Radeon", StringComparison.OrdinalIgnoreCase)) continue;
                sb.AppendLine($"{name}: {desc}");
                AppendCacheValues(sb, adapter!, "  ");
                using var umd = adapter!.OpenSubKey("UMD");
                if (umd != null) AppendCacheValues(sb, umd, "  UMD ");
            }
        }
        catch (Exception ex)
        {
            sb.AppendLine($"Registry: {ex.Message}");
        }

        return sb.ToString();
    }

    private static void AppendCacheValues(StringBuilder sb, RegistryKey key, string prefix)
    {
        foreach (string value in key.GetValueNames())
        {
            if (value.IndexOf("Cache", StringComparison.OrdinalIgnoreCase) < 0) continue;
            var kind = key.GetValueKind(value);
            object? data = key.GetValue(value);
            string text = data is byte[] bytes ? BitConverter.ToString(bytes).Replace('-', ' ') : data?.ToString() ?? string.Empty;
            sb.AppendLine($"{prefix}{value} ({kind}) = {text}");
        }
    }
}
