using System.Globalization;
using System.IO.Compression;
using System.Xml.Linq;
using RedControlUtility.Models;

namespace RedControlUtility.Services;

public sealed class AdrenalinImportResult
{
    public UtilityProfile Profile { get; } = new();
    public List<string> Imported { get; } = new();
    public List<string> Skipped { get; } = new();
}

public static class AdrenalinImportService
{
    private const int FeatureVoltage = 12;
    private const int FeatureVram = 5;
    private const int FeatureGpuClock = 26;
    private const int FeatureFanCurve = 22;

    public static AdrenalinImportResult? Load(string path)
    {
        XElement? gpu = null;
        foreach (string text in ReadXmlTexts(path))
        {
            try
            {
                var doc = XDocument.Parse(text);
                gpu = doc.Root?.Name.LocalName == "SYSTEM" ? doc.Root.Element("GPU") : null;
                if (gpu != null) break;
            }
            catch (System.Xml.XmlException)
            {
            }
        }

        if (gpu == null) return null;
        var features = new Dictionary<int, XElement>();
        foreach (var f in gpu.Elements("FEATURE"))
        {
            if (Int(f.Attribute("ID")?.Value) is { } id) features.TryAdd(id, f);
        }

        var result = new AdrenalinImportResult();
        var p = result.Profile;
        var t = p.Tuning;
        p.ProfileName = $"{Path.GetFileNameWithoutExtension(path)} (Adrenalin import)";
        p.GpuModel = App.Hardware.CurrentGpu.Name;
        p.Architecture = App.Hardware.CurrentGpu.Architecture;

        if (On(features, FeatureGpuClock))
        {
            int? min = State(features, FeatureGpuClock, 3);
            int? max = State(features, FeatureGpuClock, 4);
            if (min is > 0) { t.GpuMinMhz = min; result.Imported.Add("Adrenalin.F.GpuMin"); }
            if (max is > 0) { t.GpuMaxMhz = max; result.Imported.Add("Adrenalin.F.GpuMax"); }
        }

        if (On(features, FeatureVoltage) && State(features, FeatureVoltage, 0) is > 0 and var mv)
        {
            t.VoltageMv = mv;
            result.Imported.Add("Adrenalin.F.Voltage");
        }

        if (On(features, FeatureVram) && State(features, FeatureVram, 0) is > 0 and var vram)
        {
            t.VramMaxMhz = vram;
            result.Imported.Add("Adrenalin.F.Vram");
        }

        if (On(features, FeatureFanCurve))
        {
            var points = new List<FanCurvePoint>();
            for (int i = 0; i + 1 <= 9; i += 2)
            {
                int? temp = State(features, FeatureFanCurve, i);
                int? speed = State(features, FeatureFanCurve, i + 1);
                if (temp is >= 0 and <= 125 && speed is >= 0 and <= 100) points.Add(new FanCurvePoint { TemperatureC = temp.Value, FanSpeedPercent = speed.Value });
            }

            points = points.OrderBy(x => x.TemperatureC).ToList();
            if (points.Count >= 2) { t.FanCurve = points; result.Imported.Add("Adrenalin.F.FanCurve"); }
            else result.Skipped.Add("Adrenalin.S.FanCurve");
        }

        if (result.Imported.Count == 0 && result.Skipped.Count == 0) return null;
        LogService.Info($"Adrenalin import '{Path.GetFileName(path)}': {result.Imported.Count} imported, {result.Skipped.Count} skipped");
        return result;
    }

    private static bool On(Dictionary<int, XElement> features, int id) =>
        features.TryGetValue(id, out var f) && string.Equals(f.Attribute("Enabled")?.Value, "True", StringComparison.OrdinalIgnoreCase);

    private static int? State(Dictionary<int, XElement> features, int id, int state)
    {
        if (!features.TryGetValue(id, out var f)) return null;
        var el = f.Element("STATES")?.Elements("STATE").FirstOrDefault(s => Int(s.Attribute("ID")?.Value) == state);
        return Int(el?.Attribute("Value")?.Value);
    }

    private static int? Int(string? text) =>
        int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int v) ? v : null;

    private static IEnumerable<string> ReadXmlTexts(string path)
    {
        var texts = new List<string>();
        try
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            var head = new byte[2];
            int n = fs.Read(head, 0, 2);
            fs.Position = 0;
            if (n == 2 && head[0] == 'P' && head[1] == 'K')
            {
                using var zip = new ZipArchive(fs, ZipArchiveMode.Read);
                foreach (var e in zip.Entries.Where(e => e.Name.EndsWith(".xml", StringComparison.OrdinalIgnoreCase) && e.Length is > 0 and < 5_000_000))
                {
                    using var reader = new StreamReader(e.Open());
                    texts.Add(reader.ReadToEnd());
                }
            }
            else if (fs.Length < 5_000_000)
            {
                using var reader = new StreamReader(fs);
                texts.Add(reader.ReadToEnd());
            }
        }
        catch (Exception ex)
        {
            LogService.Warn($"Adrenalin import read: {ex.Message}");
        }

        return texts;
    }
}
