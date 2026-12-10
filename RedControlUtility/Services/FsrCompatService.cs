using System.Diagnostics;
using System.Security.Cryptography.X509Certificates;
using RedControlUtility.Models;
using RedControlUtility.Services.Adl;

namespace RedControlUtility.Services;

public enum FsrUpgradeState
{
    Supported,
    Native,
    OptiScaler,
    NoGpu,
    DriverUnsupported,
    NoFsr,
    Vulkan,
    Legacy,
    NonStandard,
    Unknown
}

public sealed record FsrUpgradeInfo(FsrUpgradeState State, string Dll, string Version, string MinDriver)
{
    public bool Ok => State is FsrUpgradeState.Supported or FsrUpgradeState.Native or FsrUpgradeState.OptiScaler;

    public bool NativeCurrent => State == FsrUpgradeState.Native && FsrCompatService.IsCurrent(Version);

    public string Short => State switch
    {
        FsrUpgradeState.Supported => UiHelper.L("Fsr.Short.Supported"),
        FsrUpgradeState.Native => UiHelper.L(NativeCurrent ? "Fsr.Short.Native" : "Fsr.Short.NativeOld"),
        FsrUpgradeState.OptiScaler => UiHelper.L("Fsr.Short.OptiScaler"),
        FsrUpgradeState.NoGpu => UiHelper.L("Fsr.Short.NoGpu"),
        FsrUpgradeState.DriverUnsupported => UiHelper.L("Fsr.Short.Driver"),
        FsrUpgradeState.NoFsr => UiHelper.L("Fsr.Short.NoFsr"),
        FsrUpgradeState.Vulkan => UiHelper.L("Fsr.Short.Vulkan"),
        FsrUpgradeState.Legacy => UiHelper.L("Fsr.Short.Legacy"),
        FsrUpgradeState.NonStandard => UiHelper.L("Fsr.Short.NonStandard"),
        _ => UiHelper.L("Fsr.Short.Unknown")
    };

    public string Long => State switch
    {
        FsrUpgradeState.Supported => UiHelper.L("Fsr.Long.Supported", Version.Length > 0 ? $"{Dll} {Version}" : Dll),
        FsrUpgradeState.Native => UiHelper.L(NativeCurrent ? "Fsr.Long.Native" : "Fsr.Long.NativeOld", Version.Length > 0 ? $"{Dll} {Version}" : Dll),
        FsrUpgradeState.OptiScaler => UiHelper.L("Fsr.Long.OptiScaler"),
        FsrUpgradeState.NoGpu => UiHelper.L("Fsr.Long.NoGpu"),
        FsrUpgradeState.DriverUnsupported => UiHelper.L("Fsr.Long.Driver", MinDriver),
        FsrUpgradeState.NoFsr => UiHelper.L("Fsr.Long.NoFsr"),
        FsrUpgradeState.Vulkan => UiHelper.L("Fsr.Long.Vulkan"),
        FsrUpgradeState.Legacy => UiHelper.L("Fsr.Long.Legacy", Dll),
        FsrUpgradeState.NonStandard => UiHelper.L("Fsr.Long.NonStandard", Dll),
        _ => UiHelper.L("Fsr.Long.Unknown")
    };
}

public static class FsrCompatService
{
    private sealed record Found(string Name, string Path, string Version, bool Amd);

    private sealed record Scanned(DateTime Stamp, DateTime At, List<Found>? Files);

    private const string Fsr31Dll = "amd_fidelityfx_dx12.dll";
    private const int ScanLimitMs = 1500;
    private const int MaxFiles = 60;
    private static readonly TimeSpan CacheTime = TimeSpan.FromMinutes(10);
    private static readonly object Gate = new();
    private static readonly Dictionary<string, Scanned> Cache = new(StringComparer.OrdinalIgnoreCase);

    private static readonly Version Fsr41 = new(4, 1);

    private static Version? Installed()
    {
        string text = DriverCheckService.InstalledVersion();
        return Version.TryParse(text, out var v) ? v : null;
    }

    public static bool IsCurrent(string fileVersion)
    {
        var digits = new string(fileVersion.TakeWhile(ch => char.IsDigit(ch) || ch == '.').ToArray());
        return Version.TryParse(digits, out var v) && v >= Fsr41;
    }

    public static string Label()
    {
        var installed = Installed();
        var arch = App.Hardware.CurrentGpu.Architecture;
        bool v41 = arch == GpuArchitecture.Rdna2
            ? installed != null && installed >= new Version(26, 10, 1)
            : installed != null && installed >= new Version(26, 6, 2);
        return v41 ? "FSR 4.1" : "FSR 4";
    }

    public static string MinDriver(GpuArchitecture arch) => arch switch
    {
        GpuArchitecture.Rdna4 => "25.9.1",
        GpuArchitecture.Rdna3 or GpuArchitecture.Rdna3_5 => "26.6.2",
        GpuArchitecture.Rdna2 => "26.10.1",
        _ => "26.10.1"
    };

    public static FsrUpgradeInfo Evaluate(AppProfile p) => Evaluate(p.ExecutablePath);

    public static FsrUpgradeInfo Evaluate(string exePath)
    {
        var arch = App.Hardware.CurrentGpu.Architecture;
        string min = MinDriver(arch);
        if (!arch.SupportsFsr4()) return new FsrUpgradeInfo(FsrUpgradeState.NoGpu, string.Empty, string.Empty, min);

        bool driverOk;
        try
        {
            driverOk = App.Hardware.Caps.Graphics.Fsr || DriverFsrService.IsSupported();
        }
        catch
        {
            driverOk = false;
        }

        if (driverOk && arch is GpuArchitecture.Rdna2 or GpuArchitecture.Rdna3 or GpuArchitecture.Rdna3_5 or GpuArchitecture.Rdna4)
        {
            var installed = Installed();
            if (installed != null && installed < Version.Parse(min)) driverOk = false;
        }

        if (!driverOk) return new FsrUpgradeInfo(FsrUpgradeState.DriverUnsupported, string.Empty, string.Empty, min);
        if (string.IsNullOrWhiteSpace(exePath)) return new FsrUpgradeInfo(FsrUpgradeState.Unknown, string.Empty, string.Empty, min);

        var files = Scan(exePath);
        if (files == null) return new FsrUpgradeInfo(FsrUpgradeState.Unknown, string.Empty, string.Empty, min);

        var opti = files.FirstOrDefault(f => f.Name.StartsWith("OptiScaler", StringComparison.OrdinalIgnoreCase));
        if (opti != null) return new FsrUpgradeInfo(FsrUpgradeState.OptiScaler, opti.Name, opti.Version, min);

        var api = files.FirstOrDefault(f => f.Name.Equals(Fsr31Dll, StringComparison.OrdinalIgnoreCase));
        if (api != null)
            return api.Amd
                ? new FsrUpgradeInfo(FsrUpgradeState.Supported, api.Name, api.Version, min)
                : new FsrUpgradeInfo(FsrUpgradeState.NonStandard, api.Name, api.Version, min);

        var native = files.FirstOrDefault(f => f.Name.StartsWith("amd_fidelityfx_loader_", StringComparison.OrdinalIgnoreCase)
                                                || f.Name.StartsWith("amd_fidelityfx_upscaler_", StringComparison.OrdinalIgnoreCase));
        if (native != null)
            return native.Amd
                ? new FsrUpgradeInfo(FsrUpgradeState.Native, native.Name, native.Version, min)
                : new FsrUpgradeInfo(FsrUpgradeState.NonStandard, native.Name, native.Version, min);

        var vk = files.FirstOrDefault(f => f.Name.StartsWith("amd_fidelityfx", StringComparison.OrdinalIgnoreCase) && f.Name.Contains("_vk", StringComparison.OrdinalIgnoreCase));
        if (vk != null) return new FsrUpgradeInfo(FsrUpgradeState.Vulkan, vk.Name, vk.Version, min);

        var legacy = files.FirstOrDefault(f => f.Name.StartsWith("ffx_", StringComparison.OrdinalIgnoreCase));
        if (legacy != null) return new FsrUpgradeInfo(FsrUpgradeState.Legacy, legacy.Name, legacy.Version, min);

        return new FsrUpgradeInfo(FsrUpgradeState.NoFsr, string.Empty, string.Empty, min);
    }

    private static string ScanRoot(string exePath, out int depth)
    {
        string dir = Path.GetDirectoryName(exePath) ?? string.Empty;
        depth = 4;
        var cur = new DirectoryInfo(dir);
        for (int i = 0; i < 5 && cur?.Parent != null; i++, cur = cur.Parent)
        {
            if (cur.Name.Equals("Binaries", StringComparison.OrdinalIgnoreCase))
            {
                depth = 7;
                return cur.Parent.FullName;
            }
        }

        return dir;
    }

    private static List<Found>? Scan(string exePath)
    {
        try
        {
            if (!File.Exists(exePath)) return null;
            DateTime stamp = File.GetLastWriteTimeUtc(exePath);
            lock (Gate)
            {
                if (Cache.TryGetValue(exePath, out var c) && c.Stamp == stamp && DateTime.UtcNow - c.At < CacheTime) return c.Files;
            }

            string root = ScanRoot(exePath, out int depth);
            var options = new EnumerationOptions
            {
                RecurseSubdirectories = true,
                MaxRecursionDepth = depth,
                IgnoreInaccessible = true,
                AttributesToSkip = FileAttributes.ReparsePoint
            };

            var list = new List<Found>();
            var clock = Stopwatch.StartNew();
            bool complete = true;
            foreach (string pattern in new[] { "OptiScaler*", "amd_fidelityfx*.dll", "ffx_*.dll" })
            {
                foreach (string file in Directory.EnumerateFiles(root, pattern, options))
                {
                    if (list.Count >= MaxFiles || clock.ElapsedMilliseconds > ScanLimitMs)
                    {
                        complete = false;
                        break;
                    }

                    list.Add(Describe(file));
                }

                if (!complete) break;
            }

            List<Found>? result = list.Count > 0 || complete ? list : null;
            lock (Gate) Cache[exePath] = new Scanned(stamp, DateTime.UtcNow, result);
            return result;
        }
        catch (Exception ex)
        {
            LogService.Warn($"FSR scan: {ex.Message}");
            return null;
        }
    }

    private static Found Describe(string path)
    {
        string version = string.Empty;
        try
        {
            var info = FileVersionInfo.GetVersionInfo(path);
            version = (info.ProductVersion ?? info.FileVersion ?? string.Empty).Trim();
        }
        catch
        {
        }

        bool amd = false;
        try
        {
            string subject = X509Certificate.CreateFromSignedFile(path).Subject;
            amd = subject.Contains("Advanced Micro Devices", StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
        }

        return new Found(Path.GetFileName(path), path, version, amd);
    }
}
