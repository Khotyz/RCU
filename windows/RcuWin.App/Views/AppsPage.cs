using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using AvPath = Avalonia.Controls.Shapes.Path;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Microsoft.UI.Dispatching;
using RedControlUtility.Models;
using RedControlUtility.Services;
using RedControlUtility.Services.Adlx;
using Core = RedControlUtility.App;

namespace RedControlUtility.Desktop.Views;

public sealed partial class AppsPage : PageBase
{
    private const int DefFrtc = 60, DefRis = 80, DefRsr = 80, DefBoost = 50, DefChillMin = 70, DefChillMax = 144;

    private bool _loading = true;
    private bool _fsrSupported;
    private AppProfile? _app;
    private DispatcherTimer? _save;
    private DispatcherTimer? _statusTimer;
    private bool _stopped;

    private readonly VStack _status = new();
    private readonly TextBlock _activeText = new() { Foreground = Skin.Text, Opacity = 0.85 };
    private readonly VStack _entries = new() { Spacing = 2 };
    private readonly VStack _history = new() { Spacing = 2 };
    private readonly TextBlock _emptyText = Ui.Muted(string.Empty);
    private readonly TextBlock _historyEmpty = Ui.Muted(string.Empty);
    private Button _remove = null!, _searchGames = null!;
    private ToggleSwitch _autoSync = null!;
    private TextBlock _editorEmpty = null!;
    private StackPanel _editorBody = null!;
    private StackPanel _globalHeader = null!;
    private Grid _headerRow = null!;
    private CheckBox _useGlobal = null!;
    private Grid _shaderPanel = null!;
    private Expander _commands = null!, _advanced = null!;
    private Border _settingsHost = null!;
    private TextBox _nameBox = null!, _runOnStart = null!, _runOnExit = null!;
    private TextBlock _pathText = null!, _shaderSize = null!, _fsrNote = null!, _shaderHelp = null!;
    private Image _appIcon = null!;
    private ToggleSwitch _enabled = null!;
    private Button _fsrEnable = null!;
    private ComboBox _antiLag = null!, _afmf = null!, _fsr = null!, _fsrFg = null!, _enhSync = null!, _chill = null!, _frtc = null!, _ris = null!, _rsr = null!, _boost = null!;
    private ComboBox _mlaa = null!, _af = null!, _tripleBuffer = null!, _surfaceFormat = null!, _vsync = null!, _power = null!;
    private ComboBox _aaMode = null!, _aaMethod = null!, _aaLevel = null!, _afLevel = null!, _tess = null!, _tessLevel = null!;
    private ComboBox _dispTemp = null!, _dispScaling = null!, _dispVsr = null!, _dispRefresh = null!;
    private ValueEditor _frtcEd = null!, _chillMinEd = null!, _chillMaxEd = null!, _risEd = null!, _rsrEd = null!, _boostEd = null!, _powerEd = null!, _dispTempEd = null!;
    private StackPanel _chillPanel = null!;

    private static List<AppProfile> Apps => Core.CurrentProfile.Apps;

    private static AppProfile GlobalApp => Core.CurrentProfile.GlobalGame;

    private static string L(string key) => UiHelper.L(key);

    private static string L(string key, params object[] args) => UiHelper.L(key, args);

    private static bool IsGlobal(AppProfile? a) => a != null && ReferenceEquals(a, GlobalApp);

    private static int BoolToTri(bool? v) => v == null ? 0 : v == true ? 1 : 2;

    private static bool? TriToBool(int i) => i == 1 ? true : i == 2 ? false : null;

    public override Control Build()
    {
        _stopped = false;
        _save = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
        _save.Tick += (_, _) =>
        {
            _save.Stop();
            SaveNow();
        };
        _statusTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(8) };
        _statusTimer.Tick += (_, _) =>
        {
            _statusTimer.Stop();
            _status.Children.Clear();
        };

        _emptyText.Text = L("Apps.Empty");
        _emptyText.Opacity = 0.7;
        _historyEmpty.Text = L("Apps.HistoryEmpty");
        _historyEmpty.Opacity = 0.7;

        var editor = BuildEditor();

        var left = Ui.Stack(8,
            Ui.Card(Ui.Stack(4, _entries, _emptyText)),
            Ui.Card(Ui.Stack(4, Ui.Section(L("Apps.History")), _history, _historyEmpty)));
        left.VerticalAlignment = VerticalAlignment.Top;

        var body = new Grid { ColumnDefinitions = new ColumnDefinitions { new ColumnDefinition(228, GridUnitType.Pixel), new ColumnDefinition(1, GridUnitType.Star) } };
        var editorCard = Ui.Card(editor);
        editorCard.VerticalAlignment = VerticalAlignment.Top;
        editorCard.Margin = new Thickness(10, 0, 0, 0);
        Grid.SetColumn(editorCard, 1);
        body.Children.Add(left);
        body.Children.Add(editorCard);

        _remove = Ui.Button(L("Apps.Remove"), Remove);
        _searchGames = Ui.Button(L("Apps.SearchGames"), () => _ = SearchGamesAsync(), false, L("Apps.SearchGamesTip"));
        _autoSync = new ToggleSwitch { IsChecked = Core.Settings.Current.AutoSyncGames, OnContent = L("Common.On"), OffContent = L("Common.Off") };
        ToolTip.SetTip(_autoSync, L("Apps.AutoSyncTip"));
        _autoSync.IsCheckedChanged += (_, _) =>
        {
            if (_loading) return;
            Core.Settings.Current.AutoSyncGames = _autoSync.IsChecked == true;
            Core.Settings.Save();
            if (_autoSync.IsChecked == true) GameSyncService.Run(new DispatcherQueue());
        };

        var autoSyncRow = Ui.Horizontal(8, Ui.Label(L("Apps.AutoSync")), _autoSync);
        var drop = Ui.Label(L("Apps.DropHint"));
        drop.Opacity = 0.65;
        var actions = Ui.Wrap(
            Ui.Button(L("Apps.Add"), () => _ = AddFileAsync(), true, L("Apps.AddTip")),
            _searchGames,
            Ui.Button(L("Apps.FromProcess"), () => _ = FromProcessAsync(), false, L("Apps.FromProcessTip")),
            _remove,
            Ui.Button(L("Apps.TestNow"), TestNow, false, L("Apps.TestNowTip")),
            autoSyncRow,
            drop);

        var root = Ui.Stack(8, Ui.PageTitle(L("Apps.Title")), _activeText, actions, _status, body);
        var host = new Border { Background = Brushes.Transparent, Child = root, MinHeight = 600 };
        DragDrop.SetAllowDrop(host, true);
        host.AddHandler(DragDrop.DragOverEvent, (object? _, DragEventArgs e) => e.DragEffects = DragDropEffects.Copy);
        host.AddHandler(DragDrop.DropEvent, (object? _, DragEventArgs e) => _ = DropAsync(e));

        Core.Engine.ActiveChanged += OnActiveChanged;
        GameSyncService.Completed += OnGamesSynced;
        FsrCompatService.DriverCheckFinished += OnFsrDriverChecked;

        Rebuild();
        return host;
    }

    public override void Stop()
    {
        _stopped = true;
        _save?.Stop();
        _statusTimer?.Stop();
        SaveNow();
        Core.Engine.ActiveChanged -= OnActiveChanged;
        GameSyncService.Completed -= OnGamesSynced;
        FsrCompatService.DriverCheckFinished -= OnFsrDriverChecked;
    }

    private static T Tip<T>(T control, string key) where T : Control
    {
        ToolTip.SetTip(control, L(key));
        return control;
    }

    private static void OnText(TextBox box, Action action) => box.PropertyChanged += (_, e) =>
    {
        if (e.Property == TextBox.TextProperty) action();
    };

    private ComboBox TriCombo()
    {
        var c = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch, ItemsSource = new[] { L("Common.Global"), L("Common.On"), L("Common.Off") }, SelectedIndex = 0 };
        c.SelectionChanged += OnField;
        return c;
    }

    private ComboBox TagCombo(params (string Text, int? Tag)[] items)
    {
        var c = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch, ItemsSource = items.Select(i => i.Text).ToList(), Tag = items.Select(i => i.Tag).ToArray(), SelectedIndex = 0 };
        c.SelectionChanged += OnField;
        return c;
    }

    private static int? SelTag(ComboBox cb) => cb.Tag is int?[] tags && cb.SelectedIndex >= 0 && cb.SelectedIndex < tags.Length ? tags[cb.SelectedIndex] : null;

    private static void SelectByTag(ComboBox cb, int? tag)
    {
        cb.SelectedIndex = 0;
        if (cb.Tag is not int?[] tags) return;
        for (int i = 0; i < tags.Length; i++)
        {
            if (tags[i] == tag)
            {
                cb.SelectedIndex = i;
                return;
            }
        }
    }

    private void OnField(object? sender, SelectionChangedEventArgs e)
    {
        if (_loading) return;
        UpdateEditorVisibility();
        if (ReferenceEquals(sender, _fsr)) UpdateFsrButton();
        Changed();
    }

    private ValueEditor Editor()
    {
        var e = new ValueEditor { VerticalAlignment = VerticalAlignment.Center };
        e.ValueChanged += Changed;
        return e;
    }

    private static Grid FormGrid()
    {
        return new Grid { ColumnDefinitions = new ColumnDefinitions { new ColumnDefinition(190, GridUnitType.Pixel), new ColumnDefinition(240, GridUnitType.Pixel), new ColumnDefinition(1, GridUnitType.Star) } };
    }

    private static int AddRowDef(Grid g)
    {
        g.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        return g.RowDefinitions.Count - 1;
    }

    private static void GridTitle(Grid g, string text, string? tip = null, bool first = false)
    {
        int r = AddRowDef(g);
        var t = Ui.Section(text);
        t.Margin = new Thickness(0, first ? 0 : 10, 0, 2);
        if (tip != null) ToolTip.SetTip(t, tip);
        Grid.SetRow(t, r);
        Grid.SetColumnSpan(t, 3);
        g.Children.Add(t);
    }

    private readonly Dictionary<Control, Control[]> RowParts = new();

    private void SetRowVisible(Control key, bool visible)
    {
        if (!RowParts.TryGetValue(key, out var parts)) return;
        foreach (var part in parts) part.IsVisible = visible;
    }

    private void GridRow(Grid g, string label, string? tip, Control c1, Control? c2 = null)
    {
        int r = AddRowDef(g);
        var text = Ui.Label(label);
        text.TextWrapping = TextWrapping.Wrap;
        text.VerticalAlignment = VerticalAlignment.Center;
        text.Margin = new Thickness(0, 4, 10, 0);
        if (tip != null) ToolTip.SetTip(text, tip);
        Grid.SetRow(text, r);
        g.Children.Add(text);
        RowParts[c1] = c2 == null ? new Control[] { text, c1 } : new Control[] { text, c1, c2 };
        c1.Margin = new Thickness(0, 4, 10, 0);
        c1.VerticalAlignment = VerticalAlignment.Center;
        if (tip != null) ToolTip.SetTip(c1, tip);
        Grid.SetRow(c1, r);
        Grid.SetColumn(c1, 1);
        g.Children.Add(c1);
        if (c2 == null) return;
        c2.Margin = new Thickness(0, 4, 0, 0);
        c2.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetRow(c2, r);
        Grid.SetColumn(c2, 2);
        g.Children.Add(c2);
    }

    private Control BuildEditor()
    {
        _editorEmpty = Ui.Muted(L("Apps.SelectHint"));
        _editorEmpty.Opacity = 0.7;

        _globalHeader = Ui.Stack(4, Ui.Section(L("Apps.GlobalTitle")), Tip(Ui.Muted(L("Apps.GlobalHint")), "Apps.GlobalHint"));
        _globalHeader.IsVisible = false;

        _appIcon = new Image { Width = 40, Height = 40, VerticalAlignment = VerticalAlignment.Center, Stretch = Stretch.Uniform };
        _nameBox = new TextBox { HorizontalAlignment = HorizontalAlignment.Stretch };
        ToolTip.SetTip(_nameBox, L("Apps.NameTip"));
        OnText(_nameBox, () =>
        {
            if (_loading || _app == null) return;
            _app.Name = _nameBox.Text ?? string.Empty;
            RefreshEntries();
            _save?.Stop();
            _save?.Start();
        });
        _pathText = new TextBlock { FontSize = 12, Opacity = 0.6, Foreground = Skin.Text, TextTrimming = TextTrimming.CharacterEllipsis };
        _enabled = new ToggleSwitch { OnContent = string.Empty, OffContent = string.Empty, VerticalAlignment = VerticalAlignment.Center };
        ToolTip.SetTip(_enabled, L("Apps.EnabledTip"));
        _enabled.IsCheckedChanged += (_, _) => Changed();

        _headerRow = new Grid { ColumnDefinitions = new ColumnDefinitions { new ColumnDefinition(GridLength.Auto), new ColumnDefinition(1, GridUnitType.Star), new ColumnDefinition(GridLength.Auto) } };
        var names = Ui.Stack(2, _nameBox, _pathText);
        names.Margin = new Thickness(10, 0, 10, 0);
        Grid.SetColumn(names, 1);
        Grid.SetColumn(_enabled, 2);
        _headerRow.Children.Add(_appIcon);
        _headerRow.Children.Add(names);
        _headerRow.Children.Add(_enabled);

        _useGlobal = new CheckBox { Content = L("Apps.UseGlobal"), Foreground = Skin.Text };
        ToolTip.SetTip(_useGlobal, L("Apps.UseGlobalTip"));
        _useGlobal.IsCheckedChanged += (_, _) =>
        {
            if (_loading || _app == null) return;
            Changed();
            ApplyHostState();
        };

        _shaderSize = new TextBlock { MinWidth = 80, VerticalAlignment = VerticalAlignment.Center, Opacity = 0.8, Foreground = Skin.Text };
        _shaderHelp = new TextBlock { Text = "?", FontWeight = FontWeight.SemiBold, Opacity = 0.8, Foreground = Skin.Text, VerticalAlignment = VerticalAlignment.Center, IsVisible = false };
        var shaderLabel = Ui.Label(L("Apps.ShaderCache"));
        ToolTip.SetTip(shaderLabel, L("Apps.ClearShaderTip"));
        var clear = Ui.Button(L("Apps.ClearShader"), () => _ = ClearShaderAsync(), false, L("Apps.ClearShaderTip"));
        _shaderPanel = new Grid { ColumnDefinitions = new ColumnDefinitions { new ColumnDefinition(190, GridUnitType.Pixel), new ColumnDefinition(1, GridUnitType.Star) }, Margin = new Thickness(0, 6, 0, 2) };
        var shaderRight = Ui.Horizontal(16, Ui.Horizontal(6, _shaderSize, _shaderHelp), clear);
        Grid.SetColumn(shaderRight, 1);
        _shaderPanel.Children.Add(shaderLabel);
        _shaderPanel.Children.Add(shaderRight);

        _runOnStart = new TextBox { HorizontalAlignment = HorizontalAlignment.Stretch };
        _runOnExit = new TextBox { HorizontalAlignment = HorizontalAlignment.Stretch };
        ToolTip.SetTip(_runOnStart, L("Tip.RunCommand"));
        ToolTip.SetTip(_runOnExit, L("Tip.RunCommand"));
        OnText(_runOnStart, Changed);
        OnText(_runOnExit, Changed);
        var cmdGrid = new Grid { ColumnDefinitions = new ColumnDefinitions { new ColumnDefinition(190, GridUnitType.Pixel), new ColumnDefinition(1, GridUnitType.Star) } };
        GridRow2(cmdGrid, L("Apps.RunOnStart"), _runOnStart);
        GridRow2(cmdGrid, L("Apps.RunOnExit"), _runOnExit);
        _commands = new Expander { Header = Ui.Section(L("Apps.Commands")), Content = cmdGrid, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch, Margin = new Thickness(0, 6, 0, 2) };

        var quickTitle = Ui.Section(L("Apps.QuickTitle"));
        ToolTip.SetTip(quickTitle, L("Apps.QuickTitleTip"));
        var quick = Ui.Wrap(
            QuickButton("competitive", "Apps.PresetCompetitive"),
            QuickButton("fps60", "Apps.Preset60"),
            QuickButton("saver", "Apps.PresetSaver"),
            QuickButton("quality", "Apps.PresetQuality"),
            QuickButton("clear", "Apps.PresetClear"));

        _antiLag = TriCombo();
        _afmf = TriCombo();
        _fsr = TriCombo();
        _fsrFg = TriCombo();
        _rsr = TriCombo();
        _ris = TriCombo();
        _boost = TriCombo();
        _frtc = TriCombo();
        _chill = TriCombo();
        _enhSync = TriCombo();
        _mlaa = TriCombo();
        _af = TriCombo();
        _tripleBuffer = TriCombo();
        _surfaceFormat = TriCombo();
        _vsync = TagCombo((L("Common.Global"), null), (L("VSync.AlwaysOff"), (int)AdlxVSyncMode.AlwaysOff), (L("VSync.OffUnlessApp"), (int)AdlxVSyncMode.OffUnlessAppSpecifies), (L("VSync.OnUnlessApp"), (int)AdlxVSyncMode.OnUnlessAppSpecifies), (L("VSync.AlwaysOn"), (int)AdlxVSyncMode.AlwaysOn));
        _power = TagCombo((L("Common.Global"), null), (L("Apps.PowerCustom"), 1));
        _dispTemp = TagCombo((L("Apps.DispUnchanged"), null), (L("Apps.PowerCustom"), 1));
        _dispScaling = TagCombo((L("Apps.DispUnchanged"), null), (L("Common.On"), 1), (L("Common.Off"), 2));
        _dispVsr = TagCombo((L("Apps.DispUnchanged"), null), (L("Common.On"), 1), (L("Common.Off"), 2));
        _dispRefresh = TagCombo((L("Apps.DispUnchanged"), null));
        string g = L("Common.Global");
        _aaMode = TagCombo((g, null), (L("Aa.UseApp"), 0), (L("Aa.Enhance"), 1), (L("Aa.Override"), 2));
        _aaMethod = TagCombo((g, null), (L("Aa.Multi"), 0), (L("Aa.Adaptive"), 1), (L("Aa.Super"), 2));
        _aaLevel = TagCombo((g, null), ("2x", 2), ("4x", 4), ("8x", 8));
        _afLevel = TagCombo(("2x", 2), ("4x", 4), ("8x", 8), ("16x", 16));
        _afLevel.HorizontalAlignment = HorizontalAlignment.Left;
        _afLevel.Width = 120;
        _tess = TagCombo((g, null), (L("Tess.Amd"), 0), (L("Tess.UseApp"), 1), (L("Tess.Override"), 2));
        _tessLevel = TagCombo((L("Tess.Off"), 1), ("2x", 2), ("4x", 4), ("6x", 6), ("8x", 8), ("16x", 16), ("32x", 32), ("64x", 64));
        _tessLevel.HorizontalAlignment = HorizontalAlignment.Left;
        _tessLevel.Width = 120;

        _rsrEd = Editor();
        _risEd = Editor();
        _boostEd = Editor();
        _frtcEd = Editor();
        _chillMinEd = Editor();
        _chillMaxEd = Editor();
        _powerEd = Editor();
        _dispTempEd = Editor();

        _fsrNote = new TextBlock { FontSize = 12, Opacity = 0.85, Foreground = Skin.Text, TextWrapping = TextWrapping.Wrap, IsVisible = false };
        _fsrEnable = new Button { Content = new TextBlock { Text = L("Fsr.Enable"), TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center }, Background = Skin.Accent, Foreground = Skin.OnAccent, IsVisible = false, HorizontalAlignment = HorizontalAlignment.Stretch };
        ToolTip.SetTip(_fsrEnable, L("Fsr.EnableTip"));
        _fsrEnable.Click += (_, _) => _fsr.SelectedIndex = 1;
        var fsrExtra = Ui.Stack(4, _fsrNote, _fsrEnable);

        var minLabel = Ui.Label(L("Feature.ChillMin"));
        minLabel.Width = 64;
        minLabel.Opacity = 0.7;
        var maxLabel = Ui.Label(L("Feature.ChillMax"));
        maxLabel.Width = 64;
        maxLabel.Opacity = 0.7;
        ToolTip.SetTip(_chillMinEd, L("Tip.ChillMin"));
        ToolTip.SetTip(_chillMaxEd, L("Tip.ChillMax"));
        _chillPanel = Ui.Stack(6, Ui.Horizontal(10, minLabel, _chillMinEd), Ui.Horizontal(10, maxLabel, _chillMaxEd));

        var main = FormGrid();
        GridTitle(main, L("Apps.GroupTech"), null, true);
        GridRow(main, L("Feature.AntiLag"), L("Tip.AntiLag"), _antiLag);
        GridRow(main, L("Feature.Afmf"), L("Tip.Afmf"), _afmf);
        GridRow(main, L("Feature.Fsr"), L("Tip.Fsr"), _fsr, fsrExtra);
        GridRow(main, L("Feature.FsrFg"), L("Tip.FsrFg"), _fsrFg);
        GridRow(main, L("Feature.Rsr"), L("Tip.Rsr"), _rsr, Tip(_rsrEd, "Tip.RsrLevel"));
        GridRow(main, L("Feature.Ris"), L("Tip.Ris"), _ris, Tip(_risEd, "Tip.RisLevel"));
        GridRow(main, L("Feature.Boost"), L("Tip.Boost"), _boost, Tip(_boostEd, "Tip.BoostRes"));
        GridTitle(main, L("Apps.GroupFrames"));
        GridRow(main, L("Feature.Frtc"), L("Tip.Frtc"), _frtc, Tip(_frtcEd, "Tip.FrtcFps"));
        GridRow(main, L("Feature.Chill"), L("Tip.Chill"), _chill, _chillPanel);
        GridRow(main, L("Feature.VSync"), L("Tip.VSync"), _vsync);
        GridRow(main, L("Feature.EnhancedSync"), L("Tip.EnhancedSync"), _enhSync);
        GridTitle(main, L("Apps.GroupTuning"));
        GridRow(main, L("Apps.PowerLimit"), L("Tip.PowerLimit"), _power, Tip(_powerEd, "Tip.PowerLimit"));

        var display = FormGrid();
        GridTitle(display, L("Apps.GroupDisplay"), L("Apps.GroupDisplayTip"));
        GridRow(display, L("Apps.DispTemp"), L("Tip.DispTemp"), _dispTemp, Tip(_dispTempEd, "Tip.DispTemp"));
        GridRow(display, L("Apps.DispScaling"), L("Tip.DispScaling"), _dispScaling);
        GridRow(display, L("Apps.DispVsr"), L("Tip.DispVsr"), _dispVsr);
        GridRow(display, L("Apps.DispRefresh"), L("Tip.DispRefresh"), _dispRefresh);
        int noteRow = AddRowDef(display);
        var note = Ui.Muted(L("Apps.DispNote"));
        note.Opacity = 0.7;
        note.Margin = new Thickness(0, 4, 0, 0);
        Grid.SetRow(note, noteRow);
        Grid.SetColumnSpan(note, 3);
        display.Children.Add(note);

        var adv = FormGrid();
        GridRow(adv, L("Feature.AaMode"), L("Tip.AaMode"), _aaMode);
        GridRow(adv, L("Feature.AaMethod"), L("Tip.AaMethod"), _aaMethod);
        GridRow(adv, L("Feature.AaLevel"), L("Tip.AaLevel"), _aaLevel);
        GridRow(adv, L("Feature.Mlaa"), L("Tip.Mlaa"), _mlaa);
        GridRow(adv, L("Feature.Af"), L("Tip.Af"), _af, _afLevel);
        GridRow(adv, L("Feature.Tess"), L("Tip.Tess"), _tess, _tessLevel);
        GridRow(adv, L("Feature.TripleBuffer"), L("Tip.TripleBuffer"), _tripleBuffer);
        GridRow(adv, L("Feature.SurfaceFormat"), L("Tip.SurfaceFormat"), _surfaceFormat);
        _advanced = new Expander { Header = Ui.Section(L("Apps.Advanced")), Content = adv, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch };

        _settingsHost = new Border { Child = Ui.Stack(4, Ui.Stack(4, quickTitle, quick), main, display, _advanced) };

        _editorBody = Ui.Stack(4, _globalHeader, _headerRow, _useGlobal, _shaderPanel, _commands, _settingsHost);
        return Ui.Stack(4, _editorEmpty, _editorBody);
    }

    private static void GridRow2(Grid g, string label, Control input)
    {
        int r = AddRowDef(g);
        var text = Ui.Label(label);
        text.Margin = new Thickness(0, 4, 10, 0);
        text.TextWrapping = TextWrapping.Wrap;
        ToolTip.SetTip(text, L("Tip.RunCommand"));
        input.Margin = new Thickness(0, 4, 0, 0);
        Grid.SetRow(text, r);
        Grid.SetRow(input, r);
        Grid.SetColumn(input, 1);
        g.Children.Add(text);
        g.Children.Add(input);
    }

    private Button QuickButton(string key, string locKey)
    {
        var b = new Button { Content = L(locKey), Tag = key };
        ToolTip.SetTip(b, L(locKey + "Tip"));
        b.Click += (_, _) => Quick(key);
        return b;
    }

    private void ApplyHostState()
    {
        if (_app == null) return;
        bool on = IsGlobal(_app) || !_app.UseGlobal;
        _settingsHost.IsEnabled = on;
        _settingsHost.Opacity = on ? 1 : 0.45;
    }

    private void Post(Action action) => Dispatcher.UIThread.Post(() =>
    {
        if (!_stopped) action();
    });

    private void OnFsrDriverChecked() => Post(() =>
    {
        if (_app != null) Fill(_app);
    });

    private void OnGamesSynced(int added, int removed, int corrected) => Post(() =>
    {
        if (added + removed + corrected == 0) return;
        Rebuild();
        Show(L("Apps.SyncResult", added, removed, corrected), null, false);
    });

    private void OnActiveChanged(AppProfile? p) => Post(() =>
    {
        RefreshHistory();
        UpdateActiveText();
        RefreshEntries();
    });

    private void Show(string title, string? detail, bool error)
    {
        _status.Children.Clear();
        var text = string.IsNullOrWhiteSpace(detail) ? title : title + "\n" + detail;
        var banner = Ui.Banner(text, error);
        banner.Cursor = new Cursor(StandardCursorType.Hand);
        banner.PointerPressed += (_, _) => _status.Children.Clear();
        _status.Children.Add(banner);
        _statusTimer?.Stop();
        _statusTimer?.Start();
    }

    private void ShowReport(ApplyReport report)
    {
        if (report.Empty) Show(L("Msg.NothingToApply"), null, false);
        else if (report.AllOk) Show(L("Msg.Applied"), report.Changes.Length > 0 ? report.Changes : report.Detail, false);
        else if (report.AnyOk) Show(L("Msg.AppliedPartial"), report.Changes.Length > 0 ? report.Changes + "\n" + report.Detail : report.Detail, false);
        else Show(L("Msg.ApplyFailed"), report.Detail, true);
    }

    private void RefreshHistory()
    {
        _history.Children.Clear();
        var entries = Core.Engine.History;
        foreach (var e in entries)
            _history.Children.Add(new TextBlock { Text = $"{e.Time:HH:mm} - {e.Name} - {e.Summary}", TextWrapping = TextWrapping.Wrap, FontSize = 12, Foreground = Skin.Text });
        _historyEmpty.IsVisible = entries.Count == 0;
    }

    private void UpdateActiveText()
    {
        var a = Core.Engine.Active;
        _activeText.Text = !Core.Settings.Current.PerAppProfilesEnabled ? L("Apps.EngineOff")
            : a == null ? L("Apps.NoneActive")
            : L("Apps.ActiveNow", a.Name);
    }

    private void Rebuild()
    {
        _loading = true;
        try
        {
            Core.Hardware.ReadGraphics();
            ConfigureEditors();
            _app ??= GlobalApp;
            RefreshList(_app);
            UpdateActiveText();
            RefreshHistory();
        }
        finally
        {
            _loading = false;
        }

        if (_app != null) Fill(_app);
    }

    private void ConfigureEditors()
    {
        var c = Core.Hardware.Caps.Graphics;
        var t = Core.Hardware.Caps.Tuning;
        _frtcEd.Configure(c.FrtcRange.IsValid ? c.FrtcRange.Min : 30, c.FrtcRange.IsValid ? c.FrtcRange.Max : 300, 1, "fps", new[] { 30, 60, 75, 90, 120, 144, 165, 240 });
        int cMin = c.ChillRange.IsValid ? c.ChillRange.Min : 30, cMax = c.ChillRange.IsValid ? c.ChillRange.Max : 300;
        _chillMinEd.Configure(cMin, cMax, 1, "fps", new[] { 40, 60, 70 });
        _chillMaxEd.Configure(cMin, cMax, 1, "fps", new[] { 60, 90, 120, 144 });
        _risEd.Configure(0, 100, 1, "%", new[] { 50, 80, 100 });
        _rsrEd.Configure(0, 100, 1, "%", new[] { 50, 80, 100 });
        _boostEd.Configure(c.BoostRange.IsValid ? c.BoostRange.Min : 30, c.BoostRange.IsValid ? c.BoostRange.Max : 100, 1, "%", new[] { 50, 70, 85 });
        var tr = DisplayTempRange();
        _dispTempEd.Configure(tr.Min, tr.Max, Math.Max(1, tr.Step), "K", new[] { 5500, 6500, 7000 }.Where(v => v >= tr.Min && v <= tr.Max));
        _powerEd.Format = v => $"{v:+0;-0;0}%";
        _powerEd.Configure(t.PowerRange.IsValid ? t.PowerRange.Min : -50, t.PowerRange.IsValid ? t.PowerRange.Max : 50, 1, "%", new[] { -10, 0, 10 });
        BuildRefreshCombo(null);
    }

    private void BuildRefreshCombo(int? selected)
    {
        var rates = DisplayModeService.AvailableRefreshRates();
        if (selected is > 0 && !rates.Contains(selected.Value)) rates.Add(selected.Value);
        var items = new List<(string, int?)> { (L("Apps.DispUnchanged"), null) };
        foreach (int hz in rates.OrderBy(r => r)) items.Add(($"{hz} Hz", hz));
        bool was = _loading;
        _loading = true;
        _dispRefresh.ItemsSource = items.Select(i => i.Item1).ToList();
        _dispRefresh.Tag = items.Select(i => i.Item2).ToArray();
        SelectByTag(_dispRefresh, selected);
        _loading = was;
    }

    private static AdlxRange DisplayTempRange()
    {
        try
        {
            foreach (var d in Core.Hardware.ReadDisplays(false, true))
                if (d.Caps.Temperature && d.Caps.TemperatureRange.IsValid) return d.Caps.TemperatureRange;
        }
        catch
        {
        }

        return new AdlxRange(2000, 10000, 100);
    }

    private static Control GlobeIcon()
    {
        return new AvPath
        {
            Data = Geometry.Parse("M12,2 A10,10 0 1 0 12,22 A10,10 0 1 0 12,2 M2,12 H22 M12,2 C7,7 7,17 12,22 C17,17 17,7 12,2"),
            Stroke = Skin.Text,
            StrokeThickness = 1.5,
            Width = 22,
            Height = 22,
            Stretch = Stretch.Uniform,
            VerticalAlignment = VerticalAlignment.Center
        };
    }

    private static Image? IconImage(string? path, int size)
    {
        if (string.IsNullOrEmpty(path) || !File.Exists(path)) return null;
        try
        {
            return new Image { Source = new Bitmap(path), Width = size, Height = size, Stretch = Stretch.Uniform, VerticalAlignment = VerticalAlignment.Center };
        }
        catch
        {
            return null;
        }
    }

    private static void SetIcon(Image img, AppProfile a)
    {
        string? path = AppIconCache.GetPath(a);
        try
        {
            img.Source = path != null && File.Exists(path) ? new Bitmap(path) : null;
        }
        catch
        {
            img.Source = null;
        }
    }

    private Control BuildEntry(AppProfile a)
    {
        bool isGlobal = IsGlobal(a);
        bool selected = ReferenceEquals(a, _app);
        Control icon = isGlobal ? GlobeIcon() : (Control?)IconImage(AppIconCache.GetPath(a), 24) ?? new Border { Width = 24, Height = 24 };
        icon.Margin = new Thickness(0, 0, 10, 0);
        var name = new TextBlock { Text = isGlobal ? L("Apps.GlobalEntry") : string.IsNullOrWhiteSpace(a.Name) ? a.ExeName : a.Name, TextTrimming = TextTrimming.CharacterEllipsis, Foreground = Skin.Text };
        var sub = new TextBlock { Text = isGlobal ? L("Apps.GlobalSub") : a.UseGlobal ? $"{a.ExeName}  ·  {L("Apps.UsesGlobalBadge")}" : a.ExeName, FontSize = 11, Opacity = 0.6, TextTrimming = TextTrimming.CharacterEllipsis, Foreground = Skin.Text };
        var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        texts.Children.Add(name);
        texts.Children.Add(sub);
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions { new ColumnDefinition(GridLength.Auto), new ColumnDefinition(1, GridUnitType.Star), new ColumnDefinition(GridLength.Auto) } };
        row.Children.Add(icon);
        Grid.SetColumn(texts, 1);
        row.Children.Add(texts);
        if (ReferenceEquals(Core.Engine.Active, a))
        {
            var dot = new Ellipse { Width = 9, Height = 9, Fill = Skin.Good, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 0, 0) };
            ToolTip.SetTip(dot, L("Apps.ActiveDot"));
            Grid.SetColumn(dot, 2);
            row.Children.Add(dot);
        }

        var card = new Border
        {
            Child = row,
            Padding = new Thickness(8, 6),
            CornerRadius = new CornerRadius(6),
            Background = selected ? Skin.Surface : Brushes.Transparent,
            BorderBrush = selected ? Skin.Accent : Brushes.Transparent,
            BorderThickness = new Thickness(selected ? 2 : 1),
            Cursor = new Cursor(StandardCursorType.Hand),
            Tag = a
        };
        card.PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(card).Properties.IsLeftButtonPressed) return;
            SelectApp(a, true);
        };
        return card;
    }

    private void RefreshEntries()
    {
        _entries.Children.Clear();
        _entries.Children.Add(BuildEntry(GlobalApp));
        foreach (var a in Apps) _entries.Children.Add(BuildEntry(a));
    }

    private void RefreshList(AppProfile? select)
    {
        _app = select != null && (IsGlobal(select) || Apps.Contains(select)) ? select : null;
        RefreshEntries();
        _emptyText.IsVisible = Apps.Count == 0;
        _remove.IsEnabled = Apps.Count > 0 && _app != null && !IsGlobal(_app);
        ShowEditor(_app != null);
    }

    private void ShowEditor(bool hasApp)
    {
        _editorEmpty.IsVisible = !hasApp;
        _editorBody.IsVisible = hasApp;
    }

    private void SelectApp(AppProfile app, bool saveFirst = false)
    {
        if (saveFirst)
        {
            _save?.Stop();
            SaveNow();
        }

        bool was = _loading;
        _loading = true;
        RefreshList(app);
        _loading = was;
        Fill(app);
    }

    private void UpdateEditorVisibility()
    {
        static void Reserve(Control el, ComboBox cb)
        {
            bool on = cb.SelectedIndex == 1;
            el.IsVisible = true;
            el.Opacity = on ? 1 : 0;
            el.IsHitTestVisible = on;
            el.Focusable = on;
        }

        Reserve(_chillPanel, _chill);
        Reserve(_frtcEd, _frtc);
        Reserve(_risEd, _ris);
        Reserve(_rsrEd, _rsr);
        Reserve(_boostEd, _boost);
        Reserve(_powerEd, _power);
        Reserve(_dispTempEd, _dispTemp);

        static void ReserveIf(Control el, bool on)
        {
            el.Opacity = on ? 1 : 0;
            el.IsHitTestVisible = on;
        }

        ReserveIf(_afLevel, _af.SelectedIndex == 1);
        ReserveIf(_tessLevel, SelTag(_tess) == 2);
    }

    private static int Def(int? v, int fallback) => v ?? fallback;

    private void UpdateFsrButton()
    {
        _fsrEnable.IsVisible = _fsrSupported && _app != null && !IsGlobal(_app) && _fsr.SelectedIndex != 1;
    }

    private void SetFsrNote(string text, FsrUpgradeState? state)
    {
        IBrush brush = state switch
        {
            FsrUpgradeState.Supported or FsrUpgradeState.Native or FsrUpgradeState.OptiScaler => Skin.Accent,
            FsrUpgradeState.NonStandard or FsrUpgradeState.DriverUnsupported or FsrUpgradeState.NoGpu => Skin.Warn,
            _ => Skin.Muted
        };
        _fsrNote.Inlines!.Clear();
        _fsrNote.Inlines.Add(new Run { Text = "\u25CF  ", Foreground = brush });
        _fsrNote.Inlines.Add(new Run { Text = text });
    }

    private async Task ShowFsrCompatAsync(AppProfile a)
    {
        string path = a.ExecutablePath;
        var info = await Task.Run(() => FsrCompatService.Evaluate(path, 15000));
        if (_stopped || !ReferenceEquals(_app, a) || !_fsrNote.IsVisible) return;
        SetFsrNote(info.Short, info.State);
        ToolTip.SetTip(_fsrNote, info.Long);
        _fsrSupported = info.State is FsrUpgradeState.Supported or FsrUpgradeState.OptiScaler;
        UpdateFsrButton();
    }

    private async Task RecheckFsrDriverAsync(AppProfile a)
    {
        await Task.Delay(1500);
        bool ok = await Task.Run(() =>
        {
            RedControlUtility.Services.Adl.DriverFsrService.ClearCache();
            return RedControlUtility.Services.Adl.DriverFsrService.IsSupported();
        });
        if (ok && !_stopped && ReferenceEquals(_app, a)) Fill(a);
    }

    private static string FormatSize(long bytes) => bytes >= 1073741824 ? $"{bytes / 1073741824.0:0.0} GB" : $"{bytes / 1048576.0:0} MB";

    private async Task RefreshShaderSizeAsync(AppProfile a)
    {
        string exe = a.ExeName;
        string path = a.ExecutablePath;
        _shaderSize.Text = string.Empty;
        _shaderHelp.IsVisible = false;
        long bytes = await Task.Run(() => ShaderCacheSessionService.SizeBytes(exe) + SteamShaderCacheService.SizeBytes(path));
        if (_stopped || !ReferenceEquals(_app, a)) return;
        _shaderSize.Text = bytes > 0 ? FormatSize(bytes) : L("Apps.ShaderEmpty");
        string? tip = bytes > 0 ? null : L("Apps.ShaderEmptyTip");
        ToolTip.SetTip(_shaderSize, tip);
        ToolTip.SetTip(_shaderHelp, tip);
        _shaderHelp.IsVisible = bytes <= 0;
    }

    private async Task ClearShaderAsync()
    {
        if (_app == null || IsGlobal(_app)) return;
        string exe = _app.ExeName;
        string path = _app.ExecutablePath;
        var r = await Task.Run(() =>
        {
            var a = ShaderCacheSessionService.Clear(exe);
            var b = SteamShaderCacheService.Clear(path);
            return (Files: a.Files + b.Files, Bytes: a.Bytes + b.Bytes);
        });
        if (r.Files == 0) Show(L("Apps.ShaderNone"), null, false);
        else Show(L("Apps.ShaderCleared", r.Files, FormatSize(r.Bytes)), null, false);
        if (_app != null) _ = RefreshShaderSizeAsync(_app);
    }

    private void Fill(AppProfile a)
    {
        bool was = _loading;
        _loading = true;
        try
        {
            ShowEditor(true);
            bool isGlobal = IsGlobal(a);
            _headerRow.IsVisible = !isGlobal;
            _globalHeader.IsVisible = isGlobal;
            _useGlobal.IsVisible = !isGlobal;
            _useGlobal.IsChecked = a.UseGlobal;
            _commands.IsVisible = !isGlobal;
            _shaderPanel.IsVisible = !isGlobal;
            if (!isGlobal) _ = RefreshShaderSizeAsync(a);
            _runOnStart.Text = a.RunOnStart ?? string.Empty;
            _runOnExit.Text = a.RunOnExit ?? string.Empty;
            _remove.IsEnabled = !isGlobal && Apps.Count > 0;
            ApplyHostState();
            _nameBox.Text = a.Name;
            _pathText.Text = a.ExecutablePath;
            SetIcon(_appIcon, a);
            _enabled.IsChecked = a.Enabled;
            var g = a.Graphics;
            _antiLag.SelectedIndex = BoolToTri(g.AntiLag);
            _afmf.SelectedIndex = BoolToTri(g.Afmf);
            _fsr.SelectedIndex = BoolToTri(g.Fsr);
            _fsrFg.SelectedIndex = BoolToTri(g.FsrFg);
            _enhSync.SelectedIndex = BoolToTri(g.EnhancedSync);
            _chill.SelectedIndex = BoolToTri(g.Chill);
            _chillMinEd.SetValue(Def(g.ChillMinFps, DefChillMin));
            _chillMaxEd.SetValue(Def(g.ChillMaxFps, DefChillMax));
            _frtc.SelectedIndex = BoolToTri(g.Frtc);
            _frtcEd.SetValue(Def(g.FrtcFps, DefFrtc));
            _ris.SelectedIndex = BoolToTri(g.ImageSharpening);
            _risEd.SetValue(Def(g.ImageSharpeningLevel, DefRis));
            _rsr.SelectedIndex = BoolToTri(g.Rsr);
            _rsrEd.SetValue(Def(g.RsrSharpness, DefRsr));
            _boost.SelectedIndex = BoolToTri(g.Boost);
            _boostEd.SetValue(Def(g.BoostResolution, DefBoost));
            SelectByTag(_vsync, g.VSyncMode);
            SelectByTag(_aaMode, g.AaMode);
            SelectByTag(_aaMethod, g.AaMethod);
            SelectByTag(_aaLevel, g.AaLevel);
            _mlaa.SelectedIndex = BoolToTri(g.Mlaa);
            _af.SelectedIndex = BoolToTri(g.AnisotropicFiltering);
            SelectByTag(_afLevel, g.AnisotropicLevel ?? 16);
            SelectByTag(_tess, g.TessellationMode);
            SelectByTag(_tessLevel, g.TessellationLevel ?? 64);
            _tripleBuffer.SelectedIndex = BoolToTri(g.TripleBuffer);
            _surfaceFormat.SelectedIndex = BoolToTri(g.SurfaceFormatOpt);
            _power.SelectedIndex = a.PowerLimitPercent.HasValue ? 1 : 0;
            _powerEd.SetValue(a.PowerLimitPercent ?? 0);
            var dsp = a.Display ?? new GameDisplaySettings();
            _dispTemp.SelectedIndex = dsp.Temperature.HasValue ? 1 : 0;
            _dispTempEd.SetValue(dsp.Temperature ?? 6500);
            _dispScaling.SelectedIndex = BoolToTri(dsp.GpuScaling);
            _dispVsr.SelectedIndex = BoolToTri(dsp.Vsr);
            BuildRefreshCombo(dsp.RefreshRate);

            var c = Core.Hardware.Caps.Graphics;
            _antiLag.IsEnabled = c.AntiLag;
            _afmf.IsEnabled = c.Afmf;
            _fsrFg.IsEnabled = c.FsrFg;
            SetRowVisible(_antiLag, c.AntiLag);
            SetRowVisible(_afmf, c.Afmf);
            SetRowVisible(_fsrFg, c.FsrFg);
            SetRowVisible(_rsr, c.Rsr);
            SetRowVisible(_ris, c.ImageSharpening);
            SetRowVisible(_boost, c.Boost);
            SetRowVisible(_frtc, c.Frtc);
            SetRowVisible(_chill, c.Chill);
            SetRowVisible(_enhSync, c.EnhancedSync);

            bool fsrGpu = Core.Hardware.CurrentGpu.Architecture.SupportsFsr4();
            bool fsrDb = !c.Fsr && fsrGpu && FsrCompatService.DriverSupported();
            bool fsrAvailable = fsrGpu && (c.Fsr || fsrDb);
            _fsr.IsEnabled = fsrAvailable;
            _fsrSupported = false;
            _fsrEnable.IsVisible = false;
            bool fsrCheck = fsrAvailable && !isGlobal && !string.IsNullOrWhiteSpace(a.ExecutablePath);
            _fsrNote.IsVisible = !(fsrAvailable && !fsrCheck);
            ToolTip.SetTip(_fsrNote, null);
            if (!fsrAvailable)
            {
                bool pending = fsrGpu && !FsrCompatService.DriverChecked;
                SetFsrNote(!fsrGpu ? L("Fsr.Short.NoGpu") : pending ? L("Fsr.Checking") : L("Fsr.Short.DriverUnconfirmed"), !fsrGpu ? FsrUpgradeState.NoGpu : FsrUpgradeState.Unknown);
                if (fsrGpu && !pending) _ = RecheckFsrDriverAsync(a);
                ToolTip.SetTip(_fsrNote, !fsrGpu ? L("Apps.FsrOldGpu", Core.Hardware.CurrentGpu.ArchitectureText) : L("Apps.FsrDriverOnly"));
            }

            if (fsrCheck)
            {
                SetFsrNote(L("Fsr.Checking"), null);
                _ = ShowFsrCompatAsync(a);
            }

            _advanced.IsVisible = Core.Settings.Current.AdvancedMode;
            _aaMode.IsEnabled = _aaMethod.IsEnabled = _aaLevel.IsEnabled = c.AntiAliasing;
            _mlaa.IsEnabled = c.Mlaa;
            _af.IsEnabled = _afLevel.IsEnabled = c.AnisotropicFiltering;
            _tess.IsEnabled = _tessLevel.IsEnabled = c.Tessellation;
            _tripleBuffer.IsEnabled = c.TripleBuffer;
            _surfaceFormat.IsEnabled = c.SurfaceFormatOpt;
            _enhSync.IsEnabled = c.EnhancedSync;
            _vsync.IsEnabled = c.VSync;
            _chill.IsEnabled = c.Chill;
            _frtc.IsEnabled = c.Frtc;
            _ris.IsEnabled = c.ImageSharpening;
            _rsr.IsEnabled = c.Rsr;
            _boost.IsEnabled = c.Boost;
            _power.IsEnabled = Core.Hardware.Caps.Tuning.PowerSupported;
            var dcaps = Core.Hardware.ReadDisplays(false, true).FirstOrDefault()?.Caps;
            _dispTemp.IsEnabled = dcaps?.Temperature == true;
            _dispScaling.IsEnabled = dcaps?.GpuScaling == true;
            _dispVsr.IsEnabled = dcaps?.Vsr == true;
            UpdateEditorVisibility();
        }
        finally
        {
            _loading = was;
        }
    }

    private void Quick(string key)
    {
        if (_app == null) return;
        var c = Core.Hardware.Caps.Graphics;
        var g = _app.Graphics;
        bool fsrOk = Core.Hardware.CurrentGpu.Architecture.SupportsFsr4() && (c.Fsr || RedControlUtility.Services.Adl.DriverFsrService.IsSupported());

        void Reset()
        {
            _app.Graphics = g = new GraphicsSettings();
            _app.PowerLimitPercent = null;
        }

        switch (key)
        {
            case "clear":
                Reset();
                _app.Display = new GameDisplaySettings();
                break;
            case "competitive":
                Reset();
                if (c.AntiLag) g.AntiLag = true;
                if (c.EnhancedSync) g.EnhancedSync = false;
                if (c.VSync) g.VSyncMode = (int)AdlxVSyncMode.AlwaysOff;
                if (c.Chill) g.Chill = false;
                if (c.Afmf) g.Afmf = false;
                break;
            case "fps60":
                Reset();
                if (c.Chill)
                {
                    g.Chill = true;
                    g.ChillMinFps = 60;
                    g.ChillMaxFps = 60;
                }

                if (c.AntiLag) g.AntiLag = true;
                break;
            case "saver":
                Reset();
                if (c.Chill)
                {
                    g.Chill = true;
                    g.ChillMinFps = 60;
                    g.ChillMaxFps = 90;
                }

                if (c.AntiLag) g.AntiLag = false;
                break;
            case "quality":
                Reset();
                if (c.ImageSharpening)
                {
                    g.ImageSharpening = true;
                    g.ImageSharpeningLevel = DefRis;
                }

                if (fsrOk) g.Fsr = true;
                if (c.AntiLag) g.AntiLag = true;
                break;
        }

        Fill(_app);
        _save?.Stop();
        _save?.Start();
    }

    private void Changed()
    {
        if (_loading || _app == null) return;
        var a = _app;
        a.Enabled = _enabled.IsChecked == true;
        a.UseGlobal = !IsGlobal(a) && _useGlobal.IsChecked == true;
        if (!IsGlobal(a))
        {
            a.RunOnStart = (_runOnStart.Text ?? string.Empty).Trim();
            a.RunOnExit = (_runOnExit.Text ?? string.Empty).Trim();
        }

        var g = a.Graphics;
        bool chillWas = g.Chill == true;
        g.AntiLag = TriToBool(_antiLag.SelectedIndex);
        g.Afmf = TriToBool(_afmf.SelectedIndex);
        g.Fsr = TriToBool(_fsr.SelectedIndex);
        g.FsrFg = TriToBool(_fsrFg.SelectedIndex);
        g.EnhancedSync = TriToBool(_enhSync.SelectedIndex);
        g.Chill = TriToBool(_chill.SelectedIndex);
        bool chillOn = _chill.SelectedIndex == 1, risOn = _ris.SelectedIndex == 1, rsrOn = _rsr.SelectedIndex == 1, boostOn = _boost.SelectedIndex == 1;
        int cmin = _chillMinEd.Value, cmax = Math.Max(cmin, _chillMaxEd.Value);
        g.ChillMinFps = chillOn ? cmin : null;
        g.ChillMaxFps = chillOn ? cmax : null;
        g.Frtc = TriToBool(_frtc.SelectedIndex);
        g.FrtcFps = _frtc.SelectedIndex == 1 ? _frtcEd.Value : null;
        g.ImageSharpening = TriToBool(_ris.SelectedIndex);
        g.ImageSharpeningLevel = risOn ? _risEd.Value : null;
        g.Rsr = TriToBool(_rsr.SelectedIndex);
        g.RsrSharpness = rsrOn ? _rsrEd.Value : null;
        g.Boost = TriToBool(_boost.SelectedIndex);
        g.BoostResolution = boostOn ? _boostEd.Value : null;
        g.VSyncMode = SelTag(_vsync);
        g.AaMode = SelTag(_aaMode);
        g.AaMethod = SelTag(_aaMethod);
        g.AaLevel = SelTag(_aaLevel);
        g.Mlaa = TriToBool(_mlaa.SelectedIndex);
        g.AnisotropicFiltering = TriToBool(_af.SelectedIndex);
        g.AnisotropicLevel = _af.SelectedIndex == 1 ? SelTag(_afLevel) : null;
        g.TessellationMode = SelTag(_tess);
        g.TessellationLevel = g.TessellationMode == 2 ? SelTag(_tessLevel) : null;
        g.TripleBuffer = TriToBool(_tripleBuffer.SelectedIndex);
        g.SurfaceFormatOpt = TriToBool(_surfaceFormat.SelectedIndex);
        a.PowerLimitPercent = _power.SelectedIndex == 1 ? _powerEd.Value : null;
        a.Display ??= new GameDisplaySettings();
        a.Display.Temperature = _dispTemp.SelectedIndex == 1 ? _dispTempEd.Value : null;
        a.Display.GpuScaling = TriToBool(_dispScaling.SelectedIndex);
        a.Display.Vsr = TriToBool(_dispVsr.SelectedIndex);
        a.Display.RefreshRate = SelTag(_dispRefresh);

        if (g.Chill == true && g.Frtc == true)
        {
            _loading = true;
            if (chillWas)
            {
                g.Chill = null;
                g.ChillMinFps = null;
                g.ChillMaxFps = null;
                _chill.SelectedIndex = 0;
            }
            else
            {
                g.Frtc = null;
                g.FrtcFps = null;
                _frtc.SelectedIndex = 0;
            }

            _loading = false;
            UpdateEditorVisibility();
        }

        _save?.Stop();
        _save?.Start();
    }

    private void SaveNow()
    {
        _save?.Stop();
        Core.SaveCurrentProfile();
        Core.RestartEngine();
    }

    private async Task AddFileAsync()
    {
        try
        {
            string? file = await Dialogs.PickFileAsync(L("Apps.Add"), "*.exe", "*.lnk");
            if (string.IsNullOrWhiteSpace(file)) return;
            var app = AddFromPath(file);
            if (app != null) SelectApp(app);
        }
        catch (Exception ex)
        {
            LogService.Error($"Add app: {ex.Message}");
            Show(L("Apps.AddFailed"), ex.Message, true);
        }
    }

    private async Task DropAsync(DragEventArgs e)
    {
        try
        {
            var paths = new List<string>();
            var files = e.Data.GetFiles();
            if (files != null)
            {
                foreach (var it in files)
                {
                    string? p = it.TryGetLocalPath();
                    if (!string.IsNullOrEmpty(p)) paths.Add(p);
                }
            }

            if (paths.Count == 0)
            {
                string t = (e.Data.GetText() ?? string.Empty).Trim().Trim('"');
                if (!string.IsNullOrEmpty(t)) paths.Add(t);
            }

            AppProfile? last = null;
            foreach (var path in paths) last = AddFromPath(path) ?? last;
            if (last != null) SelectApp(last);
            await Task.CompletedTask;
        }
        catch (Exception ex)
        {
            LogService.Error($"Drop file: {ex.Message}");
            Show(L("Apps.AddFailed"), ex.Message, true);
        }
    }

    private AppProfile? AddFromPath(string file)
    {
        string ext = System.IO.Path.GetExtension(file);
        if (ext.Equals(".url", StringComparison.OrdinalIgnoreCase))
        {
            Show(L("Apps.UrlUnsupported"), null, false);
            return null;
        }

        string exe = ShortcutResolver.ResolveTarget(file);
        if (!exe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || !File.Exists(exe))
        {
            Show(L("Apps.InvalidExe"), null, false);
            return null;
        }

        var existing = Apps.FirstOrDefault(a => string.Equals(a.ExecutablePath, exe, StringComparison.OrdinalIgnoreCase));
        if (existing != null)
        {
            Show(L("Apps.AlreadyAdded"), null, false);
            return existing;
        }

        var app = NewApp(exe, System.IO.Path.GetFileNameWithoutExtension(exe), "Manual");
        app.IconBase64 = ShortcutResolver.ExtractIconBase64(exe);
        Apps.Add(app);
        SaveNow();
        return app;
    }

    private static AppProfile NewApp(string exe, string name, string source)
    {
        var global = GlobalApp;
        return new()
        {
            Name = name,
            ExecutablePath = exe,
            Source = source,
            Graphics = global.Graphics.Clone(),
            PowerLimitPercent = global.PowerLimitPercent,
            Display = global.Display.Clone()
        };
    }

    private void TestNow()
    {
        if (_app == null) return;
        try
        {
            SaveNow();
            var report = Core.Engine.ApplyNow(_app);
            ShowReport(report);
            UpdateActiveText();
        }
        catch (Exception ex)
        {
            LogService.Error($"Apply profile now: {ex.Message}");
            Show(L("Apps.TestFailed"), ex.Message, true);
        }
    }

    private void Remove()
    {
        if (_app == null || IsGlobal(_app)) return;
        var ignored = Core.Settings.Current.GameSyncIgnored;
        if (!string.IsNullOrEmpty(_app.ExecutablePath) && !ignored.Contains(_app.ExecutablePath, StringComparer.OrdinalIgnoreCase))
        {
            ignored.Add(_app.ExecutablePath);
            Core.Settings.Save();
        }

        Apps.Remove(_app);
        SaveNow();
        SelectApp(GlobalApp);
    }
}
