using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using RedControlUtility.Models;

namespace RedControlUtility.Services;

public sealed record DriverUpdateInfo(string Latest, string Installed, string PageUrl);

public static class DriverCheckService
{
    private const string Base = "https://www.amd.com/en/support/downloads/drivers.html/graphics/";
    private const string DisplayClass = @"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}";
    private static readonly TimeSpan CacheAge = TimeSpan.FromHours(24);
    private static readonly HttpClient Http = CreateClient();
    private static readonly Regex Recommended = new(@"Adrenalin(?:\s|&nbsp;)+(\d{2}\.\d{1,2}\.\d{1,2})(?:\s|&nbsp;)*\(?(?:\s|&nbsp;)*WHQL", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly Regex FileName = new(@"whql-amd-software-adrenalin-edition-(\d{2}\.\d{1,2}\.\d{1,2})", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly Regex Plain = new(@"^\d{2}\.\d{1,2}\.\d{1,2}$", RegexOptions.Compiled);

    public static DriverUpdateInfo? Available { get; private set; }

    public static string LastStatus { get; private set; } = "not checked";

    public static string LastLatest { get; private set; } = string.Empty;

    public static event Action<DriverUpdateInfo>? Found;

    private sealed class Cache
    {
        public DateTime CheckedUtc { get; set; }
        public string Architecture { get; set; } = string.Empty;
        public string Latest { get; set; } = string.Empty;
        public string PageUrl { get; set; } = string.Empty;
    }

    private static HttpClient CreateClient()
    {
        var handler = new HttpClientHandler { AutomaticDecompression = System.Net.DecompressionMethods.All };
        var c = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(12) };
        c.DefaultRequestHeaders.UserAgent.ParseAdd($"Mozilla/5.0 (Windows NT 10.0; Win64; x64) RedControlUtility/{UpdateService.CurrentText}");
        c.DefaultRequestHeaders.Accept.ParseAdd("text/html,application/xhtml+xml");
        c.DefaultRequestHeaders.AcceptLanguage.ParseAdd("en-US,en;q=0.8");
        return c;
    }

    private const string Rdna4Page = "radeon-rx/radeon-rx-9000-series/amd-radeon-rx-9070-xt.html";
    private const string Rdna3Page = "radeon-rx/radeon-rx-7000-series/amd-radeon-rx-7900-xtx.html";
    private const string Rdna2Page = "radeon-rx/radeon-rx-6000-series/amd-radeon-rx-6750-gre-12gb.html";
    private const string Rdna1Page = "radeon-rx/radeon-rx-5000-series/amd-radeon-rx-5700-xt.html";
    private const string PolarisPage = "radeon-600-500-400/radeon-rx-500-series/radeon-rx-570.html";
    private const string VegaPage = "radeon-rx/radeon-rx-vega-series/radeon-rx-vega-64.html";
    private const string GeneralPage = "https://www.amd.com/en/support/download/drivers.html";

    private static (string[] Primary, string[] Fallback) Pages(GpuArchitecture a) => a switch
    {
        GpuArchitecture.Rdna4 => (new[] { Rdna4Page }, new[] { Rdna3Page, GeneralPage }),
        GpuArchitecture.Rdna3 or GpuArchitecture.Rdna3_5 => (new[] { Rdna3Page }, new[] { Rdna4Page, GeneralPage }),
        GpuArchitecture.Rdna2 => (new[] { Rdna2Page }, new[] { Rdna3Page, Rdna1Page, GeneralPage }),
        GpuArchitecture.Rdna1 => (new[] { Rdna1Page }, new[] { Rdna2Page, Rdna3Page, GeneralPage }),
        _ => (new[] { PolarisPage, VegaPage }, Array.Empty<string>())
    };

    public static string InstalledVersion()
    {
        try
        {
            using var baseKey = Registry.LocalMachine.OpenSubKey(DisplayClass);
            if (baseKey != null)
            {
                foreach (string sub in baseKey.GetSubKeyNames())
                {
                    if (!int.TryParse(sub, out _)) continue;
                    using var k = baseKey.OpenSubKey(sub);
                    if (k?.GetValue("RadeonSoftwareVersion") is string v && Plain.IsMatch(v.Trim())) return v.Trim();
                }
            }

            foreach (string path in new[] { @"SOFTWARE\AMD\CN", @"SOFTWARE\WOW6432Node\AMD\CN" })
            {
                using var k = Registry.LocalMachine.OpenSubKey(path);
                if (k == null) continue;
                foreach (string name in new[] { "RadeonSoftwareVersion", "DriverVersion", "Version" })
                {
                    if (k.GetValue(name) is string v && Plain.IsMatch(v.Trim())) return v.Trim();
                }
            }
        }
        catch (Exception ex)
        {
            LogService.Warn($"Driver check installed version: {ex.Message}");
        }

        string fromUninstall = UninstallVersion();
        if (fromUninstall.Length > 0) return fromUninstall;

        string fromGpu = App.Hardware.CurrentGpu.DriverVersion?.Trim() ?? string.Empty;
        return Plain.IsMatch(fromGpu) ? fromGpu : string.Empty;
    }

    private static string UninstallVersion()
    {
        try
        {
            foreach (string path in new[] { @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall", @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall" })
            {
                using var root = Registry.LocalMachine.OpenSubKey(path);
                if (root == null) continue;
                foreach (string sub in root.GetSubKeyNames())
                {
                    using var k = root.OpenSubKey(sub);
                    string name = k?.GetValue("DisplayName") as string ?? string.Empty;
                    if (!name.Contains("AMD Software", StringComparison.OrdinalIgnoreCase)) continue;
                    var m = AdrenalinVersion.Match(k?.GetValue("DisplayVersion") as string ?? string.Empty);
                    if (m.Success) return m.Groups[1].Value;
                }
            }
        }
        catch (Exception ex)
        {
            LogService.Warn($"Driver check uninstall key: {ex.Message}");
        }

        return string.Empty;
    }

    public static async Task CheckAsync(bool force = false, CancellationToken ct = default)
    {
        try
        {
            string installed = InstalledVersion();
            if (installed.Length == 0)
            {
                LastStatus = "skipped (installed Adrenalin version not readable)";
                LogService.Info("Driver check skipped: Adrenalin version not readable.");
                return;
            }

            var gpu = App.Hardware.CurrentGpu;
            var arch = gpu.Architecture;
            string key = $"{gpu.DeviceId}|{gpu.Name}";
            var cache = ReadCache();
            string latest, page;
            if (!force && cache != null && cache.Architecture == key && DateTime.UtcNow - cache.CheckedUtc < CacheAge && cache.Latest.Length > 0)
            {
                latest = cache.Latest;
                page = cache.PageUrl;
            }
            else
            {
                (latest, page) = await FetchAsync(gpu, ct).ConfigureAwait(false);
                if (latest.Length == 0)
                {
                    LogService.Warn("Driver check: no version found on the AMD page.");
                    return;
                }

                WriteCache(new Cache { CheckedUtc = DateTime.UtcNow, Architecture = key, Latest = latest, PageUrl = page });
            }

            LastLatest = latest;
            if (!Version.TryParse(latest, out var l) || !Version.TryParse(installed, out var i) || l <= i)
            {
                Available = null;
                LastStatus = $"up to date (installed {installed}, latest {latest})";
                return;
            }

            LastStatus = $"update available (installed {installed}, latest {latest})";
            if (string.Equals(App.Settings.Current.DismissedDriverVersion, latest, StringComparison.OrdinalIgnoreCase)) return;
            Available = new DriverUpdateInfo(latest, installed, page);
            Found?.Invoke(Available);
        }
        catch (Exception ex)
        {
            LastStatus = $"failed ({ex.Message})";
            LogService.Warn($"Driver check: {ex.Message}");
        }
    }

    private const string InstallerJson = "https://drivers.amd.com/drivers/installer/json/version.json";
    private static readonly Regex AdrenalinVersion = new(@"(?<![\d.])(\d{2}\.\d{1,2}\.\d{1,2})(?![\d.])", RegexOptions.Compiled);

    private static string[] Channels(GpuArchitecture a) => a switch
    {
        GpuArchitecture.Gcn or GpuArchitecture.Polaris or GpuArchitecture.Vega or GpuArchitecture.Unknown => new[] { "Consumer_Legacy_Win10", "Consumer_Maintenance_Win10", "Consumer_Whql_Win10_AllAsics" },
        GpuArchitecture.Rdna1 or GpuArchitecture.Rdna2 => new[] { "Consumer_Maintenance_Win10", "Consumer_Whql_Win10_productionASICs", "Consumer_Whql_Win10_AllAsics" },
        _ => new[] { "Consumer_Whql_Win10_productionASICs", "Consumer_Whql_Win10_AllAsics", "Consumer_Maintenance_Win10" }
    };

    private static string ChannelUrl(JsonElement root, string channel)
    {
        if (root.ValueKind != JsonValueKind.Object) return string.Empty;
        foreach (var prop in root.EnumerateObject())
        {
            if (!prop.NameEquals(channel) || prop.Value.ValueKind != JsonValueKind.Object) continue;
            foreach (var inner in prop.Value.EnumerateObject())
            {
                if (string.Equals(inner.Name, "url", StringComparison.OrdinalIgnoreCase) && inner.Value.ValueKind == JsonValueKind.String) return inner.Value.GetString() ?? string.Empty;
            }
        }

        return string.Empty;
    }

    private static string Text(JsonElement e, string name)
    {
        foreach (var p in e.EnumerateObject())
        {
            if (string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase) && p.Value.ValueKind == JsonValueKind.String) return p.Value.GetString() ?? string.Empty;
        }

        return string.Empty;
    }

    private static bool SupportsDevice(JsonElement entry, int deviceId)
    {
        string prefix = $"{deviceId:X4}-";
        foreach (var p in entry.EnumerateObject())
        {
            if (!string.Equals(p.Name, "skus", StringComparison.OrdinalIgnoreCase) || p.Value.ValueKind != JsonValueKind.Array) continue;
            foreach (var sku in p.Value.EnumerateArray())
            {
                if (sku.ValueKind == JsonValueKind.String && (sku.GetString() ?? string.Empty).StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return true;
            }
        }

        return false;
    }

    private static async Task<(string Latest, string Page)> FetchInstallerAsync(GpuInfo gpu, CancellationToken ct)
    {
        try
        {
            string catalog = await Http.GetStringAsync(InstallerJson, ct).ConfigureAwait(false);
            using var doc = JsonDocument.Parse(catalog);
            bool knownDevice = GpuArchitectureDetector.TryParseDeviceId(gpu.DeviceId, out int deviceId);
            foreach (string channel in Channels(gpu.Architecture))
            {
                string url = ChannelUrl(doc.RootElement, channel);
                if (url.Length == 0) continue;
                if (url.StartsWith("http://", StringComparison.OrdinalIgnoreCase)) url = "https://" + url.Substring(7);
                using var detail = JsonDocument.Parse(await Http.GetStringAsync(url, ct).ConfigureAwait(false));
                if (detail.RootElement.ValueKind != JsonValueKind.Array) continue;
                Version? best = null;
                string bestText = string.Empty, bestPage = string.Empty;
                foreach (var entry in detail.RootElement.EnumerateArray())
                {
                    if (entry.ValueKind != JsonValueKind.Object) continue;
                    if (knownDevice && !SupportsDevice(entry, deviceId)) continue;
                    string text = Text(entry, "externalbuildversion");
                    if (!Plain.IsMatch(text) || !Version.TryParse(text, out var v)) continue;
                    if (best == null || v > best)
                    {
                        best = v;
                        bestText = text;
                        bestPage = Text(entry, "releasenotes");
                    }
                }

                if (bestText.Length > 0) return (bestText, bestPage.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ? bestPage : GeneralPage);
            }
        }
        catch (Exception ex)
        {
            LogService.Warn($"Driver check installer catalog: {ex.Message}");
        }

        return (string.Empty, string.Empty);
    }

    private static async Task<(string Latest, string Page)> FetchAsync(GpuInfo gpu, CancellationToken ct)
    {
        var official = await FetchInstallerAsync(gpu, ct).ConfigureAwait(false);
        if (official.Latest.Length > 0) return official;

        foreach (string rel in ProductPages(gpu))
        {
            var exact = await ScanAsync(new[] { rel }, ct).ConfigureAwait(false);
            if (exact.Latest.Length > 0) return exact;
        }

        var (primary, fallback) = Pages(gpu.Architecture);
        var found = await ScanAsync(primary, ct).ConfigureAwait(false);
        if (found.Latest.Length == 0 && fallback.Length > 0) found = await ScanAsync(fallback, ct).ConfigureAwait(false);
        return found.Latest.Length == 0 ? found : (found.Latest, GeneralPage);
    }

    private static IEnumerable<string> ProductPages(GpuInfo gpu)
    {
        string name = Regex.Replace(gpu.Name ?? string.Empty, @"\(.*?\)|™|®", " ");
        var m = Regex.Match(name, @"\bRX\s*(\d{3,4})\s*(XTX|XT|GRE|M|S)?\b", RegexOptions.IgnoreCase);
        if (!m.Success) yield break;
        string num = m.Groups[1].Value;
        string suffix = m.Groups[2].Value.ToLowerInvariant();
        string slug = suffix.Length > 0 ? $"{num}-{suffix}" : num;
        if (num.Length == 4)
        {
            if ("5679".IndexOf(num[0]) < 0) yield break;
            string series = $"radeon-rx/radeon-rx-{num[0]}000-series";
            string baseSlug = $"amd-radeon-rx-{slug}";
            yield return $"{series}/{baseSlug}.html";
            int gb = (gpu.VramMb + 512) / 1024;
            if (gb > 0) yield return $"{series}/{baseSlug}-{gb}gb.html";
        }
        else if (num.Length == 3 && (num[0] == '5' || num[0] == '4'))
        {
            yield return $"radeon-600-500-400/radeon-rx-{num[0]}00-series/radeon-rx-{slug}.html";
        }
    }

    private static async Task<(string Latest, string Page)> ScanAsync(string[] pages, CancellationToken ct)
    {
        Version? best = null;
        string bestText = string.Empty, bestUrl = string.Empty, lastError = string.Empty;
        foreach (string rel in pages)
        {
            string url = rel.StartsWith("http", StringComparison.OrdinalIgnoreCase) ? rel : Base + rel;
            try
            {
                string html = await Http.GetStringAsync(url, ct).ConfigureAwait(false);
                foreach (var v in Recommended.Matches(html).Select(m => m.Groups[1].Value).Concat(FileName.Matches(html).Select(m => m.Groups[1].Value)))
                {
                    if (!Version.TryParse(v, out var parsed)) continue;
                    if (best == null || parsed > best)
                    {
                        best = parsed;
                        bestText = v;
                        bestUrl = url;
                    }
                }

                if (best == null) lastError = $"no version found on {rel}";
            }
            catch (Exception ex)
            {
                lastError = $"{rel}: {ex.Message}";
                LogService.Warn($"Driver check page {rel}: {ex.Message}");
            }
        }

        if (best == null) LastStatus = $"failed ({lastError})";
        return (bestText, bestUrl);
    }

    private static Cache? ReadCache()
    {
        try
        {
            return File.Exists(AppPaths.DriverCheckFile) ? JsonSerializer.Deserialize<Cache>(File.ReadAllText(AppPaths.DriverCheckFile), Json.Options) : null;
        }
        catch
        {
            return null;
        }
    }

    private static void WriteCache(Cache c)
    {
        try
        {
            File.WriteAllText(AppPaths.DriverCheckFile, JsonSerializer.Serialize(c, Json.Options));
        }
        catch (Exception ex)
        {
            LogService.Warn($"Driver check cache: {ex.Message}");
        }
    }
}
