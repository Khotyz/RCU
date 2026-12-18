using RedControlUtility.Services;

namespace RedControlUtility.Linux.App.Services;

public static class Autostart
{
    private static string FilePath
    {
        get
        {
            string cfg = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME") ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config");
            return Path.Combine(cfg, "autostart", "red-control-utility.desktop");
        }
    }

    public static string ExecPath
    {
        get
        {
            string? appImage = Environment.GetEnvironmentVariable("APPIMAGE");
            if (!string.IsNullOrEmpty(appImage)) return appImage;
            return Environment.ProcessPath ?? "rcu";
        }
    }

    public static bool Set(bool enabled, bool minimized)
    {
        try
        {
            if (!enabled)
            {
                if (File.Exists(FilePath)) File.Delete(FilePath);
                return true;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            string exec = "\"" + ExecPath.Replace("\"", "\\\"") + "\"";
            string text = "[Desktop Entry]\nType=Application\nName=Red Control Utility\nExec=" + exec + "\nIcon=red-control-utility\nTerminal=false\nX-GNOME-Autostart-enabled=true\n";
            File.WriteAllText(FilePath, text);
            return true;
        }
        catch (Exception ex)
        {
            LogService.Warn($"Autostart: {ex.Message}");
            return false;
        }
    }
}
