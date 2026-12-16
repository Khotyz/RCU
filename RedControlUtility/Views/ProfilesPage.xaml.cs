using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using RedControlUtility.Models;
using RedControlUtility.Services;
using static RedControlUtility.UiHelper;

namespace RedControlUtility.Views;

public sealed partial class ProfilesPage : Page
{
    private bool _loading = true;

    public ProfilesPage()
    {
        InitializeComponent();
        ProfileHotkeyPick.Changed += () => ProfileHotkey_Changed(this, new RoutedEventArgs());
    }

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        App.Localization.LanguageChanged += Load;
        Load();
    }

    protected override void OnNavigatedFrom(NavigationEventArgs e)
    {
        base.OnNavigatedFrom(e);
        App.Localization.LanguageChanged -= Load;
        CommitName();
        App.SaveCurrentProfile();
    }

    private static IntPtr Hwnd => App.MainWindowInstance != null ? WinRT.Interop.WindowNative.GetWindowHandle(App.MainWindowInstance) : IntPtr.Zero;

    private void Load()
    {
        _loading = true;
        var p = App.CurrentProfile;
        NameBox.Text = p.ProfileName;
        SummaryText.Text = L("Profiles.Summary", p.GpuModel, p.Architecture, p.Apps.Count);
        var s = App.Settings.Current;
        ProfileHotkeyToggle.IsOn = s.ProfileHotkeyEnabled;
        ProfileHotkeyPick.Set(s.ProfileHotkeyMods, s.ProfileHotkeyKey);
        ProfileHotkeyPick.IsEnabled = s.ProfileHotkeyEnabled;
        _loading = false;
        BuildList();
    }

    private void ProfileHotkey_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        var s = App.Settings.Current;
        s.ProfileHotkeyMods = ProfileHotkeyPick.Mods;
        s.ProfileHotkeyKey = ProfileHotkeyPick.Key;
        s.ProfileHotkeyEnabled = ProfileHotkeyToggle.IsOn;
        ProfileHotkeyPick.IsEnabled = ProfileHotkeyToggle.IsOn;
        bool ok = HotkeyService.Shared.Apply(HotkeyService.SlotNextProfile, s.ProfileHotkeyEnabled, s.ProfileHotkeyMods, s.ProfileHotkeyKey);
        App.Settings.Save();
        if (!ok && s.ProfileHotkeyEnabled) Show(StatusBar, InfoBarSeverity.Warning, L("Settings.OverlayHotkeyFailed"));
    }

    private void NameBox_LostFocus(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        CommitName();
        BuildList();
    }

    private void CommitName()
    {
        string name = NameBox.Text.Trim();
        if (name.Length == 0 || App.Library.NameTaken(name, ProfileLibraryService.ActiveId))
        {
            NameBox.Text = App.CurrentProfile.ProfileName;
            return;
        }

        if (name != App.CurrentProfile.ProfileName)
        {
            App.CurrentProfile.ProfileName = name;
            App.SaveCurrentProfile();
        }
    }

    private void BuildList()
    {
        ListHost.Children.Clear();
        foreach (var entry in App.Library.List()) ListHost.Children.Add(BuildRow(entry));
    }

    private Border BuildRow(ProfileEntry entry)
    {
        var colors = ThemeService.Colors;
        var card = new Border { Style = (Style)Application.Current.Resources["CardStyle"] };
        if (entry.Active)
        {
            card.BorderBrush = ThemeService.AccentBrush();
            card.BorderThickness = new Thickness(2);
        }

        var stack = new StackPanel { Spacing = 6 };
        var head = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        head.Children.Add(new TextBlock { Text = entry.Profile.ProfileName, FontSize = 15, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });
        if (entry.Active)
        {
            head.Children.Add(new Border
            {
                Background = ThemeService.AccentBrush(),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(8, 1, 8, 2),
                VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock { Text = L("Profiles.Active"), FontSize = 12, Foreground = new Microsoft.UI.Xaml.Media.SolidColorBrush(colors.Window) }
            });
        }

        stack.Children.Add(head);
        stack.Children.Add(new TextBlock { Text = ProfileLibraryService.Meta(entry), Opacity = 0.7, FontSize = 12, TextWrapping = TextWrapping.Wrap });

        var chips = new RedControlUtility.Controls.WrapPanel { HorizontalSpacing = 6, VerticalSpacing = 6, Margin = new Thickness(0, 2, 0, 0) };
        var parts = ProfileLibraryService.Parts(entry.Profile.Tuning);
        if (parts.Count == 0) parts.Add(L("Profiles.NoTuning"));
        foreach (string part in parts)
        {
            chips.Children.Add(new Border
            {
                Background = new Microsoft.UI.Xaml.Media.SolidColorBrush(colors.Surface),
                BorderBrush = new Microsoft.UI.Xaml.Media.SolidColorBrush(colors.Border),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(8, 3, 8, 3),
                Child = new TextBlock { Text = part, FontSize = 13, Foreground = new Microsoft.UI.Xaml.Media.SolidColorBrush(colors.Text) }
            });
        }

        stack.Children.Add(chips);

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Margin = new Thickness(0, 2, 0, 0) };
        if (!entry.Active) buttons.Children.Add(RowButton("Profiles.Activate", entry.Id, Activate_Click, true));
        buttons.Children.Add(RowButton("Profiles.Rename", entry.Id, Rename_Click));
        buttons.Children.Add(RowButton("Profiles.Duplicate", entry.Id, Duplicate_Click));
        buttons.Children.Add(RowButton("Profiles.Export", entry.Id, Export_Click));
        if (!entry.Active) buttons.Children.Add(RowButton("Profiles.Delete", entry.Id, Delete_Click));
        stack.Children.Add(buttons);
        card.Child = stack;
        return card;
    }

    private static Button RowButton(string key, string id, RoutedEventHandler handler, bool accent = false)
    {
        var b = new Button { Content = L(key), Tag = id };
        if (accent) b.Style = (Style)Application.Current.Resources["AccentButtonStyle"];
        b.Click += handler;
        return b;
    }

    private async void Activate_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string id }) return;
        try
        {
            var entry = App.Library.Find(id);
            if (entry == null) return;
            var now = App.Hardware.CurrentGpu.Architecture;
            var arch = entry.Profile.Architecture;
            if (arch != GpuArchitecture.Unknown && now != GpuArchitecture.Unknown && arch != now)
            {
                var answer = await ConfirmAsync(XamlRoot, L("Arch.Title"), L("Arch.Message", arch.DisplayName(), now.DisplayName()), L("Arch.Apply"), L("Common.Cancel"));
                if (answer != ContentDialogResult.Primary) return;
            }

            CommitName();
            var report = await App.SwitchProfileAsync(id);
            Load();
            ShowReport(StatusBar, report);
        }
        catch (Exception ex)
        {
            LogService.Error($"Activate profile: {ex.Message}");
            Show(StatusBar, InfoBarSeverity.Error, L("Profiles.Failed"), ex.Message);
        }
    }

    private async void Rename_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string id }) return;
        var entry = App.Library.Find(id);
        if (entry == null) return;
        string? name = await PromptNameAsync(XamlRoot, L("Profiles.Rename"), entry.Profile.ProfileName, L("Common.Ok"), L("Common.Cancel"));
        if (name == null) return;
        if (!App.Library.Rename(id, name))
        {
            Show(StatusBar, InfoBarSeverity.Warning, L("Profiles.NameTaken"));
            return;
        }

        Load();
    }

    private void Duplicate_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string id }) return;
        try
        {
            CommitName();
            string newId = App.Library.Duplicate(id);
            Load();
            string name = App.Library.Find(newId)?.Profile.ProfileName ?? string.Empty;
            Show(StatusBar, InfoBarSeverity.Success, L("Profiles.Duplicated", name));
        }
        catch (Exception ex)
        {
            LogService.Error($"Duplicate profile: {ex.Message}");
            Show(StatusBar, InfoBarSeverity.Error, L("Profiles.Failed"), ex.Message);
        }
    }

    private async void Delete_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string id }) return;
        var entry = App.Library.Find(id);
        if (entry == null) return;
        var answer = await ConfirmAsync(XamlRoot, L("Profiles.Delete"), L("Profiles.DeleteConfirm", entry.Profile.ProfileName), L("Profiles.Delete"), L("Common.Cancel"));
        if (answer != ContentDialogResult.Primary) return;
        App.Library.Delete(id);
        Load();
    }

    private async void New_Click(object sender, RoutedEventArgs e)
    {
        string? name = await PromptNameAsync(XamlRoot, L("Profiles.New"), string.Empty, L("Common.Ok"), L("Common.Cancel"));
        if (name == null) return;
        try
        {
            App.Library.CreateBlank(name);
            Load();
            Show(StatusBar, InfoBarSeverity.Success, L("Profiles.Created", name), L("Profiles.CreatedHint"));
        }
        catch (Exception ex)
        {
            LogService.Error($"New profile: {ex.Message}");
            Show(StatusBar, InfoBarSeverity.Error, L("Profiles.Failed"), ex.Message);
        }
    }

    private async void Apply_Click(object sender, RoutedEventArgs e)
    {
        var p = App.CurrentProfile;
        var report = await Task.Run(() => App.ApplyProfile(p));
        ShowReport(StatusBar, report);
    }

    private async void Capture_Click(object sender, RoutedEventArgs e)
    {
        await Task.Run(() => App.CaptureProfile());
        App.SaveCurrentProfile();
        Load();
        Show(StatusBar, InfoBarSeverity.Success, L("Profiles.Captured"));
    }

    private async Task<ProfileParts> AskExportPartsAsync()
    {
        var boxes = new Dictionary<ProfileParts, CheckBox>
        {
            [ProfileParts.Tuning] = new() { Content = L("Nav.Tuning"), IsChecked = true },
            [ProfileParts.Graphics] = new() { Content = L("Nav.Graphics"), IsChecked = true },
            [ProfileParts.Display] = new() { Content = L("Nav.Display"), IsChecked = true },
            [ProfileParts.Apps] = new() { Content = L("Nav.Apps"), IsChecked = true }
        };

        void Set(ProfileParts parts)
        {
            foreach (var (part, box) in boxes) box.IsChecked = parts.HasFlag(part);
        }

        Button Preset(string label, ProfileParts parts)
        {
            var b = new Button { Content = label };
            b.Click += (_, _) => Set(parts);
            return b;
        }

        var presets = new RedControlUtility.Controls.WrapPanel { HorizontalSpacing = 6, VerticalSpacing = 6 };
        presets.Children.Add(Preset(L("Export.PresetAll"), ProfileParts.All));
        presets.Children.Add(Preset(L("Export.Only", L("Nav.Tuning")), ProfileParts.Tuning));
        presets.Children.Add(Preset(L("Export.Only", L("Nav.Apps")), ProfileParts.Apps));
        presets.Children.Add(Preset(L("Export.Except", L("Nav.Apps")), ProfileParts.All & ~ProfileParts.Apps));

        var body = new StackPanel { Spacing = 8, MinWidth = 360 };
        body.Children.Add(new TextBlock { Text = L("Export.Text"), TextWrapping = TextWrapping.Wrap, Opacity = 0.8 });
        body.Children.Add(presets);
        foreach (var box in boxes.Values) body.Children.Add(box);
        body.Children.Add(new TextBlock { Text = L("Export.Note"), TextWrapping = TextWrapping.Wrap, Opacity = 0.6, FontSize = 12 });

        var dlg = new ContentDialog
        {
            RequestedTheme = ThemeService.Element,
            XamlRoot = XamlRoot,
            Title = L("Profiles.Export"),
            Content = body,
            PrimaryButtonText = L("Profiles.Export"),
            CloseButtonText = L("Common.Cancel"),
            DefaultButton = ContentDialogButton.Primary,
            IsPrimaryButtonEnabled = true
        };

        void Validate() => dlg.IsPrimaryButtonEnabled = boxes.Values.Any(b => b.IsChecked == true);
        foreach (var box in boxes.Values)
        {
            box.Checked += (_, _) => Validate();
            box.Unchecked += (_, _) => Validate();
        }

        if (await ThemeService.ShowAsync(dlg) != ContentDialogResult.Primary) return ProfileParts.None;
        var chosen = ProfileParts.None;
        foreach (var (part, box) in boxes)
        {
            if (box.IsChecked == true) chosen |= part;
        }

        return chosen;
    }

    private async void Export_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string id }) return;
        try
        {
            var entry = App.Library.Find(id);
            if (entry == null) return;
            var parts = await AskExportPartsAsync();
            if (parts == ProfileParts.None) return;
            string suffix = parts == ProfileParts.All ? string.Empty : "-" + string.Join("-", Enum.GetValues<ProfileParts>().Where(p => p != ProfileParts.None && p != ProfileParts.All && parts.HasFlag(p)).Select(p => p.ToString().ToLowerInvariant()));
            string? path = NativeFileDialog.ShowSaveDialog(Hwnd, $"{L("Profiles.FileFilter")}\0*.json\0", "json", $"{entry.Profile.ProfileName}{suffix}.json", L("Profiles.Export"));
            if (string.IsNullOrWhiteSpace(path)) return;
            CommitName();
            App.Library.Export(id, path, parts);
            Show(StatusBar, InfoBarSeverity.Success, L("Profiles.Exported"), path);
        }
        catch (Exception ex)
        {
            LogService.Error($"Export profile: {ex.Message}");
            Show(StatusBar, InfoBarSeverity.Error, L("Profiles.Failed"), ex.Message);
        }
    }

    private async void Import_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            string? path = NativeFileDialog.ShowOpenDialog(Hwnd, $"{L("Profiles.FileFilter")}\0*.json\0", L("Profiles.Import"));
            if (string.IsNullOrWhiteSpace(path)) return;
            var loaded = await App.Profiles.LoadProfileAsync(path);
            if (loaded == null)
            {
                Show(StatusBar, InfoBarSeverity.Error, L("Profiles.Invalid"));
                return;
            }

            var keys = await Task.Run(() => App.Hardware.ReadDisplays(false, true).Select(DisplayPersistenceService.Key).ToList());
            var skipped = ProfileCompatService.Adapt(loaded, App.Hardware.CurrentGpu, keys);
            string id = App.Library.Import(loaded, Path.GetFileNameWithoutExtension(path));
            Load();
            string name = App.Library.Find(id)?.Profile.ProfileName ?? string.Empty;
            if (skipped.Count > 0)
                Show(StatusBar, InfoBarSeverity.Warning, L("Profiles.ImportedAsNew", name), L("Profiles.ImportSkipped", string.Join(", ", skipped.Select(L))));
            else
                Show(StatusBar, InfoBarSeverity.Success, L("Profiles.ImportedAsNew", name), L("Profiles.ImportedHint"));
        }
        catch (Exception ex)
        {
            LogService.Error($"Import profile: {ex.Message}");
            Show(StatusBar, InfoBarSeverity.Error, L("Profiles.Failed"), ex.Message);
        }
    }

    private async void ImportAdrenalin_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            string? path = NativeFileDialog.ShowOpenDialog(Hwnd, $"{L("Adrenalin.FileFilter")}\0*.xml;*.zip\0", L("Profiles.ImportAdrenalin"));
            if (string.IsNullOrWhiteSpace(path)) return;
            string file = Path.GetFileName(path);
            var result = await Task.Run(() => AdrenalinImportService.Load(path));
            if (result == null)
            {
                AppliesLogService.Record("adrenalin import", file, "not an Adrenalin export");
                Show(StatusBar, InfoBarSeverity.Error, L("Adrenalin.Invalid"));
                return;
            }

            string id = App.Library.Import(result.Profile, Path.GetFileNameWithoutExtension(path));
            Load();
            string name = App.Library.Find(id)?.Profile.ProfileName ?? result.Profile.ProfileName;
            AppliesLogService.Record("adrenalin import", file, $"{result.Imported.Count} settings imported, {result.Skipped.Count} skipped");

            var body = new StackPanel { Spacing = 6, MinWidth = 360 };
            body.Children.Add(new TextBlock { Text = L("Adrenalin.Imported", result.Imported.Count), FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
            foreach (string key in result.Imported) body.Children.Add(new TextBlock { Text = "• " + L(key), TextWrapping = TextWrapping.Wrap });
            if (result.Skipped.Count > 0)
            {
                body.Children.Add(new TextBlock { Text = L("Adrenalin.Skipped", result.Skipped.Count), FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, Margin = new Thickness(0, 8, 0, 0), TextWrapping = TextWrapping.Wrap });
                foreach (string key in result.Skipped) body.Children.Add(new TextBlock { Text = "• " + L(key), TextWrapping = TextWrapping.Wrap });
            }

            var dlg = new ContentDialog
            {
                RequestedTheme = ThemeService.Element,
                XamlRoot = XamlRoot,
                Title = L("Adrenalin.DialogTitle", name),
                Content = new ScrollViewer { Content = body, MaxHeight = 420 },
                CloseButtonText = L("Common.Ok"),
                DefaultButton = ContentDialogButton.Close
            };
            await ThemeService.ShowAsync(dlg);
        }
        catch (Exception ex)
        {
            LogService.Error($"Import Adrenalin: {ex.Message}");
            Show(StatusBar, InfoBarSeverity.Error, L("Profiles.Failed"), ex.Message);
        }
    }

    private void ResetColor_Click(object sender, RoutedEventArgs e)
    {
        var p = App.CurrentProfile;
        p.ColorProfile = "Default";
        p.CustomGamma = p.CustomRed = p.CustomGreen = p.CustomBlue = 1.0;
        bool ok = App.DisplayColor.ApplyColorProfile("Default");
        Show(StatusBar, ok ? InfoBarSeverity.Success : InfoBarSeverity.Warning, L(ok ? "Profiles.ColorReset" : "Display.GammaFailed"));
    }
}
