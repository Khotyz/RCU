using RedControlUtility.Models;
using RedControlUtility.Services;

namespace RedControlUtility.Desktop.Services;

public sealed record StoredProfile(string Id, UtilityProfile Profile, DateTime Modified, bool Active);

public sealed class GpuHandle
{
    public GpuHandle(GpuInfo info) => Info = info;

    public GpuInfo Info { get; }

    public TuningSettings ReadTuning() => RedControlUtility.App.Hardware.ReadTuning();
}

public sealed class ProfileStore
{
    public const string ActiveId = ProfileLibraryService.ActiveId;

    private static ProfileLibraryService Lib => RedControlUtility.App.Library;

    public UtilityProfile Current => RedControlUtility.App.CurrentProfile;

    public void SaveCurrent() => RedControlUtility.App.SaveCurrentProfile();

    public List<StoredProfile> List() => Lib.List().Select(e => new StoredProfile(e.Id, e.Profile, e.Modified, e.Active)).ToList();

    public bool NameTaken(string name, string? exceptId = null) => Lib.NameTaken(name, exceptId);

    public string CreateBlank(string name) => Lib.CreateBlank(name);

    public string Duplicate(string id) => Lib.Duplicate(id);

    public bool Rename(string id, string name) => Lib.Rename(id, name);

    public bool Delete(string id) => Lib.Delete(id);

    public string Import(string path)
    {
        var loaded = RedControlUtility.App.Profiles.LoadProfile(path);
        if (loaded == null) return string.Empty;
        if (string.IsNullOrWhiteSpace(loaded.ProfileName)) loaded.ProfileName = Path.GetFileNameWithoutExtension(path);
        return Lib.Import(loaded, loaded.ProfileName);
    }

    public bool Export(string id, string path) => !string.IsNullOrEmpty(Lib.Export(id, path));
}

public sealed class GameWatcher
{
    public event Action? Changed;

    public AppProfile? Active => RedControlUtility.App.Engine?.Active;

    public void Start()
    {
        var engine = RedControlUtility.App.Engine;
        if (engine != null) engine.ActiveChanged += _ => Changed?.Invoke();
    }
}

public static class Backend
{
    public static SettingsService Settings => RedControlUtility.App.Settings;
    public static ProfileStore Store { get; } = new();
    public static GameWatcher Watcher { get; } = new();
    public static IReadOnlyList<GpuHandle> Gpus { get; private set; } = Array.Empty<GpuHandle>();
    public static GpuHandle? Gpu { get; private set; }
    public static TuningCapabilities Caps => RedControlUtility.App.Hardware.Caps.Tuning;

    public static event Action? StateChanged;

    public static void Start()
    {
        RedControlUtility.App.Initialize(Environment.GetCommandLineArgs());
        Watcher.Start();
        Refresh();
        _ = RedControlUtility.App.StartServicesAsync();
    }

    public static void Refresh()
    {
        var hw = RedControlUtility.App.Hardware;
        Gpus = hw.AllGpus.Select(g => new GpuHandle(g)).ToList();
        Gpu = Gpus.FirstOrDefault(g => g.Info.Name == hw.CurrentGpu.Name) ?? Gpus.FirstOrDefault() ?? new GpuHandle(hw.CurrentGpu);
        StateChanged?.Invoke();
    }

    public static void SelectGpu(int index)
    {
        RedControlUtility.App.Hardware.SelectGpu(index);
        Settings.Current.GpuIndex = index;
        Settings.Save();
        Refresh();
    }

    public static async Task<ApplyReport> ApplyAsync(TuningSettings tuning, bool persist = true)
    {
        var report = await Task.Run(() => RedControlUtility.App.Hardware.ApplyTuning(tuning, "manual"));
        StateChanged?.Invoke();
        return report;
    }

    public static async Task<ApplyReport> ResetAsync()
    {
        var report = new ApplyReport();
        var result = await Task.Run(() => RedControlUtility.App.Hardware.ResetTuningToFactory());
        report.Add("Tuning", result);
        StateChanged?.Invoke();
        return report;
    }
}

public static class ProfileActions
{
    public static event Action? Changed;

    public static async Task<ApplyReport?> ActivateAsync(string id)
    {
        var report = await RedControlUtility.App.SwitchProfileAsync(id);
        Changed?.Invoke();
        return report;
    }

    public static void Notify() => Changed?.Invoke();
}
