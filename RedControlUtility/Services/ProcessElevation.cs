using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Principal;

namespace RedControlUtility.Services;

public enum TraceAccessState
{
    Ready,
    Pending,
    Needed
}

public static class ProcessElevation
{
    private const string PerfLogUsersSid = "S-1-5-32-559";

    public static event Action? Requested;
    public static event Action? FpsRequested;

    public static bool PendingSignOut { get; private set; }

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool LookupAccountSidW(string? system, byte[] sid, char[] name, ref int nameLen, char[] domain, ref int domainLen, out int use);

    public static void RequestFps()
    {
        if (!IsElevated()) FpsRequested?.Invoke();
    }

    public static TraceAccessState TraceState(bool groupAdded)
    {
        if (IsElevated() || CanTraceWithoutAdmin()) return TraceAccessState.Ready;
        return PendingSignOut || groupAdded ? TraceAccessState.Pending : TraceAccessState.Needed;
    }

    public static bool CanTraceWithoutAdmin()
    {
        try
        {
            using var identity = WindowsIdentity.GetCurrent();
            var sid = new SecurityIdentifier(PerfLogUsersSid);
            return identity.Groups?.Contains(sid) == true;
        }
        catch
        {
            return false;
        }
    }

    public static bool GrantTraceAccess()
    {
        try
        {
            var sid = new SecurityIdentifier(PerfLogUsersSid);
            var bytes = new byte[sid.BinaryLength];
            sid.GetBinaryForm(bytes, 0);
            var name = new char[256];
            var domain = new char[256];
            int nameLen = name.Length, domainLen = domain.Length;
            if (!LookupAccountSidW(null, bytes, name, ref nameLen, domain, ref domainLen, out _)) return false;
            string group = new string(name, 0, nameLen);
            using var identity = WindowsIdentity.GetCurrent();
            string user = identity.Name;
            var info = new ProcessStartInfo("net.exe")
            {
                UseShellExecute = true,
                Verb = "runas",
                WindowStyle = ProcessWindowStyle.Hidden,
                Arguments = $"localgroup \"{group}\" \"{user}\" /add"
            };
            using var p = Process.Start(info);
            if (p == null) return false;
            p.WaitForExit();
            bool ok = p.ExitCode is 0 or 2;
            if (ok) PendingSignOut = true;
            return ok;
        }
        catch (Win32Exception)
        {
            return false;
        }
        catch (Exception ex)
        {
            LogService.Error($"Trace access: {ex.Message}");
            return false;
        }
    }

    public static void SignOut()
    {
        try
        {
            Process.Start(new ProcessStartInfo("shutdown.exe", "/l") { UseShellExecute = false, CreateNoWindow = true });
        }
        catch (Exception ex)
        {
            LogService.Error($"Sign out: {ex.Message}");
        }
    }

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
