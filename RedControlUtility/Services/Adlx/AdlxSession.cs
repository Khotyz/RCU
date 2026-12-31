using RedControlUtility.Models;

namespace RedControlUtility.Services.Adlx;

public sealed partial class AdlxSession : IDisposable
{
    private static class SysSlot
    {
        public const int GetGPUs = 1;
        public const int GetDisplaysServices = 3;
        public const int Get3DSettingsServices = 7;
        public const int GetGPUTuningServices = 8;
        public const int GetPerformanceMonitoringServices = 9;
        public const int TotalSystemRAM = 10;
    }

    private static class GpuSlot
    {
        public const int VendorId = 3, AsicFamily = 4, Type = 5, IsExternal = 6, Name = 7, DriverPath = 8, PnpString = 9,
            HasDesktops = 10, TotalVram = 11, VramType = 12, BiosInfo = 13, DeviceId = 14, RevisionId = 15,
            SubSystemId = 16, SubSystemVendorId = 17, UniqueId = 18;
    }

    private readonly object _sync = new();
    private AdlxLibrary? _lib;
    private AdlxObject? _system;
    private readonly List<AdlxObject> _gpus = new();
    private readonly List<GpuInfo> _gpuInfos = new();
    private AdlxObject? _gpu;

    private AdlxObject? _perf;
    private AdlxObject? _tuning;
    private AdlxObject? _tuning1;
    private AdlxObject? _3d;
    private AdlxObject? _3d1;
    private AdlxObject? _3d2;
    private AdlxObject? _3d3;
    private AdlxObject? _displays;
    private bool _perfTracking;

    public string BackendName => _lib?.BackendName ?? string.Empty;
    public string AdlxVersion => _lib == null ? string.Empty : (string.IsNullOrEmpty(_lib.Version) ? AdlxLibrary.FormatVersion(_lib.FullVersion) : _lib.Version);
    public IReadOnlyList<GpuInfo> Gpus => _gpuInfos;
    public int SelectedIndex { get; private set; } = -1;
    public string InitReport { get; private set; } = string.Empty;

    private AdlxSession()
    {
    }

    public static AdlxSession? Open(AdlxBackendKind kind, out string report)
    {
        var log = new System.Text.StringBuilder();
        string[] attempts = kind switch
        {
            AdlxBackendKind.AmdDll => new[] { "amd", "amd-driver" },
            AdlxBackendKind.HelperDll => new[] { "helper" },
            _ => new[] { "amd", "amd-driver", "helper" }
        };

        foreach (string attempt in attempts)
        {
            AdlxLibrary? lib;
            try
            {
                lib = AdlxLibrary.OpenAttempt(attempt, log);
            }
            catch (Exception ex)
            {
                log.AppendLine(UiHelper.L("Diag.AdlxOpenEx", attempt, ex.Message));
                continue;
            }

            if (lib == null) continue;

            var session = new AdlxSession { _lib = lib };
            try
            {
                session._system = new AdlxObject(lib.System, refCounted: false);
                if (!session.EnumerateGpusInternal(log))
                {
                    log.AppendLine(UiHelper.L("Diag.AdlxNoGpu", attempt, lib.BackendName));
                    session.Dispose();
                    continue;
                }

                session.AcquireServices(log);
                report = log.ToString().Trim();
                session.InitReport = report;
                return session;
            }
            catch (Exception ex)
            {
                log.AppendLine(UiHelper.L("Diag.AdlxSessionEx", attempt, ex.Message));
                session.Dispose();
            }
        }

        report = log.ToString().Trim();
        return null;
    }

    private bool EnumerateGpusInternal(System.Text.StringBuilder log)
    {
        if (_system == null) return false;

        var hg = _system.GetInt(0, out int hgType);
        log.AppendLine($"[ADLX] GetHybridGraphicsType => {hg} (tipo {hgType})");

        var rGpus = _system.GetPtr(SysSlot.GetGPUs, out IntPtr listPtr);
        log.AppendLine($"[ADLX] GetGPUs => {rGpus} ({rGpus.Describe()}), lista=0x{listPtr.ToInt64():X}");
        if (!rGpus.Succeeded() || listPtr == IntPtr.Zero)
        {
            return false;
        }

        using var list = new AdlxObject(listPtr);
        uint count = list.ListSize();
        log.AppendLine($"[ADLX] Lista de GPUs: Size() = {count}");
        int idx = 0;
        var listed = list.ListItems(log, typedAtSlot: 11);
        log.AppendLine($"[ADLX] Items read with At(): {listed.Count}");
        foreach (var item in listed)
        {
            AdlxObject gpuObj = item.Query("IADLXGPU") ?? item;
            if (!ReferenceEquals(gpuObj, item))
            {
                item.Dispose();
            }

            _gpus.Add(gpuObj);
            _gpuInfos.Add(DescribeGpu(gpuObj, idx++));
        }

        if (_gpus.Count == 0) return false;

        int best = 0;
        for (int i = 1; i < _gpuInfos.Count; i++)
        {
            var a = _gpuInfos[i];
            var b = _gpuInfos[best];
            if ((a.IsDiscrete && !b.IsDiscrete) || (a.IsDiscrete == b.IsDiscrete && a.VramMb > b.VramMb))
            {
                best = i;
            }
        }

        SelectGpuInternal(best);
        return true;
    }

    private static GpuInfo DescribeGpu(AdlxObject g, int index)
    {
        var info = new GpuInfo { Index = index, FromAdlx = true };

        if (g.GetString(GpuSlot.Name, out string name).Succeeded() && !string.IsNullOrWhiteSpace(name)) info.Name = name.Trim();
        if (g.GetString(GpuSlot.VendorId, out string vid).Succeeded() && vid.Length > 0) info.VendorId = vid;
        if (g.GetString(GpuSlot.DeviceId, out string did).Succeeded()) info.DeviceId = did;
        if (g.GetString(GpuSlot.RevisionId, out string rid).Succeeded()) info.RevisionId = rid;
        if (g.GetString(GpuSlot.SubSystemId, out string ssid).Succeeded()) info.SubSystemId = ssid;
        if (g.GetString(GpuSlot.SubSystemVendorId, out string ssv).Succeeded()) info.SubSystemVendorId = ssv;
        if (g.GetString(GpuSlot.PnpString, out string pnp).Succeeded()) info.PnpString = pnp;
        if (g.GetString(GpuSlot.VramType, out string vt).Succeeded()) info.VramType = vt;
        if (g.GetInt(GpuSlot.UniqueId, out int uid).Succeeded()) info.UniqueId = uid;
        if (g.GetUInt(GpuSlot.TotalVram, out uint vram).Succeeded()) info.VramMb = (int)vram;
        if (g.GetInt(GpuSlot.Type, out int type).Succeeded()) info.IsDiscrete = type != 1;
        if (g.GetString3(GpuSlot.BiosInfo, out string part, out string ver, out _).Succeeded())
        {
            info.BiosPartNumber = part;
            info.BiosVersion = ver;
        }

        return info;
    }

    internal unsafe int? GetPciLocation()
    {
        lock (_sync)
        {
            if (_lib == null || _lib.AdlMapping == IntPtr.Zero || _gpu == null) return null;
            IntPtr mapping = _lib.AdlMapping;
            var vtable = *(IntPtr**)mapping;
            var getBdf = (delegate* unmanaged[Stdcall]<IntPtr, IntPtr, int*, int*, int*, AdlxResult>)vtable[2];
            int bus = -1, device = -1, function = -1;
            if (!getBdf(mapping, _gpu.Ptr, &bus, &device, &function).Succeeded()) return null;
            return bus is >= 0 and <= 255 && device is >= 0 and <= 31 && function is >= 0 and <= 7
                ? (bus << 8) | (device << 3) | function : null;
        }
    }

    public void SelectGpu(int index)
    {
        lock (_sync)
        {
            SelectGpuInternal(index);
            ReleaseServices();
            AcquireServices();
        }
    }

    private void SelectGpuInternal(int index)
    {
        if (index < 0 || index >= _gpus.Count) index = 0;
        SelectedIndex = index;
        _gpu = _gpus[index];
    }

    private void AcquireServices(System.Text.StringBuilder? log = null)
    {
        if (_system == null) return;

        _perf = GetService(SysSlot.GetPerformanceMonitoringServices);
        _tuning = GetService(SysSlot.GetGPUTuningServices);
        _3d = GetService(SysSlot.Get3DSettingsServices);
        _displays = GetService(SysSlot.GetDisplaysServices);

        _tuning1 = _tuning?.Query("IADLXGPUTuningServices1");
        _3d1 = _3d?.Query("IADLX3DSettingsServices1");
        _3d2 = _3d?.Query("IADLX3DSettingsServices2");
        _3d3 = _3d?.Query("IADLX3DSettingsServices3");

        log?.AppendLine($"[ADLX] {UiHelper.L("Diag.Services")}: perf={_perf != null} tuning={_tuning != null} (Tuning1={_tuning1 != null}) 3D={_3d != null} (S1={_3d1 != null}, S2={_3d2 != null}, S3={_3d3 != null}) displays={_displays != null}");

        if (_perf != null)
        {
            _perf.SetInt(4, 500);
            _perfTracking = _perf.Invoke(11).Succeeded();
        }
    }

    private AdlxObject? GetService(int slot)
    {
        if (_system != null && _system.GetPtr(slot, out IntPtr p).Succeeded() && p != IntPtr.Zero)
        {
            return new AdlxObject(p);
        }

        return null;
    }

    private void ReleaseServices()
    {
        if (_perf != null && _perfTracking)
        {
            try { _perf.Invoke(12); } catch { }
        }

        _perfTracking = false;
        foreach (var o in new[] { _perf, _tuning1, _tuning, _3d3, _3d2, _3d1, _3d, _displays })
        {
            o?.Dispose();
        }

        _perf = _tuning = _tuning1 = _3d = _3d1 = _3d2 = _3d3 = _displays = null;
    }

    public void Dispose()
    {
        lock (_sync)
        {
            ReleaseServices();
            foreach (var g in _gpus) g.Dispose();
            _gpus.Clear();
            _gpu = null;
            _system = null;
            _lib?.Dispose();
            _lib = null;
        }
    }

    private int _fanMaxRpm = -1;

    private int ReadFanMaxRpm()
    {
        if (_fanMaxRpm >= 0) return _fanMaxRpm;
        _fanMaxRpm = 0;
        try
        {
            if (_perf == null || _gpu == null) return 0;
            if (!_perf.GetPtrWith(21, _gpu.Ptr, out IntPtr p).Succeeded() || p == IntPtr.Zero) return 0;
            using var support = new AdlxObject(p);
            if (support.GetInt2(19, out _, out int max).Succeeded() && max is >= 500 and <= 20000) _fanMaxRpm = max;
        }
        catch (Exception ex)
        {
            LogService.Warn($"Fan speed range: {ex.Message}");
        }

        return _fanMaxRpm;
    }

    public (int? Edge, int? Hotspot) ReadTempLimits()
    {
        lock (_sync)
        {
            if (_perf == null || _gpu == null) return (null, null);
            try
            {
                if (!_perf.GetPtrWith(21, _gpu.Ptr, out IntPtr p).Succeeded() || p == IntPtr.Zero) return (null, null);
                using var support = new AdlxObject(p);
                int? edge = null, hot = null;
                if (support.GetInt2(16, out _, out int e).Succeeded() && e is >= 60 and <= 150) edge = e;
                if (support.GetInt2(17, out _, out int h).Succeeded() && h is >= 60 and <= 150) hot = h;
                return (edge, hot);
            }
            catch (Exception ex)
            {
                LogService.Warn($"Temperature limits: {ex.Message}");
                return (null, null);
            }
        }
    }

    public MetricsSnapshot ReadMetrics()
    {
        var snap = new MetricsSnapshot { Timestamp = DateTime.Now };
        lock (_sync)
        {
            if (_perf == null || _gpu == null)
            {
                snap.Error = UiHelper.L("Err.MonitorUnavailable");
                return snap;
            }

            try
            {
                if (!_perf.GetPtrWith(18, _gpu.Ptr, out IntPtr p).Succeeded() || p == IntPtr.Zero)
                {
                    snap.Error = "GetCurrentGPUMetrics failed";
                    return snap;
                }

                using var m = new AdlxObject(p);
                snap.Valid = true;

                if (m.GetDouble(4, out double usage).Succeeded() && !double.IsNaN(usage) && usage >= 0) snap.GpuUsage = Math.Min(usage, 100);
                if (m.GetInt(5, out int clk).Succeeded()) snap.GpuClockMhz = clk;
                if (m.GetInt(6, out int vclk).Succeeded()) snap.VramClockMhz = vclk;
                if (m.GetDouble(7, out double t).Succeeded()) snap.TempEdgeC = t;
                if (m.GetDouble(8, out double hs).Succeeded()) snap.TempHotspotC = hs;
                if (m.GetDouble(9, out double pw).Succeeded()) snap.PowerW = pw;
                if (m.GetDouble(10, out double bp).Succeeded()) snap.BoardPowerW = bp;
                if (m.GetInt(11, out int fan).Succeeded() && fan is >= 0 and <= 20000) snap.FanRpm = fan;
                if (m.GetInt(12, out int vram).Succeeded()) snap.VramUsedMb = vram;
                if (m.GetInt(13, out int volt).Succeeded()) snap.VoltageMv = volt;

                using var m1 = m.Query("IADLXGPUMetrics1");
                if (m1 != null && m1.GetDouble(15, out double mt).Succeeded()) snap.TempMemoryC = mt;

                using var m3 = m.Query("IADLXGPUMetrics3");
                if (m3 != null && m3.GetInt(19, out int duty).Succeeded() && duty is >= 0 and <= 100) snap.FanDutyPercent = duty;
                if (snap.FanDutyPercent == null && snap.FanRpm.HasValue)
                {
                    int max = ReadFanMaxRpm();
                    if (max > 0) snap.FanDutyPercent = Math.Clamp((int)Math.Round(snap.FanRpm.Value * 100.0 / max), 0, 100);
                }
            }
            catch (Exception ex)
            {
                snap.Valid = false;
                snap.Error = ex.Message;
            }
        }

        return snap;
    }

    public int? ReadFps()
    {
        lock (_sync)
        {
            if (_perf == null) return null;
            try
            {
                if (!_perf.GetPtr(20, out IntPtr p).Succeeded() || p == IntPtr.Zero) return null;
                using var f = new AdlxObject(p);
                return f.GetInt(4, out int fps).Succeeded() && fps >= 0 ? fps : null;
            }
            catch
            {
                return null;
            }
        }
    }

    public void SetFpsTracking(bool on)
    {
        lock (_sync)
        {
            try
            {
                _perf?.Invoke(on ? 11 : 12);
            }
            catch
            {
            }
        }
    }

    public int TotalSystemRamMb()
    {
        lock (_sync)
        {
            return _system != null && _system.GetUInt(SysSlot.TotalSystemRAM, out uint ram).Succeeded() ? (int)ram : 0;
        }
    }

    public (bool Supported, bool Enabled) ReadSam()
    {
        lock (_sync)
        {
            using var sam = GetSam();
            if (sam == null) return (false, false);
            bool supported = sam.Supported(3);
            bool enabled = supported && sam.GetBool(4, out bool e).Succeeded() && e;
            return (supported, enabled);
        }
    }

    private AdlxObject? GetSam()
    {
        if (_tuning1 == null || _gpu == null) return null;
        return _tuning1.GetPtrWith(18, _gpu.Ptr, out IntPtr p).Succeeded() && p != IntPtr.Zero ? new AdlxObject(p) : null;
    }
}
