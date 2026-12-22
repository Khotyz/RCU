using System.Globalization;
using System.Text;
using RedControlUtility.Models;

namespace RedControlUtility.Services;

public static class SensorRecorderService
{
    private static readonly object Gate = new();
    private static StreamWriter? _writer;
    private static DateTime _started;
    private static long _rows;
    private static CancellationTokenSource? _cts;
    private static string _path = string.Empty;
    private static readonly List<SensorSample> Samples = new();
    private const int MaxSamples = 200000;

    public static string? LastReportPath { get; private set; }

    public static event Action? StateChanged;

    public static bool IsRecording
    {
        get
        {
            lock (Gate) return _writer != null;
        }
    }

    public static long Rows
    {
        get
        {
            lock (Gate) return _rows;
        }
    }

    public static TimeSpan Elapsed
    {
        get
        {
            lock (Gate) return _writer == null ? TimeSpan.Zero : DateTime.Now - _started;
        }
    }

    public static bool Start(string path)
    {
        lock (Gate)
        {
            if (_writer != null) return true;
            try
            {
                var stream = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.Read);
                _writer = new StreamWriter(stream, new UTF8Encoding(true)) { AutoFlush = true };
                _writer.WriteLine(string.Join(Sep, "time", "gpu_usage_percent", "gpu_clock_mhz", "vram_clock_mhz", "temp_edge_c", "temp_hotspot_c", "temp_memory_c", "power_w", "board_power_w", "fan_rpm", "fan_duty_percent", "vram_used_mb", "voltage_mv"));
                _started = DateTime.Now;
                _rows = 0;
                _path = path;
                Samples.Clear();
                LastReportPath = null;
            }
            catch (Exception ex)
            {
                LogService.Error($"Sensor recording: {ex.Message}");
                _writer?.Dispose();
                _writer = null;
                return false;
            }
        }

        int interval = Math.Clamp(App.Settings.Current.SensorIntervalMs, 500, 10000);
        var cts = new CancellationTokenSource();
        _cts = cts;
        _ = Task.Run(() => Loop(interval, cts.Token));
        StateChanged?.Invoke();
        return true;
    }

    public static void Stop()
    {
        _cts?.Cancel();
        _cts = null;
        lock (Gate)
        {
            if (_writer == null) return;
            try
            {
                _writer.Dispose();
            }
            catch (Exception ex)
            {
                LogService.Warn($"Sensor recording: {ex.Message}");
            }

            _writer = null;
        }

        string gpu = "AMD Radeon GPU";
        try
        {
            gpu = App.Hardware.CurrentGpu.Name;
        }
        catch
        {
        }

        List<SensorSample> copy;
        lock (Gate) copy = Samples.ToList();
        LastReportPath = SensorReportService.Write(_path, copy, gpu);
        lock (Gate) Samples.Clear();
        StateChanged?.Invoke();
    }

    private static async Task Loop(int intervalMs, CancellationToken token)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(intervalMs));
        try
        {
            do
            {
                try
                {
                    Write(App.Hardware.ReadMetrics());
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    LogService.Error($"Sensor recording: {ex.Message}");
                }
            }
            while (await timer.WaitForNextTickAsync(token));
        }
        catch (OperationCanceledException)
        {
        }
    }

    private static void Write(MetricsSnapshot s)
    {
        if (!s.Valid) return;
        lock (Gate)
        {
            if (_writer == null) return;
            try
            {
                _writer.WriteLine(string.Join(Sep,
                    s.Timestamp.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture),
                    F(s.GpuUsage), F(s.GpuClockMhz), F(s.VramClockMhz), F(s.TempEdgeC), F(s.TempHotspotC), F(s.TempMemoryC),
                    F(s.PowerW), F(s.BoardPowerW), F(s.FanRpm), F(s.FanDutyPercent), F(s.VramUsedMb), F(s.VoltageMv)));
                _rows++;
                if (Samples.Count < MaxSamples)
                    Samples.Add(new SensorSample { Time = s.Timestamp, Values = new double?[] { s.GpuUsage, s.GpuClockMhz, s.VramClockMhz, s.TempEdgeC, s.TempHotspotC, s.TempMemoryC, s.PowerW, s.BoardPowerW, s.FanRpm, s.FanDutyPercent, s.VramUsedMb, s.VoltageMv } });
            }
            catch (Exception ex)
            {
                LogService.Error($"Sensor recording: {ex.Message}");
            }
        }
    }

    private static string Sep
    {
        get
        {
            string s = CultureInfo.CurrentCulture.TextInfo.ListSeparator;
            return string.IsNullOrEmpty(s) ? "," : s;
        }
    }

    private static CultureInfo Num => Sep == "," ? CultureInfo.InvariantCulture : CultureInfo.CurrentCulture;

    private static string F(double? v) => v?.ToString("0.##", Num) ?? string.Empty;

    private static string F(int? v) => v?.ToString(Num) ?? string.Empty;
}
