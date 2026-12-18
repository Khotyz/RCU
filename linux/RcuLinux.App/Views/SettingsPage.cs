using System.Diagnostics;
using Avalonia.Controls;
using RedControlUtility.Linux.App.Services;
using RedControlUtility.Services;
using Diag = RedControlUtility.Linux.App.Services.Diagnostics;

namespace RedControlUtility.Linux.App.Views;

public sealed class SettingsPage : PageBase
{
    public override Control Build()
    {
        var s = Backend.Settings.Current;
        var root = Ui.Stack(8, Ui.PageTitle(UiHelper.L("Settings.Title")));

        var langs = LocalizationService.Supported;
        string current = string.IsNullOrWhiteSpace(s.Language) ? UiHelper.Localization.Language : s.Language;
        int langIndex = Math.Max(0, langs.ToList().FindIndex(l => l.Code == current));
        var general = Ui.Stack(10,
            Ui.Section(UiHelper.L("Settings.GroupGeneral")),
            Ui.Row(UiHelper.L("Settings.Language"), Ui.Combo(langs.Select(l => l.Name), langIndex, i =>
            {
                s.Language = langs[i].Code;
                Backend.Settings.Save();
                UiHelper.Localization.LoadLanguage(langs[i].Code);
            }), UiHelper.L("Settings.LanguageTip")),
            Ui.Row(UiHelper.L("Settings.Theme"), Ui.Combo(Theme.Names.Select(n => UiHelper.L(n.Key)), Math.Max(0, Theme.Names.ToList().FindIndex(n => n.Id == s.Theme)), i =>
            {
                s.Theme = Theme.Names[i].Id;
                Backend.Settings.Save();
                Theme.Apply(s.Theme);
            }), UiHelper.L("Linux.ThemeTip")),
            Ui.Row(UiHelper.L("Settings.AutoRevert"), Ui.Toggle(s.AutoRevertTuning, v => { s.AutoRevertTuning = v; Backend.Settings.Save(); }, UiHelper.L("Settings.AutoRevertTip"))),
            Ui.Row(UiHelper.L("Tuning.ConfirmTitle"), Ui.Toggle(s.ConfirmTuning, v => { s.ConfirmTuning = v; Backend.Settings.Save(); })));
        root.Children.Add(Ui.Card(general));

        var apps = Ui.Stack(10,
            Ui.Section(UiHelper.L("Settings.GroupApps")),
            Ui.Row(UiHelper.L("Settings.PerApp"), Ui.Toggle(s.PerAppProfilesEnabled, v => { s.PerAppProfilesEnabled = v; Backend.Settings.Save(); })));
        root.Children.Add(Ui.Card(apps));

        var startup = Ui.Stack(10,
            Ui.Section(UiHelper.L("Settings.GroupStartup")),
            Ui.Row(UiHelper.L("Linux.Settings.Autostart"), Ui.Toggle(s.StartWithWindows, v =>
            {
                s.StartWithWindows = v;
                Backend.Settings.Save();
                if (!Autostart.Set(v, s.StartMinimized)) MainWindow.Toast(UiHelper.L("Settings.StartupFailed"), true);
            })),
            Ui.Row(UiHelper.L("Settings.StartMinimized"), Ui.Toggle(s.StartMinimized, v => { s.StartMinimized = v; Backend.Settings.Save(); }, UiHelper.L("Settings.StartMinimizedTip"))),
            Ui.Row(UiHelper.L("Settings.MinimizeToTray"), Ui.Toggle(s.MinimizeToTray, v => { s.MinimizeToTray = v; Backend.Settings.Save(); }, UiHelper.L("Linux.Settings.TrayTip"))));
        root.Children.Add(Ui.Card(startup));

        var versionText = new TextBlock { Foreground = Theme.Muted, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center, Text = UiHelper.L("Settings.UpdateVersion", UpdateNotice.CurrentText) };
        var updates = Ui.Stack(10,
            Ui.Section(UiHelper.L("Settings.GroupUpdates")),
            Ui.Row(UiHelper.L("Settings.UpdateAuto"), Ui.Toggle(s.CheckForUpdates, v => { s.CheckForUpdates = v; Backend.Settings.Save(); }, UiHelper.L("Settings.UpdateAutoTip"))),
            Ui.Row(UiHelper.L("Settings.UpdateCheck"), Ui.Horizontal(12, Ui.Button(UiHelper.L("Settings.UpdateCheck"), () => _ = CheckUpdateAsync(versionText)), versionText)));
        root.Children.Add(Ui.Card(updates));

        var gpus = Backend.Gpus;
        var hardware = Ui.Stack(10, Ui.Section(UiHelper.L("Settings.GroupHardware")));
        if (gpus.Count > 1)
        {
            hardware.Children.Add(Ui.Row(UiHelper.L("Settings.Gpu"), Ui.Combo(gpus.Select(g => g.Info.Name), s.GpuIndex, i =>
            {
                s.GpuIndex = i;
                Backend.Settings.Save();
                Backend.SelectGpu(i);
                MainWindow.Toast(UiHelper.L("Settings.GpuChanged"));
            })));
        }

        int interval = Math.Max(0, Array.IndexOf(SettingsService.IntervalPresets, s.SensorIntervalMs));
        hardware.Children.Add(Ui.Row(UiHelper.L("Settings.SensorInterval"), Ui.Combo(SettingsService.IntervalPresets.Select(p => p < 1000 ? $"{p} ms" : $"{p / 1000} s"), interval, i =>
        {
            s.SensorIntervalMs = SettingsService.IntervalPresets[i];
            Backend.Settings.Save();
            Sensors.Restart();
        }), UiHelper.L("Settings.SensorIntervalTip")));
        var shaderText = new TextBlock { Foreground = Theme.Muted };
        hardware.Children.Add(Ui.Row(UiHelper.L("Settings.ClearShader"), Ui.Horizontal(12, Ui.Button(UiHelper.L("Apps.ClearShader"), () =>
        {
            var r = ShaderCache.Clear(ShaderCache.GlobalDirs());
            shaderText.Text = UiHelper.L("Apps.ShaderCleared", r.Files, ShaderCache.Size(r.Bytes));
        }), shaderText)));
        root.Children.Add(Ui.Card(hardware));

        var diag = Ui.Stack(10,
            Ui.Section(UiHelper.L("Settings.GroupDiag")),
            Ui.Wrap(
                Ui.Button(UiHelper.L("Settings.CopyDiag"), () => _ = CopyAsync()),
                Ui.Button(UiHelper.L("Linux.Settings.ShowDiag"), () => _ = Dialogs.MessageAsync(UiHelper.L("Diag.Title"), Diag.Report())),
                Ui.Button(UiHelper.L("Settings.OpenLogs"), OpenLogs, false, UiHelper.L("Settings.OpenLogsTip")),
                Ui.Button(UiHelper.L("Linux.Settings.HelperCheck"), () => _ = CheckHelperAsync())));
        root.Children.Add(Ui.Card(diag));
        root.Children.Add(Ui.Muted("Red Control Utility " + (typeof(SettingsPage).Assembly.GetName().Version?.ToString(3) ?? string.Empty)));
        return root;
    }

    private static async Task CopyAsync()
    {
        var clip = Dialogs.Owner?.Clipboard;
        if (clip == null) return;
        await clip.SetTextAsync(Diag.Report());
        MainWindow.Toast(UiHelper.L("Settings.Copied"));
    }

    private static void OpenLogs()
    {
        try
        {
            Process.Start(new ProcessStartInfo("xdg-open", AppPaths.LogDir) { UseShellExecute = false });
        }
        catch (Exception ex)
        {
            LogService.Warn($"Open logs: {ex.Message}");
            MainWindow.Toast(UiHelper.L("Settings.OpenLogsFailed"), true);
        }
    }

    private static async Task CheckUpdateAsync(TextBlock status)
    {
        status.Text = UiHelper.L("Settings.UpdateChecking");
        var (ok, newer) = await UpdateNotice.CheckAsync();
        status.Text = !ok ? UiHelper.L("Settings.UpdateFailed") : newer == null ? UiHelper.L("Settings.UpdateLatest", UpdateNotice.CurrentText) : UiHelper.L("Settings.UpdateFound", newer.Version.ToString(3));
    }

    private static async Task CheckHelperAsync()
    {
        bool ok = await Backend.ProbeHelperAsync();
        MainWindow.Toast(ok ? UiHelper.L("Linux.Helper.Ok") : Backend.DescribeHelperError(Backend.LastHelperError), !ok);
    }
}
