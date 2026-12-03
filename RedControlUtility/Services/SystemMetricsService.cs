using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace RedControlUtility.Services;

public sealed class SystemSnapshot
{
    public double? CpuUsage { get; set; }
    public double? CpuClockMhz { get; set; }
    public double RamUsedGb { get; set; }
    public double RamTotalGb { get; set; }
    public double? ProcCpu { get; set; }
    public double? ProcRamMb { get; set; }
    public string Api { get; set; } = string.Empty;
}

public sealed class SystemMetricsService
{
    public static SystemMetricsService Shared { get; } = new();

    [StructLayout(LayoutKind.Sequential)] private struct FILETIME { public uint Lo, Hi; public ulong Value => ((ulong)Hi << 32) | Lo; }

    [StructLayout(LayoutKind.Sequential)]
    private struct MEMORYSTATUSEX
    {
        public uint dwLength, dwMemoryLoad;
        public ulong ullTotalPhys, ullAvailPhys, ullTotalPageFile, ullAvailPageFile, ullTotalVirtual, ullAvailVirtual, ullAvailExtendedVirtual;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PROCESS_MEMORY_COUNTERS_EX
    {
        public uint cb, PageFaultCount;
        public nuint PeakWorkingSetSize, WorkingSetSize, QuotaPeakPagedPoolUsage, QuotaPagedPoolUsage, QuotaPeakNonPagedPoolUsage, QuotaNonPagedPoolUsage, PagefileUsage, PeakPagefileUsage, PrivateUsage;
    }

    [DllImport("kernel32.dll")] private static extern bool GetSystemTimes(out FILETIME idle, out FILETIME kernel, out FILETIME user);
    [DllImport("kernel32.dll")] private static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX m);
    [DllImport("kernel32.dll")] private static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr h);
    [DllImport("kernel32.dll")] private static extern bool GetProcessTimes(IntPtr h, out FILETIME creation, out FILETIME exit, out FILETIME kernel, out FILETIME user);
    [DllImport("kernel32.dll")] private static extern bool GetExitCodeProcess(IntPtr h, out uint code);
    [DllImport("kernel32.dll")] private static extern bool K32GetProcessMemoryInfo(IntPtr h, ref PROCESS_MEMORY_COUNTERS_EX c, uint size);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern bool QueryFullProcessImageNameW(IntPtr h, uint flags, StringBuilder name, ref uint size);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("powrprof.dll")] private static extern int CallNtPowerInformation(int level, IntPtr input, uint inputLen, IntPtr output, uint outputLen);

    private const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;

    private static readonly HashSet<string> Ignored = new(StringComparer.OrdinalIgnoreCase)
    {
        "explorer", "dwm", "searchhost", "shellexperiencehost", "startmenuexperiencehost", "applicationframehost", "textinputhost", "lockapp", "systemsettings"
    };

    private readonly object _gate = new();
    private ulong _lastIdle, _lastKernel, _lastUser;
    private bool _haveCpu;
    private uint _pid;
    public uint TargetPid => _pid;
    private uint _rejected;
    private IntPtr _handle;
    private string _api = string.Empty;
    private ulong _lastProcTicks;
    private long _lastStamp;

    public void Reset()
    {
        lock (_gate)
        {
            _haveCpu = false;
            CloseProcess();
            _rejected = 0;
        }
    }

    private void CloseProcess()
    {
        if (_handle != IntPtr.Zero) CloseHandle(_handle);
        _handle = IntPtr.Zero;
        _pid = 0;
        _api = string.Empty;
        _lastProcTicks = 0;
        _lastStamp = 0;
    }

    public SystemSnapshot Sample(bool wantProcess, bool wantClock)
    {
        var s = new SystemSnapshot();
        lock (_gate)
        {
            if (GetSystemTimes(out var idle, out var kernel, out var user))
            {
                ulong i = idle.Value, k = kernel.Value, u = user.Value;
                if (_haveCpu)
                {
                    ulong dTotal = (k - _lastKernel) + (u - _lastUser);
                    ulong dIdle = i - _lastIdle;
                    if (dTotal > 0) s.CpuUsage = Math.Clamp((dTotal - dIdle) * 100.0 / dTotal, 0, 100);
                }

                _lastIdle = i;
                _lastKernel = k;
                _lastUser = u;
                _haveCpu = true;
            }

            var mem = new MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf<MEMORYSTATUSEX>() };
            if (GlobalMemoryStatusEx(ref mem))
            {
                s.RamTotalGb = mem.ullTotalPhys / 1073741824.0;
                s.RamUsedGb = (mem.ullTotalPhys - mem.ullAvailPhys) / 1073741824.0;
            }

            if (wantClock) s.CpuClockMhz = ReadClock();
            if (wantProcess) SampleProcess(s);
        }

        return s;
    }

    private static double? ReadClock()
    {
        int n = Environment.ProcessorCount;
        uint size = (uint)(n * 24);
        IntPtr buf = Marshal.AllocHGlobal((int)size);
        try
        {
            if (CallNtPowerInformation(11, IntPtr.Zero, 0, buf, size) != 0) return null;
            double sum = 0;
            for (int i = 0; i < n; i++) sum += (uint)Marshal.ReadInt32(buf, i * 24 + 8);
            return sum / n;
        }
        catch
        {
            return null;
        }
        finally
        {
            Marshal.FreeHGlobal(buf);
        }
    }

    private bool PickTarget()
    {
        IntPtr fg = GetForegroundWindow();
        if (fg == IntPtr.Zero) return _handle != IntPtr.Zero && IsAlive(_handle);
        GetWindowThreadProcessId(fg, out uint pid);
        if (pid == 0 || pid == (uint)Environment.ProcessId || pid == _rejected) return _handle != IntPtr.Zero && IsAlive(_handle);
        if (pid == _pid && _handle != IntPtr.Zero && IsAlive(_handle)) return true;

        IntPtr h = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
        if (h == IntPtr.Zero)
        {
            _rejected = pid;
            return _handle != IntPtr.Zero && IsAlive(_handle);
        }

        var sb = new StringBuilder(1024);
        uint len = (uint)sb.Capacity;
        string path = QueryFullProcessImageNameW(h, 0, sb, ref len) ? sb.ToString() : string.Empty;
        string name = Path.GetFileNameWithoutExtension(path);
        if (path.Length == 0 || Ignored.Contains(name))
        {
            CloseHandle(h);
            _rejected = pid;
            return _handle != IntPtr.Zero && IsAlive(_handle);
        }

        CloseProcess();
        _handle = h;
        _pid = pid;
        _rejected = 0;
        _api = ApiDetector.Detect(path);
        return true;
    }

    private static bool IsAlive(IntPtr h) => GetExitCodeProcess(h, out uint code) && code == 259;

    private void SampleProcess(SystemSnapshot s)
    {
        if (!PickTarget() || _handle == IntPtr.Zero) return;
        s.Api = _api;
        if (GetProcessTimes(_handle, out _, out _, out var kernel, out var user))
        {
            ulong ticks = kernel.Value + user.Value;
            long now = Stopwatch.GetTimestamp();
            if (_lastStamp != 0)
            {
                double wall = (now - _lastStamp) * 1e7 / Stopwatch.Frequency;
                if (wall > 0) s.ProcCpu = Math.Clamp((ticks - _lastProcTicks) / (wall * Environment.ProcessorCount) * 100.0, 0, 100);
            }

            _lastProcTicks = ticks;
            _lastStamp = now;
        }

        var c = new PROCESS_MEMORY_COUNTERS_EX { cb = (uint)Marshal.SizeOf<PROCESS_MEMORY_COUNTERS_EX>() };
        if (K32GetProcessMemoryInfo(_handle, ref c, c.cb)) s.ProcRamMb = (double)c.WorkingSetSize / 1048576.0;
    }
}
