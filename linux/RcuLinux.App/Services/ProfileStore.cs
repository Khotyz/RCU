using System.Text.Json;
using RedControlUtility.Models;
using RedControlUtility.Services;

namespace RedControlUtility.Linux.App.Services;

public sealed record StoredProfile(string Id, UtilityProfile Profile, bool Active);

public sealed class ProfileStore
{
    public const string ActiveId = "";
    private readonly ProfileManager _manager = new();

    public UtilityProfile Current { get; private set; } = new();

    public void Load()
    {
        var loaded = _manager.LoadProfile(AppPaths.ProfileFile);
        if (loaded != null) Current = loaded;
        if (Backend.Gpu != null && string.IsNullOrEmpty(Current.GpuModel))
        {
            Current.GpuModel = Backend.Gpu.Info.Name;
            Current.Architecture = Backend.Gpu.Info.Architecture;
        }
    }

    public void SaveCurrent()
    {
        try
        {
            AtomicFile.Write(AppPaths.ProfileFile, JsonSerializer.Serialize(Current, Json.Options));
        }
        catch (Exception ex)
        {
            LogService.Error($"Save profile: {ex.Message}");
        }
    }

    private static string PathFor(string id) => Path.Combine(AppPaths.ProfilesDir, id + ".json");

    public List<StoredProfile> List()
    {
        var list = new List<StoredProfile> { new(ActiveId, Current, true) };
        try
        {
            if (!Directory.Exists(AppPaths.ProfilesDir)) return list;
            var others = new List<StoredProfile>();
            foreach (string file in Directory.GetFiles(AppPaths.ProfilesDir, "*.json"))
            {
                var p = _manager.LoadProfile(file);
                if (p != null) others.Add(new StoredProfile(Path.GetFileNameWithoutExtension(file), p, false));
            }

            list.AddRange(others.OrderBy(e => e.Profile.ProfileName, StringComparer.CurrentCultureIgnoreCase));
        }
        catch (Exception ex)
        {
            LogService.Warn($"Profile list: {ex.Message}");
        }

        return list;
    }

    public bool NameTaken(string name, string? exceptId = null) =>
        List().Any(e => e.Id != exceptId && string.Equals(e.Profile.ProfileName.Trim(), name.Trim(), StringComparison.CurrentCultureIgnoreCase));

    public string UniqueName(string wanted, string? exceptId = null)
    {
        string baseName = string.IsNullOrWhiteSpace(wanted) ? "Profile" : wanted.Trim();
        string name = baseName;
        for (int i = 2; NameTaken(name, exceptId); i++) name = $"{baseName} ({i})";
        return name;
    }

    private static string NewId(string name)
    {
        string safe = new string(name.Where(char.IsLetterOrDigit).ToArray());
        if (safe.Length == 0) safe = "profile";
        return $"{safe}-{Guid.NewGuid():N}"[..Math.Min(40, safe.Length + 9)];
    }

    private void Write(string id, UtilityProfile p)
    {
        Directory.CreateDirectory(AppPaths.ProfilesDir);
        AtomicFile.Write(PathFor(id), JsonSerializer.Serialize(p, Json.Options));
    }

    public UtilityProfile Clone(UtilityProfile source) =>
        JsonSerializer.Deserialize<UtilityProfile>(JsonSerializer.Serialize(source, Json.Options), Json.Options) ?? new UtilityProfile();

    public string Add(UtilityProfile p)
    {
        p.ProfileName = UniqueName(p.ProfileName);
        string id = NewId(p.ProfileName);
        Write(id, p);
        return id;
    }

    public string CreateBlank(string name) => Add(new UtilityProfile
    {
        ProfileName = name,
        GpuModel = Backend.Gpu?.Info.Name ?? string.Empty,
        Architecture = Backend.Gpu?.Info.Architecture ?? GpuArchitecture.Unknown
    });

    public string Duplicate(string id)
    {
        var source = id == ActiveId ? Current : _manager.LoadProfile(PathFor(id));
        if (source == null) return string.Empty;
        var copy = Clone(source);
        copy.ProfileName = UniqueName(source.ProfileName + " copy");
        return Add(copy);
    }

    public bool Rename(string id, string name)
    {
        if (string.IsNullOrWhiteSpace(name)) return false;
        if (id == ActiveId)
        {
            Current.ProfileName = name.Trim();
            SaveCurrent();
            return true;
        }

        var p = _manager.LoadProfile(PathFor(id));
        if (p == null) return false;
        p.ProfileName = name.Trim();
        Write(id, p);
        return true;
    }

    public bool Delete(string id)
    {
        if (id == ActiveId) return false;
        try
        {
            File.Delete(PathFor(id));
            return true;
        }
        catch (Exception ex)
        {
            LogService.Warn($"Delete profile: {ex.Message}");
            return false;
        }
    }

    public UtilityProfile? Activate(string id)
    {
        if (id == ActiveId) return Current;
        var target = _manager.LoadProfile(PathFor(id));
        if (target == null) return null;
        var previous = Current;
        previous.ProfileName = UniqueName(previous.ProfileName, ActiveId);
        Add(previous);
        Delete(id);
        Current = target;
        SaveCurrent();
        return Current;
    }

    public string Import(string path)
    {
        var loaded = _manager.LoadProfile(path);
        if (loaded == null) return string.Empty;
        foreach (var app in loaded.Apps)
        {
            app.RunOnStart = string.Empty;
            app.RunOnExit = string.Empty;
        }

        if (string.IsNullOrWhiteSpace(loaded.ProfileName)) loaded.ProfileName = Path.GetFileNameWithoutExtension(path);
        return Add(loaded);
    }

    public bool Export(string id, string path)
    {
        var p = id == ActiveId ? Current : _manager.LoadProfile(PathFor(id));
        if (p == null) return false;
        File.WriteAllText(path, JsonSerializer.Serialize(p, Json.Options));
        return true;
    }
}
