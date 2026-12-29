using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Threading;
using RedControlUtility.Models;
using RedControlUtility.Services;

namespace RedControlUtility.Desktop.Views;

public static class Safety
{
    public static async Task<bool> ConfirmKeepAsync(int seconds)
    {
        var owner = Dialogs.Owner;
        if (owner == null) return true;
        int left = seconds;
        bool keep = false;
        var text = new TextBlock { TextWrapping = Avalonia.Media.TextWrapping.Wrap, Foreground = Skin.Text, Text = UiHelper.L("Safe.Text", left) };
        var dlg = new Window
        {
            Title = UiHelper.L("Safe.Title"),
            Width = 460,
            SizeToContent = SizeToContent.Height,
            CanResize = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Background = Skin.Window
        };
        var ok = Ui.Button(UiHelper.L("Safe.Keep"), () => { keep = true; dlg.Close(); }, true);
        var revert = Ui.Button(UiHelper.L("Safe.Revert"), () => dlg.Close());
        var buttons = Ui.Horizontal(8, ok, revert);
        buttons.HorizontalAlignment = HorizontalAlignment.Right;
        dlg.Content = new Border { Padding = new Avalonia.Thickness(20), Child = Ui.Stack(16, new TextBlock { Text = UiHelper.L("Safe.Title"), FontSize = 16, FontWeight = Avalonia.Media.FontWeight.SemiBold, Foreground = Skin.Text }, text, buttons) };
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        timer.Tick += (_, _) =>
        {
            left--;
            if (left <= 0)
            {
                timer.Stop();
                dlg.Close();
            }
            else
            {
                text.Text = UiHelper.L("Safe.Text", left);
            }
        };
        timer.Start();
        await Dialogs.ShowThemed(dlg, owner);
        timer.Stop();
        return keep;
    }

    public static async Task<(ApplyReport Report, bool Kept)> ApplyTuningSafeAsync(TuningSettings settings)
    {
        var hw = RedControlUtility.App.Hardware;
        var before = await Task.Run(() => hw.ReadTuning());
        try { File.WriteAllText(AppPaths.PendingFlag, DateTime.Now.ToString("o")); } catch { }

        UiHelper.LastTuningApplyUtc = DateTime.UtcNow;
        var report = await Task.Run(() => hw.ApplyTuning(settings));
        UiHelper.LastTuningApplyUtc = DateTime.UtcNow;
        bool kept = true;
        if (report.AnyOk && RedControlUtility.App.Settings.Current.AutoRevertTuning)
        {
            kept = await ConfirmKeepAsync(15);
            if (!kept)
            {
                var back = await Task.Run(() => hw.ApplyTuning(before, "revert"));
                LogService.Info($"Tuning reverted: {back.Summary}");
                UiHelper.LastTuningApplyUtc = DateTime.UtcNow;
            }
        }

        try { File.Delete(AppPaths.PendingFlag); } catch { }
        if (kept && report.AnyOk)
        {
            TuningPersistenceService.Remember(settings);
            try
            {
                var after = await Task.Run(() => hw.ReadTuning());
                report.Changes = TuningDiff.Describe(before, after, settings);
            }
            catch (Exception ex)
            {
                LogService.Warn($"Tuning diff: {ex.Message}");
            }
        }

        return (report, kept);
    }

    public static async Task<ApplyReport?> OfferRestoreBaselineAsync()
    {
        var baseline = DriverBaselineService.Load();
        if (baseline == null || !baseline.Tuning.HasValues()) return null;
        bool yes = await Dialogs.ConfirmAsync(UiHelper.L("Baseline.Title"), UiHelper.L("Baseline.Text", baseline.CapturedUtc.ToLocalTime().ToString("g")), UiHelper.L("Baseline.Restore"));
        if (!yes) return null;
        var (report, _) = await ApplyTuningSafeAsync(baseline.Tuning);
        return report;
    }

    public static void Report(ApplyReport report)
    {
        if (report.Empty) MainWindow.Toast(UiHelper.L("Msg.NothingToApply"));
        else if (report.AllOk) MainWindow.Toast(UiHelper.L("Msg.Applied") + (report.Changes.Length > 0 ? "\n" + report.Changes : string.Empty));
        else if (report.AnyOk) MainWindow.Toast(UiHelper.L("Msg.AppliedPartial") + "\n" + report.Detail, true);
        else MainWindow.Toast(UiHelper.L("Msg.ApplyFailed") + "\n" + report.Detail, true);
    }
}
