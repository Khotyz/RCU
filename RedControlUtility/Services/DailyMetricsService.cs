using System.Text.Json;
using RedControlUtility.Models;

namespace RedControlUtility.Services;

public sealed class DailyMetric
{
    public string Date { get; set; } = string.Empty;
    public double AvgPowerW { get; set; }
    public double PeakPowerW { get; set; }
    public double PeakTempC { get; set; }
    public double Hours { get; set; }
    public int Samples { get; set; }
}

public sealed class DailyMetricsService : IDisposable
{
    private const int KeepDays = 30;
    private const int SampleSeconds = 60;
    private const double ActiveUsage = 5;
    private const double TrendThresholdPercent = 15;
    private readonly object _gate = new();
    private readonly Dictionary<string, DailyMetric> _days = new();
    private Timer? _sampler;
    private Timer? _writer;
    private int _sampling;

    public void Load()
    {
        try
        {
            if (!File.Exists(AppPaths.MetricsDailyFile)) return;
            var list = JsonSerializer.Deserialize<List<DailyMetric>>(File.ReadAllText(AppPaths.MetricsDailyFile), Json.Options);
            if (list == null) return;
            lock (_gate)
            {
                _days.Clear();
                foreach (var d in list.Where(d => !string.IsNullOrEmpty(d.Date))) _days[d.Date] = d;
                Trim();
            }
        }
        catch (Exception ex)
        {
            LogService.Warn($"Daily metrics read: {ex.Message}");
        }
    }

    public void Start()
    {
        Stop();
        _sampler = new Timer(_ => Sample(), null, SampleSeconds * 1000, SampleSeconds * 1000);
        _writer = new Timer(_ => Flush(), null, TimeSpan.FromHours(1), TimeSpan.FromHours(1));
    }

    public void Stop()
    {
        _sampler?.Dispose();
        _writer?.Dispose();
        _sampler = null;
        _writer = null;
        Flush();
    }

    public void Dispose() => Stop();

    private void Sample()
    {
        if (Interlocked.Exchange(ref _sampling, 1) == 1) return;
        try
        {
            var snap = App.Hardware.ReadMetrics();
            if (!snap.Valid) return;
            Add(snap);
        }
        catch (Exception ex)
        {
            LogService.Warn($"Daily metrics sample: {ex.Message}");
        }
        finally
        {
            Interlocked.Exchange(ref _sampling, 0);
        }
    }

    public void Add(MetricsSnapshot s)
    {
        if ((s.GpuUsage ?? 0) < ActiveUsage) return;
        double power = s.BoardPowerW ?? s.PowerW ?? 0;
        double temp = s.TempHotspotC ?? s.TempEdgeC ?? 0;
        string key = DateTime.Now.ToString("yyyy-MM-dd");
        lock (_gate)
        {
            if (!_days.TryGetValue(key, out var d))
            {
                d = new DailyMetric { Date = key };
                _days[key] = d;
            }

            if (power > 0)
            {
                d.AvgPowerW = (d.AvgPowerW * d.Samples + power) / (d.Samples + 1);
                d.PeakPowerW = Math.Max(d.PeakPowerW, power);
            }

            d.PeakTempC = Math.Max(d.PeakTempC, temp);
            d.Samples++;
            d.Hours = d.Samples * SampleSeconds / 3600.0;
            Trim();
        }
    }

    private void Trim()
    {
        if (_days.Count <= KeepDays) return;
        foreach (string k in _days.Keys.OrderBy(k => k, StringComparer.Ordinal).Take(_days.Count - KeepDays).ToList()) _days.Remove(k);
    }

    public void Flush()
    {
        try
        {
            List<DailyMetric> list;
            lock (_gate)
            {
                if (_days.Count == 0) return;
                list = _days.Values.OrderBy(d => d.Date, StringComparer.Ordinal).Select(d => new DailyMetric
                {
                    Date = d.Date,
                    AvgPowerW = Math.Round(d.AvgPowerW, 1),
                    PeakPowerW = Math.Round(d.PeakPowerW, 1),
                    PeakTempC = Math.Round(d.PeakTempC, 1),
                    Hours = Math.Round(d.Hours, 2),
                    Samples = d.Samples
                }).ToList();
            }

            File.WriteAllText(AppPaths.MetricsDailyFile, JsonSerializer.Serialize(list, Json.Options));
        }
        catch (Exception ex)
        {
            LogService.Warn($"Daily metrics write: {ex.Message}");
        }
    }

    public int? PowerTrendPercent()
    {
        lock (_gate)
        {
            string today = DateTime.Now.ToString("yyyy-MM-dd");
            var recent = _days.Values.Where(d => d.Samples >= 20 && d.AvgPowerW > 0).OrderByDescending(d => d.Date, StringComparer.Ordinal).ToList();
            if (recent.Count < 4) return null;
            var latest = recent[0];
            var baseline = recent.Skip(1).Where(d => d.Date != latest.Date && string.CompareOrdinal(d.Date, latest.Date) < 0).Take(7).ToList();
            if (baseline.Count < 3) return null;
            double avg = baseline.Average(d => d.AvgPowerW);
            if (avg <= 0) return null;
            double pct = (latest.AvgPowerW - avg) / avg * 100;
            return pct >= TrendThresholdPercent ? (int)Math.Round(pct) : null;
        }
    }
}
