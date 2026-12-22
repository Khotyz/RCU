using System.Globalization;
using System.Net;
using System.Text;

namespace RedControlUtility.Services;

public sealed class SensorSample
{
    public DateTime Time { get; init; }

    public double?[] Values { get; init; } = Array.Empty<double?>();
}

public static class SensorReportService
{
    public const int ColumnCount = 12;

    private static readonly string[] Keys =
    {
        "Report.Usage", "Report.GpuClock", "Report.VramClock", "Report.TempEdge", "Report.TempHotspot", "Report.TempMemory",
        "Report.Power", "Report.BoardPower", "Report.FanRpm", "Report.FanDuty", "Report.VramUsed", "Report.Voltage"
    };

    private static readonly string[] Units = { "%", "MHz", "MHz", "°C", "°C", "°C", "W", "W", "RPM", "%", "MB", "mV" };

    private static readonly string[] Colors = { "#e5484d", "#3e9bff", "#30a46c", "#f5a524", "#a78bfa", "#22d3ee" };

    private sealed record Group(string TitleKey, int[] Series, double? FixedMax);

    private static readonly Group[] Groups =
    {
        new("Report.Usage", new[] { 0 }, 100),
        new("Report.GroupClocks", new[] { 1, 2 }, null),
        new("Report.GroupTemps", new[] { 3, 4, 5 }, null),
        new("Report.GroupPower", new[] { 6, 7 }, null),
        new("Report.FanRpm", new[] { 8 }, null),
        new("Report.FanDuty", new[] { 9 }, 100),
        new("Report.VramUsed", new[] { 10 }, null),
        new("Report.Voltage", new[] { 11 }, null)
    };

    public static string? Write(string csvPath, IReadOnlyList<SensorSample> samples, string gpuName)
    {
        try
        {
            if (samples.Count < 2) return null;
            string path = Path.ChangeExtension(csvPath, ".html");
            File.WriteAllText(path, Build(samples, gpuName), new UTF8Encoding(false));
            return path;
        }
        catch (Exception ex)
        {
            LogService.Error($"Sensor report: {ex.Message}");
            return null;
        }
    }

    private static string L(string key) => UiHelper.L(key);

    private static string N(double v) => v.ToString("0.##", CultureInfo.InvariantCulture);

    private static string E(string s) => WebUtility.HtmlEncode(s);

    private static string Build(IReadOnlyList<SensorSample> samples, string gpuName)
    {
        var first = samples[0].Time;
        var span = samples[^1].Time - first;
        var sb = new StringBuilder(64 * 1024);
        sb.Append("<!doctype html><html><head><meta charset=\"utf-8\"><meta name=\"viewport\" content=\"width=device-width,initial-scale=1\">");
        sb.Append("<title>").Append(E(L("Report.Title"))).Append("</title><style>");
        sb.Append(":root{--bg:#f4f5f7;--card:#fff;--text:#16181d;--muted:#5b6170;--line:#d9dce3;--grid:#e6e8ee}");
        sb.Append("@media(prefers-color-scheme:dark){:root{--bg:#14161a;--card:#1d2026;--text:#eef0f4;--muted:#9aa1b1;--line:#2d313a;--grid:#2a2e37}}");
        sb.Append("*{box-sizing:border-box}body{margin:0;background:var(--bg);color:var(--text);font:14px/1.5 system-ui,Segoe UI,Roboto,sans-serif}");
        sb.Append("main{max-width:1180px;margin:0 auto;padding:28px 20px 48px}h1{font-size:22px;margin:0 0 4px}h2{font-size:15px;margin:0 0 10px}");
        sb.Append(".meta{color:var(--muted);margin-bottom:22px}.meta span{margin-right:18px}");
        sb.Append(".card{background:var(--card);border:1px solid var(--line);border-radius:10px;padding:16px 18px}");
        sb.Append(".grid{display:grid;grid-template-columns:repeat(2,minmax(0,1fr));gap:14px;margin-top:14px}@media(max-width:860px){.grid{grid-template-columns:1fr}}");
        sb.Append("table{width:100%;border-collapse:collapse}th,td{padding:7px 10px;text-align:right;border-bottom:1px solid var(--line)}th:first-child,td:first-child{text-align:left}th{color:var(--muted);font-weight:600;font-size:12px}tr:last-child td{border-bottom:0}");
        sb.Append(".dot{display:inline-block;width:9px;height:9px;border-radius:50%;margin-right:8px}.legend{display:flex;flex-wrap:wrap;gap:14px;color:var(--muted);font-size:12px;margin-bottom:6px}svg{width:100%;height:auto;display:block}svg text{fill:var(--muted);font-size:11px}");
        sb.Append("</style></head><body><main>");
        sb.Append("<h1>").Append(E(L("Report.Title"))).Append("</h1><div class=\"meta\">");
        sb.Append("<span>").Append(E(gpuName)).Append("</span>");
        sb.Append("<span>").Append(E(L("Report.Started"))).Append(": ").Append(E(first.ToString("g", CultureInfo.CurrentCulture))).Append("</span>");
        sb.Append("<span>").Append(E(L("Report.Duration"))).Append(": ").Append(E(Duration(span))).Append("</span>");
        sb.Append("<span>").Append(E(L("Report.Samples"))).Append(": ").Append(samples.Count).Append("</span></div>");

        sb.Append("<div class=\"card\"><h2>").Append(E(L("Report.Summary"))).Append("</h2><table><thead><tr><th>").Append(E(L("Report.Metric")));
        sb.Append("</th><th>").Append(E(L("Report.Min"))).Append("</th><th>").Append(E(L("Report.Avg"))).Append("</th><th>").Append(E(L("Report.Max"))).Append("</th></tr></thead><tbody>");
        for (int s = 0; s < ColumnCount; s++)
        {
            var v = Column(samples, s);
            if (v.Count == 0) continue;
            sb.Append("<tr><td>").Append(E(L(Keys[s]))).Append(" (").Append(E(Units[s])).Append(")</td><td>").Append(N(v.Min())).Append("</td><td>").Append(N(v.Average())).Append("</td><td>").Append(N(v.Max())).Append("</td></tr>");
        }

        sb.Append("</tbody></table></div><div class=\"grid\">");
        foreach (var g in Groups)
        {
            var active = g.Series.Where(s => Column(samples, s).Count > 0).ToArray();
            if (active.Length == 0) continue;
            sb.Append("<div class=\"card\"><h2>").Append(E(L(g.TitleKey))).Append(" (").Append(E(Units[active[0]])).Append(")</h2>");
            if (active.Length > 1)
            {
                sb.Append("<div class=\"legend\">");
                for (int i = 0; i < active.Length; i++)
                    sb.Append("<span><i class=\"dot\" style=\"background:").Append(Colors[i % Colors.Length]).Append("\"></i>").Append(E(L(Keys[active[i]]))).Append("</span>");
                sb.Append("</div>");
            }

            Chart(sb, samples, active, g.FixedMax, Units[active[0]], span);
            sb.Append("</div>");
        }

        sb.Append("</div></main></body></html>");
        return sb.ToString();
    }

    private static List<double> Column(IReadOnlyList<SensorSample> samples, int s)
    {
        var list = new List<double>(samples.Count);
        foreach (var x in samples)
            if (s < x.Values.Length && x.Values[s] is double d) list.Add(d);
        return list;
    }

    private static string Duration(TimeSpan t) => t.TotalHours >= 1 ? $"{(int)t.TotalHours}:{t.Minutes:00}:{t.Seconds:00}" : $"{t.Minutes}:{t.Seconds:00}";

    private static void Chart(StringBuilder sb, IReadOnlyList<SensorSample> samples, int[] series, double? fixedMax, string unit, TimeSpan span)
    {
        const double W = 560, H = 220, PL = 48, PR = 10, PT = 10, PB = 24;
        double pw = W - PL - PR, ph = H - PT - PB;
        double lo = double.MaxValue, hi = double.MinValue;
        foreach (int s in series)
        {
            var c = Column(samples, s);
            lo = Math.Min(lo, c.Min());
            hi = Math.Max(hi, c.Max());
        }

        if (fixedMax.HasValue)
        {
            lo = 0;
            hi = fixedMax.Value;
        }
        else
        {
            double pad = Math.Max((hi - lo) * 0.08, Math.Max(1, Math.Abs(hi) * 0.03));
            lo = Math.Max(0, lo - pad);
            hi += pad;
            if (hi - lo < 1) hi = lo + 1;
        }

        double total = Math.Max(1, span.TotalSeconds);
        sb.Append("<svg viewBox=\"0 0 ").Append(N(W)).Append(' ').Append(N(H)).Append("\" role=\"img\">");
        for (int i = 0; i <= 4; i++)
        {
            double y = PT + ph * i / 4.0;
            double val = hi - (hi - lo) * i / 4.0;
            sb.Append("<line x1=\"").Append(N(PL)).Append("\" x2=\"").Append(N(PL + pw)).Append("\" y1=\"").Append(N(y)).Append("\" y2=\"").Append(N(y)).Append("\" stroke=\"var(--grid)\"/>");
            sb.Append("<text x=\"").Append(N(PL - 6)).Append("\" y=\"").Append(N(y + 4)).Append("\" text-anchor=\"end\">").Append(val.ToString("0", CultureInfo.InvariantCulture)).Append("</text>");
        }

        for (int i = 0; i <= 4; i++)
        {
            double x = PL + pw * i / 4.0;
            sb.Append("<text x=\"").Append(N(x)).Append("\" y=\"").Append(N(H - 6)).Append("\" text-anchor=\"").Append(i == 0 ? "start" : i == 4 ? "end" : "middle").Append("\">").Append(Duration(TimeSpan.FromSeconds(total * i / 4.0))).Append("</text>");
        }

        for (int k = 0; k < series.Length; k++)
        {
            var pts = Reduce(samples, series[k], 420);
            if (pts.Count == 0) continue;
            string color = Colors[k % Colors.Length];
            var line = new StringBuilder();
            var first = samples[0].Time;
            double X(DateTime t) => PL + pw * Math.Clamp((t - first).TotalSeconds / total, 0, 1);
            double Y(double v) => PT + ph - ph * Math.Clamp((v - lo) / (hi - lo), 0, 1);
            for (int i = 0; i < pts.Count; i++) line.Append(i == 0 ? 'M' : 'L').Append(N(X(pts[i].Time))).Append(' ').Append(N(Y(pts[i].Value))).Append(' ');
            if (series.Length == 1)
            {
                sb.Append("<path d=\"").Append(line).Append('L').Append(N(X(pts[^1].Time))).Append(' ').Append(N(PT + ph)).Append('L').Append(N(X(pts[0].Time))).Append(' ').Append(N(PT + ph)).Append("Z\" fill=\"").Append(color).Append("\" fill-opacity=\"0.14\"/>");
            }

            sb.Append("<path d=\"").Append(line).Append("\" fill=\"none\" stroke=\"").Append(color).Append("\" stroke-width=\"2\" stroke-linejoin=\"round\" stroke-linecap=\"round\"/>");
        }

        sb.Append("</svg>");
    }

    private static List<(DateTime Time, double Value)> Reduce(IReadOnlyList<SensorSample> samples, int s, int max)
    {
        var all = new List<(DateTime, double)>(samples.Count);
        foreach (var x in samples)
            if (s < x.Values.Length && x.Values[s] is double d) all.Add((x.Time, d));
        if (all.Count <= max) return all;
        var result = new List<(DateTime, double)>(max);
        double step = all.Count / (double)max;
        for (int i = 0; i < max; i++)
        {
            int a = (int)(i * step), b = Math.Min(all.Count, Math.Max(a + 1, (int)((i + 1) * step)));
            double sum = 0;
            for (int j = a; j < b; j++) sum += all[j].Item2;
            result.Add((all[a].Item1, sum / (b - a)));
        }

        return result;
    }
}
