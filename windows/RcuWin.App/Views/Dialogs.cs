using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Layout;
using Avalonia.Platform.Storage;
using RedControlUtility.Services;

namespace RedControlUtility.Desktop.Views;

public static class Dialogs
{
    public static Window? Owner => (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.MainWindow;

    public static void Theme(Window w)
    {
        if (w.Content is not Control body || w.Tag is "themed") return;
        w.Tag = "themed";
        w.ExtendClientAreaToDecorationsHint = true;
        w.ExtendClientAreaChromeHints = Avalonia.Platform.ExtendClientAreaChromeHints.PreferSystemChrome;
        w.ExtendClientAreaTitleBarHeightHint = 36;
        w.Background = Skin.Window;
        var icon = Logo.Glyph(16, Skin.Colors.Accent);
        icon.Margin = new Thickness(12, 0, 8, 0);
        icon.VerticalAlignment = VerticalAlignment.Center;
        var text = new TextBlock { Text = w.Title, FontSize = 12, FontWeight = Avalonia.Media.FontWeight.SemiBold, Foreground = Skin.Muted, VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false, TextTrimming = Avalonia.Media.TextTrimming.CharacterEllipsis };
        var row = new StackPanel { Orientation = Orientation.Horizontal, IsHitTestVisible = false };
        row.Children.Add(icon);
        row.Children.Add(text);
        var chrome = new Border { Background = Skin.Panel, BorderBrush = Skin.Border, BorderThickness = new Thickness(0, 0, 0, 1), Child = row, Height = 36 };
        chrome.PointerPressed += (_, e) =>
        {
            if (e.GetCurrentPoint(chrome).Properties.IsLeftButtonPressed) w.BeginMoveDrag(e);
        };
        var grid = new Grid { RowDefinitions = new RowDefinitions("36,*"), Background = Skin.Window };
        Grid.SetRow(chrome, 0);
        Grid.SetRow(body, 1);
        w.Content = null;
        grid.Children.Add(chrome);
        grid.Children.Add(body);
        w.Content = grid;
    }

    public static Task ShowThemed(Window dlg, Window owner)
    {
        Theme(dlg);
        return dlg.ShowDialog(owner);
    }

    private static Window Shell(string title, Control body)
    {
        var w = new Window
        {
            Title = title,
            Width = 460,
            SizeToContent = SizeToContent.Height,
            CanResize = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Background = Skin.Window,
            Content = new Border { Padding = new Thickness(20), Child = body }
        };
        w.KeyDown += (_, e) =>
        {
            if (e.Key != Avalonia.Input.Key.Escape) return;
            e.Handled = true;
            w.Close();
        };
        return w;
    }

    public static async Task<bool> ConfirmAsync(string title, string text, string? okText = null)
    {
        var owner = Owner;
        if (owner == null) return false;
        bool result = false;
        var dlg = Shell(title, null!);
        var ok = new Button { Content = okText ?? UiHelper.L("Common.Ok"), Background = Skin.Accent, Foreground = Skin.OnAccent };
        var cancel = new Button { Content = UiHelper.L("Common.Cancel") };
        ok.Click += (_, _) => { result = true; dlg.Close(); };
        cancel.Click += (_, _) => dlg.Close();
        var buttons = Ui.Horizontal(8, ok, cancel);
        buttons.HorizontalAlignment = HorizontalAlignment.Right;
        ((Border)dlg.Content!).Child = Ui.Stack(16, new TextBlock { Text = text, TextWrapping = Avalonia.Media.TextWrapping.Wrap, Foreground = Skin.Text }, buttons);
        await ShowThemed(dlg, owner);
        return result;
    }

    public static async Task WhatsNewAsync()
    {
        var owner = Owner;
        if (owner == null) return;
        var dlg = Shell(UiHelper.L("WhatsNew.Title", UpdateService.CurrentText), null!);
        var ok = new Button { Content = UiHelper.L("Common.Ok"), Background = Skin.Accent, Foreground = Skin.OnAccent, HorizontalAlignment = HorizontalAlignment.Right };
        ok.Click += (_, _) => dlg.Close();
        var body = new TextBlock { Text = UiHelper.L("WhatsNew.Body"), TextWrapping = Avalonia.Media.TextWrapping.Wrap, Foreground = Skin.Text, LineHeight = 22 };
        ((Border)dlg.Content!).Child = Ui.Stack(16, body, ok);
        await ShowThemed(dlg, owner);
    }

    public static async Task MessageAsync(string title, string text)
    {
        var owner = Owner;
        if (owner == null) return;
        var dlg = Shell(title, null!);
        var ok = new Button { Content = UiHelper.L("Common.Ok"), HorizontalAlignment = HorizontalAlignment.Right };
        ok.Click += (_, _) => dlg.Close();
        var box = new TextBox { Text = text, IsReadOnly = true, TextWrapping = Avalonia.Media.TextWrapping.Wrap, MaxHeight = 360, AcceptsReturn = true };
        ((Border)dlg.Content!).Child = Ui.Stack(16, box, ok);
        await ShowThemed(dlg, owner);
    }

    public static async Task<string?> PromptAsync(string title, string initial)
    {
        var owner = Owner;
        if (owner == null) return null;
        string? result = null;
        var dlg = Shell(title, null!);
        var input = new TextBox { Text = initial, MaxLength = 60 };
        var ok = new Button { Content = UiHelper.L("Common.Ok"), Background = Skin.Accent, Foreground = Skin.OnAccent };
        var cancel = new Button { Content = UiHelper.L("Common.Cancel") };
        void Accept()
        {
            string t = (input.Text ?? string.Empty).Trim();
            if (t.Length == 0) return;
            result = t;
            dlg.Close();
        }

        ok.Click += (_, _) => Accept();
        cancel.Click += (_, _) => dlg.Close();
        input.KeyDown += (_, e) =>
        {
            if (e.Key != Avalonia.Input.Key.Enter) return;
            e.Handled = true;
            Accept();
        };
        dlg.Opened += (_, _) =>
        {
            input.Focus();
            input.SelectAll();
        };
        var buttons = Ui.Horizontal(8, ok, cancel);
        buttons.HorizontalAlignment = HorizontalAlignment.Right;
        ((Border)dlg.Content!).Child = Ui.Stack(16, input, buttons);
        await ShowThemed(dlg, owner);
        return result;
    }

    public static async Task<string?> PickFileAsync(string title, params string[] patterns)
    {
        var owner = Owner;
        if (owner == null) return null;
        var files = await owner.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = title,
            AllowMultiple = false,
            FileTypeFilter = patterns.Length == 0 ? null : new[] { new FilePickerFileType(title) { Patterns = patterns } }
        });
        return files.Count == 0 ? null : files[0].TryGetLocalPath();
    }

    public static async Task<string?> SaveFileAsync(string title, string suggested, string extension)
    {
        var owner = Owner;
        if (owner == null) return null;
        var file = await owner.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions { Title = title, SuggestedFileName = suggested, DefaultExtension = extension });
        return file?.TryGetLocalPath();
    }
}
