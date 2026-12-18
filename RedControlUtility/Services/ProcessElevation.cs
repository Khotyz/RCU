using System.ComponentModel;
using System.Diagnostics;
using System.Security.Principal;

namespace RedControlUtility.Services;

public static class ProcessElevation
{
    public static event Action? Requested;

    public static void Request()
    {
        if (!PackageService.IsPackaged && !IsElevated()) Requested?.Invoke();
    }

    public static bool IsElevated()
    {
        try
        {
            using var identity = WindowsIdentity.GetCurrent();
            return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
        }
        catch
        {
            return false;
        }
    }

    public static bool RestartElevated()
    {
        if (PackageService.IsPackaged) return false;
        try
        {
            string? exe = Environment.ProcessPath;
            if (string.IsNullOrEmpty(exe)) return false;
            using var p = Process.Start(new ProcessStartInfo(exe) { UseShellExecute = true, Verb = "runas", Arguments = "--restarted" });
            return p != null;
        }
        catch (Win32Exception)
        {
            return false;
        }
        catch (Exception ex)
        {
            LogService.Error($"Elevation: {ex.Message}");
            return false;
        }
    }
}
