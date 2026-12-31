using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using RedControlUtility.Desktop.Services;
using RedControlUtility.Models;
using RedControlUtility.Services;

namespace RedControlUtility.Desktop.Views;

public sealed class ProfilesPage : PageBase
{
    private bool _loading = true;
    private TextBox _name = new();
    private TextBlock _summary = new();
    private VStack _list = new() { Spacing = 8 };
    private ToggleSwitch _hotkeyToggle = new();
    private HotkeyPicker _hotkey = new();

    public override Control Build()
    {
        var root = Ui.Stack(8, Ui.PageTitle(UiHelper.L("Profiles.Title")));

        _name = new TextBox { Width = 360, HorizontalAlignment = HorizontalAlignment.Left };
        _name.LostFocus += (_, _) =>
        {
            if (_loading) return;
            CommitName();
            BuildList();
        };
        _summary = new TextBlock { Foreground = Skin.Muted, TextWrapping = TextWrapping.Wrap };
        var current = Ui.Stack(10,
            Field(UiHelper.L("Profiles.Name"), _name),
            _summary,
            Ui.Wrap(
                Ui.Button(UiHelper.L("Profiles.ApplyNow"), () => _ = ApplyAsync(), true),
                Ui.Button(UiHelper.L("Profiles.Capture"), () => _ = CaptureAsync())));
        root.Children.Add(Ui.Card(current));

        var library = Ui.Stack(10,
            Ui.Section(UiHelper.L("Profiles.Library")),
            Ui.Muted(UiHelper.L("Profiles.LibraryHint")),
            Ui.Wrap(
                Ui.Button(UiHelper.L("Profiles.New"), () => _ = NewAsync(), true, UiHelper.L("Profiles.NewTip")),
                Ui.Button(UiHelper.L("Profiles.Import"), () => _ = ImportAsync(), false, UiHelper.L("Profiles.ImportTip")),
                Ui.Button(UiHelper.L("Profiles.ImportAdrenalin"), () => _ = ImportAdrenalinAsync(), false, UiHelper.L("Profiles.ImportAdrenalinTip"))),
            _list);
        root.Children.Add(Ui.Card(library));

        _hotkeyToggle = Ui.Toggle(false, _ => HotkeyChanged(), UiHelper.L("Profiles.HotkeyTip"));
        _hotkey = new HotkeyPicker();
        _hotkey.Changed += HotkeyChanged;
        ToolTip.SetTip(_hotkey, UiHelper.L("Settings.OverlayHotkeyKeysTip"));
        root.Children.Add(Ui.Card(Ui.Stack(6,
            Ui.Row(UiHelper.L("Profiles.Hotkey"), _hotkeyToggle, UiHelper.L("Profiles.HotkeyTip")),
            Ui.Row(UiHelper.L("Settings.OverlayHotkeyKeys"), _hotkey))));

        Load();
        return root;
    }

    private static Control Field(string header, Control input)
    {
        var panel = new StackPanel { Spacing = 4 };
        panel.Children.Add(new TextBlock { Text = header, FontSize = 12, Foreground = Skin.Muted });
        panel.Children.Add(input);
        return panel;
    }

    public override void Stop()
    {
        CommitName();
        RedControlUtility.App.SaveCurrentProfile();
    }

    private void Load()
    {
        _loading = true;
        var p = RedControlUtility.App.CurrentProfile;
        _name.Text = p.ProfileName;
        _summary.Text = UiHelper.L("Profiles.Summary", p.GpuModel, p.Architecture, p.Apps.Count);
        var s = Backend.Settings.Current;
        _hotkeyToggle.IsChecked = s.ProfileHotkeyEnabled;
        _hotkey.Set(s.ProfileHotkeyMods, s.ProfileHotkeyKey);
        _hotkey.IsEnabled = s.ProfileHotkeyEnabled;
        _loading = false;
        BuildList();
    }

    private void HotkeyChanged()
    {
        if (_loading) return;
        var s = Backend.Settings.Current;
        s.ProfileHotkeyMods = _hotkey.Mods;
        s.ProfileHotkeyKey = _hotkey.Key;
        s.ProfileHotkeyEnabled = _hotkeyToggle.IsChecked == true;
        _hotkey.IsEnabled = s.ProfileHotkeyEnabled;
        bool ok = HotkeyService.Shared.Apply(HotkeyService.SlotNextProfile, s.ProfileHotkeyEnabled, s.ProfileHotkeyMods, s.ProfileHotkeyKey);
        Backend.Settings.Save();
        if (!ok && s.ProfileHotkeyEnabled) MainWindow.Toast(UiHelper.L("Settings.OverlayHotkeyFailed"), true);
    }

    private void CommitName()
    {
        string name = (_name.Text ?? string.Empty).Trim();
        if (name.Length == 0 || RedControlUtility.App.Library.NameTaken(name, ProfileLibraryService.ActiveId))
        {
            _name.Text = RedControlUtility.App.CurrentProfile.ProfileName;
            return;
        }

        if (name != RedControlUtility.App.CurrentProfile.ProfileName)
        {
            RedControlUtility.App.CurrentProfile.ProfileName = name;
            RedControlUtility.App.SaveCurrentProfile();
        }
    }

    private void BuildList()
    {
        _list.Children.Clear();
        foreach (var entry in RedControlUtility.App.Library.List()) _list.Children.Add(BuildRow(entry));
    }

    private Control BuildRow(ProfileEntry entry)
    {
        var stack = new VStack { Spacing = 6 };
        var head = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        head.Children.Add(new TextBlock { Text = entry.Profile.ProfileName, FontSize = 15, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center, Foreground = Skin.Text, TextTrimming = TextTrimming.CharacterEllipsis });
        if (entry.Active)
        {
            head.Children.Add(new Border
            {
                Background = Skin.Accent,
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(8, 1, 8, 2),
                VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock { Text = UiHelper.L("Profiles.Active"), FontSize = 12, Foreground = new SolidColorBrush(Skin.Colors.Window) }
            });
        }

        stack.Children.Add(head);
        stack.Children.Add(Ui.Muted(ProfileLibraryService.Meta(entry)));

        var chips = new WrapPanel { Margin = new Thickness(0, 2, 0, 0) };
        var parts = ProfileLibraryService.Parts(entry.Profile.Tuning);
        if (parts.Count == 0) parts.Add(UiHelper.L("Profiles.NoTuning"));
        foreach (string part in parts)
        {
            chips.Children.Add(new Border
            {
                Background = Skin.Surface,
                BorderBrush = Skin.Border,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(8, 3),
                Margin = new Thickness(0, 0, 6, 6),
                Child = new TextBlock { Text = part, FontSize = 13, Foreground = Skin.Text }
            });
        }

        stack.Children.Add(chips);

        var buttons = new List<Control>();
        string id = entry.Id;
        if (!entry.Active) buttons.Add(Ui.Button(UiHelper.L("Profiles.Activate"), () => _ = ActivateAsync(id), true));
        buttons.Add(Ui.Button(UiHelper.L("Profiles.Rename"), () => _ = RenameAsync(id)));
        buttons.Add(Ui.Button(UiHelper.L("Profiles.Duplicate"), () => Duplicate(id)));
        buttons.Add(Ui.Button(UiHelper.L("Profiles.Export"), () => _ = ExportAsync(id)));
        if (!entry.Active) buttons.Add(Ui.Button(UiHelper.L("Profiles.Delete"), () => _ = DeleteAsync(id)));
        stack.Children.Add(Ui.Wrap(buttons.ToArray()));

        var card = Ui.Card(stack);
        if (entry.Active)
        {
            card.BorderBrush = Skin.Accent;
            card.BorderThickness = new Thickness(2);
        }

        return card;
    }

    private async Task ActivateAsync(string id)
    {
        try
        {
            var entry = RedControlUtility.App.Library.Find(id);
            if (entry == null) return;
            var now = RedControlUtility.App.Hardware.CurrentGpu.Architecture;
            var arch = entry.Profile.Architecture;
            if (arch != GpuArchitecture.Unknown && now != GpuArchitecture.Unknown && arch != now)
            {
                if (!await Dialogs.ConfirmAsync(UiHelper.L("Arch.Title"), UiHelper.L("Arch.Message", arch.DisplayName(), now.DisplayName()), UiHelper.L("Arch.Apply"))) return;
            }

            CommitName();
            var report = await ProfileActions.ActivateAsync(id);
            Load();
            if (report != null) Safety.Report(report);
        }
        catch (Exception ex)
        {
            LogService.Error($"Activate profile: {ex.Message}");
            MainWindow.Toast(UiHelper.L("Profiles.Failed") + " " + ex.Message, true);
        }
    }

    private async Task RenameAsync(string id)
    {
        var entry = RedControlUtility.App.Library.Find(id);
        if (entry == null) return;
        string? name = await Dialogs.PromptAsync(UiHelper.L("Profiles.Rename"), entry.Profile.ProfileName);
        if (name == null) return;
        if (!RedControlUtility.App.Library.Rename(id, name))
        {
            MainWindow.Toast(UiHelper.L("Profiles.NameTaken"), true);
            return;
        }

        Load();
        ProfileActions.Notify();
    }

    private void Duplicate(string id)
    {
        try
        {
            CommitName();
            string newId = RedControlUtility.App.Library.Duplicate(id);
            Load();
            ProfileActions.Notify();
            MainWindow.Toast(UiHelper.L("Profiles.Duplicated", RedControlUtility.App.Library.Find(newId)?.Profile.ProfileName ?? string.Empty));
        }
        catch (Exception ex)
        {
            LogService.Error($"Duplicate profile: {ex.Message}");
            MainWindow.Toast(UiHelper.L("Profiles.Failed") + " " + ex.Message, true);
        }
    }

    private async Task DeleteAsync(string id)
    {
        var entry = RedControlUtility.App.Library.Find(id);
        if (entry == null) return;
        if (!await Dialogs.ConfirmAsync(UiHelper.L("Profiles.Delete"), UiHelper.L("Profiles.DeleteConfirm", entry.Profile.ProfileName), UiHelper.L("Profiles.Delete"))) return;
        RedControlUtility.App.Library.Delete(id);
        Load();
        ProfileActions.Notify();
    }

    private async Task NewAsync()
    {
        string? name = await Dialogs.PromptAsync(UiHelper.L("Profiles.New"), string.Empty);
        if (string.IsNullOrWhiteSpace(name)) return;
        try
        {
            RedControlUtility.App.Library.CreateBlank(name);
            Load();
            ProfileActions.Notify();
            MainWindow.Toast(UiHelper.L("Profiles.Created", name) + " " + UiHelper.L("Profiles.CreatedHint"));
        }
        catch (Exception ex)
        {
            LogService.Error($"New profile: {ex.Message}");
            MainWindow.Toast(UiHelper.L("Profiles.Failed") + " " + ex.Message, true);
        }
    }

    private async Task ApplyAsync()
    {
        var p = RedControlUtility.App.CurrentProfile;
        var report = await Task.Run(() => RedControlUtility.App.ApplyProfile(p));
        Safety.Report(report);
    }

    private async Task CaptureAsync()
    {
        await Task.Run(() => RedControlUtility.App.CaptureProfile());
        RedControlUtility.App.SaveCurrentProfile();
        Load();
        MainWindow.Toast(UiHelper.L("Profiles.Captured"));
    }

    private async Task<ProfileParts> AskExportPartsAsync()
    {
        var owner = Dialogs.Owner;
        if (owner == null) return ProfileParts.None;
        var boxes = new Dictionary<ProfileParts, CheckBox>
        {
            [ProfileParts.Tuning] = new() { Content = UiHelper.L("Nav.Tuning"), IsChecked = true },
            [ProfileParts.Graphics] = new() { Content = UiHelper.L("Nav.Graphics"), IsChecked = true },
            [ProfileParts.Display] = new() { Content = UiHelper.L("Nav.Display"), IsChecked = true },
            [ProfileParts.Apps] = new() { Content = UiHelper.L("Nav.Apps"), IsChecked = true },
            [ProfileParts.Overlay] = new() { Content = UiHelper.L("Nav.Overlay"), IsChecked = true }
        };
        var dlg = new Window
        {
            Title = UiHelper.L("Profiles.Export"),
            Width = 460,
            SizeToContent = SizeToContent.Height,
            CanResize = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Background = Skin.Window
        };
        var chosen = ProfileParts.None;
        var export = Ui.Button(UiHelper.L("Profiles.Export"), () =>
        {
            foreach (var (part, box) in boxes)
            {
                if (box.IsChecked == true) chosen |= part;
            }

            dlg.Close();
        }, true);
        void Validate() => export.IsEnabled = boxes.Values.Any(b => b.IsChecked == true);
        foreach (var box in boxes.Values) box.IsCheckedChanged += (_, _) => Validate();

        Button Preset(string label, ProfileParts parts)
        {
            return Ui.Button(label, () =>
            {
                foreach (var (part, box) in boxes) box.IsChecked = parts.HasFlag(part);
            });
        }

        var presets = Ui.Wrap(
            Preset(UiHelper.L("Export.PresetAll"), ProfileParts.All),
            Preset(UiHelper.L("Export.Only", UiHelper.L("Nav.Tuning")), ProfileParts.Tuning),
            Preset(UiHelper.L("Export.Only", UiHelper.L("Nav.Apps")), ProfileParts.Apps),
            Preset(UiHelper.L("Export.Except", UiHelper.L("Nav.Apps")), ProfileParts.All & ~ProfileParts.Apps));
        var body = new VStack { Spacing = 8 };
        body.Children.Add(new TextBlock { Text = UiHelper.L("Profiles.Export"), FontSize = 16, FontWeight = FontWeight.SemiBold, Foreground = Skin.Text });
        body.Children.Add(Ui.Muted(UiHelper.L("Export.Text")));
        body.Children.Add(presets);
        foreach (var box in boxes.Values) body.Children.Add(box);
        body.Children.Add(Ui.Muted(UiHelper.L("Export.Note")));
        var buttons = Ui.Horizontal(8, export, Ui.Button(UiHelper.L("Common.Cancel"), () => dlg.Close()));
        buttons.HorizontalAlignment = HorizontalAlignment.Right;
        body.Children.Add(buttons);
        dlg.Content = new Border { Padding = new Thickness(20), Child = body };
        await Dialogs.ShowThemed(dlg, owner);
        return chosen;
    }

    private async Task ExportAsync(string id)
    {
        try
        {
            var entry = RedControlUtility.App.Library.Find(id);
            if (entry == null) return;
            var parts = await AskExportPartsAsync();
            if (parts == ProfileParts.None) return;
            string suffix = parts == ProfileParts.All ? string.Empty : "-" + string.Join("-", Enum.GetValues<ProfileParts>().Where(p => p != ProfileParts.None && p != ProfileParts.All && parts.HasFlag(p)).Select(p => p.ToString().ToLowerInvariant()));
            string? path = await Dialogs.SaveFileAsync(UiHelper.L("Profiles.Export"), $"{entry.Profile.ProfileName}{suffix}.json", "json");
            if (string.IsNullOrWhiteSpace(path)) return;
            CommitName();
            RedControlUtility.App.Library.Export(id, path, parts, OverlayLook.From(Backend.Settings.Current));
            MainWindow.Toast(UiHelper.L("Profiles.Exported") + " " + path);
        }
        catch (Exception ex)
        {
            LogService.Error($"Export profile: {ex.Message}");
            MainWindow.Toast(UiHelper.L("Profiles.Failed") + " " + ex.Message, true);
        }
    }

    private async Task ImportAsync()
    {
        try
        {
            string? path = await Dialogs.PickFileAsync(UiHelper.L("Profiles.Import"), "*.json");
            if (string.IsNullOrWhiteSpace(path)) return;
            var loaded = await RedControlUtility.App.Profiles.LoadProfileAsync(path);
            if (loaded == null)
            {
                MainWindow.Toast(UiHelper.L("Profiles.Invalid"), true);
                return;
            }

            var keys = await Task.Run(() => RedControlUtility.App.Hardware.ReadDisplays(false, true).Select(DisplayPersistenceService.Key).ToList());
            var skipped = ProfileCompatService.Adapt(loaded, RedControlUtility.App.Hardware.CurrentGpu, keys);
            bool overlayApplied = false;
            if (loaded.Overlay != null)
            {
                loaded.Overlay.ApplyTo(Backend.Settings.Current);
                loaded.Overlay = null;
                Backend.Settings.Save();
                MetricsOverlayService.Shared.Reconfigure();
                overlayApplied = true;
            }

            string id = RedControlUtility.App.Library.Import(loaded, Path.GetFileNameWithoutExtension(path));
            Load();
            ProfileActions.Notify();
            string name = RedControlUtility.App.Library.Find(id)?.Profile.ProfileName ?? string.Empty;
            if (overlayApplied) MainWindow.Toast(UiHelper.L("Profiles.OverlayImported"));
            else if (skipped.Count > 0) MainWindow.Toast(UiHelper.L("Profiles.ImportedAsNew", name) + "\n" + UiHelper.L("Profiles.ImportSkipped", string.Join(", ", skipped.Select(k => UiHelper.L(k)))), true);
            else MainWindow.Toast(UiHelper.L("Profiles.ImportedAsNew", name) + " " + UiHelper.L("Profiles.ImportedHint"));
        }
        catch (Exception ex)
        {
            LogService.Error($"Import profile: {ex.Message}");
            MainWindow.Toast(UiHelper.L("Profiles.Failed") + " " + ex.Message, true);
        }
    }

    private async Task ImportAdrenalinAsync()
    {
        try
        {
            string? path = await Dialogs.PickFileAsync(UiHelper.L("Profiles.ImportAdrenalin"), "*.xml", "*.zip");
            if (string.IsNullOrWhiteSpace(path)) return;
            string file = Path.GetFileName(path);
            var result = await Task.Run(() => AdrenalinImportService.Load(path));
            if (result == null)
            {
                AppliesLogService.Record("adrenalin import", file, "not an Adrenalin export");
                MainWindow.Toast(UiHelper.L("Adrenalin.Invalid"), true);
                return;
            }

            string id = RedControlUtility.App.Library.Import(result.Profile, Path.GetFileNameWithoutExtension(path));
            Load();
            ProfileActions.Notify();
            string name = RedControlUtility.App.Library.Find(id)?.Profile.ProfileName ?? result.Profile.ProfileName;
            AppliesLogService.Record("adrenalin import", file, $"{result.Imported.Count} settings imported, {result.Skipped.Count} skipped");

            var lines = new List<string> { UiHelper.L("Adrenalin.Imported", result.Imported.Count) };
            lines.AddRange(result.Imported.Select(k => "• " + UiHelper.L(k)));
            if (result.Skipped.Count > 0)
            {
                lines.Add(string.Empty);
                lines.Add(UiHelper.L("Adrenalin.Skipped", result.Skipped.Count));
                lines.AddRange(result.Skipped.Select(k => "• " + UiHelper.L(k)));
            }

            await Dialogs.MessageAsync(UiHelper.L("Adrenalin.DialogTitle", name), string.Join("\n", lines));
        }
        catch (Exception ex)
        {
            LogService.Error($"Import Adrenalin: {ex.Message}");
            MainWindow.Toast(UiHelper.L("Profiles.Failed") + " " + ex.Message, true);
        }
    }
}
