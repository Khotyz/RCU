using System.Runtime.InteropServices;

namespace RedControlUtility.Services;

public enum EtwFpsStatus
{
    Stopped,
    Running,
    NeedsAdmin,
    Failed
}

public sealed record FrameStats(float[] Frames, int Count, double AverageMs, double Low1Fps, double Low01Fps);

public sealed unsafe class EtwFpsService
{
    public static EtwFpsService Shared { get; } = new();

    private const string SessionName = "RCU_FrameSession";
    private const uint WNODE_FLAG_TRACED_GUID = 0x20000;
    private const uint EVENT_TRACE_REAL_TIME_MODE = 0x100;
    private const uint PROCESS_TRACE_MODE_REAL_TIME = 0x100;
    private const uint PROCESS_TRACE_MODE_EVENT_RECORD = 0x10000000;
    private const uint EVENT_TRACE_CONTROL_STOP = 1;
    private const uint EVENT_CONTROL_CODE_ENABLE_PROVIDER = 1;
    private const uint ERROR_ALREADY_EXISTS = 183;
    private const uint ERROR_ACCESS_DENIED = 5;
    private const ushort PresentStartId = 42;
    private const int PropsSize = 120;
    private const int NameOffset = 120;
    private static readonly Guid DxgiProvider = new("CA11C036-0102-4A2D-A6AD-F03CFED5D3C9");
    private static readonly IntPtr InvalidHandle = new(-1);

    [StructLayout(LayoutKind.Sequential)]
    private struct TimeZoneInfo
    {
        public int Bias;
        public fixed byte Rest[168];
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct TraceLogfileHeader
    {
        public uint BufferSize, Version, ProviderVersion, NumberOfProcessors;
        public long EndTime;
        public uint TimerResolution, MaximumFileSize, LogFileMode, BuffersWritten;
        public Guid LogInstanceGuid;
        public IntPtr LoggerName, LogFileName;
        public TimeZoneInfo TimeZone;
        public long BootTime, PerfFreq, StartTime;
        public uint ReservedFlags, BuffersLost;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct EventTrace
    {
        public ushort Size;
        public ushort FieldTypeFlags;
        public uint Version;
        public uint ThreadId, ProcessId;
        public long TimeStamp;
        public Guid Guid;
        public ulong ProcessorTime;
        public uint InstanceId, ParentInstanceId;
        public Guid ParentGuid;
        public IntPtr MofData;
        public uint MofLength, ClientContext;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct EventTraceLogfile
    {
        public IntPtr LogFileName, LoggerName;
        public long CurrentTime;
        public uint BuffersRead, ProcessTraceMode;
        public EventTrace CurrentEvent;
        public TraceLogfileHeader LogfileHeader;
        public IntPtr BufferCallback;
        public uint BufferSize, Filled, EventsLost;
        public IntPtr EventRecordCallback;
        public uint IsKernelTrace;
        public IntPtr Context;
    }

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode)] private static extern uint StartTraceW(out ulong handle, string name, IntPtr props);
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode)] private static extern uint ControlTraceW(ulong handle, string? name, IntPtr props, uint code);
    [DllImport("advapi32.dll")] private static extern uint EnableTraceEx2(ulong handle, ref Guid provider, uint control, byte level, ulong matchAny, ulong matchAll, uint timeout, IntPtr parameters);
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode)] private static extern ulong OpenTraceW(ref EventTraceLogfile logfile);
    [DllImport("advapi32.dll")] private static extern uint ProcessTrace(ulong* handles, uint count, IntPtr start, IntPtr end);
    [DllImport("advapi32.dll")] private static extern uint CloseTrace(ulong handle);
    [DllImport("kernel32.dll")] private static extern bool QueryPerformanceFrequency(out long freq);

    private sealed class Window
    {
        public int Count;
        public long First, Last;
        public long LastSeen;
        public long PrevTs;
        public float[] Ring = new float[RingSize];
        public int Head, RingCount;
    }

    public const int RingSize = 500;
    private const int MinFramesForLows = 100;

    private static readonly object Gate = new();
    private static readonly Dictionary<uint, Window> Windows = new();
    private static long _freq = 10_000_000;

    private readonly object _life = new();
    private ulong _session;
    private ulong _consumer;
    private Thread? _thread;
    private IntPtr _logfileNamePtr;

    public EtwFpsStatus Status { get; private set; } = EtwFpsStatus.Stopped;

    public bool Start()
    {
        lock (_life)
        {
            if (Status == EtwFpsStatus.Running) return true;
            if (Status == EtwFpsStatus.NeedsAdmin || Status == EtwFpsStatus.Failed) return false;
            try
            {
                QueryPerformanceFrequency(out _freq);
                if (_freq <= 0) _freq = 10_000_000;
                if (!StartSession()) return false;
                if (!OpenConsumer()) return false;
                Status = EtwFpsStatus.Running;
                return true;
            }
            catch (Exception ex)
            {
                LogService.Error($"EtwFps: {ex.Message}");
                StopInternal();
                Status = EtwFpsStatus.Failed;
                return false;
            }
        }
    }

    private IntPtr BuildProps()
    {
        int total = NameOffset + (SessionName.Length + 1) * 2 + 4;
        IntPtr p = Marshal.AllocHGlobal(total);
        new Span<byte>((void*)p, total).Clear();
        Marshal.WriteInt32(p, 0, total);
        Marshal.WriteInt32(p, 40, 1);
        Marshal.WriteInt32(p, 44, (int)WNODE_FLAG_TRACED_GUID);
        Marshal.WriteInt32(p, 48, 64);
        Marshal.WriteInt32(p, 52, 4);
        Marshal.WriteInt32(p, 56, 24);
        Marshal.WriteInt32(p, 64, (int)EVENT_TRACE_REAL_TIME_MODE);
        Marshal.WriteInt32(p, 68, 1);
        Marshal.WriteInt32(p, 116, NameOffset);
        return p;
    }

    private bool StartSession()
    {
        IntPtr props = BuildProps();
        try
        {
            uint rc = StartTraceW(out _session, SessionName, props);
            if (rc == ERROR_ALREADY_EXISTS)
            {
                ControlTraceW(0, SessionName, props, EVENT_TRACE_CONTROL_STOP);
                Marshal.FreeHGlobal(props);
                props = BuildProps();
                rc = StartTraceW(out _session, SessionName, props);
            }

            if (rc == ERROR_ACCESS_DENIED)
            {
                Status = EtwFpsStatus.NeedsAdmin;
                ProcessElevation.RequestFps();
                return false;
            }

            if (rc != 0)
            {
                LogService.Error($"EtwFps: StartTrace {rc}");
                Status = EtwFpsStatus.Failed;
                return false;
            }

            var guid = DxgiProvider;
            rc = EnableTraceEx2(_session, ref guid, EVENT_CONTROL_CODE_ENABLE_PROVIDER, 5, ulong.MaxValue, 0, 0, IntPtr.Zero);
            if (rc != 0)
            {
                LogService.Error($"EtwFps: EnableTraceEx2 {rc}");
                StopInternal();
                Status = EtwFpsStatus.Failed;
                return false;
            }

            return true;
        }
        finally
        {
            Marshal.FreeHGlobal(props);
        }
    }

    private bool OpenConsumer()
    {
        _logfileNamePtr = Marshal.StringToHGlobalUni(SessionName);
        var lf = new EventTraceLogfile
        {
            LoggerName = _logfileNamePtr,
            ProcessTraceMode = PROCESS_TRACE_MODE_REAL_TIME | PROCESS_TRACE_MODE_EVENT_RECORD,
            EventRecordCallback = (IntPtr)(delegate* unmanaged[Stdcall]<IntPtr, void>)&OnEvent
        };
        _consumer = OpenTraceW(ref lf);
        if ((IntPtr)(long)_consumer == InvalidHandle || _consumer == ulong.MaxValue || _consumer == 0)
        {
            LogService.Error("EtwFps: OpenTrace failed");
            StopInternal();
            Status = EtwFpsStatus.Failed;
            return false;
        }

        ulong consumer = _consumer;
        _thread = new Thread(() =>
        {
            try
            {
                ulong handle = consumer;
                ProcessTrace(&handle, 1, IntPtr.Zero, IntPtr.Zero);
            }
            catch
            {
            }
        })
        { IsBackground = true, Name = "RcuEtwFps" };
        _thread.Start();
        return true;
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(System.Runtime.CompilerServices.CallConvStdcall) })]
    private static void OnEvent(IntPtr record)
    {
        if (record == IntPtr.Zero) return;
        if ((ushort)Marshal.ReadInt16(record, 40) != PresentStartId) return;
        uint pid = (uint)Marshal.ReadInt32(record, 12);
        long ts = Marshal.ReadInt64(record, 16);
        lock (Gate)
        {
            if (!Windows.TryGetValue(pid, out var w))
            {
                if (Windows.Count > 64) return;
                w = new Window();
                Windows[pid] = w;
            }

            if (w.PrevTs != 0 && _freq > 0)
            {
                double ms = (ts - w.PrevTs) * 1000.0 / _freq;
                if (ms > 0 && ms < 2000)
                {
                    w.Ring[w.Head] = (float)ms;
                    w.Head = (w.Head + 1) % RingSize;
                    if (w.RingCount < RingSize) w.RingCount++;
                }
            }

            w.PrevTs = ts;
            if (w.Count == 0) w.First = ts;
            w.Last = ts;
            w.Count++;
            w.LastSeen = Environment.TickCount64;
        }
    }

    public (int Fps, double FrametimeMs)? Read(uint pid)
    {
        if (Status != EtwFpsStatus.Running || pid == 0) return null;
        lock (Gate)
        {
            long now = Environment.TickCount64;
            List<uint>? stale = null;
            foreach (var kv in Windows)
            {
                if (now - kv.Value.LastSeen > 10000) (stale ??= new()).Add(kv.Key);
            }

            if (stale != null) foreach (var k in stale) Windows.Remove(k);
            if (!Windows.TryGetValue(pid, out var w) || w.Count < 2) return null;
            double sec = (w.Last - w.First) / (double)_freq;
            int n = w.Count;
            w.Count = 0;
            if (sec <= 0) return null;
            double ft = sec * 1000.0 / (n - 1);
            return ((int)Math.Round(1000.0 / ft), ft);
        }
    }

    public FrameStats? ReadFrames(uint pid)
    {
        if (Status != EtwFpsStatus.Running || pid == 0) return null;
        float[] ordered;
        int n;
        lock (Gate)
        {
            if (!Windows.TryGetValue(pid, out var w) || w.RingCount < 2) return null;
            n = w.RingCount;
            ordered = new float[RingSize];
            for (int k = 0; k < n; k++) ordered[RingSize - n + k] = w.Ring[(w.Head - n + k + RingSize * 2) % RingSize];
        }

        double avg = 0;
        for (int k = RingSize - n; k < RingSize; k++) avg += ordered[k];
        avg /= n;
        double low1 = double.NaN, low01 = double.NaN;
        if (n >= MinFramesForLows)
        {
            var sorted = new float[n];
            Array.Copy(ordered, RingSize - n, sorted, 0, n);
            Array.Sort(sorted);
            low1 = LowFps(sorted, 0.01);
            low01 = LowFps(sorted, 0.001);
        }

        return new FrameStats(ordered, n, avg, low1, low01);
    }

    private static double LowFps(float[] ascending, double fraction)
    {
        int take = Math.Max(1, (int)Math.Ceiling(ascending.Length * fraction));
        double sum = 0;
        for (int k = 0; k < take; k++) sum += ascending[ascending.Length - 1 - k];
        double avg = sum / take;
        return avg > 0 ? 1000.0 / avg : double.NaN;
    }

    public void Stop()
    {
        lock (_life)
        {
            StopInternal();
            if (Status == EtwFpsStatus.Running) Status = EtwFpsStatus.Stopped;
        }
    }

    private void StopInternal()
    {
        try
        {
            if (_session != 0)
            {
                IntPtr props = BuildProps();
                try
                {
                    ControlTraceW(_session, null, props, EVENT_TRACE_CONTROL_STOP);
                }
                finally
                {
                    Marshal.FreeHGlobal(props);
                }
            }

            if (_consumer != 0 && _consumer != ulong.MaxValue) CloseTrace(_consumer);
            _thread?.Join(1000);
        }
        catch
        {
        }

        _session = 0;
        _consumer = 0;
        _thread = null;
        if (_logfileNamePtr != IntPtr.Zero) Marshal.FreeHGlobal(_logfileNamePtr);
        _logfileNamePtr = IntPtr.Zero;
        lock (Gate) Windows.Clear();
    }
}
