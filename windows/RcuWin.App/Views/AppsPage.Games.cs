using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using RedControlUtility.Models;
using RedControlUtility.Services;
using Core = RedControlUtility.App;

namespace RedControlUtility.Desktop.Views;

public sealed partial class AppsPage
{
    private static void LoadIcons(IEnumerable<string> paths, Action<string, string?> assign)
    {
        Parallel.ForEach(paths, new ParallelOptions { MaxDegreeOfParallelism = 4 }, path =>
        {
            assign(path, AppIconCache.GetPath(new AppProfile { ExecutablePath = path }));
        });
    }

    private static bool IsListed(string exe) => Apps.Any(a => string.Equals(a.ExecutablePath, exe, StringComparison.OrdinalIgnoreCase));

    private static Window Modal(string title, Control content, double width)
    {
        return new Window
        {
            Title = title,
            Width = width,
            SizeToContent = SizeToContent.Height,
            MaxHeight = 760,
            CanResize = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Background = Skin.Window,
            Content = new Border { Padding = new Thickness(20), Child = content }
        };
    }

    private static Border Selectable(Control content, bool selected, bool listed)
    {
        return new Border
        {
            Child = content,
            Padding = new Thickness(8, 6),
            CornerRadius = new CornerRadius(6),
            Background = selected ? Skin.Surface : Brushes.Transparent,
            BorderBrush = selected ? Skin.Accent : Brushes.Transparent,
            BorderThickness = new Thickness(2),
            Opacity = listed ? 0.45 : 1,
            Cursor = listed ? Cursor.Default : new Cursor(StandardCursorType.Hand)
        };
    }

    private static Control IconOrBlank(string? path, int size)
    {
        return (Control?)IconImage(path, size) ?? new Border { Width = size, Height = size };
    }

    private async Task SearchGamesAsync()
    {
        _searchGames.IsEnabled = false;
        try
        {
            Show(L("Apps.Scanning"), null, false);
            var found = await Task.Run(() =>
            {
                var list = GameLibraryService.Scan();
                LoadIcons(list.Select(g => g.ExecutablePath), (path, icon) =>
                {
                    var g = list.First(x => x.ExecutablePath == path);
                    g.IconPath = icon;
                });
                return list;
            });
            _status.Children.Clear();
            if (found.Count == 0)
            {
                Show(L("Apps.ScanNone"), null, false);
                return;
            }

            await ShowGamesDialogAsync(found);
        }
        catch (Exception ex)
        {
            LogService.Error($"Search games: {ex.Message}");
            Show(L("Apps.AddFailed"), ex.Message, true);
        }
        finally
        {
            _searchGames.IsEnabled = true;
        }
    }

    private async Task ShowGamesDialogAsync(List<GameEntry> games)
    {
        var owner = Dialogs.Owner;
        if (owner == null) return;
        var selected = new HashSet<GameEntry>();
        bool grid = string.Equals(Core.Settings.Current.GamesViewMode, "Grid", StringComparison.OrdinalIgnoreCase);
        bool accepted = false;

        var filter = new TextBox { Watermark = L("Apps.GamesFilter"), Width = 260 };
        var gridButton = new ToggleButton { Content = L("Apps.ViewGrid") };
        var listButton = new ToggleButton { Content = L("Apps.ViewList") };
        var selectAll = new Button { Content = L("Apps.SelectAll") };
        var selectNone = new Button { Content = L("Apps.SelectNone") };
        var count = new TextBlock { Opacity = 0.75, Foreground = Skin.Text };
        var listHost = new VStack { Spacing = 2 };
        var gridHost = new WrapPanel();
        var scroll = new ScrollViewer { Height = 400, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled, VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto };
        var useGlobal = new CheckBox { Content = L("Apps.UseGlobal"), IsChecked = false, Foreground = Skin.Text };
        ToolTip.SetTip(useGlobal, L("Apps.UseGlobalTip"));
        var add = new Button { Content = L("Apps.AddSelected"), Background = Skin.Accent, Foreground = Skin.OnAccent, IsEnabled = false };
        var cancel = new Button { Content = L("Common.Cancel") };

        var dlg = Modal(L("Apps.GamesTitle"), null!, 860);

        void UpdateState()
        {
            count.Text = L("Apps.GamesFound", games.Count, selected.Count);
            add.IsEnabled = selected.Count > 0;
        }

        Control Tile(GameEntry g, bool tile, bool listed)
        {
            bool sel = selected.Contains(g);
            Control inner;
            if (tile)
            {
                var s = new StackPanel { Width = 128, Spacing = 4 };
                var icon = IconOrBlank(g.IconPath, 48);
                icon.HorizontalAlignment = HorizontalAlignment.Center;
                s.Children.Add(icon);
                s.Children.Add(new TextBlock { Text = g.Name, TextWrapping = TextWrapping.Wrap, MaxLines = 2, TextAlignment = TextAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, Foreground = Skin.Text });
                s.Children.Add(new TextBlock { Text = listed ? L("Apps.AlreadyListed") : g.Launcher, FontSize = 11, Opacity = 0.6, TextAlignment = TextAlignment.Center, Foreground = Skin.Text });
                inner = s;
            }
            else
            {
                var row = new Grid { ColumnDefinitions = new ColumnDefinitions { new ColumnDefinition(GridLength.Auto), new ColumnDefinition(1, GridUnitType.Star), new ColumnDefinition(GridLength.Auto) } };
                var icon = IconOrBlank(g.IconPath, 28);
                icon.Margin = new Thickness(0, 0, 12, 0);
                row.Children.Add(icon);
                var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                texts.Children.Add(new TextBlock { Text = g.Name, TextTrimming = TextTrimming.CharacterEllipsis, Foreground = Skin.Text });
                texts.Children.Add(new TextBlock { Text = g.ExecutablePath, FontSize = 11, Opacity = 0.6, TextTrimming = TextTrimming.CharacterEllipsis, Foreground = Skin.Text });
                Grid.SetColumn(texts, 1);
                row.Children.Add(texts);
                var tag = new TextBlock { Text = listed ? L("Apps.AlreadyListed") : g.Launcher, Opacity = 0.65, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0), Foreground = Skin.Text };
                Grid.SetColumn(tag, 2);
                row.Children.Add(tag);
                inner = row;
            }

            var card = Selectable(inner, sel, listed);
            ToolTip.SetTip(card, g.ExecutablePath);
            if (!listed)
            {
                card.PointerPressed += (_, e) =>
                {
                    if (!e.GetCurrentPoint(card).Properties.IsLeftButtonPressed) return;
                    if (!selected.Add(g)) selected.Remove(g);
                    Populate();
                };
            }

            return card;
        }

        void Populate()
        {
            gridButton.IsChecked = grid;
            listButton.IsChecked = !grid;
            listHost.Children.Clear();
            gridHost.Children.Clear();
            scroll.Content = grid ? gridHost : listHost;
            string q = (filter.Text ?? string.Empty).Trim();
            foreach (var g in games.Where(g => q.Length == 0 || g.Name.Contains(q, StringComparison.CurrentCultureIgnoreCase) || g.Launcher.Contains(q, StringComparison.CurrentCultureIgnoreCase)))
            {
                bool listed = IsListed(g.ExecutablePath);
                if (listed) selected.Remove(g);
                (grid ? (Panel)gridHost : listHost).Children.Add(Tile(g, grid, listed));
            }

            UpdateState();
        }

        filter.PropertyChanged += (_, e) =>
        {
            if (e.Property == TextBox.TextProperty) Populate();
        };
        gridButton.Click += (_, _) =>
        {
            grid = true;
            Core.Settings.Current.GamesViewMode = "Grid";
            Populate();
        };
        listButton.Click += (_, _) =>
        {
            grid = false;
            Core.Settings.Current.GamesViewMode = "List";
            Populate();
        };
        selectAll.Click += (_, _) =>
        {
            foreach (var g in games.Where(g => !IsListed(g.ExecutablePath))) selected.Add(g);
            Populate();
        };
        selectNone.Click += (_, _) =>
        {
            selected.Clear();
            Populate();
        };
        add.Click += (_, _) =>
        {
            accepted = true;
            dlg.Close();
        };
        cancel.Click += (_, _) => dlg.Close();

        var buttons = Ui.Horizontal(8, add, cancel);
        buttons.HorizontalAlignment = HorizontalAlignment.Right;
        var bar = Ui.Wrap(filter, gridButton, listButton, selectAll, selectNone);
        var note = Ui.Muted(L("Apps.GamesNote"));
        note.Opacity = 0.85;
        ((Border)dlg.Content!).Child = Ui.Stack(10, Ui.Section(L("Apps.GamesTitle")), note, bar, count, scroll, useGlobal, buttons);

        Populate();
        await Dialogs.ShowThemed(dlg, owner);
        if (!accepted) return;

        AppProfile? last = null;
        int added = 0;
        foreach (var g in selected.Where(g => !IsListed(g.ExecutablePath)))
        {
            var app = NewApp(g.ExecutablePath, g.Name, g.Launcher);
            app.UseGlobal = useGlobal.IsChecked == true;
            Apps.Add(app);
            Core.Settings.Current.GameSyncIgnored.RemoveAll(x => string.Equals(x, g.ExecutablePath, StringComparison.OrdinalIgnoreCase));
            last = app;
            added++;
        }

        if (last == null) return;
        SaveNow();
        SelectApp(last);
        Show(L("Apps.GamesAdded", added), L("Apps.RestartNote"), false);
    }

    private async Task FromProcessAsync()
    {
        try
        {
            var owner = Dialogs.Owner;
            if (owner == null) return;
            var all = new List<RunningProcess>();
            RunningProcess? chosen = null;
            bool accepted = false;

            var note = Ui.Banner(L("Apps.ProcNoteTitle") + "\n" + L("Apps.RestartNote"));
            var filter = new TextBox { Watermark = L("Apps.ProcFilter"), Width = 260 };
            var onlyWindows = new CheckBox { Content = L("Apps.ProcOnlyWindows"), IsChecked = true, Foreground = Skin.Text, VerticalAlignment = VerticalAlignment.Center };
            var refresh = new Button { Content = L("Apps.ProcRefresh") };
            var host = new VStack { Spacing = 2 };
            var scroll = new ScrollViewer { Height = 340, Content = host, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled, VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto };
            var empty = new TextBlock { Text = L("Apps.ProcNone"), Opacity = 0.7, IsVisible = false, Foreground = Skin.Text };
            var add = new Button { Content = L("Apps.ProcAdd"), Background = Skin.Accent, Foreground = Skin.OnAccent, IsEnabled = false };
            var cancel = new Button { Content = L("Common.Cancel") };
            var dlg = Modal(L("Apps.ProcTitle"), null!, 820);

            void Fill()
            {
                host.Children.Clear();
                string q = (filter.Text ?? string.Empty).Trim();
                int shown = 0;
                foreach (var p in all.Where(p => q.Length == 0 || p.Name.Contains(q, StringComparison.CurrentCultureIgnoreCase) || p.Title.Contains(q, StringComparison.CurrentCultureIgnoreCase)))
                {
                    bool listed = IsListed(p.ExecutablePath);
                    var row = new Grid { ColumnDefinitions = new ColumnDefinitions { new ColumnDefinition(GridLength.Auto), new ColumnDefinition(1, GridUnitType.Star), new ColumnDefinition(GridLength.Auto) } };
                    var icon = IconOrBlank(p.IconPath, 28);
                    icon.Margin = new Thickness(0, 0, 12, 0);
                    row.Children.Add(icon);
                    var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                    texts.Children.Add(new TextBlock { Text = string.IsNullOrEmpty(p.Title) ? p.Name : $"{p.Name}  -  {p.Title}", TextTrimming = TextTrimming.CharacterEllipsis, Foreground = Skin.Text });
                    texts.Children.Add(new TextBlock { Text = p.ExecutablePath, FontSize = 11, Opacity = 0.6, TextTrimming = TextTrimming.CharacterEllipsis, Foreground = Skin.Text });
                    Grid.SetColumn(texts, 1);
                    row.Children.Add(texts);
                    if (listed)
                    {
                        var tag = new TextBlock { Text = L("Apps.AlreadyListed"), Opacity = 0.65, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0), Foreground = Skin.Text };
                        Grid.SetColumn(tag, 2);
                        row.Children.Add(tag);
                    }

                    var card = Selectable(row, ReferenceEquals(chosen, p), listed);
                    ToolTip.SetTip(card, p.ExecutablePath);
                    if (!listed)
                    {
                        card.PointerPressed += (_, e) =>
                        {
                            if (!e.GetCurrentPoint(card).Properties.IsLeftButtonPressed) return;
                            chosen = p;
                            add.IsEnabled = true;
                            Fill();
                        };
                    }

                    host.Children.Add(card);
                    shown++;
                }

                empty.IsVisible = shown == 0;
                if (chosen != null && !all.Contains(chosen))
                {
                    chosen = null;
                    add.IsEnabled = false;
                }
            }

            async Task Reload()
            {
                refresh.IsEnabled = false;
                bool only = onlyWindows.IsChecked == true;
                all = await Task.Run(() =>
                {
                    var l = ProcessListService.List(only);
                    LoadIcons(l.Select(x => x.ExecutablePath).Distinct(StringComparer.OrdinalIgnoreCase), (path, icon) =>
                    {
                        foreach (var p in l.Where(x => string.Equals(x.ExecutablePath, path, StringComparison.OrdinalIgnoreCase))) p.IconPath = icon;
                    });
                    return l;
                });
                chosen = null;
                add.IsEnabled = false;
                Fill();
                refresh.IsEnabled = true;
            }

            filter.PropertyChanged += (_, e) =>
            {
                if (e.Property == TextBox.TextProperty) Fill();
            };
            refresh.Click += async (_, _) => await Reload();
            onlyWindows.IsCheckedChanged += async (_, _) => await Reload();
            add.Click += (_, _) =>
            {
                accepted = true;
                dlg.Close();
            };
            cancel.Click += (_, _) => dlg.Close();

            var buttons = Ui.Horizontal(8, add, cancel);
            buttons.HorizontalAlignment = HorizontalAlignment.Right;
            var bar = Ui.Wrap(filter, onlyWindows, refresh);
            ((Border)dlg.Content!).Child = Ui.Stack(10, Ui.Section(L("Apps.ProcTitle")), note, bar, scroll, empty, buttons);

            await Reload();
            await Dialogs.ShowThemed(dlg, owner);
            if (!accepted || chosen == null) return;

            var app = NewApp(chosen.ExecutablePath, chosen.Name, "Process");
            Apps.Add(app);
            SaveNow();
            SelectApp(app);
            Show(L("Apps.ProcAdded", app.Name), L("Apps.RestartNote"), false);
        }
        catch (Exception ex)
        {
            LogService.Error($"Add from process: {ex.Message}");
            Show(L("Apps.AddFailed"), ex.Message, true);
        }
    }
}
