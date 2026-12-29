using System.Globalization;
using System.Text.RegularExpressions;
using RedControlUtility.Models;
using RedControlUtility.Services;
using RedControlUtility.Services.Adlx;

namespace RedControlUtility.Linux;

public sealed class AmdGpu
{
    public const string SclkSection = "OD_SCLK";
    public const string MclkSection = "OD_MCLK";
    public const string OffsetSection = "OD_VDDGFX_OFFSET";

    private readonly string _drmRoot;

    private AmdGpu(string drmRoot, string card, string devicePath, string? hwmonPath, GpuInfo info)
    {
        _drmRoot = drmRoot;
        Card = card;
        DevicePath = devicePath;
        HwmonPath = hwmonPath;
        Info = info;
    }

    public string Card { get; }
    public string DevicePath { get; }
    public string? HwmonPath { get; }
    public GpuInfo Info { get; }

    public bool IsGcnTable => OdTable.Parse(Sysfs.Read(OdFile)).IsGcn;

    public string OdFile => Path.Combine(DevicePath, "pp_od_clk_voltage");
    public string ProfileFile => Path.Combine(DevicePath, "pp_power_profile_mode");

    public List<(int Index, string Name, bool Current)> ReadPowerProfiles()
    {
        var list = new List<(int, string, bool)>();
        string? text = Sysfs.Read(ProfileFile);
        if (string.IsNullOrWhiteSpace(text)) return list;
        foreach (Match m in Regex.Matches(text, @"^\s*(\d+)\s+([A-Za-z0-9_]+)\s*(\*)?", RegexOptions.Multiline))
        {
            string name = m.Groups[2].Value;
            if (name.Equals("CUSTOM", StringComparison.OrdinalIgnoreCase)) continue;
            list.Add((int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture), name, m.Groups[3].Success));
        }

        return list;
    }

    public string LevelFile => Path.Combine(DevicePath, "power_dpm_force_performance_level");

    public string? FanCurveFile => Sysfs.FirstExisting(Path.Combine(DevicePath, "gpu_od", "fan_ctrl", "fan_curve"), Path.Combine(DevicePath, "fan_curve"));
    public string? ZeroRpmFile => Sysfs.FirstExisting(Path.Combine(DevicePath, "gpu_od", "fan_ctrl", "fan_zero_rpm_enable"), Path.Combine(DevicePath, "fan_zero_rpm_enable"));

    public string? Hwmon(string name) => HwmonPath == null ? null : Path.Combine(HwmonPath, name);

    public static IReadOnlyList<AmdGpu> Discover(string? drmRoot = null)
    {
        drmRoot ??= Environment.GetEnvironmentVariable("RCU_DRM_ROOT") ?? "/sys/class/drm";
        var list = new List<AmdGpu>();
        try
        {
            if (!Directory.Exists(drmRoot)) return list;
            foreach (string dir in Directory.GetDirectories(drmRoot, "card*").OrderBy(p => p, StringComparer.Ordinal))
            {
                string card = Path.GetFileName(dir);
                if (!Regex.IsMatch(card, @"^card\d+$")) continue;
                string device = Path.Combine(dir, "device");
                if (!string.Equals(Sysfs.Read(Path.Combine(device, "vendor")), "0x1002", StringComparison.OrdinalIgnoreCase)) continue;
                if (!UsesAmdgpu(device)) continue;
                string? hwmon = Sysfs.FirstDirectory(Path.Combine(device, "hwmon"), "hwmon*");
                list.Add(new AmdGpu(drmRoot, card, device, hwmon, BuildInfo(device, list.Count)));
            }
        }
        catch (Exception ex)
        {
            LogService.Warn($"GPU discovery: {ex.Message}");
        }

        return list;
    }

    private static bool UsesAmdgpu(string device)
    {
        if (Environment.GetEnvironmentVariable("RCU_DEMO") == "1") return true;
        try
        {
            var link = new DirectoryInfo(Path.Combine(device, "driver")).ResolveLinkTarget(true);
            return link != null && link.Name.Equals("amdgpu", StringComparison.Ordinal);
        }
        catch
        {
            return false;
        }
    }

    private static string Hex(string? text) => (text ?? string.Empty).Replace("0x", string.Empty, StringComparison.OrdinalIgnoreCase).Trim().ToUpperInvariant();

    private static GpuInfo BuildInfo(string device, int index)
    {
        string id = Hex(Sysfs.Read(Path.Combine(device, "device")));
        var (arch, chip) = GpuArchitectureDetector.Detect(id, null, null);
        string rev = Hex(Sysfs.Read(Path.Combine(device, "revision")));
        string? pretty = AmdGpuIds.Lookup(id, rev) ?? PciIds.Lookup("1002", id);
        long vram = Sysfs.ReadLong(Path.Combine(device, "mem_info_vram_total")) ?? 0;
        var info = new GpuInfo
        {
            Index = index,
            VendorId = "1002",
            DeviceId = id,
            RevisionId = Hex(Sysfs.Read(Path.Combine(device, "revision"))),
            SubSystemId = Hex(Sysfs.Read(Path.Combine(device, "subsystem_device"))),
            SubSystemVendorId = Hex(Sysfs.Read(Path.Combine(device, "subsystem_vendor"))),
            Architecture = arch,
            ChipName = chip,
            VramMb = (int)(vram / 1048576),
            IsDiscrete = vram >= 1L << 30,
            DriverVersion = Sysfs.Read("/proc/version")?.Split(' ').ElementAtOrDefault(2) ?? string.Empty,
            BiosVersion = Sysfs.Read(Path.Combine(device, "vbios_version")) ?? string.Empty,
            BiosPartNumber = Sysfs.Read(Path.Combine(device, "vbios_part_number")) ?? string.Empty,
            PnpString = Sysfs.Read(Path.Combine(device, "uevent"))?.Split('\n').FirstOrDefault(l => l.StartsWith("PCI_SLOT_NAME=", StringComparison.Ordinal))?.Substring(14) ?? string.Empty
        };
        info.Name = pretty ?? (string.IsNullOrEmpty(chip) ? "AMD Radeon GPU" : "AMD Radeon " + Regex.Replace(chip, @"\s+(Rdna|Gcn|Rdna\d|Gcn\d)\s*\d*$", string.Empty, RegexOptions.IgnoreCase));
        return info;
    }

    public MetricsSnapshot ReadMetrics()
    {
        var m = new MetricsSnapshot { Timestamp = DateTime.Now };
        try
        {
            m.GpuUsage = Sysfs.ReadLong(Path.Combine(DevicePath, "gpu_busy_percent"));
            long? used = Sysfs.ReadLong(Path.Combine(DevicePath, "mem_info_vram_used"));
            if (used != null) m.VramUsedMb = (int)(used.Value / 1048576);

            if (HwmonPath != null)
            {
                long? core = Sysfs.ReadLong(Hwmon("freq1_input")!);
                if (core != null) m.GpuClockMhz = (int)(core.Value / 1000000);
                long? mem = Sysfs.ReadLong(Hwmon("freq2_input")!);
                if (mem != null) m.VramClockMhz = (int)(mem.Value / 1000000);

                for (int i = 1; i <= 3; i++)
                {
                    long? t = Sysfs.ReadLong(Hwmon($"temp{i}_input")!);
                    if (t == null) continue;
                    string label = (Sysfs.Read(Hwmon($"temp{i}_label")!) ?? string.Empty).ToLowerInvariant();
                    double c = t.Value / 1000.0;
                    long? crit = Sysfs.ReadLong(Hwmon($"temp{i}_crit")!);
                    double? limit = crit != null && crit.Value >= 60000 && crit.Value <= 150000 ? crit.Value / 1000.0 : null;
                    if (label.Contains("junction") || label.Contains("hotspot") || (label.Length == 0 && i == 2))
                    {
                        m.TempHotspotC = c;
                        m.TempHotspotLimitC = limit;
                    }
                    else if (label.Contains("mem") || (label.Length == 0 && i == 3))
                    {
                        m.TempMemoryC = c;
                        m.TempMemoryLimitC = limit;
                    }
                    else if (m.TempEdgeC == null)
                    {
                        m.TempEdgeC = c;
                        m.TempEdgeLimitC = limit;
                    }
                }

                long? power = Sysfs.ReadLong(Hwmon("power1_average")!) ?? Sysfs.ReadLong(Hwmon("power1_input")!);
                if (power != null) m.PowerW = power.Value / 1000000.0;

                long? rpm = Sysfs.ReadLong(Hwmon("fan1_input")!);
                if (rpm != null) m.FanRpm = (int)rpm.Value;

                long? pwm = Sysfs.ReadLong(Hwmon("pwm1")!);
                long pwmMax = Sysfs.ReadLong(Hwmon("pwm1_max")!) ?? 255;
                if (pwm != null && pwmMax > 0) m.FanDutyPercent = (int)Math.Round(pwm.Value * 100.0 / pwmMax);

                long? volts = Sysfs.ReadLong(Hwmon("in0_input")!);
                if (volts != null) m.VoltageMv = (int)volts.Value;
            }

            m.Valid = m.GpuUsage != null || m.TempEdgeC != null || m.TempHotspotC != null || m.PowerW != null;
        }
        catch (Exception ex)
        {
            m.Error = ex.Message;
            m.Valid = false;
        }

        return m;
    }

    public TuningCapabilities ReadCapabilities()
    {
        var caps = new TuningCapabilities();
        var od = OdTable.Parse(Sysfs.Read(OdFile));

        if (od.Has(SclkSection))
        {
            var range = od.RangeOf("SCLK");
            if (range is { } r)
            {
                caps.MinFreqRange = new AdlxRange((int)r.Min, (int)r.Max, 1);
                caps.MaxFreqRange = new AdlxRange((int)r.Min, (int)r.Max, 1);
            }

            caps.DefaultMinFreq = (int?)od.Value(SclkSection, 0);
            caps.DefaultMaxFreq = (int?)od.Value(SclkSection, 1);
            caps.GfxMode = GfxTuningMode.MinMaxVoltage;
        }

        if (od.IsGcn)
        {
            var vr = od.RangeOf("VDDC");
            if (vr is { } v)
            {
                caps.VoltageRange = new AdlxRange((int)v.Min, (int)v.Max, 1);
                caps.DefaultVoltage = (int?)od.Volts[SclkSection][od.LastIndex(SclkSection)];
            }

            caps.DefaultMinFreq = (int?)od.Value(SclkSection, 0);
            caps.DefaultMaxFreq = (int?)od.Value(SclkSection, od.LastIndex(SclkSection));
            caps.GfxMode = GfxTuningMode.MinMaxVoltage;
        }
        else if (od.Has(OffsetSection))
        {
            var range = od.RangeOf("VDDGFX_OFFSET");
            caps.VoltageRange = range is { } r ? new AdlxRange((int)r.Min, (int)r.Max, 1) : new AdlxRange(-200, 0, 1);
            caps.DefaultVoltage = 0;
            caps.GfxMode = GfxTuningMode.MinMaxVoltage;
        }

        if (od.Has(MclkSection))
        {
            caps.VramSupported = true;
            caps.VramFreqSupported = true;
            var range = od.RangeOf("MCLK");
            if (range is { } r) caps.VramFreqRange = new AdlxRange((int)r.Min, (int)r.Max, 1);
        }

        long? capNow = Sysfs.ReadLong(Hwmon("power1_cap") ?? string.Empty);
        long? capMin = Sysfs.ReadLong(Hwmon("power1_cap_min") ?? string.Empty);
        long? capMax = Sysfs.ReadLong(Hwmon("power1_cap_max") ?? string.Empty);
        long? capDef = Sysfs.ReadLong(Hwmon("power1_cap_default") ?? string.Empty) ?? capMax;
        if (capNow != null && capMin != null && capMax != null && capDef is > 0)
        {
            caps.PowerSupported = true;
            caps.PowerDefault = 0;
            caps.PowerRange = new AdlxRange(Percent(capMin.Value, capDef.Value), Percent(capMax.Value, capDef.Value), 1);
        }

        bool pwm = HwmonPath != null && File.Exists(Hwmon("pwm1")!) && File.Exists(Hwmon("pwm1_enable")!);
        var curve = ParseFanCurve(FanCurveFile);
        if (curve.Points.Count > 0)
        {
            caps.FanSupported = true;
            caps.FanPointCount = curve.Points.Count;
            caps.FanTempRange = curve.TempRange;
            caps.FanSpeedRange = curve.SpeedRange;
        }
        else if (pwm)
        {
            caps.FanSupported = true;
            caps.FanPointCount = 5;
            caps.FanTempRange = new AdlxRange(20, 100, 1);
            caps.FanSpeedRange = new AdlxRange(0, 100, 1);
        }

        caps.ZeroRpmSupported = ZeroRpmFile != null;
        caps.PowerProfiles = ReadPowerProfiles().Select(p => p.Name).ToList();
        return caps;
    }

    private static int Percent(long value, long reference) => (int)Math.Round((value * 100.0 / reference) - 100.0);

    public sealed record FanCurveInfo(List<FanCurvePoint> Points, AdlxRange TempRange, AdlxRange SpeedRange);

    public static FanCurveInfo ParseFanCurve(string? file)
    {
        var points = new List<FanCurvePoint>();
        var temp = new AdlxRange(25, 100, 1);
        var speed = new AdlxRange(0, 100, 1);
        string? text = file == null ? null : Sysfs.Read(file);
        if (text != null)
        {
            foreach (string raw in text.Split('\n'))
            {
                string line = raw.Trim();
                var e = Regex.Match(line, @"^(\d+):\s*(\d+)\s*C\s+(\d+)\s*%");
                if (e.Success)
                {
                    points.Add(new FanCurvePoint { TemperatureC = int.Parse(e.Groups[2].Value, CultureInfo.InvariantCulture), FanSpeedPercent = int.Parse(e.Groups[3].Value, CultureInfo.InvariantCulture) });
                    continue;
                }

                var r = Regex.Match(line, @"FAN_CURVE\(([^)]*)\):\s*(\d+)\D+(\d+)");
                if (!r.Success) continue;
                int lo = int.Parse(r.Groups[2].Value, CultureInfo.InvariantCulture);
                int hi = int.Parse(r.Groups[3].Value, CultureInfo.InvariantCulture);
                if (r.Groups[1].Value.Contains("temp", StringComparison.OrdinalIgnoreCase)) temp = new AdlxRange(lo, hi, 1);
                else speed = new AdlxRange(lo, hi, 1);
            }
        }

        return new FanCurveInfo(points, temp, speed);
    }

    public TuningSettings ReadTuning()
    {
        var t = new TuningSettings();
        var od = OdTable.Parse(Sysfs.Read(OdFile));
        bool gcn = od.IsGcn;
        int sTop = gcn ? od.LastIndex(SclkSection) : 1;
        int mTop = gcn ? od.LastIndex(MclkSection) : 1;
        if (od.Value(SclkSection, 0) is { } min) t.GpuMinMhz = (int)min;
        if (od.Value(SclkSection, sTop) is { } max) t.GpuMaxMhz = (int)max;
        if (od.Value(MclkSection, mTop) is { } mem) t.VramMaxMhz = (int)mem;
        if (gcn && od.Volts.TryGetValue(SclkSection, out var sv) && sv.TryGetValue(sTop, out double volt)) t.VoltageMv = (int)volt;
        if (od.Value(OffsetSection, 0) is { } off) t.VoltageOffsetMv = (int)off;

        long? cap = Sysfs.ReadLong(Hwmon("power1_cap") ?? string.Empty);
        long? def = Sysfs.ReadLong(Hwmon("power1_cap_default") ?? string.Empty) ?? Sysfs.ReadLong(Hwmon("power1_cap_max") ?? string.Empty);
        if (cap != null && def is > 0) t.PowerLimitPercent = Percent(cap.Value, def.Value);

        var curve = ParseFanCurve(FanCurveFile);
        if (curve.Points.Count > 0) t.FanCurve = curve.Points;
        var active = ReadPowerProfiles().FirstOrDefault(p => p.Current);
        if (active.Name != null) t.PowerProfile = active.Name;
        if (ZeroRpmFile != null && Sysfs.Read(ZeroRpmFile) is { } z)
        {
            var m = Regex.Match(z, @"(?:FAN_ZERO_RPM_ENABLE:)?\s*(\d)");
            if (m.Success) t.ZeroRpm = m.Groups[1].Value == "1";
        }

        return t;
    }
}

public static class AmdGpuIds
{
    private static readonly string[] Files = { "/usr/share/libdrm/amdgpu.ids", "/usr/local/share/libdrm/amdgpu.ids", "/usr/share/libdrm/amdgpu.ids.gz" };

    public static string? Lookup(string device, string revision)
    {
        try
        {
            string? file = Files.FirstOrDefault(f => File.Exists(f) && !f.EndsWith(".gz", StringComparison.Ordinal));
            if (file == null) return null;
            foreach (string line in File.ReadLines(file))
            {
                if (line.Length == 0 || line[0] == '#') continue;
                string[] parts = line.Split(',', 3);
                if (parts.Length < 3) continue;
                if (!parts[0].Trim().Equals(device, StringComparison.OrdinalIgnoreCase)) continue;
                if (!parts[1].Trim().Equals(revision, StringComparison.OrdinalIgnoreCase)) continue;
                string name = parts[2].Trim();
                return name.Length == 0 ? null : name;
            }
        }
        catch
        {
        }

        return null;
    }
}

public static class PciIds
{
    private static readonly string[] Files = { "/usr/share/hwdata/pci.ids", "/usr/share/misc/pci.ids", "/usr/share/pci.ids", "/var/lib/pciutils/pci.ids" };

    public static string? Lookup(string vendor, string device)
    {
        try
        {
            string? file = Files.FirstOrDefault(File.Exists);
            if (file == null) return null;
            bool inVendor = false;
            foreach (string line in File.ReadLines(file))
            {
                if (line.Length == 0 || line[0] == '#') continue;
                if (line[0] != '\t')
                {
                    if (inVendor) return null;
                    inVendor = line.StartsWith(vendor, StringComparison.OrdinalIgnoreCase);
                    continue;
                }

                if (!inVendor || line.Length < 7 || line[1] == '\t') continue;
                if (string.Equals(line.Substring(1, 4), device, StringComparison.OrdinalIgnoreCase))
                {
                    return Pretty(line.Substring(7).Trim());
                }
            }
        }
        catch
        {
        }

        return null;
    }

    private static string Pretty(string raw)
    {
        var m = Regex.Match(raw, @"\[(.+)\]");
        string name = m.Success ? m.Groups[1].Value : raw;
        return name.StartsWith("Radeon", StringComparison.OrdinalIgnoreCase) || name.StartsWith("AMD", StringComparison.OrdinalIgnoreCase) ? name : "AMD " + name;
    }
}
