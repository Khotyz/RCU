using System.Runtime.InteropServices;
using System.Text;

namespace RedControlUtility.Services;

public sealed unsafe class GpuLoadService : IDisposable
{
    private const uint AmdVendor = 0x1002;
    private const int Threads = 256;
    private const int Groups = 4096;
    private const int Elements = Threads * Groups;
    private const string Shader =
        "RWStructuredBuffer<float> o : register(u0);\n" +
        "[numthreads(256,1,1)]\n" +
        "void main(uint3 id : SV_DispatchThreadID)\n" +
        "{\n" +
        "  float x = id.x * 0.001f + 1.0f;\n" +
        "  [loop] for (int i = 0; i < 1536; i++)\n" +
        "  {\n" +
        "    x = sin(x) * cos(x) + sqrt(abs(x)) + 1.0001f;\n" +
        "    x = mad(x, 1.0001f, 0.5f);\n" +
        "  }\n" +
        "  o[id.x] = x;\n" +
        "}\n";

    [DllImport("d3d11.dll")]
    private static extern int D3D11CreateDevice(IntPtr adapter, uint driverType, IntPtr software, uint flags, IntPtr levels, uint levelCount, uint sdkVersion, out IntPtr device, out int level, out IntPtr context);

    [DllImport("dxgi.dll")]
    private static extern int CreateDXGIFactory1(ref Guid riid, out IntPtr factory);

    [DllImport("d3dcompiler_47.dll")]
    private static extern int D3DCompile(byte* src, nuint size, byte* name, IntPtr defines, IntPtr include, byte* entry, byte* target, uint flags1, uint flags2, out IntPtr code, out IntPtr errors);

    private IntPtr _device, _context, _shader, _buffer, _uav, _query;
    private Thread? _thread;
    private volatile bool _stop;
    private volatile int _duty;

    public bool Running => _thread is { IsAlive: true };
    public string Error { get; private set; } = string.Empty;

    private static IntPtr* Table(IntPtr obj) => *(IntPtr**)obj;

    private static void Release(ref IntPtr obj)
    {
        if (obj == IntPtr.Zero) return;
        ((delegate* unmanaged[Stdcall]<IntPtr, uint>)Table(obj)[2])(obj);
        obj = IntPtr.Zero;
    }

    public bool Start(int dutyPercent)
    {
        _duty = Math.Clamp(dutyPercent, 5, 100);
        if (Running) return true;
        Error = string.Empty;
        try
        {
            if (!Init()) return false;
        }
        catch (Exception ex)
        {
            Error = ex.Message;
            Cleanup();
            return false;
        }

        _stop = false;
        _thread = new Thread(Loop) { IsBackground = true, Name = "RcuGpuLoad", Priority = ThreadPriority.BelowNormal };
        _thread.Start();
        return true;
    }

    public void SetDuty(int dutyPercent) => _duty = Math.Clamp(dutyPercent, 5, 100);

    public void Stop()
    {
        _stop = true;
        var t = _thread;
        _thread = null;
        try { if (t != null && !t.Join(6000)) return; } catch { }
        Cleanup();
    }

    private bool Init()
    {
        IntPtr adapter = FindAmdAdapter();
        if (adapter == IntPtr.Zero)
        {
            Error = "No AMD adapter found";
            return false;
        }

        try
        {
            int hr = D3D11CreateDevice(adapter, 0, IntPtr.Zero, 0, IntPtr.Zero, 0, 7, out _device, out _, out _context);
            if (hr < 0 || _device == IntPtr.Zero || _context == IntPtr.Zero)
            {
                Error = $"D3D11CreateDevice 0x{hr:X8}";
                return false;
            }
        }
        finally
        {
            IntPtr a = adapter;
            Release(ref a);
        }

        byte[] bytecode = Compile();
        if (bytecode.Length == 0) return false;

        fixed (byte* pc = bytecode)
        {
            int hr = ((delegate* unmanaged[Stdcall]<IntPtr, byte*, nuint, IntPtr, out IntPtr, int>)Table(_device)[18])(_device, pc, (nuint)bytecode.Length, IntPtr.Zero, out _shader);
            if (hr < 0)
            {
                Error = $"CreateComputeShader 0x{hr:X8}";
                return false;
            }
        }

        uint* bufferDesc = stackalloc uint[6];
        bufferDesc[0] = Elements * 4;
        bufferDesc[1] = 0;
        bufferDesc[2] = 0x80;
        bufferDesc[3] = 0;
        bufferDesc[4] = 0x40;
        bufferDesc[5] = 4;
        int hrb = ((delegate* unmanaged[Stdcall]<IntPtr, uint*, IntPtr, out IntPtr, int>)Table(_device)[3])(_device, bufferDesc, IntPtr.Zero, out _buffer);
        if (hrb < 0)
        {
            Error = $"CreateBuffer 0x{hrb:X8}";
            return false;
        }

        uint* uavDesc = stackalloc uint[5];
        uavDesc[0] = 0;
        uavDesc[1] = 1;
        uavDesc[2] = 0;
        uavDesc[3] = Elements;
        uavDesc[4] = 0;
        int hru = ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, uint*, out IntPtr, int>)Table(_device)[8])(_device, _buffer, uavDesc, out _uav);
        if (hru < 0)
        {
            Error = $"CreateUnorderedAccessView 0x{hru:X8}";
            return false;
        }

        uint* queryDesc = stackalloc uint[2];
        queryDesc[0] = 1;
        queryDesc[1] = 0;
        int hrq = ((delegate* unmanaged[Stdcall]<IntPtr, uint*, out IntPtr, int>)Table(_device)[24])(_device, queryDesc, out _query);
        if (hrq < 0)
        {
            Error = $"CreateQuery 0x{hrq:X8}";
            return false;
        }

        return true;
    }

    private static IntPtr FindAmdAdapter()
    {
        Guid iid = new("770AAE78-F26F-4DBA-A829-253C83D1B387");
        if (CreateDXGIFactory1(ref iid, out IntPtr factory) < 0 || factory == IntPtr.Zero) return IntPtr.Zero;
        IntPtr best = IntPtr.Zero;
        ulong bestMem = 0;
        try
        {
            for (uint i = 0; i < 16; i++)
            {
                int hr = ((delegate* unmanaged[Stdcall]<IntPtr, uint, out IntPtr, int>)Table(factory)[12])(factory, i, out IntPtr adapter);
                if (hr < 0 || adapter == IntPtr.Zero) break;
                byte* desc = stackalloc byte[320];
                new Span<byte>(desc, 320).Clear();
                int dh = ((delegate* unmanaged[Stdcall]<IntPtr, byte*, int>)Table(adapter)[10])(adapter, desc);
                uint vendor = dh >= 0 ? *(uint*)(desc + 256) : 0;
                ulong mem = dh >= 0 ? *(ulong*)(desc + 272) : 0;
                if (vendor == AmdVendor && mem >= bestMem)
                {
                    IntPtr old = best;
                    Release(ref old);
                    best = adapter;
                    bestMem = mem;
                }
                else
                {
                    IntPtr a = adapter;
                    Release(ref a);
                }
            }
        }
        finally
        {
            Release(ref factory);
        }

        return best;
    }

    private byte[] Compile()
    {
        byte[] src = Encoding.ASCII.GetBytes(Shader);
        byte[] entry = Encoding.ASCII.GetBytes("main\0");
        byte[] target = Encoding.ASCII.GetBytes("cs_5_0\0");
        IntPtr code, errors;
        int hr;
        fixed (byte* ps = src)
        fixed (byte* pe = entry)
        fixed (byte* pt = target)
            hr = D3DCompile(ps, (nuint)src.Length, null, IntPtr.Zero, IntPtr.Zero, pe, pt, 0, 0, out code, out errors);
        Release(ref errors);
        if (hr < 0 || code == IntPtr.Zero)
        {
            Error = $"D3DCompile 0x{hr:X8}";
            return Array.Empty<byte>();
        }

        try
        {
            IntPtr data = ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr>)Table(code)[3])(code);
            nuint size = ((delegate* unmanaged[Stdcall]<IntPtr, nuint>)Table(code)[4])(code);
            var bytes = new byte[(int)size];
            Marshal.Copy(data, bytes, 0, bytes.Length);
            return bytes;
        }
        finally
        {
            Release(ref code);
        }
    }

    private void Loop()
    {
        try
        {
            IntPtr* uavs = stackalloc IntPtr[1];
            uavs[0] = _uav;
            uint initial = 0xFFFFFFFF;
            ((delegate* unmanaged[Stdcall]<IntPtr, uint, uint, IntPtr*, uint*, void>)Table(_context)[68])(_context, 0, 1, uavs, &initial);
            ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, IntPtr, uint, void>)Table(_context)[69])(_context, _shader, IntPtr.Zero, 0);

            var clock = System.Diagnostics.Stopwatch.StartNew();
            while (!_stop)
            {
                long begin = clock.ElapsedMilliseconds;
                ((delegate* unmanaged[Stdcall]<IntPtr, uint, uint, uint, void>)Table(_context)[41])(_context, Groups, 1, 1);
                ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, void>)Table(_context)[28])(_context, _query);
                ((delegate* unmanaged[Stdcall]<IntPtr, void>)Table(_context)[111])(_context);

                int spins = 0;
                while (!_stop)
                {
                    int hr = ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, IntPtr, uint, uint, int>)Table(_context)[29])(_context, _query, IntPtr.Zero, 0, 0);
                    if (hr == 0) break;
                    if (hr < 0) throw new InvalidOperationException($"GetData 0x{hr:X8}");
                    Thread.Sleep(1);
                    if (++spins > 5000) throw new TimeoutException("GPU did not finish a dispatch in 5 seconds");
                }

                int duty = _duty;
                if (duty < 100)
                {
                    long busy = Math.Max(1, clock.ElapsedMilliseconds - begin);
                    long idle = busy * (100 - duty) / duty;
                    if (idle > 0) Thread.Sleep((int)Math.Min(idle, 500));
                }
            }
        }
        catch (Exception ex)
        {
            Error = ex.Message;
            LogService.Warn($"GPU load stopped: {ex.Message}");
        }
    }

    private void Cleanup()
    {
        Release(ref _query);
        Release(ref _uav);
        Release(ref _buffer);
        Release(ref _shader);
        if (_context != IntPtr.Zero)
        {
            try { ((delegate* unmanaged[Stdcall]<IntPtr, void>)Table(_context)[110])(_context); } catch { }
        }

        Release(ref _context);
        Release(ref _device);
    }

    public void Dispose() => Stop();
}
