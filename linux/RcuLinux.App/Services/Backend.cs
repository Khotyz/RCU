using RedControlUtility.Models;
using RedControlUtility.Services;
using RedControlUtility.Services.Adlx;

namespace RedControlUtility.Linux.App.Services;

public static class Backend
{
    public static SettingsService Settings { get; } = new();
    public static ProfileStore Store { get; } = new();
    public static HelperClient Helper { get; } = new();
    public static IReadOnlyList<AmdGpu> Gpus { get; private set; } = Array.Empty<AmdGpu>();
    public static AmdGpu? Gpu { get; private set; }
    public static TuningCapabilities Caps { get; private set; } = new();
    public static GameWatcher Watcher { get; } = new();
    public static string LastHelperError { get; private set; } = string.Empty;
    public static bool HelperOnline { get; private set; }

    public static event Action? StateChanged;

    public static void Start()
    {
        Settings.Load();
        string lang = Settings.Current.Language;
        if (string.IsNullOrWhiteSpace(lang)) lang = LocalizationService.DetectSystemLanguage();
        UiHelper.Localization.LoadLanguage(lang);
        SelectGpu(Settings.Current.GpuIndex);
        Store.Load();
        Watcher.Start();
        Sensors.Start();
        _ = ProbeHelperAsync();
    }

    public static void SelectGpu(int index)
    {
        Gpus = AmdGpu.Discover();
        if (Gpus.Count == 0)
        {
            Gpu = null;
            Caps = new TuningCapabilities();
            return;
        }

        Gpu = Gpus[Math.Clamp(index, 0, Gpus.Count - 1)];
        Caps = Gpu.ReadCapabilities();
        Settings.Current.GpuIndex = Array.IndexOf(Gpus.ToArray(), Gpu);
    }

    public static void RefreshCaps()
    {
        if (Gpu != null) Caps = Gpu.ReadCapabilities();
        StateChanged?.Invoke();
    }

    public static async Task<bool> ProbeHelperAsync()
    {
        var response = await Helper.CallAsync(new HelperRequest { Op = HelperOps.Hello });
        HelperOnline = response.Ok;
        LastHelperError = response.Ok ? string.Empty : response.Error ?? "unreachable";
        StateChanged?.Invoke();
        return response.Ok;
    }

    public static string DescribeHelperError(string? error) => error switch
    {
        "helper-missing" => UiHelper.L("Linux.Helper.Missing"),
        "denied" => UiHelper.L("Linux.Helper.Denied"),
        "timeout" => UiHelper.L("Linux.Helper.Timeout"),
        null or "" => UiHelper.L("Linux.Helper.Unreachable"),
        _ => UiHelper.L("Linux.Helper.Failed", error)
    };

    public static async Task<ApplyReport> ApplyAsync(TuningSettings tuning, bool persist = true)
    {
        var report = new ApplyReport();
        if (Gpu == null)
        {
            report.Add(UiHelper.L("Linux.Gpu.None"), AdlxResult.NotSupported);
            return report;
        }

        var response = await Helper.CallAsync(new HelperRequest { Op = HelperOps.Apply, Card = Gpu.Card, Tuning = tuning, Persist = persist });
        HelperOnline = response.Error is not ("helper-missing" or "denied" or "unreachable" or "timeout");
        if (!response.Ok && response.Items.Count == 0)
        {
            LastHelperError = response.Error ?? string.Empty;
            report.Add(DescribeHelperError(response.Error), AdlxResult.Fail);
            StateChanged?.Invoke();
            return report;
        }

        LastHelperError = string.Empty;
        RefreshCaps();
        return response.ToReport();
    }

    public static async Task<ApplyReport> ResetAsync()
    {
        var report = new ApplyReport();
        if (Gpu == null)
        {
            report.Add(UiHelper.L("Linux.Gpu.None"), AdlxResult.NotSupported);
            return report;
        }

        var response = await Helper.CallAsync(new HelperRequest { Op = HelperOps.Reset, Card = Gpu.Card });
        if (!response.Ok && response.Items.Count == 0)
        {
            report.Add(DescribeHelperError(response.Error), AdlxResult.Fail);
            return report;
        }

        RefreshCaps();
        return response.ToReport();
    }
}
