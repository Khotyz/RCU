using System.Diagnostics;
using System.Net.Http;
using System.Text.Json;
using RedControlUtility.Services;

namespace RedControlUtility.Linux.App.Services;

public sealed record ReleaseInfo(string Tag, Version Version, string PageUrl);

public static class UpdateNotice
{
    private const string Owner = "Khotyz";
    private const string Repo = "RCU";

    private static readonly HttpClient Http = CreateClient();

    public static Version Current { get; } = ReadCurrent();

    public static string CurrentText => $"{Current.Major}.{Current.Minor}.{Math.Max(Current.Build, 0)}";

    public static ReleaseInfo? Available { get; private set; }

    public static event Action<ReleaseInfo>? Found;

    private static HttpClient CreateClient()
    {
        var c = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
        c.DefaultRequestHeaders.UserAgent.ParseAdd("RedControlUtility-Linux");
        c.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return c;
    }

    private static Version ReadCurrent()
    {
        var v = typeof(UpdateNotice).Assembly.GetName().Version ?? new Version(0, 0, 0);
        return new Version(v.Major, v.Minor, Math.Max(v.Build, 0));
    }

    private static Version? ParseVersion(string tag)
    {
        int start = 0;
        while (start < tag.Length && !char.IsDigit(tag[start])) start++;
        int end = start;
        while (end < tag.Length && (char.IsDigit(tag[end]) || tag[end] == '.')) end++;
        if (end <= start) return null;
        if (!Version.TryParse(tag[start..end].TrimEnd('.'), out var v)) return null;
        return new Version(v.Major, v.Minor, Math.Max(v.Build, 0));
    }

    public static async Task<(bool Ok, ReleaseInfo? Newer)> CheckAsync()
    {
        try
        {
            using var res = await Http.GetAsync($"https://api.github.com/repos/{Owner}/{Repo}/releases?per_page=15").ConfigureAwait(false);
            if (!res.IsSuccessStatusCode) return (false, null);
            await using var stream = await res.Content.ReadAsStreamAsync().ConfigureAwait(false);
            using var doc = await JsonDocument.ParseAsync(stream).ConfigureAwait(false);
            if (doc.RootElement.ValueKind != JsonValueKind.Array) return (false, null);

            foreach (var release in doc.RootElement.EnumerateArray())
            {
                if (release.TryGetProperty("draft", out var draft) && draft.ValueKind == JsonValueKind.True) continue;
                if (release.TryGetProperty("prerelease", out var pre) && pre.ValueKind == JsonValueKind.True) continue;
                if (!HasLinuxFiles(release)) continue;
                string tag = release.TryGetProperty("tag_name", out var t) ? t.GetString() ?? string.Empty : string.Empty;
                var version = ParseVersion(tag);
                if (version == null) continue;
                string page = release.TryGetProperty("html_url", out var h) && h.GetString() is { Length: > 0 } u ? u : ReleasesPage;
                if (version <= Current)
                {
                    Available = null;
                    return (true, null);
                }

                var info = new ReleaseInfo(tag, version, page);
                Available = info;
                Found?.Invoke(info);
                return (true, info);
            }

            Available = null;
            return (true, null);
        }
        catch (Exception ex)
        {
            LogService.Warn($"Update check: {ex.Message}");
            return (false, null);
        }
    }

    private static bool HasLinuxFiles(JsonElement release)
    {
        if (!release.TryGetProperty("assets", out var assets) || assets.ValueKind != JsonValueKind.Array) return false;
        foreach (var a in assets.EnumerateArray())
        {
            string name = a.TryGetProperty("name", out var n) ? n.GetString() ?? string.Empty : string.Empty;
            if (name.StartsWith("RCU-Linux-", StringComparison.OrdinalIgnoreCase)) return true;
        }

        return false;
    }

    public static string ReleasesPage => $"https://github.com/{Owner}/{Repo}/releases";

    public static void OpenPage(string? url = null)
    {
        try
        {
            Process.Start(new ProcessStartInfo("xdg-open", url ?? Available?.PageUrl ?? ReleasesPage) { UseShellExecute = false });
        }
        catch (Exception ex)
        {
            LogService.Warn($"Open page: {ex.Message}");
        }
    }
}
