using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace RedControlUtility.Services;

public static class PackageService
{
    private const int NoPackage = 15700;
    public const string AliasName = "rcu.exe";

    public static bool IsPackaged { get; } = Detect();

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetCurrentPackageFamilyName(ref uint length, StringBuilder? name);

    private static bool Detect()
    {
        try
        {
            uint length = 0;
            return GetCurrentPackageFamilyName(ref length, null) != NoPackage;
        }
        catch
        {
            return false;
        }
    }

    public static string? ExecutablePath
    {
        get
        {
            if (IsPackaged)
            {
                string? local = Environment.GetEnvironmentVariable("LOCALAPPDATA");
                if (!string.IsNullOrEmpty(local))
                {
                    string alias = Path.Combine(local, "Microsoft", "WindowsApps", AliasName);
                    if (File.Exists(alias)) return alias;
                }
            }

            return Environment.ProcessPath;
        }
    }

    public static bool StartedByStartupTask()
    {
        if (!IsPackaged) return false;
        try
        {
            using var self = Process.GetCurrentProcess();
            var explorer = Process.GetProcessesByName("explorer");
            try
            {
                if (explorer.Length == 0) return false;
                var logon = explorer.Min(p => p.StartTime);
                return self.StartTime - logon < TimeSpan.FromSeconds(90);
            }
            finally
            {
                foreach (var p in explorer) p.Dispose();
            }
        }
        catch
        {
            return false;
        }
    }
}
