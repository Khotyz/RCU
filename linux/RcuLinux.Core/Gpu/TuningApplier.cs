using System.Globalization;
using RedControlUtility.Models;
using RedControlUtility.Services;
using RedControlUtility.Services.Adlx;

namespace RedControlUtility.Linux;

public sealed class TuningApplier
{
    private readonly AmdGpu _gpu;

    public TuningApplier(AmdGpu gpu)
    {
        _gpu = gpu;
    }

    public bool NeedsSoftwareFan(TuningSettings t) => t.FanCurve is { Count: > 0 } && _gpu.FanCurveFile == null;

    public ApplyReport Apply(TuningSettings t)
    {
        var report = new ApplyReport();
        var caps = _gpu.ReadCapabilities();
        ApplyClocks(t, caps, report);
        ApplyPower(t, caps, report);
        ApplyFan(t, caps, report);
        ApplyProfile(t, report);
        return report;
    }

    private static AdlxResult Guard(Action action)
    {
        try
        {
            action();
            return AdlxResult.Ok;
        }
        catch (UnauthorizedAccessException)
        {
            return AdlxResult.NotActive;
        }
        catch (FileNotFoundException)
        {
            return AdlxResult.NotSupported;
        }
        catch (DirectoryNotFoundException)
        {
            return AdlxResult.NotSupported;
        }
        catch (IOException ex)
        {
            LogService.Warn($"sysfs write: {ex.Message}");
            return AdlxResult.InvalidArgs;
        }
        catch (Exception ex)
        {
            LogService.Warn($"sysfs write: {ex.Message}");
            return AdlxResult.Fail;
        }
    }

    private sealed record Staged(string Feature, List<string> Commands, Func<TuningSettings, int?> Read);

    private void ApplyClocks(TuningSettings t, TuningCapabilities caps, ApplyReport report)
    {
        bool wantsMin = t.GpuMinMhz != null;
        bool wantsMax = t.GpuMaxMhz != null;
        bool wantsMem = t.VramMaxMhz != null;
        bool wantsOffset = t.VoltageOffsetMv != null;
        bool wantsVolt = t.VoltageMv != null;
        if (!(wantsMin || wantsMax || wantsMem || wantsOffset || wantsVolt)) return;

        var table0 = OdTable.Parse(Sysfs.Read(_gpu.OdFile));
        bool gcn = table0.IsGcn;
        bool ok = caps.GfxMode != GfxTuningMode.None;
        var rejected = new List<(string Feature, AdlxResult Result)>();
        var want = new List<(string Feature, Func<TuningSettings, int?> Read)>();

        void Check(string feature, AdlxRange range, bool supported, int value, Func<TuningSettings, int?> read)
        {
            if (!supported) rejected.Add((feature, AdlxResult.NotSupported));
            else if (range.IsValid && (value < range.Min || value > range.Max)) rejected.Add((feature, AdlxResult.InvalidArgs));
            else want.Add((feature, read));
        }

        if (wantsMin) Check("GPU minimum clock", caps.MinFreqRange, ok, t.GpuMinMhz!.Value, x => x.GpuMinMhz);
        if (wantsMax) Check("GPU maximum clock", caps.MaxFreqRange, ok, t.GpuMaxMhz!.Value, x => x.GpuMaxMhz);
        if (wantsMem) Check("VRAM clock", caps.VramFreqRange, caps.VramFreqSupported, t.VramMaxMhz!.Value, x => x.VramMaxMhz);
        if (wantsOffset) Check("Voltage offset", caps.VoltageRange, caps.VoltageRange.IsValid && !gcn, t.VoltageOffsetMv!.Value, x => x.VoltageOffsetMv);
        if (wantsVolt) Check("Voltage", caps.VoltageRange, caps.VoltageRange.IsValid && gcn, t.VoltageMv!.Value, x => x.VoltageMv);
        foreach (var r in rejected) report.Add(r.Feature, r.Result);
        if (want.Count == 0) return;

        Guard(() => Sysfs.Write(_gpu.LevelFile, "auto"));
        var level = Guard(() => Sysfs.Write(_gpu.LevelFile, "manual"));
        if (!level.Succeeded())
        {
            foreach (var w in want) report.Add(w.Feature, level);
            return;
        }

        var reset = Guard(() => Sysfs.Write(_gpu.OdFile, "r"));
        if (!reset.Succeeded())
        {
            foreach (var w in want) report.Add(w.Feature, reset);
            return;
        }

        var table = OdTable.Parse(Sysfs.Read(_gpu.OdFile));
        var commands = gcn ? GcnCommands(table, t) : RdnaCommands(table, t);
        var failed = false;
        foreach (string c in commands)
        {
            var r = Guard(() => Sysfs.Write(_gpu.OdFile, c));
            if (!r.Succeeded())
            {
                failed = true;
                break;
            }
        }

        var commit = failed ? AdlxResult.InvalidArgs : Guard(() => Sysfs.Write(_gpu.OdFile, "c"));
        if (!commit.Succeeded()) Guard(() => Sysfs.Write(_gpu.OdFile, "r"));

        var now = _gpu.ReadTuning();
        foreach (var w in want)
        {
            if (!commit.Succeeded()) report.Add(w.Feature, commit);
            else report.Add(w.Feature, w.Read(now) == w.Read(t) ? AdlxResult.Ok : AdlxResult.Fail);
        }
    }

    private static List<string> RdnaCommands(OdTable table, TuningSettings t)
    {
        var list = new List<string>();
        double? oldMax = table.Value(AmdGpu.SclkSection, 1);
        bool maxFirst = t.GpuMinMhz is { } min && oldMax is { } om && min > om && t.GpuMaxMhz != null;
        if (maxFirst) list.Add($"s 1 {t.GpuMaxMhz}");
        if (t.GpuMinMhz != null) list.Add($"s 0 {t.GpuMinMhz}");
        if (t.GpuMaxMhz != null && !maxFirst) list.Add($"s 1 {t.GpuMaxMhz}");
        if (t.VramMaxMhz != null) list.Add($"m 1 {t.VramMaxMhz}");
        if (t.VoltageOffsetMv != null) list.Add($"vo {t.VoltageOffsetMv}");
        return list;
    }

    private static List<string> GcnCommands(OdTable table, TuningSettings t)
    {
        var list = new List<string>();
        int sTop = table.LastIndex(AmdGpu.SclkSection);
        int mTop = table.LastIndex(AmdGpu.MclkSection);
        table.Volts.TryGetValue(AmdGpu.SclkSection, out var sv);
        table.Volts.TryGetValue(AmdGpu.MclkSection, out var mv);
        foreach (var kv in table.Sections.TryGetValue(AmdGpu.SclkSection, out var sc) ? sc : new SortedDictionary<int, double>())
        {
            double clock = kv.Key == 0 && t.GpuMinMhz != null ? t.GpuMinMhz.Value : kv.Key == sTop && t.GpuMaxMhz != null ? t.GpuMaxMhz.Value : kv.Value;
            double volt = sv != null && sv.TryGetValue(kv.Key, out double v) ? v : 0;
            if (kv.Key == sTop && t.VoltageMv != null) volt = t.VoltageMv.Value;
            list.Add($"s {kv.Key} {clock.ToString("0", CultureInfo.InvariantCulture)} {volt.ToString("0", CultureInfo.InvariantCulture)}");
        }

        foreach (var kv in table.Sections.TryGetValue(AmdGpu.MclkSection, out var mc) ? mc : new SortedDictionary<int, double>())
        {
            double clock = kv.Key == mTop && t.VramMaxMhz != null ? t.VramMaxMhz.Value : kv.Value;
            double volt = mv != null && mv.TryGetValue(kv.Key, out double v) ? v : 0;
            list.Add($"m {kv.Key} {clock.ToString("0", CultureInfo.InvariantCulture)} {volt.ToString("0", CultureInfo.InvariantCulture)}");
        }

        return list;
    }

    private void ApplyPower(TuningSettings t, TuningCapabilities caps, ApplyReport report)
    {
        if (t.PowerLimitPercent == null) return;
        if (!caps.PowerSupported)
        {
            report.Add("Power limit", AdlxResult.NotSupported);
            return;
        }

        int pct = t.PowerLimitPercent.Value;
        if (pct < caps.PowerRange.Min || pct > caps.PowerRange.Max)
        {
            report.Add("Power limit", AdlxResult.InvalidArgs);
            return;
        }

        long def = Sysfs.ReadLong(_gpu.Hwmon("power1_cap_default") ?? string.Empty) ?? Sysfs.ReadLong(_gpu.Hwmon("power1_cap_max") ?? string.Empty) ?? 0;
        if (def <= 0)
        {
            report.Add("Power limit", AdlxResult.NotSupported);
            return;
        }

        long micro = (long)Math.Round(def * (1 + pct / 100.0));
        string file = _gpu.Hwmon("power1_cap")!;
        var r = Guard(() => Sysfs.Write(file, micro.ToString(CultureInfo.InvariantCulture)));
        if (r.Succeeded() && Sysfs.ReadLong(file) is { } now && Math.Abs(now - micro) > 1000) r = AdlxResult.Fail;
        report.Add("Power limit", r);
    }

    private void ApplyProfile(TuningSettings t, ApplyReport report)
    {
        if (t.PowerProfile == null) return;
        var match = _gpu.ReadPowerProfiles().FirstOrDefault(p => p.Name.Equals(t.PowerProfile, StringComparison.OrdinalIgnoreCase));
        if (match.Name == null)
        {
            report.Add("Power profile", AdlxResult.NotSupported);
            return;
        }

        if (match.Current) return;
        var level = Guard(() => Sysfs.Write(_gpu.LevelFile, "manual"));
        if (!level.Succeeded())
        {
            report.Add("Power profile", level);
            return;
        }

        report.Add("Power profile", Guard(() => Sysfs.Write(_gpu.ProfileFile, match.Index.ToString(CultureInfo.InvariantCulture))));
    }

    private void ApplyFan(TuningSettings t, TuningCapabilities caps, ApplyReport report)
    {
        if (t.ZeroRpm != null)
        {
            string? file = _gpu.ZeroRpmFile;
            if (file == null) report.Add("Zero RPM", AdlxResult.NotSupported);
            else
            {
                var r = Guard(() =>
                {
                    Sysfs.Write(file, t.ZeroRpm.Value ? "1" : "0");
                    Sysfs.Write(file, "c");
                });
                report.Add("Zero RPM", r);
            }
        }

        if (t.FanCurve is not { Count: > 0 }) return;
        string? curveFile = _gpu.FanCurveFile;
        if (curveFile == null)
        {
            report.Add("Fan curve", caps.FanSupported ? AdlxResult.Ok : AdlxResult.NotSupported);
            return;
        }

        var info = AmdGpu.ParseFanCurve(curveFile);
        var points = t.FanCurve.OrderBy(p => p.TemperatureC).Take(info.Points.Count).ToList();
        if (points.Count < info.Points.Count || points.Any(p => p.TemperatureC < info.TempRange.Min || p.TemperatureC > info.TempRange.Max || p.FanSpeedPercent < info.SpeedRange.Min || p.FanSpeedPercent > info.SpeedRange.Max))
        {
            report.Add("Fan curve", AdlxResult.InvalidArgs);
            return;
        }

        var res = Guard(() =>
        {
            for (int i = 0; i < points.Count; i++)
            {
                Sysfs.Write(curveFile, $"{i} {points[i].TemperatureC} {points[i].FanSpeedPercent}");
            }

            Sysfs.Write(curveFile, "c");
        });
        report.Add("Fan curve", res);
    }

    public ApplyReport Reset()
    {
        var report = new ApplyReport();
        var caps = _gpu.ReadCapabilities();
        if (caps.GfxMode != GfxTuningMode.None || caps.VramSupported)
        {
            var r = Guard(() =>
            {
                Sysfs.Write(_gpu.OdFile, "r");
                Sysfs.Write(_gpu.OdFile, "c");
            });
            if (r.Succeeded()) Guard(() => Sysfs.Write(_gpu.LevelFile, "auto"));
            report.Add("Clocks and voltage", r);
        }

        if (caps.PowerProfiles.Count > 0 && caps.GfxMode == GfxTuningMode.None && !caps.VramSupported)
        {
            report.Add("Power profile", Guard(() => Sysfs.Write(_gpu.LevelFile, "auto")));
        }

        if (caps.PowerSupported)
        {
            long def = Sysfs.ReadLong(_gpu.Hwmon("power1_cap_default") ?? string.Empty) ?? Sysfs.ReadLong(_gpu.Hwmon("power1_cap_max") ?? string.Empty) ?? 0;
            string file = _gpu.Hwmon("power1_cap")!;
            report.Add("Power limit", def > 0 ? Guard(() => Sysfs.Write(file, def.ToString(CultureInfo.InvariantCulture))) : AdlxResult.NotSupported);
        }

        if (_gpu.FanCurveFile is { } curve)
        {
            report.Add("Fan curve", Guard(() =>
            {
                Sysfs.Write(curve, "r");
                Sysfs.Write(curve, "c");
            }));
        }

        if (_gpu.ZeroRpmFile is { } zero)
        {
            report.Add("Zero RPM", Guard(() =>
            {
                Sysfs.Write(zero, "r");
                Sysfs.Write(zero, "c");
            }));
        }

        if (_gpu.HwmonPath != null && File.Exists(_gpu.Hwmon("pwm1_enable")!))
        {
            report.Add("Fan mode", Guard(() => Sysfs.Write(_gpu.Hwmon("pwm1_enable")!, "2")));
        }

        return report;
    }

    public AdlxResult SetFanAuto() => Guard(() => Sysfs.Write(_gpu.Hwmon("pwm1_enable")!, "2"));

    public AdlxResult SetFanManual(int percent)
    {
        string enable = _gpu.Hwmon("pwm1_enable")!;
        string pwm = _gpu.Hwmon("pwm1")!;
        long max = Sysfs.ReadLong(_gpu.Hwmon("pwm1_max")!) ?? 255;
        long min = Sysfs.ReadLong(_gpu.Hwmon("pwm1_min")!) ?? 0;
        long value = Math.Clamp((long)Math.Round(Math.Clamp(percent, 0, 100) * max / 100.0), min, max);
        return Guard(() =>
        {
            if (Sysfs.Read(enable) != "1") Sysfs.Write(enable, "1");
            Sysfs.Write(pwm, value.ToString(CultureInfo.InvariantCulture));
        });
    }
}
