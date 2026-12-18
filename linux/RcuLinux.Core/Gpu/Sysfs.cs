using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace RedControlUtility.Linux;

public static class Sysfs
{
    public static string? Read(string path)
    {
        try
        {
            return File.Exists(path) ? File.ReadAllText(path).Trim() : null;
        }
        catch
        {
            return null;
        }
    }

    public static long? ReadLong(string path) =>
        long.TryParse(Read(path), NumberStyles.Integer, CultureInfo.InvariantCulture, out long v) ? v : null;

    public static void Write(string path, string value)
    {
        byte[] bytes = new UTF8Encoding(false).GetBytes(value + "\n");
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Write, FileShare.ReadWrite, 1, FileOptions.None);
        fs.Write(bytes, 0, bytes.Length);
        fs.Flush();
    }

    public static string? FirstExisting(params string[] paths) => paths.FirstOrDefault(File.Exists);

    public static string? FirstDirectory(string parent, string pattern)
    {
        try
        {
            return Directory.Exists(parent) ? Directory.GetDirectories(parent, pattern).OrderBy(p => p, StringComparer.Ordinal).FirstOrDefault() : null;
        }
        catch
        {
            return null;
        }
    }
}

public sealed class OdTable
{
    private static readonly Regex Entry = new(@"^(\d+):\s*(-?\d+(?:\.\d+)?)\s*([A-Za-z%]*)", RegexOptions.Compiled);
    private static readonly Regex Single = new(@"^(-?\d+(?:\.\d+)?)\s*(mV|Mhz|MHz)$", RegexOptions.Compiled);
    private static readonly Regex Volt = new(@"(-?\d+(?:\.\d+)?)\s*mV\s*$", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly Regex Range = new(@"^([A-Za-z0-9_]+(?:\([^)]*\))?):\s*(-?\d+(?:\.\d+)?)\s*[A-Za-z%]*\s+(-?\d+(?:\.\d+)?)\s*[A-Za-z%]*", RegexOptions.Compiled);

    public Dictionary<string, SortedDictionary<int, double>> Sections { get; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, SortedDictionary<int, double>> Volts { get; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, (double Min, double Max)> Ranges { get; } = new(StringComparer.OrdinalIgnoreCase);

    public static OdTable Parse(string? text)
    {
        var table = new OdTable();
        if (string.IsNullOrWhiteSpace(text)) return table;
        string? section = null;
        bool inRange = false;
        foreach (string raw in text.Split('\n'))
        {
            string line = raw.Trim();
            if (line.Length == 0) continue;
            if (line.EndsWith(':') && !char.IsDigit(line[0]) && line[0] != '-')
            {
                section = line.TrimEnd(':');
                inRange = section.Equals("OD_RANGE", StringComparison.OrdinalIgnoreCase);
                if (!inRange) table.Sections[section] = new SortedDictionary<int, double>();
                continue;
            }

            if (inRange)
            {
                var r = Range.Match(line);
                if (r.Success)
                {
                    table.Ranges[r.Groups[1].Value] = (Num(r.Groups[2].Value), Num(r.Groups[3].Value));
                }

                continue;
            }

            if (section == null) continue;
            var e = Entry.Match(line);
            if (e.Success)
            {
                int idx = int.Parse(e.Groups[1].Value, CultureInfo.InvariantCulture);
                table.Sections[section][idx] = Num(e.Groups[2].Value);
                var mv = Volt.Match(line);
                if (mv.Success)
                {
                    if (!table.Volts.TryGetValue(section, out var vs)) table.Volts[section] = vs = new SortedDictionary<int, double>();
                    vs[idx] = Num(mv.Groups[1].Value);
                }

                continue;
            }

            var s = Single.Match(line);
            if (s.Success) table.Sections[section][0] = Num(s.Groups[1].Value);
        }

        return table;
    }

    private static double Num(string text) => double.Parse(text, CultureInfo.InvariantCulture);

    public double? Value(string section, int index) =>
        Sections.TryGetValue(section, out var s) && s.TryGetValue(index, out double v) ? v : null;

    public bool IsGcn => Volts.TryGetValue("OD_SCLK", out var v) && v.Count > 1 && !Has("OD_VDDGFX_OFFSET");

    public int LastIndex(string section) => Sections.TryGetValue(section, out var s) && s.Count > 0 ? s.Keys.Max() : -1;

    public bool Has(string section) => Sections.TryGetValue(section, out var s) && s.Count > 0;

    public (double Min, double Max)? RangeOf(string name) => Ranges.TryGetValue(name, out var r) ? r : null;
}
