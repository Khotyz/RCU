using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using RedControlUtility.Linux.App.Services;
using RedControlUtility.Models;
using RedControlUtility.Services;

namespace RedControlUtility.Linux.App.Views;

public sealed class AppsPage : PageBase
{
    private StackPanel? _list;

    public override Control Build()
    {
        var root = Ui.Stack(8, Ui.PageTitle(UiHelper.L("Apps.Title")));
        if (!Backend.Settings.Current.PerAppProfilesEnabled) root.Children.Add(Ui.Banner(UiHelper.L("Apps.EngineOff")));
        var active = Backend.Watcher.Active;
        root.Children.Add(Ui.Muted(active != null ? UiHelper.L("Apps.ActiveNow", active.Name) : UiHelper.L("Apps.NoneActive")));
        root.Children.Add(Ui.Card(Ui.Stack(8,
            Ui.Wrap(
                Ui.Button(UiHelper.L("Linux.Apps.Add"), () => _ = AddFileAsync(), false, UiHelper.L("Linux.Apps.AddTip")),
                Ui.Button(UiHelper.L("Apps.SearchGames"), () => _ = SearchGamesAsync(), false, UiHelper.L("Linux.Apps.SearchTip")),
                Ui.Button(UiHelper.L("Apps.FromProcess"), () => _ = FromProcessAsync(), false, UiHelper.L("Apps.FromProcessTip"))),
            Ui.Muted(UiHelper.L("Linux.Apps.LaunchHint")),
            Ui.Horizontal(8, new TextBox { Text = "rcu --launch %command%", IsReadOnly = true, Width = 280 },
                Ui.Button(UiHelper.L("Settings.CopyDiag").Split(' ')[0], () => _ = CopyAsync("rcu --launch %command%"))))));
        _list = new StackPanel { Spacing = 8 };
        root.Children.Add(_list);
        Fill();
        return root;
    }

    private static async Task CopyAsync(string text)
    {
        var clip = Dialogs.Owner?.Clipboard;
        if (clip != null) await clip.SetTextAsync(text);
        MainWindow.Toast(UiHelper.L("Settings.Copied"));
    }

    private void Fill()
    {
        if (_list == null) return;
        _list.Children.Clear();
        var apps = Backend.Store.Current.Apps;
        if (apps.Count == 0)
        {
            _list.Children.Add(Ui.Muted(UiHelper.L("Apps.Empty")));
            return;
        }

        foreach (var app in apps) _list.Children.Add(Card(app));
    }

    private Control Card(AppProfile app)
    {
        var panel = new StackPanel { Spacing = 8 };
        panel.Children.Add(Ui.Row(UiHelper.L("Apps.Enabled"), Ui.Toggle(app.Enabled, v => { app.Enabled = v; Save(); })));
        var name = new TextBox { Text = app.Name, Width = 300, HorizontalAlignment = HorizontalAlignment.Left };
        name.LostFocus += (_, _) => { if (!string.IsNullOrWhiteSpace(name.Text)) { app.Name = name.Text.Trim(); Save(); } };
        panel.Children.Add(Ui.Row(UiHelper.L("Apps.Name"), name));

        if (Backend.Caps.PowerSupported)
        {
            var useCap = new CheckBox { IsChecked = app.PowerLimitPercent != null, Content = UiHelper.L("Apps.PowerLimit") };
            var num = new NumericUpDown { Minimum = Backend.Caps.PowerRange.Min, Maximum = Backend.Caps.PowerRange.Max, Value = app.PowerLimitPercent ?? 0, Width = 160, FormatString = "0", IsEnabled = app.PowerLimitPercent != null };
            useCap.IsCheckedChanged += (_, _) =>
            {
                num.IsEnabled = useCap.IsChecked == true;
                app.PowerLimitPercent = useCap.IsChecked == true ? (int)(num.Value ?? 0) : null;
                Save();
            };
            num.ValueChanged += (_, _) =>
            {
                if (useCap.IsChecked == true) app.PowerLimitPercent = (int)(num.Value ?? 0);
                Save();
            };
            panel.Children.Add(Ui.Row(string.Empty, Ui.Horizontal(12, useCap, num)));
        }

        panel.Children.Add(Ui.Section(UiHelper.L("Linux.Mesa.Title")));
        foreach (var option in MesaOptions.Toggles)
        {
            var o = option;
            panel.Children.Add(Ui.Row(UiHelper.L(o.LabelKey), Ui.Toggle(MesaOptions.IsOn(app.LaunchEnv, o), v => { MesaOptions.Set(app.LaunchEnv, o, v); Save(); }, UiHelper.L(o.TipKey))));
        }

        var fps = new NumericUpDown { Minimum = 0, Maximum = 1000, Value = MesaOptions.FrameLimit(app.LaunchEnv), Width = 160, FormatString = "0", HorizontalAlignment = HorizontalAlignment.Left };
        fps.ValueChanged += (_, _) => { MesaOptions.SetFrameLimit(app.LaunchEnv, (int)(fps.Value ?? 0)); Save(); };
        panel.Children.Add(Ui.Row(UiHelper.L("Linux.Mesa.FrameLimit"), fps, UiHelper.L("Linux.Mesa.FrameLimitTip")));
        panel.Children.Add(Ui.Muted(UiHelper.L("Linux.Mesa.Note")));

        var start = new TextBox { Text = app.RunOnStart, Width = 380, HorizontalAlignment = HorizontalAlignment.Left };
        start.LostFocus += (_, _) => { app.RunOnStart = start.Text ?? string.Empty; Save(); };
        var exit = new TextBox { Text = app.RunOnExit, Width = 380, HorizontalAlignment = HorizontalAlignment.Left };
        exit.LostFocus += (_, _) => { app.RunOnExit = exit.Text ?? string.Empty; Save(); };
        panel.Children.Add(Ui.Row(UiHelper.L("Apps.RunOnStart"), start));
        panel.Children.Add(Ui.Row(UiHelper.L("Apps.RunOnExit"), exit));

        var shaderDirs = ShaderCache.GameDirs(app.Source).ToList();
        var buttons = new List<Control>();
        var shaderRow = new TextBlock { Foreground = Skin.Muted };
        if (shaderDirs.Count > 0)
        {
            var (files, bytes) = ShaderCache.Measure(shaderDirs);
            shaderRow.Text = files == 0 ? UiHelper.L("Apps.ShaderEmpty") : UiHelper.L("Settings.ShaderSize", ShaderCache.Size(bytes));
            buttons.Add(Ui.Button(UiHelper.L("Apps.ClearShader"), () =>
            {
                var r = ShaderCache.Clear(shaderDirs);
                MainWindow.Toast(UiHelper.L("Apps.ShaderCleared", r.Files, ShaderCache.Size(r.Bytes)));
                shaderRow.Text = UiHelper.L("Apps.ShaderEmpty");
            }, false, UiHelper.L("Apps.ClearShaderTip")));
        }
        else
        {
            shaderRow.Text = UiHelper.L("Apps.ShaderEmpty");
            ToolTip.SetTip(shaderRow, UiHelper.L("Linux.Apps.ShaderEmptyTip"));
        }

        buttons.Add(Ui.Button(UiHelper.L("Apps.Remove"), () =>
        {
            Backend.Store.Current.Apps.Remove(app);
            Save();
            Fill();
        }));
        panel.Children.Add(Ui.Row(UiHelper.L("Apps.ShaderCache"), shaderRow));
        panel.Children.Add(Ui.Wrap(buttons.ToArray()));

        var header = Ui.Stack(2, new TextBlock { Text = app.Name, FontWeight = Avalonia.Media.FontWeight.SemiBold, Foreground = Skin.Text }, Ui.Muted(app.ExecutablePath));
        var expander = new Expander { Header = header, Content = panel, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch };
        return Ui.Card(expander);
    }

    private static void Save() => Backend.Store.SaveCurrent();

    private bool AddApp(string name, string path, string source)
    {
        var apps = Backend.Store.Current.Apps;
        if (apps.Any(a => string.Equals(a.ExecutablePath, path, StringComparison.Ordinal) || (!string.IsNullOrEmpty(source) && a.Source == source)))
        {
            MainWindow.Toast(UiHelper.L("Apps.AlreadyAdded"), true);
            return false;
        }

        apps.Add(new AppProfile { Name = name, ExecutablePath = path, Source = source, UseGlobal = false });
        Save();
        return true;
    }

    private async Task AddFileAsync()
    {
        string? path = await Dialogs.PickFileAsync(UiHelper.L("Apps.FileFilter"));
        if (path == null) return;
        if (!File.Exists(path))
        {
            MainWindow.Toast(UiHelper.L("Apps.InvalidExe"), true);
            return;
        }

        if (AddApp(Path.GetFileNameWithoutExtension(path), path, string.Empty)) Fill();
    }

    private async Task SearchGamesAsync()
    {
        MainWindow.Toast(UiHelper.L("Apps.Scanning"));
        var games = await Task.Run(SteamLibrary.Games);
        if (games.Count == 0)
        {
            MainWindow.Toast(UiHelper.L("Apps.ScanNone"), true);
            return;
        }

        var boxes = new List<(CheckBox Box, SteamGame Game)>();
        var list = new StackPanel { Spacing = 2 };
        foreach (var g in games)
        {
            bool listed = Backend.Store.Current.Apps.Any(a => a.Source == SteamLibrary.SourceFor(g.AppId));
            var box = new CheckBox { Content = listed ? $"{g.Name} ({UiHelper.L("Apps.AlreadyListed")})" : g.Name, IsEnabled = !listed };
            boxes.Add((box, g));
            list.Children.Add(box);
        }

        var dlg = new Window { Title = UiHelper.L("Apps.GamesTitle"), Width = 520, Height = 560, Background = Skin.Window, WindowStartupLocation = WindowStartupLocation.CenterOwner };
        var add = Ui.Button(UiHelper.L("Apps.AddSelected"), () =>
        {
            int n = 0;
            foreach (var (box, game) in boxes.Where(b => b.Box.IsChecked == true))
            {
                string? exe = SteamLibrary.FindExecutable(game.InstallDir);
                if (exe == null) continue;
                if (AddApp(game.Name, exe, SteamLibrary.SourceFor(game.AppId))) n++;
            }

            dlg.Close();
            MainWindow.Toast(UiHelper.L("Apps.GamesAdded", n));
            Fill();
        }, true);
        var all = Ui.Button(UiHelper.L("Apps.SelectAll"), () => { foreach (var b in boxes.Where(b => b.Box.IsEnabled)) b.Box.IsChecked = true; });
        var none = Ui.Button(UiHelper.L("Apps.SelectNone"), () => { foreach (var b in boxes) b.Box.IsChecked = false; });
        var dock = new DockPanel { Margin = new Thickness(16) };
        var bar = Ui.Horizontal(8, add, all, none);
        DockPanel.SetDock(bar, Dock.Bottom);
        bar.Margin = new Thickness(0, 8, 0, 0);
        dock.Children.Add(bar);
        dock.Children.Add(new ScrollViewer { Content = list });
        dlg.Content = dock;
        dlg.SetValue(TextBlock.ForegroundProperty, Skin.Text);
        if (Dialogs.Owner != null) await dlg.ShowDialog(Dialogs.Owner);
    }

    private static readonly string[] SystemPrefixes = { "/usr/lib", "/usr/bin", "/bin", "/usr/sbin", "/sbin", "/usr/libexec", "/lib", "/usr/share" };

    private async Task FromProcessAsync()
    {
        var found = await Task.Run(() =>
        {
            var result = new Dictionary<string, (string Name, string Path)>(StringComparer.OrdinalIgnoreCase);
            foreach (string dir in Directory.EnumerateDirectories("/proc"))
            {
                string pid = System.IO.Path.GetFileName(dir);
                if (pid.Length == 0 || !char.IsDigit(pid[0])) continue;
                try
                {
                    string cmd = File.ReadAllText(System.IO.Path.Combine(dir, "cmdline"));
                    if (cmd.Length == 0) continue;
                    string[] args = cmd.Split('\0', StringSplitOptions.RemoveEmptyEntries);
                    string? exeArg = args.FirstOrDefault(a => a.EndsWith(".exe", StringComparison.OrdinalIgnoreCase));
                    string path;
                    if (exeArg != null) path = exeArg;
                    else
                    {
                        string? target = new FileInfo(System.IO.Path.Combine(dir, "exe")).ResolveLinkTarget(false)?.FullName;
                        if (target == null || SystemPrefixes.Any(p => target.StartsWith(p, StringComparison.Ordinal))) continue;
                        path = target;
                    }

                    int cut = Math.Max(path.LastIndexOf('/'), path.LastIndexOf('\\'));
                    string file = cut >= 0 ? path[(cut + 1)..] : path;
                    result.TryAdd(file, (file, path));
                }
                catch (Exception) { }
            }

            return result.Values.OrderBy(v => v.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        });

        if (found.Count == 0)
        {
            MainWindow.Toast(UiHelper.L("Apps.ProcNone"), true);
            return;
        }

        var dlg = new Window { Title = UiHelper.L("Apps.ProcTitle"), Width = 520, Height = 560, Background = Skin.Window, WindowStartupLocation = WindowStartupLocation.CenterOwner };
        var filter = new TextBox { Watermark = UiHelper.L("Apps.ProcFilter") };
        var list = new ListBox { ItemsSource = found.Select(f => f.Name).ToList() };
        filter.TextChanged += (_, _) =>
        {
            string q = filter.Text ?? string.Empty;
            list.ItemsSource = found.Select(f => f.Name).Where(n => n.Contains(q, StringComparison.OrdinalIgnoreCase)).ToList();
        };
        var add = Ui.Button(UiHelper.L("Apps.ProcAdd"), () =>
        {
            if (list.SelectedItem is not string pick) return;
            var item = found.First(f => f.Name == pick);
            dlg.Close();
            if (AddApp(System.IO.Path.GetFileNameWithoutExtension(item.Name), item.Path, string.Empty))
            {
                MainWindow.Toast(UiHelper.L("Apps.ProcAdded", item.Name));
                Fill();
            }
        }, true);
        var dock = new DockPanel { Margin = new Thickness(16) };
        DockPanel.SetDock(filter, Dock.Top);
        DockPanel.SetDock(add, Dock.Bottom);
        add.Margin = new Thickness(0, 8, 0, 0);
        dock.Children.Add(filter);
        dock.Children.Add(add);
        dock.Children.Add(list);
        dlg.Content = dock;
        dlg.SetValue(TextBlock.ForegroundProperty, Skin.Text);
        if (Dialogs.Owner != null) await dlg.ShowDialog(Dialogs.Owner);
    }
}
