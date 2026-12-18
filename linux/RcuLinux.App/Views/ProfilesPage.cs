using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using RedControlUtility.Linux.App.Services;
using RedControlUtility.Models;
using RedControlUtility.Services;

namespace RedControlUtility.Linux.App.Views;

public sealed class ProfilesPage : PageBase
{
    public override Control Build()
    {
        var root = Ui.Stack(8, Ui.PageTitle(UiHelper.L("Profiles.Title")));
        root.Children.Add(Ui.Card(Ui.Stack(8,
            Ui.Section(UiHelper.L("Profiles.Library")),
            Ui.Muted(UiHelper.L("Profiles.LibraryHint")),
            Ui.Wrap(
                Ui.Button(UiHelper.L("Profiles.New"), () => _ = CreateAsync(), false, UiHelper.L("Profiles.NewTip")),
                Ui.Button(UiHelper.L("Profiles.Import"), () => _ = ImportAsync(), false, UiHelper.L("Profiles.ImportTip"))))));
        foreach (var entry in Backend.Store.List()) root.Children.Add(Row(entry));
        return root;
    }

    private static string Meta(StoredProfile e) => UiHelper.L("Profiles.RowMeta", e.Profile.Architecture.DisplayName(), e.Profile.Apps.Count, DateTime.Now.ToString("g"));

    private static string Parts(TuningSettings t)
    {
        var parts = new List<string>();
        if (t.GpuMinMhz != null && t.GpuMaxMhz != null) parts.Add(UiHelper.L("Profiles.T.GpuRange", t.GpuMinMhz, t.GpuMaxMhz));
        else if (t.GpuMaxMhz != null) parts.Add(UiHelper.L("Profiles.T.GpuMax", t.GpuMaxMhz));
        else if (t.GpuMinMhz != null) parts.Add(UiHelper.L("Profiles.T.GpuMin", t.GpuMinMhz));
        if (t.VoltageOffsetMv != null) parts.Add(UiHelper.L("Linux.Profiles.T.Offset", t.VoltageOffsetMv));
        if (t.PowerLimitPercent != null) parts.Add(UiHelper.L("Profiles.T.Power", t.PowerLimitPercent.Value > 0 ? $"+{t.PowerLimitPercent.Value}" : t.PowerLimitPercent.Value.ToString()));
        if (t.VramMaxMhz != null) parts.Add(UiHelper.L("Profiles.T.Vram", t.VramMaxMhz));
        if (t.ZeroRpm != null) parts.Add(UiHelper.L(t.ZeroRpm == true ? "Profiles.T.ZeroOn" : "Profiles.T.ZeroOff"));
        if (t.FanCurve is { Count: > 0 }) parts.Add(UiHelper.L("Profiles.T.FanCurve", t.FanCurve.Count));
        return parts.Count == 0 ? UiHelper.L("Profiles.NoTuning") : string.Join(" · ", parts);
    }

    private Control Row(StoredProfile e)
    {
        var title = Ui.Horizontal(8, new TextBlock { Text = e.Profile.ProfileName, FontSize = 14, FontWeight = Avalonia.Media.FontWeight.SemiBold, Foreground = Theme.Text });
        if (e.Active) title.Children.Add(new TextBlock { Text = UiHelper.L("Profiles.Active"), Foreground = Theme.Accent, VerticalAlignment = VerticalAlignment.Center });
        var buttons = new List<Control>();
        if (!e.Active) buttons.Add(Ui.Button(UiHelper.L("Profiles.Activate"), () => _ = ActivateAsync(e), true));
        buttons.Add(Ui.Button(UiHelper.L("Profiles.Rename"), () => _ = RenameAsync(e)));
        buttons.Add(Ui.Button(UiHelper.L("Profiles.Duplicate"), () => Duplicate(e)));
        buttons.Add(Ui.Button(UiHelper.L("Profiles.Export"), () => _ = ExportAsync(e)));
        if (!e.Active) buttons.Add(Ui.Button(UiHelper.L("Profiles.Delete"), () => _ = DeleteAsync(e)));
        return Ui.Card(Ui.Stack(4, title, Ui.Muted(Parts(e.Profile.Tuning)), Ui.Muted(Meta(e)), Ui.Wrap(buttons.ToArray())));
    }

    private static async Task ActivateAsync(StoredProfile e)
    {
        var report = await ProfileActions.ActivateAsync(e.Id);
        if (report == null)
        {
            MainWindow.Toast(UiHelper.L("Profiles.Failed"), true);
            return;
        }

        MainWindow.Toast(report.Summary, !report.AnyOk);
    }

    private static async Task CreateAsync()
    {
        string? name = await Dialogs.PromptAsync(UiHelper.L("Profiles.New"), UiHelper.L("Profiles.Name"));
        if (string.IsNullOrWhiteSpace(name)) return;
        if (Backend.Store.NameTaken(name))
        {
            MainWindow.Toast(UiHelper.L("Profiles.NameTaken"), true);
            return;
        }

        Backend.Store.CreateBlank(name);
        MainWindow.Toast(UiHelper.L("Profiles.Created", name) + " " + UiHelper.L("Profiles.CreatedHint"));
        ProfileActions.Notify();
    }

    private static async Task RenameAsync(StoredProfile e)
    {
        string? name = await Dialogs.PromptAsync(UiHelper.L("Profiles.Rename"), e.Profile.ProfileName);
        if (string.IsNullOrWhiteSpace(name) || name == e.Profile.ProfileName) return;
        if (Backend.Store.NameTaken(name, e.Id))
        {
            MainWindow.Toast(UiHelper.L("Profiles.NameTaken"), true);
            return;
        }

        Backend.Store.Rename(e.Id, name);
        ProfileActions.Notify();
    }

    private static void Duplicate(StoredProfile e)
    {
        string id = Backend.Store.Duplicate(e.Id);
        if (id.Length == 0)
        {
            MainWindow.Toast(UiHelper.L("Profiles.Failed"), true);
            return;
        }

        var copy = Backend.Store.List().FirstOrDefault(p => p.Id == id);
        MainWindow.Toast(UiHelper.L("Profiles.Duplicated", copy?.Profile.ProfileName ?? string.Empty));
        ProfileActions.Notify();
    }

    private static async Task DeleteAsync(StoredProfile e)
    {
        if (!await Dialogs.ConfirmAsync(UiHelper.L("Profiles.Delete"), UiHelper.L("Profiles.DeleteConfirm", e.Profile.ProfileName))) return;
        Backend.Store.Delete(e.Id);
        ProfileActions.Notify();
    }

    private static async Task ExportAsync(StoredProfile e)
    {
        string? path = await Dialogs.SaveFileAsync(UiHelper.L("Profiles.Export"), e.Profile.ProfileName + ".json", "json");
        if (path == null) return;
        try
        {
            MainWindow.Toast(Backend.Store.Export(e.Id, path) ? UiHelper.L("Profiles.Exported") : UiHelper.L("Profiles.Failed"), false);
        }
        catch (Exception ex)
        {
            LogService.Warn($"Export: {ex.Message}");
            MainWindow.Toast(UiHelper.L("Profiles.Failed"), true);
        }
    }

    private static async Task ImportAsync()
    {
        string? path = await Dialogs.PickFileAsync(UiHelper.L("Profiles.FileFilter"), "*.json");
        if (path == null) return;
        string id = Backend.Store.Import(path);
        if (id.Length == 0)
        {
            MainWindow.Toast(UiHelper.L("Profiles.Invalid"), true);
            return;
        }

        var added = Backend.Store.List().FirstOrDefault(p => p.Id == id);
        MainWindow.Toast(UiHelper.L("Profiles.ImportedAsNew", added?.Profile.ProfileName ?? string.Empty));
        ProfileActions.Notify();
    }
}
