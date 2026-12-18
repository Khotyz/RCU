using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Threading;
using RedControlUtility.Linux.App.Services;
using RedControlUtility.Services;

namespace RedControlUtility.Linux.App.Views;

public sealed class MainWindow : Window
{
    private static MainWindow? _instance;

    private static readonly (string Key, string Icon, Func<PageBase> Factory)[] Nav =
    {
        ("Nav.Dashboard", "M3 3h8v8H3z M13 3h8v8h-8z M3 13h8v8H3z M13 13h8v8h-8z", () => new DashboardPage()),
        ("Nav.Display", "M2 4h20v13H2z M8 20h8", () => new InfoPage("Nav.Display", "Linux.Display.Known")),
        ("Nav.Apps", "M4 4h6v6H4z M14 4h6v6h-6z M4 14h6v6H4z M17 14l3 3-3 3-3-3z", () => new AppsPage()),
        ("Nav.Overlay", "M12 3l9 5-9 5-9-5z M3 12l9 5 9-5 M3 16l9 5 9-5", () => new InfoPage("Nav.Overlay", "Linux.Overlay.Known")),
        ("Nav.Tuning", "M4 7h16 M4 17h16 M9 4v6 M15 14v6", () => new TuningPage()),
        ("Nav.Profiles", "M4 6h16 M4 12h16 M4 18h10", () => new ProfilesPage()),
        ("Nav.Settings", "M12 8a4 4 0 1 0 0.01 0 M12 2v3 M12 19v3 M2 12h3 M19 12h3 M5 5l2 2 M17 17l2 2 M19 5l-2 2 M7 17l-2 2", () => new SettingsPage())
    };

    private readonly Grid _root = new();
    private readonly ContentControl _host = new();
    private readonly Border _toast = new();
    private readonly Border _updateBanner = new();
    private TextBlock _updateText = new();
    private readonly ScrollViewer _scroll = new() { HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled, Padding = new Thickness(16, 8, 12, 10) };
    private readonly Grid _content = new() { RowDefinitions = new RowDefinitions("Auto,*") };
    private readonly TextBlock _toastText = new();
    private readonly DispatcherTimer _toastTimer = new() { Interval = TimeSpan.FromSeconds(5) };
    private PageBase? _page;
    private int _index;

    public MainWindow()
    {
        _instance = this;
        Title = "Red Control Utility";
        Width = Math.Max(900, Backend.Settings.Current.WindowW);
        Height = Math.Max(640, Backend.Settings.Current.WindowH);
        MinWidth = 820;
        MinHeight = 560;
        try
        {
            using var stream = AssetLoader.Open(new Uri("avares://rcu/Assets/AppIcon.png"));
            Icon = new WindowIcon(stream);
        }
        catch (Exception ex)
        {
            LogService.Warn($"Window icon: {ex.Message}");
        }

        _scroll.Content = _host;
        Grid.SetRow(_updateBanner, 0);
        Grid.SetRow(_scroll, 1);
        _content.Children.Add(_updateBanner);
        _content.Children.Add(_scroll);
        Grid.SetColumn(_content, 1);
        Content = _root;
        _toastTimer.Tick += (_, _) =>
        {
            _toastTimer.Stop();
            _toast.IsVisible = false;
        };
        Theme.Changed += () => Dispatcher.UIThread.Post(Rebuild);
        UiHelper.Localization.LanguageChanged += () => Dispatcher.UIThread.Post(Rebuild);
        Backend.StateChanged += () => Dispatcher.UIThread.Post(() => { if (_index == 0) Navigate(0); });
        ProfileActions.Changed += () => Dispatcher.UIThread.Post(() => { if (_index == 5) Navigate(5); });
        Closing += OnClosing;
        UpdateNotice.Found += _ => Dispatcher.UIThread.Post(RefreshUpdateBanner);
        Rebuild();
        if (Backend.Settings.Current.CheckForUpdates) _ = UpdateNotice.CheckAsync();
    }

    private void Rebuild()
    {
        _root.Children.Clear();
        _root.ColumnDefinitions.Clear();
        _root.Background = Theme.Window;
        _root.ColumnDefinitions.Add(new ColumnDefinition(190, GridUnitType.Pixel));
        _root.ColumnDefinitions.Add(new ColumnDefinition(1, GridUnitType.Star));
        TextBlock.SetForeground(_root, Theme.Text);

        var nav = new StackPanel { Margin = new Thickness(6, 10) , Spacing = 2 };
        for (int i = 0; i < Nav.Length; i++) nav.Children.Add(NavItem(i));
        var pane = new Border { Background = Theme.Panel, BorderBrush = Theme.Border, BorderThickness = new Thickness(0, 0, 1, 0), Child = nav };
        _root.Children.Add(pane);

        _updateText = new TextBlock { Foreground = Theme.Text, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
        var openButton = Ui.Button(UiHelper.L("Linux.Update.Open"), () => UpdateNotice.OpenPage(), true);
        var bannerRow = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        bannerRow.Children.Add(_updateText);
        Grid.SetColumn(openButton, 1);
        bannerRow.Children.Add(openButton);
        _updateBanner.Child = bannerRow;
        _updateBanner.Background = Theme.Panel;
        _updateBanner.BorderBrush = Theme.Accent;
        _updateBanner.BorderThickness = new Thickness(2);
        _updateBanner.CornerRadius = new CornerRadius(8);
        _updateBanner.Padding = new Thickness(12, 8);
        _updateBanner.Margin = new Thickness(16, 8, 12, 0);
        _root.Children.Add(_content);
        RefreshUpdateBanner();

        _toast.Background = Theme.Panel;
        _toast.BorderBrush = Theme.Accent;
        _toast.BorderThickness = new Thickness(2);
        _toast.CornerRadius = new CornerRadius(8);
        _toast.Padding = new Thickness(14, 8);
        _toast.HorizontalAlignment = HorizontalAlignment.Center;
        _toast.VerticalAlignment = VerticalAlignment.Bottom;
        _toast.Margin = new Thickness(0, 0, 0, 20);
        _toast.MaxWidth = 640;
        _toast.IsVisible = false;
        _toastText.Foreground = Theme.Text;
        _toastText.TextWrapping = TextWrapping.Wrap;
        _toast.Child = _toastText;
        Grid.SetColumn(_toast, 1);
        _root.Children.Add(_toast);

        Navigate(_index);
    }

    private void RefreshUpdateBanner()
    {
        var info = UpdateNotice.Available;
        _updateBanner.IsVisible = info != null;
        if (info != null) _updateText.Text = UiHelper.L("Update.Available", info.Version.ToString(3)) + ". " + UiHelper.L("Linux.Update.Hint");
    }

    private Control NavItem(int i)
    {
        bool selected = i == _index;
        var path = new Avalonia.Controls.Shapes.Path
        {
            Data = Geometry.Parse(Nav[i].Icon),
            Stroke = selected ? Theme.Accent : Theme.Muted,
            StrokeThickness = 1.6,
            StrokeLineCap = PenLineCap.Round,
            StrokeJoin = PenLineJoin.Round,
            Width = 18,
            Height = 18,
            Stretch = Stretch.Uniform
        };
        var bar = new Border { Width = 3, Height = 16, CornerRadius = new CornerRadius(2), Background = selected ? Theme.Accent : Brushes.Transparent, Margin = new Thickness(0, 0, 8, 0) };
        var text = new TextBlock { Text = UiHelper.L(Nav[i].Key), Foreground = Theme.Text, VerticalAlignment = VerticalAlignment.Center, FontWeight = selected ? FontWeight.SemiBold : FontWeight.Normal };
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Children = { bar, path, text } };
        var item = new Border
        {
            Child = row,
            Padding = new Thickness(6, 9),
            CornerRadius = new CornerRadius(6),
            Background = selected ? Theme.Surface : Brushes.Transparent,
            Cursor = new Cursor(StandardCursorType.Hand)
        };
        int index = i;
        item.PointerPressed += (_, _) => Navigate(index);
        item.PointerEntered += (_, _) => { if (index != _index) item.Background = Theme.Surface; };
        item.PointerExited += (_, _) => { if (index != _index) item.Background = Brushes.Transparent; };
        return item;
    }

    public void Navigate(int index)
    {
        _page?.Stop();
        _index = Math.Clamp(index, 0, Nav.Length - 1);
        _page = Nav[_index].Factory();
        try
        {
            _host.Content = _page.Build();
        }
        catch (Exception ex)
        {
            LogService.Error($"Page {_index}: {ex}");
            _host.Content = Ui.Banner(ex.Message, true);
        }

        if (_root.Children.Count > 0 && _root.Children[0] is Border pane && pane.Child is StackPanel nav)
        {
            nav.Children.Clear();
            for (int i = 0; i < Nav.Length; i++) nav.Children.Add(NavItem(i));
        }
    }

    public static void Toast(string text, bool error = false)
    {
        Dispatcher.UIThread.Post(() =>
        {
            var w = _instance;
            if (w == null) return;
            w._toastText.Text = text;
            w._toast.BorderBrush = error ? new SolidColorBrush(Color.Parse("#E5252A")) : Theme.Accent;
            w._toast.IsVisible = true;
            w._toastTimer.Stop();
            w._toastTimer.Start();
        });
    }

    private void OnClosing(object? sender, WindowClosingEventArgs e)
    {
        var s = Backend.Settings.Current;
        if (WindowState == WindowState.Normal)
        {
            s.WindowW = (int)Width;
            s.WindowH = (int)Height;
        }

        Backend.Settings.Save();
        if (s.MinimizeToTray && Tray.Available && !e.IsProgrammatic)
        {
            e.Cancel = true;
            ShowInTaskbar = false;
            Hide();
            return;
        }

        Tray.Quit();
    }
}

public sealed class InfoPage : PageBase
{
    private readonly string _title;
    private readonly string _body;

    public InfoPage(string titleKey, string bodyKey)
    {
        _title = titleKey;
        _body = bodyKey;
    }

    public override Control Build() => Ui.Stack(8, Ui.PageTitle(UiHelper.L(_title)), Ui.Card(Ui.Stack(6, Ui.Section(UiHelper.L("Linux.Known.Title")), new TextBlock { Text = UiHelper.L(_body), TextWrapping = TextWrapping.Wrap, Foreground = Theme.Text })));
}
