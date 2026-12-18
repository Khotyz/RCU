using RedControlUtility.Models;

namespace RedControlUtility.Linux.Helper;

public sealed class FanController
{
    private readonly object _gate = new();
    private readonly Dictionary<string, CancellationTokenSource> _running = new();

    public bool IsActive(string card)
    {
        lock (_gate) return _running.ContainsKey(card);
    }

    public void Start(AmdGpu gpu, List<FanCurvePoint> curve)
    {
        Stop(gpu.Card, false);
        var points = curve.OrderBy(p => p.TemperatureC).ToList();
        if (points.Count < 2) return;
        var cts = new CancellationTokenSource();
        lock (_gate) _running[gpu.Card] = cts;
        _ = Task.Run(() => Loop(gpu, points, cts.Token));
    }

    public void Stop(string card, bool restoreAuto, AmdGpu? gpu = null)
    {
        CancellationTokenSource? cts;
        lock (_gate)
        {
            _running.Remove(card, out cts);
        }

        cts?.Cancel();
        if (restoreAuto && gpu != null) new TuningApplier(gpu).SetFanAuto();
    }

    public void StopAll(IEnumerable<AmdGpu> gpus)
    {
        foreach (var g in gpus) Stop(g.Card, true, g);
    }

    private static int Target(List<FanCurvePoint> points, double temp)
    {
        if (temp <= points[0].TemperatureC) return points[0].FanSpeedPercent;
        for (int i = 1; i < points.Count; i++)
        {
            if (temp <= points[i].TemperatureC)
            {
                var a = points[i - 1];
                var b = points[i];
                double span = Math.Max(1, b.TemperatureC - a.TemperatureC);
                return (int)Math.Round(a.FanSpeedPercent + (b.FanSpeedPercent - a.FanSpeedPercent) * (temp - a.TemperatureC) / span);
            }
        }

        return points[^1].FanSpeedPercent;
    }

    private void Loop(AmdGpu gpu, List<FanCurvePoint> points, CancellationToken ct)
    {
        var applier = new TuningApplier(gpu);
        int current = -1;
        int failures = 0;
        while (!ct.IsCancellationRequested)
        {
            try
            {
                var m = gpu.ReadMetrics();
                double? temp = m.TempHotspotC ?? m.TempEdgeC;
                if (temp == null)
                {
                    applier.SetFanAuto();
                    break;
                }

                int target = temp >= 95 ? 100 : Target(points, temp.Value);
                if (current < 0) current = target;
                else if (target > current) current = target;
                else if (current - target >= 3) current = Math.Max(target, current - 5);

                var r = applier.SetFanManual(current);
                failures = r == RedControlUtility.Services.Adlx.AdlxResult.Ok ? 0 : failures + 1;
                if (failures >= 3)
                {
                    applier.SetFanAuto();
                    break;
                }
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"fan loop: {ex.Message}");
                applier.SetFanAuto();
                break;
            }

            if (ct.WaitHandle.WaitOne(2000)) break;
        }

        lock (_gate)
        {
            if (_running.TryGetValue(gpu.Card, out var self) && self.Token == ct) _running.Remove(gpu.Card);
        }
    }
}
