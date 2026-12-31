using RedControlUtility.Desktop.Services;
using RedControlUtility.Services;

namespace RedControlUtility.Desktop.Views;

public static class FpsAccess
{
    public static event Action? Changed;

    public static async Task RunAsync()
    {
        if (!await Dialogs.ConfirmAsync(UiHelper.L("Fps.ConfirmTitle"), UiHelper.L("Fps.ConfirmText"), UiHelper.L("Fps.ConfirmButton"))) return;
        bool ok = await Task.Run(ProcessElevation.GrantTraceAccess);
        if (!ok)
        {
            MainWindow.Toast(UiHelper.L("Fps.Failed"), true);
            return;
        }

        Backend.Settings.Current.TraceGroupAdded = true;
        Backend.Settings.Save();
        Changed?.Invoke();
        if (await Dialogs.ConfirmAsync(UiHelper.L("Fps.SignOutTitle"), UiHelper.L("Fps.SignOutMessage"), UiHelper.L("Fps.SignOut"))) ProcessElevation.SignOut();
    }

    public static TraceAccessState State() => ProcessElevation.TraceState(Backend.Settings.Current.TraceGroupAdded);
}
