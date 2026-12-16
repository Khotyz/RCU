using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using RedControlUtility.Models;
using RedControlUtility.Services;
using RedControlUtility.Services.Adlx;
using static RedControlUtility.UiHelper;

namespace RedControlUtility.Views;

public sealed partial class AppsPage : Page
{
    private bool _loading = true;
    private bool _fsrSupported;
    private AppProfile? _app;
    private Debouncer? _saveDebounce;

    private static List<AppProfile> Apps => App.CurrentProfile.Apps;
    private static AppProfile GlobalApp => App.CurrentProfile.GlobalGame;
    private bool IsGlobal(AppProfile? a) => a != null && ReferenceEquals(a, GlobalApp);

    public AppsPage()
    {
        InitializeComponent();
        foreach (var ed in new[] { FrtcEditor, ChillMinEditor, ChillMaxEditor, RisEditor, RsrEditor, BoostEditor, PowerEditor, DispTempEditor })
            ed.ValueChanged += Changed;
    }

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        _saveDebounce = new Debouncer(DispatcherQueue, 400, SaveNow);
        App.Localization.LanguageChanged += Rebuild;
        App.Engine.ActiveChanged += OnActiveChanged;
        GameSyncService.Completed += OnGamesSynced;
        FsrCompatService.DriverCheckFinished += OnFsrDriverChecked;
        _syncLoading = true;
        AutoSyncToggle.IsOn = App.Settings.Current.AutoSyncGames;
        _syncLoading = false;
        Rebuild();
    }

    private bool _syncLoading;

    private void AutoSync_Toggled(object sender, RoutedEventArgs e)
    {
        if (_syncLoading) return;
        App.Settings.Current.AutoSyncGames = AutoSyncToggle.IsOn;
        App.Settings.Save();
        if (AutoSyncToggle.IsOn) GameSyncService.Run(DispatcherQueue);
    }

    private void OnFsrDriverChecked()
    {
        DispatcherQueue.TryEnqueue(() =>
        {
            if (_app != null) Fill(_app);
        });
    }

    private void OnGamesSynced(int added, int removed, int corrected)
    {
        DispatcherQueue.TryEnqueue(() =>
        {
            if (added + removed + corrected == 0) return;
            Rebuild();
            Show(StatusBar, InfoBarSeverity.Success, L("Apps.SyncResult", added, removed, corrected));
        });
    }

    protected override void OnNavigatedFrom(NavigationEventArgs e)
    {
        base.OnNavigatedFrom(e);
        _saveDebounce?.Cancel();
        SaveNow();
        App.Localization.LanguageChanged -= Rebuild;
        App.Engine.ActiveChanged -= OnActiveChanged;
        GameSyncService.Completed -= OnGamesSynced;
        FsrCompatService.DriverCheckFinished -= OnFsrDriverChecked;
    }

    private void RefreshHistory()
    {
        HistoryList.Items.Clear();
        var entries = App.Engine.History;
        foreach (var e in entries)
        {
            HistoryList.Items.Add(new TextBlock { Text = $"{e.Time:HH:mm} - {e.Name} - {e.Summary}", TextWrapping = TextWrapping.Wrap, FontSize = 12 });
        }

        HistoryEmpty.Visibility = entries.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnActiveChanged(AppProfile? p) => DispatcherQueue.TryEnqueue(() =>
    {
        RefreshHistory();
        UpdateActiveText();
        RefreshEntries();
    });

    private void RefreshEntries()
    {
        foreach (var item in AppsList.Items.OfType<ListViewItem>())
        {
            if (item.Tag is AppProfile p) item.Content = BuildListEntry(p);
        }
    }

    private void UpdateActiveText()
    {
        var a = App.Engine.Active;
        ActiveText.Text = !App.Settings.Current.PerAppProfilesEnabled ? L("Apps.EngineOff")
            : a == null ? L("Apps.NoneActive")
            : L("Apps.ActiveNow", a.Name);
    }

    private void Rebuild()
    {
        _loading = true;
        try
        {
            App.Hardware.ReadGraphics();
            BuildCombos();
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
        DispatcherQueue.TryEnqueue(() => PageScroll.ChangeView(null, 0, null, true));
    }

    private static void FillTri(ComboBox cb)
    {
        cb.Items.Clear();
        cb.Items.Add(Item(L("Common.Global")));
        cb.Items.Add(Item(L("Common.On")));
        cb.Items.Add(Item(L("Common.Off")));
    }

    private void BuildCombos()
    {
        foreach (var cb in new[] { AntiLagCombo, AfmfCombo, FsrCombo, EnhSyncCombo, ChillCombo, FrtcCombo, RisCombo, RsrCombo, BoostCombo, MlaaCombo, AfCombo, TripleBufferCombo, SurfaceFormatCombo })
            FillTri(cb);

        BuildAdvancedCombos();

        VSyncCombo.Items.Clear();
        VSyncCombo.Items.Add(Item(L("Common.Global"), null));
        VSyncCombo.Items.Add(Item(L("VSync.AlwaysOff"), (int)AdlxVSyncMode.AlwaysOff));
        VSyncCombo.Items.Add(Item(L("VSync.OffUnlessApp"), (int)AdlxVSyncMode.OffUnlessAppSpecifies));
        VSyncCombo.Items.Add(Item(L("VSync.OnUnlessApp"), (int)AdlxVSyncMode.OnUnlessAppSpecifies));
        VSyncCombo.Items.Add(Item(L("VSync.AlwaysOn"), (int)AdlxVSyncMode.AlwaysOn));

        PowerCombo.Items.Clear();
        PowerCombo.Items.Add(Item(L("Common.Global")));
        PowerCombo.Items.Add(Item(L("Apps.PowerCustom")));

        DispTempCombo.Items.Clear();
        DispTempCombo.Items.Add(Item(L("Apps.DispUnchanged")));
        DispTempCombo.Items.Add(Item(L("Apps.PowerCustom")));
        foreach (var cb in new[] { DispScalingCombo, DispVsrCombo })
        {
            cb.Items.Clear();
            cb.Items.Add(Item(L("Apps.DispUnchanged")));
            cb.Items.Add(Item(L("Common.On")));
            cb.Items.Add(Item(L("Common.Off")));
        }

        BuildRefreshCombo(null);

        ConfigureEditors();
    }

    private void BuildRefreshCombo(int? selected)
    {
        DispRefreshCombo.Items.Clear();
        DispRefreshCombo.Items.Add(Item(L("Apps.DispUnchanged"), null));
        var rates = DisplayModeService.AvailableRefreshRates();
        if (selected is > 0 && !rates.Contains(selected.Value)) rates.Add(selected.Value);
        foreach (int hz in rates.OrderBy(r => r)) DispRefreshCombo.Items.Add(Item($"{hz} Hz", hz));
        SelectByTag(DispRefreshCombo, selected);
    }

    private void BuildAdvancedCombos()
    {
        void Tags(ComboBox cb, params (string Text, int? Tag)[] items)
        {
            cb.Items.Clear();
            foreach (var (text, tag) in items) cb.Items.Add(Item(text, tag));
        }

        string g = L("Common.Global");
        Tags(AaModeCombo, (g, null), (L("Aa.UseApp"), 0), (L("Aa.Enhance"), 1), (L("Aa.Override"), 2));
        Tags(AaMethodCombo, (g, null), (L("Aa.Multi"), 0), (L("Aa.Adaptive"), 1), (L("Aa.Super"), 2));
        Tags(AaLevelCombo, (g, null), ("2x", 2), ("4x", 4), ("8x", 8));
        Tags(AfLevelCombo, ("2x", 2), ("4x", 4), ("8x", 8), ("16x", 16));
        Tags(TessCombo, (g, null), (L("Tess.Amd"), 0), (L("Tess.UseApp"), 1), (L("Tess.Override"), 2));
        Tags(TessLevelCombo, (L("Tess.Off"), 1), ("2x", 2), ("4x", 4), ("6x", 6), ("8x", 8), ("16x", 16), ("32x", 32), ("64x", 64));
    }

    private static int? SelTag(ComboBox cb) => cb.SelectedItem is ComboBoxItem { Tag: int v } ? v : null;

    private void RefreshList(AppProfile? select)
    {
        AppsList.Items.Clear();
        AppsList.Items.Add(new ListViewItem { Content = BuildListEntry(GlobalApp), Tag = GlobalApp });
        foreach (var a in Apps)
        {
            AppsList.Items.Add(new ListViewItem { Content = BuildListEntry(a), Tag = a });
        }

        EmptyText.Visibility = Apps.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        RemoveButton.IsEnabled = Apps.Count > 0 && select != null && !IsGlobal(select);
        int idx = select == null ? -1 : IsGlobal(select) ? 0 : Apps.IndexOf(select) + 1;
        if (idx == 0 && !IsGlobal(select)) idx = -1;
        AppsList.SelectedIndex = idx;
        if (idx < 0)
        {
            _app = null;
            ShowEditor(false);
        }
    }

    private void ShowEditor(bool hasApp)
    {
        EditorEmpty.Visibility = hasApp ? Visibility.Collapsed : Visibility.Visible;
        EditorBody.Visibility = hasApp ? Visibility.Visible : Visibility.Collapsed;
    }

    private void AppsList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading) return;
        if (AppsList.SelectedItem is ListViewItem { Tag: AppProfile a })
        {
            SaveNow();
            _app = a;
            Fill(a);
        }
        else
        {
            _app = null;
            ShowEditor(false);
        }
    }

    private const int DefFrtc = 60, DefRis = 80, DefRsr = 80, DefBoost = 50, DefChillMin = 70, DefChillMax = 144;

    private void ConfigureEditors()
    {
        var c = App.Hardware.Caps.Graphics;
        var t = App.Hardware.Caps.Tuning;
        FrtcEditor.Format = null;
        FrtcEditor.Configure(c.FrtcRange.IsValid ? c.FrtcRange.Min : 30, c.FrtcRange.IsValid ? c.FrtcRange.Max : 300, 1, "fps", new[] { 30, 60, 75, 90, 120, 144, 165, 240 });
        int cMin = c.ChillRange.IsValid ? c.ChillRange.Min : 30, cMax = c.ChillRange.IsValid ? c.ChillRange.Max : 300;
        ChillMinEditor.Configure(cMin, cMax, 1, "fps", new[] { 40, 60, 70 });
        ChillMaxEditor.Configure(cMin, cMax, 1, "fps", new[] { 60, 90, 120, 144 });
        RisEditor.Configure(0, 100, 1, "%", new[] { 50, 80, 100 });
        RsrEditor.Configure(0, 100, 1, "%", new[] { 50, 80, 100 });
        BoostEditor.Configure(c.BoostRange.IsValid ? c.BoostRange.Min : 30, c.BoostRange.IsValid ? c.BoostRange.Max : 100, 1, "%", new[] { 50, 70, 85 });
        var tr = DisplayTempRange();
        DispTempEditor.Format = null;
        DispTempEditor.Configure(tr.Min, tr.Max, Math.Max(1, tr.Step), "K", new[] { 5500, 6500, 7000 }.Where(v => v >= tr.Min && v <= tr.Max));
        PowerEditor.Format = v => $"{v:+0;-0;0}%";
        PowerEditor.Configure(t.PowerRange.IsValid ? t.PowerRange.Min : -50, t.PowerRange.IsValid ? t.PowerRange.Max : 50, 1, "%", new[] { -10, 0, 10 });
    }

    private async Task ShowFsrCompatAsync(AppProfile a)
    {
        string path = a.ExecutablePath;
        var info = await Task.Run(() => FsrCompatService.Evaluate(path, 15000));
        if (!ReferenceEquals(_app, a) || FsrNote.Visibility != Visibility.Visible) return;
        SetFsrNote(info.Short, info.State);
        UiHelper.SetTip(FsrNote, info.Long);
        _fsrSupported = info.State is FsrUpgradeState.Supported or FsrUpgradeState.OptiScaler;
        UpdateFsrButton();
    }

    private async Task RecheckFsrDriverAsync(AppProfile a)
    {
        await Task.Delay(1500);
        bool ok = await Task.Run(() =>
        {
            Services.Adl.DriverFsrService.ClearCache();
            return Services.Adl.DriverFsrService.IsSupported();
        });
        if (ok && ReferenceEquals(_app, a)) Fill(a);
    }

    private void SetFsrNote(string text, FsrUpgradeState? state)
    {
        string glyph = state switch
        {
            FsrUpgradeState.Supported or FsrUpgradeState.Native or FsrUpgradeState.OptiScaler => "\uE73E",
            FsrUpgradeState.NoFsr or FsrUpgradeState.Vulkan or FsrUpgradeState.Legacy => "\uE946",
            FsrUpgradeState.NonStandard or FsrUpgradeState.DriverUnsupported or FsrUpgradeState.NoGpu => "\uE7BA",
            _ => "\uE897"
        };
        var brush = state switch
        {
            FsrUpgradeState.Supported or FsrUpgradeState.Native or FsrUpgradeState.OptiScaler => ThemeService.AccentBrush(),
            FsrUpgradeState.NonStandard or FsrUpgradeState.DriverUnsupported or FsrUpgradeState.NoGpu => Application.Current.Resources.TryGetValue("SystemFillColorCautionBrush", out var c) && c is Microsoft.UI.Xaml.Media.Brush cb ? cb : ThemeService.AccentBrush(),
            _ => ThemeService.MutedBrush()
        };
        FsrNote.Inlines.Clear();
        FsrNote.Inlines.Add(new Microsoft.UI.Xaml.Documents.Run { Text = glyph + "  ", FontFamily = new Microsoft.UI.Xaml.Media.FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), Foreground = brush });
        FsrNote.Inlines.Add(new Microsoft.UI.Xaml.Documents.Run { Text = text });
    }

    private void UpdateFsrButton()
    {
        FsrEnableButton.Visibility = _fsrSupported && _app != null && !IsGlobal(_app) && FsrCombo.SelectedIndex != 1
            ? Visibility.Visible
            : Visibility.Collapsed;
    }

    private static string FormatSize(long bytes) => bytes >= 1073741824 ? $"{bytes / 1073741824.0:0.0} GB" : $"{bytes / 1048576.0:0} MB";

    private async Task RefreshShaderSizeAsync(AppProfile a)
    {
        string exe = a.ExeName;
        string path = a.ExecutablePath;
        ShaderSizeText.Text = string.Empty;
        ShaderHelpIcon.Visibility = Visibility.Collapsed;
        long bytes = await Task.Run(() => ShaderCacheSessionService.SizeBytes(exe) + SteamShaderCacheService.SizeBytes(path));
        if (!ReferenceEquals(_app, a)) return;
        ShaderSizeText.Text = bytes > 0 ? FormatSize(bytes) : L("Apps.ShaderEmpty");
        string? tip = bytes > 0 ? null : L("Apps.ShaderEmptyTip");
        ToolTipService.SetToolTip(ShaderSizeText, tip);
        ToolTipService.SetToolTip(ShaderHelpIcon, tip);
        ShaderHelpIcon.Visibility = bytes > 0 ? Visibility.Collapsed : Visibility.Visible;
    }

    private async void ClearAppShader_Click(object sender, RoutedEventArgs e)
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
        if (r.Files == 0)
        {
            Show(StatusBar, InfoBarSeverity.Informational, L("Apps.ShaderNone"));
            if (_app != null) _ = RefreshShaderSizeAsync(_app);
            return;
        }

        Show(StatusBar, InfoBarSeverity.Success, L("Apps.ShaderCleared", r.Files, FormatSize(r.Bytes)));
        if (_app != null) _ = RefreshShaderSizeAsync(_app);
    }

    private void FsrEnable_Click(object sender, RoutedEventArgs e)
    {
        FsrCombo.SelectedIndex = 1;
    }

    private static AdlxRange DisplayTempRange()
    {
        try
        {
            foreach (var d in App.Hardware.ReadDisplays(false, true))
                if (d.Caps.Temperature && d.Caps.TemperatureRange.IsValid) return d.Caps.TemperatureRange;
        }
        catch
        {
        }

        return new AdlxRange(2000, 10000, 100);
    }

    private static int Def(int? v, int fallback) => v ?? fallback;

    private void UpdateEditorVisibility()
    {
        static void Reserve(FrameworkElement el, ComboBox cb)
        {
            bool on = cb.SelectedIndex == 1;
            el.Visibility = Visibility.Visible;
            el.Opacity = on ? 1 : 0;
            el.IsHitTestVisible = on;
            if (el is Control c) c.IsTabStop = on;
        }

        Reserve(ChillPanel, ChillCombo);
        Reserve(FrtcEditor, FrtcCombo);
        Reserve(RisEditor, RisCombo);
        Reserve(RsrEditor, RsrCombo);
        Reserve(BoostEditor, BoostCombo);
        Reserve(PowerEditor, PowerCombo);
        Reserve(DispTempEditor, DispTempCombo);

        void ReserveIf(FrameworkElement el, bool on)
        {
            el.Opacity = on ? 1 : 0;
            el.IsHitTestVisible = on;
        }

        ReserveIf(AfLevelCombo, AfCombo.SelectedIndex == 1);
        ReserveIf(TessLevelCombo, SelTag(TessCombo) == 2);
    }

    private static void SelectByTag(ComboBox cb, object? tag)
    {
        cb.SelectedIndex = 0;
        for (int i = 0; i < cb.Items.Count; i++)
        {
            if (cb.Items[i] is ComboBoxItem it && Equals(it.Tag, tag)) { cb.SelectedIndex = i; return; }
        }
    }

    private void Fill(AppProfile a)
    {
        _loading = true;
        try
        {
            ShowEditor(true);
            bool isGlobal = IsGlobal(a);
            HeaderRow.Visibility = isGlobal ? Visibility.Collapsed : Visibility.Visible;
            GlobalHeader.Visibility = isGlobal ? Visibility.Visible : Visibility.Collapsed;
            UseGlobalCheck.Visibility = isGlobal ? Visibility.Collapsed : Visibility.Visible;
            UseGlobalCheck.IsChecked = a.UseGlobal;
            CommandsPanel.Visibility = isGlobal ? Visibility.Collapsed : Visibility.Visible;
            ShaderPanel.Visibility = isGlobal ? Visibility.Collapsed : Visibility.Visible;
            if (!isGlobal) _ = RefreshShaderSizeAsync(a);
            RunOnStartBox.Text = a.RunOnStart ?? string.Empty;
            RunOnExitBox.Text = a.RunOnExit ?? string.Empty;
            RemoveButton.IsEnabled = !isGlobal && Apps.Count > 0;
            SettingsHost.IsEnabled = isGlobal || !a.UseGlobal;
            SettingsHost.Opacity = SettingsHost.IsEnabled ? 1 : 0.45;
            NameBox.Text = a.Name;
            PathText.Text = a.ExecutablePath;
            SetIcon(AppIconImage, a, 40);
            EnabledToggle.IsOn = a.Enabled;
            var g = a.Graphics;
            AntiLagCombo.SelectedIndex = BoolToTri(g.AntiLag);
            AfmfCombo.SelectedIndex = BoolToTri(g.Afmf);
            FsrCombo.SelectedIndex = BoolToTri(g.Fsr);
            EnhSyncCombo.SelectedIndex = BoolToTri(g.EnhancedSync);
            ChillCombo.SelectedIndex = BoolToTri(g.Chill);
            ChillMinEditor.SetValue(Def(g.ChillMinFps, DefChillMin));
            ChillMaxEditor.SetValue(Def(g.ChillMaxFps, DefChillMax));
            FrtcCombo.SelectedIndex = BoolToTri(g.Frtc);
            FrtcEditor.SetValue(Def(g.FrtcFps, DefFrtc));
            RisCombo.SelectedIndex = BoolToTri(g.ImageSharpening);
            RisEditor.SetValue(Def(g.ImageSharpeningLevel, DefRis));
            RsrCombo.SelectedIndex = BoolToTri(g.Rsr);
            RsrEditor.SetValue(Def(g.RsrSharpness, DefRsr));
            BoostCombo.SelectedIndex = BoolToTri(g.Boost);
            BoostEditor.SetValue(Def(g.BoostResolution, DefBoost));
            SelectByTag(VSyncCombo, g.VSyncMode);
            SelectByTag(AaModeCombo, g.AaMode);
            SelectByTag(AaMethodCombo, g.AaMethod);
            SelectByTag(AaLevelCombo, g.AaLevel);
            MlaaCombo.SelectedIndex = BoolToTri(g.Mlaa);
            AfCombo.SelectedIndex = BoolToTri(g.AnisotropicFiltering);
            SelectByTag(AfLevelCombo, g.AnisotropicLevel ?? 16);
            SelectByTag(TessCombo, g.TessellationMode);
            SelectByTag(TessLevelCombo, g.TessellationLevel ?? 64);
            TripleBufferCombo.SelectedIndex = BoolToTri(g.TripleBuffer);
            SurfaceFormatCombo.SelectedIndex = BoolToTri(g.SurfaceFormatOpt);
            PowerCombo.SelectedIndex = a.PowerLimitPercent.HasValue ? 1 : 0;
            PowerEditor.SetValue(a.PowerLimitPercent ?? 0);
            var dsp = a.Display ?? new GameDisplaySettings();
            DispTempCombo.SelectedIndex = dsp.Temperature.HasValue ? 1 : 0;
            DispTempEditor.SetValue(dsp.Temperature ?? 6500);
            DispScalingCombo.SelectedIndex = BoolToTri(dsp.GpuScaling);
            DispVsrCombo.SelectedIndex = BoolToTri(dsp.Vsr);
            BuildRefreshCombo(dsp.RefreshRate);

            var c = App.Hardware.Caps.Graphics;
            AntiLagCombo.IsEnabled = c.AntiLag; AfmfCombo.IsEnabled = c.Afmf;

            bool fsrGpu = App.Hardware.CurrentGpu.Architecture.SupportsFsr4();
            bool fsrDb = !c.Fsr && fsrGpu && FsrCompatService.DriverSupported();
            bool fsrAvailable = fsrGpu && (c.Fsr || fsrDb);
            FsrCombo.IsEnabled = fsrAvailable;
            _fsrSupported = false;
            FsrEnableButton.Visibility = Visibility.Collapsed;
            bool fsrCheck = fsrAvailable && !isGlobal && !string.IsNullOrWhiteSpace(a.ExecutablePath);
            FsrNote.Visibility = fsrAvailable && !fsrCheck ? Visibility.Collapsed : Visibility.Visible;
            ToolTipService.SetToolTip(FsrNote, null);
            if (!fsrAvailable)
            {
                bool pending = fsrGpu && !FsrCompatService.DriverChecked;
                SetFsrNote(!fsrGpu ? L("Fsr.Short.NoGpu") : pending ? L("Fsr.Checking") : L("Fsr.Short.DriverUnconfirmed"), !fsrGpu ? FsrUpgradeState.NoGpu : FsrUpgradeState.Unknown);
                if (fsrGpu && !pending) _ = RecheckFsrDriverAsync(a);
                UiHelper.SetTip(FsrNote, !fsrGpu ? L("Apps.FsrOldGpu", App.Hardware.CurrentGpu.ArchitectureText) : L("Apps.FsrDriverOnly"));
            }

            if (fsrCheck)
            {
                SetFsrNote(L("Fsr.Checking"), null);
                _ = ShowFsrCompatAsync(a);
            }

            AdvancedExpander.Visibility = App.Settings.Current.AdvancedMode ? Visibility.Visible : Visibility.Collapsed;
            AaModeCombo.IsEnabled = AaMethodCombo.IsEnabled = AaLevelCombo.IsEnabled = c.AntiAliasing;
            MlaaCombo.IsEnabled = c.Mlaa;
            AfCombo.IsEnabled = AfLevelCombo.IsEnabled = c.AnisotropicFiltering;
            TessCombo.IsEnabled = TessLevelCombo.IsEnabled = c.Tessellation;
            TripleBufferCombo.IsEnabled = c.TripleBuffer;
            SurfaceFormatCombo.IsEnabled = c.SurfaceFormatOpt;
            EnhSyncCombo.IsEnabled = c.EnhancedSync; VSyncCombo.IsEnabled = c.VSync;
            ChillCombo.IsEnabled = c.Chill;
            FrtcCombo.IsEnabled = c.Frtc;
            RisCombo.IsEnabled = c.ImageSharpening;
            RsrCombo.IsEnabled = c.Rsr;
            BoostCombo.IsEnabled = c.Boost;
            var t = App.Hardware.Caps.Tuning;
            PowerCombo.IsEnabled = t.PowerSupported;
            var dcaps = App.Hardware.ReadDisplays(false, true).FirstOrDefault()?.Caps;
            DispTempCombo.IsEnabled = dcaps?.Temperature == true;
            DispScalingCombo.IsEnabled = dcaps?.GpuScaling == true;
            DispVsrCombo.IsEnabled = dcaps?.Vsr == true;
            UpdateEditorVisibility();
        }
        finally
        {
            _loading = false;
        }
    }

    private void Field_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading) return;
        UpdateEditorVisibility();
        if (ReferenceEquals(sender, FsrCombo)) UpdateFsrButton();
        Changed();
    }

    private void Quick_Click(object sender, RoutedEventArgs e)
    {
        if (_app == null || sender is not Button { Tag: string key }) return;
        var c = App.Hardware.Caps.Graphics;
        var g = _app.Graphics;
        bool fsrOk = App.Hardware.CurrentGpu.Architecture.SupportsFsr4() && (c.Fsr || Services.Adl.DriverFsrService.IsSupported());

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
                if (c.Chill) { g.Chill = true; g.ChillMinFps = 60; g.ChillMaxFps = 60; }
                if (c.AntiLag) g.AntiLag = true;
                break;
            case "saver":
                Reset();
                if (c.Chill) { g.Chill = true; g.ChillMinFps = 60; g.ChillMaxFps = 90; }
                if (c.AntiLag) g.AntiLag = false;
                break;
            case "quality":
                Reset();
                if (c.ImageSharpening) { g.ImageSharpening = true; g.ImageSharpeningLevel = DefRis; }
                if (fsrOk) g.Fsr = true;
                if (c.AntiLag) g.AntiLag = true;
                break;
        }

        Fill(_app);
        _saveDebounce?.Trigger();
    }

    private void Field_Toggled(object sender, RoutedEventArgs e) => Changed();

    private void Command_TextChanged(object sender, TextChangedEventArgs e) => Changed();

    private void UseGlobal_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading || _app == null) return;
        Changed();
        SettingsHost.IsEnabled = IsGlobal(_app) || !_app.UseGlobal;
        SettingsHost.Opacity = SettingsHost.IsEnabled ? 1 : 0.45;
    }

    private void NameBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_loading || _app == null) return;
        _app.Name = NameBox.Text;
        RefreshEntries();
        _saveDebounce?.Trigger();
    }

    private void Changed()
    {
        if (_loading || _app == null) return;
        var a = _app;
        a.Enabled = EnabledToggle.IsOn;
        a.UseGlobal = !IsGlobal(a) && UseGlobalCheck.IsChecked == true;
        if (!IsGlobal(a))
        {
            a.RunOnStart = RunOnStartBox.Text.Trim();
            a.RunOnExit = RunOnExitBox.Text.Trim();
        }
        var g = a.Graphics;
        bool chillWas = g.Chill == true;
        g.AntiLag = TriToBool(AntiLagCombo.SelectedIndex);
        g.Afmf = TriToBool(AfmfCombo.SelectedIndex);
        g.Fsr = TriToBool(FsrCombo.SelectedIndex);
        g.EnhancedSync = TriToBool(EnhSyncCombo.SelectedIndex);
        g.Chill = TriToBool(ChillCombo.SelectedIndex);
        bool chillOn = ChillCombo.SelectedIndex == 1, risOn = RisCombo.SelectedIndex == 1,
             rsrOn = RsrCombo.SelectedIndex == 1, boostOn = BoostCombo.SelectedIndex == 1;
        int cmin = ChillMinEditor.Value, cmax = Math.Max(cmin, ChillMaxEditor.Value);
        g.ChillMinFps = chillOn ? cmin : null;
        g.ChillMaxFps = chillOn ? cmax : null;
        g.Frtc = TriToBool(FrtcCombo.SelectedIndex);
        g.FrtcFps = FrtcCombo.SelectedIndex == 1 ? FrtcEditor.Value : null;
        g.ImageSharpening = TriToBool(RisCombo.SelectedIndex);
        g.ImageSharpeningLevel = risOn ? RisEditor.Value : null;
        g.Rsr = TriToBool(RsrCombo.SelectedIndex);
        g.RsrSharpness = rsrOn ? RsrEditor.Value : null;
        g.Boost = TriToBool(BoostCombo.SelectedIndex);
        g.BoostResolution = boostOn ? BoostEditor.Value : null;
        g.VSyncMode = VSyncCombo.SelectedItem is ComboBoxItem { Tag: int v } ? v : null;
        g.AaMode = SelTag(AaModeCombo);
        g.AaMethod = SelTag(AaMethodCombo);
        g.AaLevel = SelTag(AaLevelCombo);
        g.Mlaa = TriToBool(MlaaCombo.SelectedIndex);
        g.AnisotropicFiltering = TriToBool(AfCombo.SelectedIndex);
        g.AnisotropicLevel = AfCombo.SelectedIndex == 1 ? SelTag(AfLevelCombo) : null;
        g.TessellationMode = SelTag(TessCombo);
        g.TessellationLevel = g.TessellationMode == 2 ? SelTag(TessLevelCombo) : null;
        g.TripleBuffer = TriToBool(TripleBufferCombo.SelectedIndex);
        g.SurfaceFormatOpt = TriToBool(SurfaceFormatCombo.SelectedIndex);
        a.PowerLimitPercent = PowerCombo.SelectedIndex == 1 ? PowerEditor.Value : null;
        a.Display ??= new GameDisplaySettings();
        a.Display.Temperature = DispTempCombo.SelectedIndex == 1 ? DispTempEditor.Value : null;
        a.Display.GpuScaling = TriToBool(DispScalingCombo.SelectedIndex);
        a.Display.Vsr = TriToBool(DispVsrCombo.SelectedIndex);
        a.Display.RefreshRate = SelTag(DispRefreshCombo);

        if (g.Chill == true && g.Frtc == true)
        {
            _loading = true;
            if (chillWas)
            {
                g.Chill = null;
                g.ChillMinFps = null;
                g.ChillMaxFps = null;
                ChillCombo.SelectedIndex = 0;
            }
            else
            {
                g.Frtc = null;
                g.FrtcFps = null;
                FrtcCombo.SelectedIndex = 0;
            }

            _loading = false;
            UpdateEditorVisibility();
        }

        _saveDebounce?.Trigger();
    }

    private void SaveNow()
    {
        _saveDebounce?.Cancel();
        App.SaveCurrentProfile();
        App.RestartEngine();
    }

    private void Add_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            IntPtr hwnd = App.MainWindowInstance != null ? WinRT.Interop.WindowNative.GetWindowHandle(App.MainWindowInstance) : IntPtr.Zero;
            string filter = $"{L("Apps.FileFilter")}\0*.exe;*.lnk\0";
            string? file = NativeFileDialog.ShowOpenDialog(hwnd, filter, L("Apps.Add"));
            if (string.IsNullOrWhiteSpace(file)) return;
            var app = AddFromPath(file);
            if (app != null) SelectApp(app);
        }
        catch (Exception ex)
        {
            LogService.Error($"Adicionar app: {ex.Message}");
            Show(StatusBar, InfoBarSeverity.Error, L("Apps.AddFailed"), ex.Message);
        }
    }

    private static void SetIcon(Image img, AppProfile a, int size)
    {
        string? path = AppIconCache.GetPath(a);
        img.Source = path == null ? null : new Microsoft.UI.Xaml.Media.Imaging.BitmapImage(new Uri(path)) { DecodePixelWidth = size, DecodePixelHeight = size };
    }

    private UIElement BuildListEntry(AppProfile a)
    {
        var img = new Image { Width = 24, Height = 24, VerticalAlignment = VerticalAlignment.Center };
        SetIcon(img, a, 24);
        bool isGlobal = IsGlobal(a);
        if (isGlobal) img.Source = null;
        var name = new TextBlock { Text = isGlobal ? L("Apps.GlobalEntry") : string.IsNullOrWhiteSpace(a.Name) ? a.ExeName : a.Name, TextTrimming = TextTrimming.CharacterEllipsis };
        var sub = new TextBlock { Text = isGlobal ? L("Apps.GlobalSub") : a.UseGlobal ? $"{a.ExeName}  ·  {L("Apps.UsesGlobalBadge")}" : a.ExeName, FontSize = 11, Opacity = 0.6, TextTrimming = TextTrimming.CharacterEllipsis };
        var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        texts.Children.Add(name);
        texts.Children.Add(sub);
        var row = new Grid { ColumnSpacing = 10 };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        if (isGlobal)
        {
            var glyph = new FontIcon { Glyph = "\uE774", FontSize = 18, Width = 24, VerticalAlignment = VerticalAlignment.Center };
            row.Children.Add(glyph);
        }
        else row.Children.Add(img);
        Grid.SetColumn(texts, 1);
        row.Children.Add(texts);
        if (ReferenceEquals(App.Engine.Active, a))
        {
            var dot = new Microsoft.UI.Xaml.Shapes.Ellipse { Width = 9, Height = 9, Fill = new Microsoft.UI.Xaml.Media.SolidColorBrush(Windows.UI.Color.FromArgb(255, 0x6C, 0xCB, 0x5F)), VerticalAlignment = VerticalAlignment.Center };
            UiHelper.SetTip(dot, L("Apps.ActiveDot"));
            Grid.SetColumn(dot, 2);
            row.Children.Add(dot);
        }

        return row;
    }

    private void Page_DragOver(object sender, DragEventArgs e)
    {
        e.AcceptedOperation = Windows.ApplicationModel.DataTransfer.DataPackageOperation.Copy;
        if (e.DragUIOverride != null)
        {
            e.DragUIOverride.Caption = L("Apps.DropCaption");
            e.DragUIOverride.IsGlyphVisible = true;
        }
    }

    private async void Page_Drop(object sender, DragEventArgs e)
    {
        try
        {
            var dv = e.DataView;
            var paths = new List<string>();
            if (dv.Contains(Windows.ApplicationModel.DataTransfer.StandardDataFormats.StorageItems))
            {
                foreach (var it in await dv.GetStorageItemsAsync())
                    if (!string.IsNullOrEmpty(it.Path)) paths.Add(it.Path);
            }
            else if (dv.Contains(Windows.ApplicationModel.DataTransfer.StandardDataFormats.Text))
            {
                string t = (await dv.GetTextAsync()).Trim().Trim('"');
                if (!string.IsNullOrEmpty(t)) paths.Add(t);
            }

            AppProfile? last = null;
            foreach (var path in paths) last = AddFromPath(path) ?? last;
            if (last != null) SelectApp(last);
        }
        catch (Exception ex)
        {
            LogService.Error($"Soltar arquivo: {ex.Message}");
            Show(StatusBar, InfoBarSeverity.Error, L("Apps.AddFailed"), ex.Message);
        }
    }

    private void SelectApp(AppProfile app)
    {
        _loading = true;
        RefreshList(app);
        _loading = false;
        _app = app;
        Fill(app);
    }

    private AppProfile? AddFromPath(string file)
    {
        string ext = Path.GetExtension(file);
        if (ext.Equals(".url", StringComparison.OrdinalIgnoreCase))
        {
            Show(StatusBar, InfoBarSeverity.Warning, L("Apps.UrlUnsupported"));
            return null;
        }

        string exe = ShortcutResolver.ResolveTarget(file);
        if (!exe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || !File.Exists(exe))
        {
            Show(StatusBar, InfoBarSeverity.Warning, L("Apps.InvalidExe"));
            return null;
        }

        var existing = Apps.FirstOrDefault(a => string.Equals(a.ExecutablePath, exe, StringComparison.OrdinalIgnoreCase));
        if (existing != null)
        {
            Show(StatusBar, InfoBarSeverity.Informational, L("Apps.AlreadyAdded"));
            return existing;
        }

        var app = NewApp(exe, Path.GetFileNameWithoutExtension(exe), "Manual");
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

    private void Test_Click(object sender, RoutedEventArgs e)
    {
        if (_app == null) return;

        try
        {
            SaveNow();
            var report = App.Engine.ApplyNow(_app);
            ShowReport(StatusBar, report);
            UpdateActiveText();
        }
        catch (Exception ex)
        {
            LogService.Error($"Apply profile now: {ex.Message}");
            Show(StatusBar, InfoBarSeverity.Error, L("Apps.TestFailed"), ex.Message);
        }
    }

    private void Remove_Click(object sender, RoutedEventArgs e)
    {
        if (_app == null || IsGlobal(_app)) return;
        var ignored = App.Settings.Current.GameSyncIgnored;
        if (!string.IsNullOrEmpty(_app.ExecutablePath) && !ignored.Contains(_app.ExecutablePath, StringComparer.OrdinalIgnoreCase))
        {
            ignored.Add(_app.ExecutablePath);
            App.Settings.Save();
        }

        Apps.Remove(_app);
        SaveNow();
        SelectApp(GlobalApp);
    }
}
