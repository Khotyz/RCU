using System.Diagnostics;
using System.Net.Http;
using System.Reflection;
using System.Text.Json;

namespace RedControlUtility.Services;

public sealed record UpdateProgress(string Stage, int Percent = 0, long Bytes = 0, long Total = 0);

public sealed record UpdateInfo(string Tag, Version Version, string PageUrl, string? AssetUrl, string AssetName, string Notes);

public static class UpdateService
{
    public const string Owner = "Khotyz";
    public const string Repo = "RCU";

    public const string StageDownload = "download";
    private static string InstallerLanguage() => (App.Localization.Language ?? string.Empty).ToLowerInvariant() switch
    {
        var l when l.StartsWith("pt") => "brazilianportuguese",
        var l when l.StartsWith("es") => "spanish",
        var l when l.StartsWith("zh") => "simplifiedchinese",
        _ => "english"
    };

    public static string StageText(UpdateProgress p) => p.Stage == StageDownload
        ? UiHelper.L("Update.Step.Download", p.Percent, p.Bytes / 1048576, p.Total / 1048576)
        : UiHelper.L("Update.Step." + p.Stage);

    public const string StageDownloaded = "downloaded";
    public const string StageLaunch = "launch";
    public const string StageLaunched = "launched";
    public const string StageClosing = "closing";
    public const string StagePage = "page";

    public static Version Current { get; } = ReadCurrentVersion();

    public static string CurrentText => $"{Current.Major}.{Current.Minor}.{Math.Max(Current.Build, 0)}";

    private static readonly HttpClient Http = CreateClient();

    public static UpdateInfo? Available { get; private set; }

    public static event Action<UpdateInfo>? Found;

    private static HttpClient CreateClient()
    {
        var c = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
        c.DefaultRequestHeaders.UserAgent.ParseAdd($"RedControlUtility/{CurrentText}");
        c.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return c;
    }

    private static Version ReadCurrentVersion()
    {
        try
        {
            var asm = typeof(UpdateService).Assembly;
            string? info = asm.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
            if (!string.IsNullOrWhiteSpace(info))
            {
                int cut = info.IndexOfAny(new[] { '+', '-' });
                if (cut > 0) info = info[..cut];
                if (Version.TryParse(info, out var v)) return Normalize(v);
            }

            return Normalize(asm.GetName().Version ?? new Version(0, 1, 0));
        }
        catch
        {
            return new Version(0, 1, 0);
        }
    }

    private static Version Normalize(Version v) => new(v.Major, v.Minor, Math.Max(v.Build, 0));

    public static Version? ParseVersion(string? tag)
    {
        if (string.IsNullOrWhiteSpace(tag)) return null;
        string s = tag.Trim();
        int start = 0;
        while (start < s.Length && !char.IsDigit(s[start])) start++;
        int end = start;
        while (end < s.Length && (char.IsDigit(s[end]) || s[end] == '.')) end++;
        if (end <= start) return null;
        return Version.TryParse(s[start..end].TrimEnd('.'), out var v) ? Normalize(v) : null;
    }

    public static async Task<(UpdateInfo? Info, string? Error)> CheckAsync(CancellationToken ct = default)
    {
        if (PackageService.IsPackaged) return (null, null);
        try
        {
            string url = $"https://api.github.com/repos/{Owner}/{Repo}/releases?per_page=15";
            using var res = await Http.GetAsync(url, ct).ConfigureAwait(false);
            if (!res.IsSuccessStatusCode)
            {
                if (res.StatusCode is System.Net.HttpStatusCode.Forbidden or System.Net.HttpStatusCode.TooManyRequests)
                {
                    LogService.Warn($"Update: GitHub API answered {(int)res.StatusCode}, using the fallback path.");
                    return await CheckFallbackAsync(ct).ConfigureAwait(false);
                }

                return (null, UiHelper.L("Err.GitHubStatus", (int)res.StatusCode));
            }

            await using var stream = await res.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
            using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct).ConfigureAwait(false);
            if (doc.RootElement.ValueKind != JsonValueKind.Array) return (null, UiHelper.L("Err.ReleaseNoVersion"));

            UpdateInfo? first = null;
            foreach (var release in doc.RootElement.EnumerateArray())
            {
                if (release.TryGetProperty("draft", out var draft) && draft.ValueKind == JsonValueKind.True) continue;
                if (release.TryGetProperty("prerelease", out var pre) && pre.ValueKind == JsonValueKind.True) continue;
                var info = ReadRelease(release);
                if (info == null) continue;
                first ??= info;
                if (info.AssetUrl != null) return Publish(info);
            }

            return first == null ? (null, UiHelper.L("Err.ReleaseNoVersion")) : Publish(first);
        }
        catch (OperationCanceledException)
        {
            return (null, UiHelper.L("Err.Timeout"));
        }
        catch (Exception ex)
        {
            LogService.Warn($"Update: check failed ({ex.Message})");
            return (null, ex.Message);
        }
    }

    private static UpdateInfo? ReadRelease(JsonElement root)
    {
        string tag = root.TryGetProperty("tag_name", out var tagEl) ? tagEl.GetString() ?? string.Empty : string.Empty;
        var version = ParseVersion(tag);
        if (version == null) return null;

        string page = root.TryGetProperty("html_url", out var htmlEl) && htmlEl.GetString() is { Length: > 0 } h
            ? h
            : $"https://github.com/{Owner}/{Repo}/releases";
        string notes = root.TryGetProperty("body", out var bodyEl) ? bodyEl.GetString() ?? string.Empty : string.Empty;

        string? assetUrl = null;
        string assetName = string.Empty;
        if (root.TryGetProperty("assets", out var assets) && assets.ValueKind == JsonValueKind.Array)
        {
            foreach (var a in assets.EnumerateArray())
            {
                string name = a.TryGetProperty("name", out var n) ? n.GetString() ?? string.Empty : string.Empty;
                string? dl = a.TryGetProperty("browser_download_url", out var d) ? d.GetString() : null;
                if (string.IsNullOrEmpty(dl) || string.IsNullOrEmpty(name)) continue;
                if (a.TryGetProperty("state", out var st) && !string.Equals(st.GetString(), "uploaded", StringComparison.OrdinalIgnoreCase)) continue;
                if (!name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) &&
                    !name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)) continue;
                bool setup = name.Contains("Setup", StringComparison.OrdinalIgnoreCase) && name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase);
                if (assetUrl != null && !setup) continue;
                assetUrl = dl;
                assetName = name;
                if (setup) break;
            }
        }

        return new UpdateInfo(tag, version, page, assetUrl, assetName, notes);
    }

    private static (UpdateInfo? Info, string? Error) Publish(UpdateInfo info)
    {
        bool newer = info.Version > Current;
        bool hasFiles = info.AssetUrl != null;
        Available = newer && hasFiles ? info : null;
        LogService.Info($"Update: installed {CurrentText}, GitHub {info.Tag} ({info.Version}) => {(Available != null ? "new version available" : newer ? "release has no Windows files, ignored" : "up to date")}");
        if (Available != null) Found?.Invoke(Available);
        return (info, null);
    }

    private static async Task<(UpdateInfo? Info, string? Error)> CheckFallbackAsync(CancellationToken ct)
    {
        try
        {
            using var handler = new HttpClientHandler { AllowAutoRedirect = false };
            using var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(10) };
            client.DefaultRequestHeaders.UserAgent.ParseAdd($"RedControlUtility/{CurrentText}");
            using var res = await client.GetAsync($"https://github.com/{Owner}/{Repo}/releases/latest", ct).ConfigureAwait(false);
            string location = res.Headers.Location?.ToString() ?? string.Empty;
            int cut = location.LastIndexOf("/releases/tag/", StringComparison.OrdinalIgnoreCase);
            if (cut < 0) return (null, UiHelper.L("Err.GitHubStatus", (int)res.StatusCode));

            string tag = Uri.UnescapeDataString(location[(cut + "/releases/tag/".Length)..]);
            var version = ParseVersion(tag);
            if (version == null) return (null, UiHelper.L("Err.ReleaseNoVersion"));

            string text = $"{version.Major}.{version.Minor}.{version.Build}";
            string baseUrl = $"https://github.com/{Owner}/{Repo}/releases/download/{Uri.EscapeDataString(tag)}/";
            string? assetUrl = null;
            string assetName = string.Empty;
            foreach (string name in new[] { $"RCU-Windows-Setup-{text}.exe", $"RCU-Windows-Portable-{text}.zip", $"RCU-Setup-{text}.exe", $"RCU-Portable-{text}.zip" })
            {
                using var head = new HttpRequestMessage(HttpMethod.Head, baseUrl + name);
                using var probe = await client.SendAsync(head, ct).ConfigureAwait(false);
                int code = (int)probe.StatusCode;
                if (code == 200 || code == 302)
                {
                    assetUrl = baseUrl + name;
                    assetName = name;
                    break;
                }
            }

            return Publish(new UpdateInfo(tag, version, $"https://github.com/{Owner}/{Repo}/releases/tag/{tag}", assetUrl, assetName, string.Empty));
        }
        catch (OperationCanceledException)
        {
            return (null, UiHelper.L("Err.Timeout"));
        }
        catch (Exception ex)
        {
            LogService.Warn($"Update: fallback path failed ({ex.Message})");
            return (null, ex.Message);
        }
    }

    public static async Task<(bool Ok, string Message)> InstallAsync(UpdateInfo info, IProgress<UpdateProgress>? progress = null, CancellationToken ct = default)
    {
        try
        {
            if (string.IsNullOrEmpty(info.AssetUrl))
            {
                progress?.Report(new UpdateProgress(StagePage));
                OpenPage(info.PageUrl);
                return (true, UiHelper.L("Update.PageOpened"));
            }

            string dir = Path.Combine(Path.GetTempPath(), "RedControlUtility", "update-" + info.Tag.Replace('/', '_'));
            Directory.CreateDirectory(dir);
            string file = Path.Combine(dir, info.AssetName);

            using (var res = await Http.GetAsync(info.AssetUrl, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false))
            {
                res.EnsureSuccessStatusCode();
                long total = res.Content.Headers.ContentLength ?? 0;
                await using var src = await res.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
                await using var dst = File.Create(file);
                var buffer = new byte[81920];
                long done = 0;
                int lastPercent = -1;
                int read;
                while ((read = await src.ReadAsync(buffer, ct).ConfigureAwait(false)) > 0)
                {
                    await dst.WriteAsync(buffer.AsMemory(0, read), ct).ConfigureAwait(false);
                    done += read;
                    int percent = total > 0 ? (int)(done * 100 / total) : 0;
                    if (percent != lastPercent)
                    {
                        lastPercent = percent;
                        progress?.Report(new UpdateProgress(StageDownload, percent, done, total));
                    }
                }
            }

            progress?.Report(new UpdateProgress(StageDownloaded, 100));

            bool installer = info.AssetName.Contains("Setup", StringComparison.OrdinalIgnoreCase) &&
                             info.AssetName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase);
            progress?.Report(new UpdateProgress(StageLaunch));
            Process.Start(new ProcessStartInfo
            {
                FileName = file,
                Arguments = installer ? $"/SILENT /SUPPRESSMSGBOXES /CLOSEAPPLICATIONS /LANG={InstallerLanguage()}" : string.Empty,
                UseShellExecute = true,
                Verb = installer ? "runas" : string.Empty
            });
            progress?.Report(new UpdateProgress(StageLaunched));
            if (installer)
            {
                progress?.Report(new UpdateProgress(StageClosing));
                _ = Task.Run(async () =>
                {
                    await Task.Delay(2500).ConfigureAwait(false);
                    Environment.Exit(0);
                });
            }

            return (true, file);
        }
        catch (Exception ex)
        {
            LogService.Error($"Update: download failed ({ex.Message})");
            return (false, ex.Message);
        }
    }

    public static void OpenPage(string url)
    {
        try
        {
            Process.Start(new ProcessStartInfo { FileName = url, UseShellExecute = true });
        }
        catch (Exception ex)
        {
            LogService.Error($"Update: could not open the browser ({ex.Message})");
        }
    }
}
