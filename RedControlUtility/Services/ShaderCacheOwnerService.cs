using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace RedControlUtility.Services;

public static class ShaderCacheOwnerService
{
    private const int ErrorMoreData = 234;

    [StructLayout(LayoutKind.Sequential)]
    private struct UniqueProcess
    {
        public int ProcessId;
        public System.Runtime.InteropServices.ComTypes.FILETIME StartTime;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct ProcessInfo
    {
        public UniqueProcess Process;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)]
        public string AppName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)]
        public string ServiceName;
        public int ApplicationType;
        public uint AppStatus;
        public uint SessionId;
        [MarshalAs(UnmanagedType.Bool)]
        public bool Restartable;
    }

    [DllImport("rstrtmgr.dll", CharSet = CharSet.Unicode)]
    private static extern int RmStartSession(out uint handle, int flags, StringBuilder key);

    [DllImport("rstrtmgr.dll", CharSet = CharSet.Unicode)]
    private static extern int RmRegisterResources(uint handle, uint files, string[] fileNames, uint apps, IntPtr applications, uint services, string[]? serviceNames);

    [DllImport("rstrtmgr.dll")]
    private static extern int RmGetList(uint handle, out uint needed, ref uint count, [In, Out] ProcessInfo[]? info, out uint reasons);

    [DllImport("rstrtmgr.dll")]
    private static extern int RmEndSession(uint handle);

    public static string NameKey(string exeName)
    {
        uint hash = 2166136261;
        foreach (byte b in Encoding.Unicode.GetBytes(exeName))
        {
            hash ^= b;
            hash *= 16777619;
        }

        return hash.ToString("x");
    }

    public static HashSet<int> HoldersOf(string path)
    {
        var result = new HashSet<int>();
        uint handle = 0;
        var key = new StringBuilder(33);
        if (RmStartSession(out handle, 0, key) != 0) return result;
        try
        {
            if (RmRegisterResources(handle, 1, new[] { path }, 0, IntPtr.Zero, 0, null) != 0) return result;
            uint needed = 0;
            uint count = 0;
            int rc = RmGetList(handle, out needed, ref count, null, out _);
            if (rc != ErrorMoreData || needed == 0) return result;
            var info = new ProcessInfo[needed];
            count = needed;
            if (RmGetList(handle, out needed, ref count, info, out _) != 0) return result;
            for (int i = 0; i < count; i++) result.Add(info[i].Process.ProcessId);
        }
        catch
        {
        }
        finally
        {
            RmEndSession(handle);
        }

        return result;
    }

    public static HashSet<string> KeysHeldBy(string exeName, HashSet<string> skip)
    {
        var keys = new HashSet<string>();
        string wanted = Path.GetFileNameWithoutExtension(exeName);
        var pids = new HashSet<int>();
        try
        {
            foreach (var p in Process.GetProcessesByName(wanted))
            {
                pids.Add(p.Id);
                p.Dispose();
            }
        }
        catch
        {
        }

        if (pids.Count == 0) return keys;
        var tested = new HashSet<string>();
        foreach (string file in ShaderCacheService.Files())
        {
            string k = ShaderCacheService.KeyOf(file);
            if (skip.Contains(k) || keys.Contains(k) || !tested.Add(k)) continue;
            foreach (int pid in HoldersOf(file))
            {
                if (!pids.Contains(pid)) continue;
                keys.Add(k);
                break;
            }
        }

        return keys;
    }
}
