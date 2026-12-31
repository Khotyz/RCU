using System.Text.Json;
using System.Text.Json.Serialization;
using RedControlUtility.Models;

namespace RedControlUtility.Services;

public static class Json
{
    public static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() }
    };
}

public sealed class SettingsService
{
    public static readonly int[] IntervalPresets = { 250, 1000, 3000 };

    private static int SnapInterval(int ms) => IntervalPresets.OrderBy(p => Math.Abs(p - ms)).First();

    public static bool Frozen { get; set; }

    public AppSettings Current { get; private set; } = new();

    public bool FreshInstall { get; private set; }

    public void Load()
    {
        FreshInstall = !File.Exists(AppPaths.SettingsFile);
        try
        {
            if (File.Exists(AppPaths.SettingsFile))
            {
                var loaded = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(AppPaths.SettingsFile), Json.Options);
                if (loaded != null)
                {
                    loaded.SensorIntervalMs = SnapInterval(loaded.SensorIntervalMs);
                    Current = loaded;
                }
            }
        }
        catch (Exception ex)
        {
            LogService.Error($"Failed to read settings.json: {ex.Message}");
        }
    }

    public void Save()
    {
        if (Frozen) return;
        try
        {
            AtomicFile.Write(AppPaths.SettingsFile, JsonSerializer.Serialize(Current, Json.Options));
        }
        catch (Exception ex)
        {
            LogService.Error($"Failed to save settings.json: {ex.Message}");
        }
    }
}
