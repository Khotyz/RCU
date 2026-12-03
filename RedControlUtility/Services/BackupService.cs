using System.IO.Compression;
using System.Text;

namespace RedControlUtility.Services;

public static class BackupService
{
    private const int LogDays = 7;
    private const int LogTailBytes = 256 * 1024;

    public static void Export(string zipPath)
    {
        App.SaveCurrentProfile();
        App.Settings.Save();
        if (File.Exists(zipPath)) File.Delete(zipPath);
        using var zip = ZipFile.Open(zipPath, ZipArchiveMode.Create);
        AddFile(zip, "profile.json", AppPaths.ProfileFile);
        AddFile(zip, "settings.json", AppPaths.SettingsFile);

        if (Directory.Exists(AppPaths.ThemesDir))
        {
            foreach (string file in Directory.GetFiles(AppPaths.ThemesDir, "*", SearchOption.AllDirectories))
                AddFile(zip, "themes/" + Path.GetRelativePath(AppPaths.ThemesDir, file).Replace('\\', '/'), file);
        }

        if (Directory.Exists(AppPaths.ProfilesDir))
        {
            foreach (string file in Directory.GetFiles(AppPaths.ProfilesDir, "*.json"))
                AddFile(zip, "profiles/" + Path.GetFileName(file), file);
        }

        var cutoff = DateTime.Now.AddDays(-LogDays);
        foreach (string file in Directory.GetFiles(AppPaths.LogDir))
        {
            if (File.GetLastWriteTime(file) < cutoff) continue;
            AddTail(zip, "logs/" + Path.GetFileName(file), file);
        }
    }

    public static bool IsValid(string zipPath)
    {
        try
        {
            using var zip = ZipFile.OpenRead(zipPath);
            return zip.Entries.Any(e => e.FullName == "profile.json" || e.FullName == "settings.json");
        }
        catch
        {
            return false;
        }
    }

    public static void Import(string zipPath)
    {
        using var zip = ZipFile.OpenRead(zipPath);
        string themesRoot = Path.GetFullPath(AppPaths.ThemesDir) + Path.DirectorySeparatorChar;
        foreach (var entry in zip.Entries)
        {
            if (entry.FullName.EndsWith('/') || entry.Length == 0 && entry.Name.Length == 0) continue;
            if (entry.FullName == "profile.json") Extract(entry, AppPaths.ProfileFile);
            else if (entry.FullName == "settings.json") Extract(entry, AppPaths.SettingsFile);
            else if (entry.FullName.StartsWith("profiles/", StringComparison.Ordinal) && entry.FullName.EndsWith(".json", StringComparison.Ordinal))
            {
                string name = Path.GetFileName(entry.FullName);
                if (name.Length == 0 || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) continue;
                Directory.CreateDirectory(AppPaths.ProfilesDir);
                Extract(entry, Path.Combine(AppPaths.ProfilesDir, name));
            }
            else if (entry.FullName.StartsWith("themes/", StringComparison.Ordinal))
            {
                string target = Path.GetFullPath(Path.Combine(AppPaths.ThemesDir, entry.FullName[7..]));
                if (!target.StartsWith(themesRoot, StringComparison.OrdinalIgnoreCase)) continue;
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                Extract(entry, target);
            }
        }
    }

    private static void Extract(ZipArchiveEntry entry, string target)
    {
        string temp = target + ".import";
        entry.ExtractToFile(temp, true);
        File.Move(temp, target, true);
    }

    private static void AddFile(ZipArchive zip, string name, string path)
    {
        if (!File.Exists(path)) return;
        var entry = zip.CreateEntry(name, CompressionLevel.Optimal);
        using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var output = entry.Open();
        input.CopyTo(output);
    }

    private static void AddTail(ZipArchive zip, string name, string path)
    {
        try
        {
            using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            if (input.Length > LogTailBytes) input.Seek(-LogTailBytes, SeekOrigin.End);
            using var reader = new StreamReader(input, Encoding.UTF8);
            string text = reader.ReadToEnd();
            var entry = zip.CreateEntry(name, CompressionLevel.Optimal);
            using var writer = new StreamWriter(entry.Open(), new UTF8Encoding(false));
            writer.Write(text);
        }
        catch (Exception ex)
        {
            LogService.Warn($"Backup log {name}: {ex.Message}");
        }
    }
}
