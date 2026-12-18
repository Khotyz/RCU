using RedControlUtility.Models;
using RedControlUtility.Services;

namespace RedControlUtility.Linux.App.Services;

public static class ProfileActions
{
    public static event Action? Changed;

    public static async Task<ApplyReport?> ActivateAsync(string id)
    {
        var profile = Backend.Store.Activate(id);
        if (profile == null) return null;
        ApplyReport report;
        if (profile.Tuning.HasValues()) report = await Backend.ApplyAsync(profile.Tuning);
        else report = await Backend.ResetAsync();
        Tray.Rebuild();
        Changed?.Invoke();
        return report;
    }

    public static void Notify()
    {
        Tray.Rebuild();
        Changed?.Invoke();
    }
}
