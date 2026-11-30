using System.Diagnostics;
using System.Runtime;
using System.Runtime.InteropServices;

namespace RedControlUtility.Services;

public static class MemoryService
{
    [DllImport("psapi.dll")]
    private static extern bool EmptyWorkingSet(IntPtr hProcess);

    public static void TrimLight()
    {
        try
        {
            ProcessListService.ReleaseBuffer();
            GC.Collect(1, GCCollectionMode.Forced, true, false);
            GC.WaitForPendingFinalizers();
            using var p = Process.GetCurrentProcess();
            EmptyWorkingSet(p.Handle);
        }
        catch
        {
        }
    }

    public static void Trim()
    {
        try
        {
            ProcessListService.ReleaseBuffer();
            GCSettings.LargeObjectHeapCompactionMode = GCLargeObjectHeapCompactionMode.CompactOnce;
            GC.Collect(2, GCCollectionMode.Forced, true, true);
            GC.WaitForPendingFinalizers();
            GC.Collect();
            using var p = Process.GetCurrentProcess();
            EmptyWorkingSet(p.Handle);
        }
        catch
        {
        }
    }
}
