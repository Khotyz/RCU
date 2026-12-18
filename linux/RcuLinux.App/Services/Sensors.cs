using RedControlUtility.Models;
using RedControlUtility.Services;

namespace RedControlUtility.Linux.App.Services;

public static class Sensors
{
    private static Timer? _timer;
    private static int _busy;

    public static MetricsSnapshot Latest { get; private set; } = new();

    public static event Action<MetricsSnapshot>? Updated;

    public static void Start()
    {
        Restart();
    }

    public static void Restart()
    {
        _timer?.Dispose();
        int interval = Math.Max(250, Backend.Settings.Current.SensorIntervalMs);
        _timer = new Timer(_ => Poll(), null, 0, interval);
    }

    public static void Stop()
    {
        _timer?.Dispose();
        _timer = null;
    }

    private static void Poll()
    {
        if (Interlocked.Exchange(ref _busy, 1) == 1) return;
        try
        {
            var gpu = Backend.Gpu;
            if (gpu == null) return;
            var m = gpu.ReadMetrics();
            Latest = m;
            if (m.Valid) MetricsHistory.Add(m);
            Updated?.Invoke(m);
        }
        catch (Exception ex)
        {
            LogService.Warn($"Sensors: {ex.Message}");
        }
        finally
        {
            Interlocked.Exchange(ref _busy, 0);
        }
    }
}
