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
        var list = new List<ProfileEntry> { new(ActiveId, App.CurrentProfile, DateTime.Now, true) };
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

    public string Export(string id, string path)
    {
        var p = id == ActiveId ? App.CurrentProfile : App.Profiles.LoadProfile(PathFor(id));
        if (p == null) return string.Empty;
        File.WriteAllText(path, JsonSerializer.Serialize(p, Json.Options));
        return path;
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

    public static string Summary(UtilityProfile p)
    {
        string tuning = p.Tuning.HasValues() ? AppliesLogService.Describe(p.Tuning) : UiHelper.L("Profiles.NoTuning");
        return UiHelper.L("Profiles.RowSummary", p.Architecture.DisplayName(), tuning, p.Apps.Count);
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
