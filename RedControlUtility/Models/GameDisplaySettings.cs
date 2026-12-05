namespace RedControlUtility.Models;

public sealed class GameDisplaySettings
{
    public int? Temperature { get; set; }
    public bool? GpuScaling { get; set; }
    public bool? Vsr { get; set; }
    public int? RefreshRate { get; set; }

    [System.Text.Json.Serialization.JsonIgnore]
    public bool IsEmpty => Temperature == null && GpuScaling == null && Vsr == null && RefreshRate == null;

    public GameDisplaySettings Clone() => (GameDisplaySettings)MemberwiseClone();
}
