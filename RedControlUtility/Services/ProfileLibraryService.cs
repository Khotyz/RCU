using System.Text;
using System.Text.Json;
using RedControlUtility.Models;

namespace RedControlUtility.Services;

public sealed record ProfileEntry(string Id, UtilityProfile Profile, DateTime Modified, bool Active);

public sealed class ProfileLibraryService
{
    public const string ActiveId = "";
    private readonly object _gate = new();

    public List<ProfileEntry> List()
    {
        DateTime activeModified = File.Exists(AppPaths.ProfileFile) ? File.GetLastWriteTime(AppPaths.ProfileFile) : DateTime.Now;
        var list = new List<ProfileEntry> { new(ActiveId, App.CurrentProfile, activeModified, true) };
        try
        {
            if (!Directory.Exists(AppPaths.ProfilesDir)) return list;
            var others = new List<ProfileEntry>();
            lock (_gate)
            {
                foreach (string file in Directory.GetFiles(AppPaths.ProfilesDir, "*.json"))
                {
                    var p = App.Profiles.LoadProfile(file);
                    if (p == null) continue;
                    others.Add(new ProfileEntry(Path.GetFileNameWithoutExtension(file), p, File.GetLastWriteTime(file), false));
                }
            }

            list.AddRange(others.OrderBy(e => e.Profile.ProfileName, StringComparer.CurrentCultureIgnoreCase));
        }
        catch (Exception ex)
        {
            LogService.Warn($"Profile library list: {ex.Message}");
        }

        return list;
    }

    public ProfileEntry? Find(string id) => List().FirstOrDefault(e => e.Id == id);

    public bool NameTaken(string name, string? exceptId = null)
    {
        return List().Any(e => e.Id != exceptId && string.Equals(e.Profile.ProfileName.Trim(), name.Trim(), StringComparison.CurrentCultureIgnoreCase));
    }

    public string UniqueName(string wanted, string? exceptId = null)
    {
        string baseName = string.IsNullOrWhiteSpace(wanted) ? "Profile" : wanted.Trim();
        string name = baseName;
        for (int i = 2; NameTaken(name, exceptId); i++) name = $"{baseName} ({i})";
        return name;
    }

    public string Add(UtilityProfile profile)
    {
        Directory.CreateDirectory(AppPaths.ProfilesDir);
        profile.ProfileName = UniqueName(profile.ProfileName);
        string id = NewId(profile.ProfileName);
        Write(id, profile);
        return id;
    }

    public void Update(string id, UtilityProfile profile)
    {
        if (id == ActiveId) return;
        Write(id, profile);
    }

    public bool Delete(string id)
    {
        if (id == ActiveId) return false;
        try
        {
            string path = PathFor(id);
            if (File.Exists(path)) File.Delete(path);
            return true;
        }
        catch (Exception ex)
        {
            LogService.Warn($"Profile delete: {ex.Message}");
            return false;
        }
    }

    public bool Rename(string id, string name)
    {
        name = name.Trim();
        if (name.Length == 0 || NameTaken(name, id)) return false;
        if (id == ActiveId)
        {
            App.CurrentProfile.ProfileName = name;
            App.SaveCurrentProfile();
            return true;
        }

        var p = App.Profiles.LoadProfile(PathFor(id));
        if (p == null) return false;
        p.ProfileName = name;
        Write(id, p);
        return true;
    }

    public UtilityProfile Clone(UtilityProfile source)
    {
        return JsonSerializer.Deserialize<UtilityProfile>(JsonSerializer.Serialize(source, Json.Options), Json.Options) ?? new UtilityProfile();
    }

    public string Duplicate(string id)
    {
        var source = id == ActiveId ? App.CurrentProfile : App.Profiles.LoadProfile(PathFor(id));
        if (source == null) return string.Empty;
        var copy = Clone(source);
        copy.ProfileName = UniqueName(source.ProfileName + " copy");
        return Add(copy);
    }

    public string CreateBlank(string name)
    {
        var p = new UtilityProfile
        {
            ProfileName = UniqueName(name),
            GpuModel = App.Hardware.CurrentGpu.Name,
            Architecture = App.Hardware.CurrentGpu.Architecture
        };
        return Add(p);
    }

    public string Import(UtilityProfile loaded, string fallbackName)
    {
        foreach (var app in loaded.Apps)
        {
            app.RunOnStart = string.Empty;
            app.RunOnExit = string.Empty;
        }

        if (string.IsNullOrWhiteSpace(loaded.ProfileName)) loaded.ProfileName = fallbackName;
        return Add(loaded);
    }

    public string Export(string id, string path, ProfileParts parts = ProfileParts.All, OverlayLook? overlay = null)
    {
        var p = id == ActiveId ? App.CurrentProfile : App.Profiles.LoadProfile(PathFor(id));
        if (p == null || parts == ProfileParts.None) return string.Empty;
        p = Strip(Clone(p), parts);
        p.Overlay = parts.HasFlag(ProfileParts.Overlay) ? overlay : null;
        File.WriteAllText(path, JsonSerializer.Serialize(p, Json.Options));
        return path;
    }

    public static UtilityProfile Strip(UtilityProfile p, ProfileParts keep)
    {
        var blank = new UtilityProfile();
        if (!keep.HasFlag(ProfileParts.Overlay)) p.Overlay = null;
        if (!keep.HasFlag(ProfileParts.Tuning)) p.Tuning = blank.Tuning;
        if (!keep.HasFlag(ProfileParts.Graphics)) p.Graphics = blank.Graphics;
        if (!keep.HasFlag(ProfileParts.Display))
        {
            p.Displays = blank.Displays;
            p.ColorProfile = blank.ColorProfile;
            p.CustomGamma = blank.CustomGamma;
            p.CustomRed = blank.CustomRed;
            p.CustomGreen = blank.CustomGreen;
            p.CustomBlue = blank.CustomBlue;
        }

        if (!keep.HasFlag(ProfileParts.Apps))
        {
            if (keep.HasFlag(ProfileParts.Display))
            {
                p.Apps = p.Apps
                    .Where(a => !a.Display.IsEmpty)
                    .Select(a => new AppProfile { Name = a.Name, ExecutablePath = a.ExecutablePath, IconBase64 = a.IconBase64, Enabled = a.Enabled, Display = a.Display })
                    .ToList();
                p.GlobalGame = new AppProfile { Name = p.GlobalGame.Name, Display = p.GlobalGame.Display };
            }
            else
            {
                p.Apps = blank.Apps;
                p.GlobalGame = blank.GlobalGame;
            }
        }
        else if (!keep.HasFlag(ProfileParts.Display))
        {
            foreach (var a in p.Apps) a.Display = new GameDisplaySettings();
            p.GlobalGame.Display = new GameDisplaySettings();
        }

        return p;
    }

    public UtilityProfile? Activate(string id)
    {
        if (id == ActiveId) return App.CurrentProfile;
        string path = PathFor(id);
        var target = App.Profiles.LoadProfile(path);
        if (target == null) return null;
        var previous = App.CurrentProfile;
        previous.ProfileName = UniqueName(previous.ProfileName, ActiveId);
        Add(previous);
        Delete(id);
        App.CurrentProfile = target;
        App.SaveCurrentProfile();
        return target;
    }

    public static string Meta(ProfileEntry e)
    {
        return UiHelper.L("Profiles.RowMeta", e.Profile.Architecture.DisplayName(), e.Profile.Apps.Count, e.Modified.ToString("g"));
    }

    public static List<string> Parts(TuningSettings t)
    {
        var parts = new List<string>();
        if (t.GpuMinMhz != null && t.GpuMaxMhz != null) parts.Add(UiHelper.L("Profiles.T.GpuRange", t.GpuMinMhz, t.GpuMaxMhz));
        else if (t.GpuMaxMhz != null) parts.Add(UiHelper.L("Profiles.T.GpuMax", t.GpuMaxMhz));
        else if (t.GpuMinMhz != null) parts.Add(UiHelper.L("Profiles.T.GpuMin", t.GpuMinMhz));
        if (t.VoltageMv != null) parts.Add(UiHelper.L("Profiles.T.Voltage", t.VoltageMv));
        if (t.PowerLimitPercent != null) parts.Add(UiHelper.L("Profiles.T.Power", t.PowerLimitPercent.Value > 0 ? $"+{t.PowerLimitPercent.Value}" : t.PowerLimitPercent.Value.ToString()));
        if (t.VramMaxMhz != null) parts.Add(UiHelper.L("Profiles.T.Vram", t.VramMaxMhz));
        if (t.VramTiming != null) parts.Add(UiHelper.L("Profiles.T.Timing", UiHelper.L($"Timing.{t.VramTiming}")));
        if (t.ZeroRpm != null) parts.Add(UiHelper.L(t.ZeroRpm == true ? "Profiles.T.ZeroOn" : "Profiles.T.ZeroOff"));
        if (t.FanMinRpm != null) parts.Add(UiHelper.L("Profiles.T.FanMin", t.FanMinRpm));
        if (t.FanTargetRpm != null) parts.Add(UiHelper.L("Profiles.T.FanTarget", t.FanTargetRpm));
        if (t.FanCurve is { Count: > 0 }) parts.Add(UiHelper.L("Profiles.T.FanCurve", t.FanCurve.Count));
        if (t.VfStates is { Count: > 0 }) parts.Add(UiHelper.L("Profiles.T.VfCurve", t.VfStates.Count));
        return parts;
    }

    private static string PathFor(string id) => Path.Combine(AppPaths.ProfilesDir, id + ".json");

    private static string NewId(string name)
    {
        var sb = new StringBuilder();
        foreach (char c in name)
            if (char.IsLetterOrDigit(c) && c < 128) sb.Append(char.ToLowerInvariant(c));
            else if (sb.Length > 0 && sb[^1] != '-') sb.Append('-');
        string slug = sb.ToString().Trim('-');
        if (slug.Length > 32) slug = slug[..32];
        if (slug.Length == 0) slug = "profile";
        return $"{slug}-{Guid.NewGuid().ToString("N")[..8]}";
    }

    private void Write(string id, UtilityProfile profile)
    {
        lock (_gate)
        {
            Directory.CreateDirectory(AppPaths.ProfilesDir);
            File.WriteAllText(PathFor(id), JsonSerializer.Serialize(profile, Json.Options));
        }
    }
}
