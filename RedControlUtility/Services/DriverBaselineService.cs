using System.Text.Json;
using RedControlUtility.Models;

namespace RedControlUtility.Services;

public sealed class DriverBaseline
{
    public DateTime CapturedUtc { get; set; }
    public string Gpu { get; set; } = string.Empty;
    public string DriverVersion { get; set; } = string.Empty;
    public TuningSettings Tuning { get; set; } = new();
}

public static class DriverBaselineService
{
    private static bool _captured;

    public static DriverBaseline? Load()
    {
        try
        {
            if (!File.Exists(AppPaths.BaselineFile)) return null;
            return JsonSerializer.Deserialize<DriverBaseline>(File.ReadAllText(AppPaths.BaselineFile), Json.Options);
        }
        catch (Exception ex)
        {
            LogService.Warn($"Driver baseline: {ex.Message}");
            return null;
        }
    }

    public static void ResetCapture() => _captured = false;

    public static void CaptureOnce(TuningSettings read, GpuInfo gpu)
    {
        if (_captured || !read.HasValues()) return;
        _captured = true;
        try
        {
            var existing = Load();
            if (existing != null && existing.Gpu == gpu.Name && existing.DriverVersion == gpu.DriverVersion) return;
            var baseline = new DriverBaseline
            {
                CapturedUtc = DateTime.UtcNow,
                Gpu = gpu.Name,
                DriverVersion = gpu.DriverVersion,
                Tuning = read.Clone()
            };
            File.WriteAllText(AppPaths.BaselineFile, JsonSerializer.Serialize(baseline, new JsonSerializerOptions(Json.Options) { WriteIndented = false }));
            LogService.Info("Driver baseline captured.");
        }
        catch (Exception ex)
        {
            LogService.Warn($"Driver baseline save: {ex.Message}");
        }
    }
}
