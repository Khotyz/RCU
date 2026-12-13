namespace RedControlUtility.Services;

public static class AppPaths
{
    public const string AppName = "RedControlUtility";
    public const string PortableMarker = "portable.txt";

    public static bool IsPortable { get; } = DetectPortable();

    private static string ExeDir => Path.GetDirectoryName(Environment.ProcessPath) ?? AppContext.BaseDirectory;

    public static string DataDir { get; } = Ensure(IsPortable
        ? Path.Combine(ExeDir, "data")
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), AppName));

    public static string LocalDir { get; } = Ensure(IsPortable
        ? Path.Combine(ExeDir, "data", "local")
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), AppName));

    public static string LogDir { get; } = Ensure(Path.Combine(LocalDir, "logs"));

    public static string SettingsFile => Path.Combine(DataDir, "settings.json");
    public static string ProfileFile => Path.Combine(DataDir, "profile.json");
    public static string PendingFlag => Path.Combine(DataDir, "tuning.pending");
    public static string BaselineFile => Path.Combine(DataDir, "driver-baseline.json");
    public static string ProfilesDir => Path.Combine(DataDir, "profiles");
    public static string ThemesDir => Path.Combine(DataDir, "themes");
    public static string UvTestFile => Path.Combine(LocalDir, "uvtest.json");
    public static string DriverCheckFile => Path.Combine(LocalDir, "driver-check.json");
    public static string ShaderSessionsFile => Path.Combine(LocalDir, "shader-sessions.json");
    public static string FsrCacheFile => Path.Combine(LocalDir, "fsr-games.json");
    public static string ShaderKeysFile => Path.Combine(LocalDir, "shader-keys.json");
    public static string AppliesLog => Path.Combine(LocalDir, "applies.log");

    private static bool DetectPortable()
    {
        try
        {
            return File.Exists(Path.Combine(Path.GetDirectoryName(Environment.ProcessPath) ?? AppContext.BaseDirectory, PortableMarker));
        }
        catch
        {
            return false;
        }
    }

    private static string Ensure(string path)
    {
        try
        {
            Directory.CreateDirectory(path);
        }
        catch
        {
        }

        return path;
    }
}
