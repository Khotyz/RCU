using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Threading;
using RedControlUtility.Linux.App.Services;
using RedControlUtility.Models;
using RedControlUtility.Services;
using RedControlUtility.Services.Adlx;

namespace RedControlUtility.Linux.App.Views;

public sealed class TuningPage : PageBase
{
    private TuningSettings _edit = new();
    private NumericUpDown? _min, _max, _offset, _vram, _power;
    private ToggleSwitch? _zero;
    private FanCurveEditor? _curve;
    private StackPanel? _confirm;
    private TextBlock? _pending;
    private DispatcherTimer? _revertTimer;
    private int _left;
    private TuningSettings? _previous;
    private bool _loading;
    private ComboBox? _profile;

    public override Control Build()
    {
        var caps = Backend.Caps;
        var root = Ui.Stack(8, Ui.PageTitle(UiHelper.L("Nav.Tuning")));
        if (Backend.Gpu == null)
        {
            root.Children.Add(Ui.Banner(UiHelper.L("Linux.Gpu.None"), true));
            return root;
        }

        if (!Backend.HelperOnline) root.Children.Add(Ui.Banner(Backend.DescribeHelperError(Backend.LastHelperError)));
        if (!caps.AnyTuning)
        {
            root.Children.Add(Ui.Banner(UiHelper.L("Tuning.Unsupported") + " " + UiHelper.L("Linux.Tuning.FeatureMask")));
            return root;
        }

        _edit = Backend.Gpu.ReadTuning();
        _confirm = new StackPanel { Spacing = 6, IsVisible = false };
        root.Children.Add(_confirm);

        _loading = true;
        var core = new StackPanel { Spacing = 10 };
        if (caps.MinFreqRange.IsValid)
        {
            _min = Num(caps.MinFreqRange, _edit.GpuMinMhz ?? caps.DefaultMinFreq ?? caps.MinFreqRange.Min);
            _max = Num(caps.MaxFreqRange, _edit.GpuMaxMhz ?? caps.DefaultMaxFreq ?? caps.MaxFreqRange.Max);
            core.Children.Add(Ui.Row(UiHelper.L("Tuning.GpuMin"), _min, UiHelper.L("Tuning.GpuMinTip")));
            core.Children.Add(Ui.Row(UiHelper.L("Tuning.GpuMax"), _max, UiHelper.L("Tuning.GpuMaxTip")));
        }

        if (caps.VoltageRange.IsValid)
        {
            _offset = Num(caps.VoltageRange, _edit.VoltageOffsetMv ?? 0);
            core.Children.Add(Ui.Row(UiHelper.L("Linux.Tuning.VoltageOffset"), _offset, UiHelper.L("Linux.Tuning.VoltageOffsetTip")));
        }

        if (caps.VramFreqSupported && caps.VramFreqRange.IsValid)
        {
            _vram = Num(caps.VramFreqRange, _edit.VramMaxMhz ?? caps.VramFreqRange.Max);
            core.Children.Add(Ui.Row(UiHelper.L("Tuning.VramClock"), _vram, UiHelper.L("Tuning.VramClockTip")));
        }

        if (caps.PowerSupported)
        {
            _power = Num(caps.PowerRange, _edit.PowerLimitPercent ?? 0);
            core.Children.Add(Ui.Row(UiHelper.L("Tuning.PowerLimit") + " (%)", _power, UiHelper.L("Tuning.PowerLimitTip")));
        }

        if (caps.PowerProfiles.Count > 0)
        {
            var names = caps.PowerProfiles.Select(n => string.Join(" ", n.Split('_', StringSplitOptions.RemoveEmptyEntries).Select(w => char.ToUpperInvariant(w[0]) + w.Substring(1).ToLowerInvariant()))).ToList();
            _profile = new ComboBox { ItemsSource = names, SelectedIndex = Math.Max(0, caps.PowerProfiles.FindIndex(n => n.Equals(_edit.PowerProfile, StringComparison.OrdinalIgnoreCase))), Width = 260, HorizontalAlignment = HorizontalAlignment.Left };
            _profile.SelectionChanged += (_, _) => MarkPending();
            core.Children.Add(Ui.Row(UiHelper.L("Linux.Tuning.PowerProfile"), _profile, UiHelper.L("Linux.Tuning.PowerProfileTip")));
        }

        if (core.Children.Count > 0) root.Children.Add(Ui.Card(core));

        if (caps.FanSupported) root.Children.Add(FanCard(caps));
        _loading = false;

        _pending = new TextBlock { Foreground = Skin.Accent, IsVisible = false, Text = UiHelper.L("Common.PendingChanges") };
        root.Children.Add(_pending);
        root.Children.Add(Ui.Horizontal(8,
            Ui.Button(UiHelper.L("Common.Apply"), () => _ = ApplyAsync(), true, UiHelper.L("Common.ApplyTip")),
            Ui.Button(UiHelper.L("Common.ReloadFromDriver"), Reload, false, UiHelper.L("Common.ReloadFromDriverTip")),
            Ui.Button(UiHelper.L("Tuning.ResetFactory"), () => _ = ResetAsync(), false, UiHelper.L("Tuning.ResetFactoryTip"))));
        return root;
    }

    private NumericUpDown Num(AdlxRange range, int value)
    {
        var n = new NumericUpDown { Minimum = range.Min, Maximum = range.Max, Increment = Math.Max(1, range.Step), Value = Math.Clamp(value, range.Min, range.Max), Width = 180, FormatString = "0", HorizontalAlignment = HorizontalAlignment.Left };
        n.ValueChanged += (_, _) => MarkPending();
        return n;
    }

    private void MarkPending()
    {
        if (_loading || _pending == null) return;
        _pending.IsVisible = true;
    }

    private Control FanCard(TuningCapabilities caps)
    {
        var panel = new StackPanel { Spacing = 10 };
        panel.Children.Add(Ui.Section(UiHelper.L("Stat.Fan")));
        var points = (_edit.FanCurve ?? DefaultCurve(caps)).Select(p => p.Clone()).ToList();
        _curve = new FanCurveEditor(points, caps.FanTempRange, caps.FanSpeedRange);
        _curve.Edited += MarkPending;
        string[] presets = { UiHelper.L("Tuning.FanPresetDriver"), UiHelper.L("Tuning.FanPresetOptimized"), UiHelper.L("Tuning.FanPresetCustom") };
        var combo = Ui.Combo(presets, 2, i =>
        {
            if (_loading) return;
            if (i == 1) SetCurve(OptimizedCurve(caps));
            if (i == 0)
            {
                try { SetCurve(Backend.Gpu!.ReadTuning().FanCurve ?? DefaultCurve(caps)); }
                catch (Exception ex) { LogService.Warn($"Fan preset: {ex.Message}"); SetCurve(DefaultCurve(caps)); }
            }
        });
        panel.Children.Add(Ui.Row(UiHelper.L("Tuning.FanPreset"), combo, UiHelper.L("Tuning.FanPresetTip")));
        var holder = new ContentControl { Content = _curve };
        ToolTip.SetTip(holder, UiHelper.L("Tuning.FanChartTip"));
        panel.Children.Add(holder);
        if (Backend.Gpu!.FanCurveFile == null) panel.Children.Add(Ui.Muted(UiHelper.L("Linux.Tuning.SoftwareFan")));
        if (caps.ZeroRpmSupported)
        {
            _zero = new ToggleSwitch { IsChecked = _edit.ZeroRpm ?? true, OnContent = UiHelper.L("Common.On"), OffContent = UiHelper.L("Common.Off") };
            _zero.IsCheckedChanged += (_, _) => MarkPending();
            panel.Children.Add(Ui.Row(UiHelper.L("Tuning.ZeroRpm"), _zero, UiHelper.L("Tuning.ZeroRpmTip")));
        }

        return Ui.Card(panel);
    }

    private void SetCurve(List<FanCurvePoint> pts)
    {
        if (_curve == null) return;
        var list = pts.Select(p => p.Clone()).ToList();
        for (int i = 0; i < _curve.Points.Count && i < list.Count; i++)
        {
            _curve.Points[i].TemperatureC = list[i].TemperatureC;
            _curve.Points[i].FanSpeedPercent = list[i].FanSpeedPercent;
        }

        _curve.InvalidateVisual();
        MarkPending();
    }

    private static List<FanCurvePoint> DefaultCurve(TuningCapabilities caps)
    {
        int n = Math.Max(2, caps.FanPointCount);
        var list = new List<FanCurvePoint>();
        int lo = caps.FanTempRange.IsValid ? caps.FanTempRange.Min : 25;
        int hi = caps.FanTempRange.IsValid ? caps.FanTempRange.Max : 100;
        for (int i = 0; i < n; i++)
        {
            list.Add(new FanCurvePoint { TemperatureC = lo + (hi - lo) * i / (n - 1), FanSpeedPercent = 20 + 80 * i / (n - 1) });
        }

        return list;
    }

    private static List<FanCurvePoint> OptimizedCurve(TuningCapabilities caps)
    {
        var list = DefaultCurve(caps);
        for (int i = 0; i < list.Count; i++)
        {
            double f = list.Count == 1 ? 1 : i / (double)(list.Count - 1);
            int temp = (int)Math.Round(40 + 40 * f);
            list[i].TemperatureC = caps.FanTempRange.IsValid ? caps.FanTempRange.Clamp(temp) : temp;
            list[i].FanSpeedPercent = caps.FanSpeedRange.IsValid ? caps.FanSpeedRange.Clamp((int)Math.Round(30 + 70 * f)) : (int)Math.Round(30 + 70 * f);
        }

        return list;
    }

    private TuningSettings Collect()
    {
        var t = new TuningSettings();
        if (_min != null && _max != null)
        {
            t.GpuMinMhz = (int)(_min.Value ?? 0);
            t.GpuMaxMhz = (int)(_max.Value ?? 0);
            if (t.GpuMinMhz >= t.GpuMaxMhz) t.GpuMinMhz = Math.Max(Backend.Caps.MinFreqRange.Min, t.GpuMaxMhz.Value - 1);
        }

        if (_offset != null) t.VoltageOffsetMv = (int)(_offset.Value ?? 0);
        if (_vram != null) t.VramMaxMhz = (int)(_vram.Value ?? 0);
        if (_power != null) t.PowerLimitPercent = (int)(_power.Value ?? 0);
        if (_curve != null) t.FanCurve = _curve.Points.Select(p => p.Clone()).ToList();
        if (_zero != null) t.ZeroRpm = _zero.IsChecked == true;
        if (_profile != null && _profile.SelectedIndex >= 0) t.PowerProfile = Backend.Caps.PowerProfiles[_profile.SelectedIndex];
        return t;
    }

    private async Task ApplyAsync()
    {
        var settings = Backend.Settings.Current;
        if (settings.ConfirmTuning)
        {
            bool ok = await Dialogs.ConfirmAsync(UiHelper.L("Tuning.ConfirmTitle"), UiHelper.L("Tuning.ConfirmText"), UiHelper.L("Common.Apply"));
            if (!ok) return;
        }

        var t = Collect();
        _previous = Backend.Store.Current.Tuning.HasValues() ? Backend.Store.Current.Tuning.Clone() : null;
        var report = await Backend.ApplyAsync(t);
        MainWindow.Toast(report.Summary, !report.AnyOk);
        if (!report.AnyOk) return;
        if (report.AllOk)
        {
            Backend.Store.Current.Tuning = t;
            Backend.Store.SaveCurrent();
            if (_pending != null) _pending.IsVisible = false;
        }

        if (settings.AutoRevertTuning) StartRevertCountdown();
    }

    private void StartRevertCountdown()
    {
        if (_confirm == null) return;
        _revertTimer?.Stop();
        _left = 15;
        var text = new TextBlock { Text = UiHelper.L("Safe.Text", _left), Foreground = Skin.Text, TextWrapping = Avalonia.Media.TextWrapping.Wrap };
        var keep = Ui.Button(UiHelper.L("Common.Ok"), () => FinishRevert(false), true);
        var revert = Ui.Button(UiHelper.L("Safe.Revert"), () => FinishRevert(true));
        _confirm.Children.Clear();
        _confirm.Children.Add(Ui.Card(Ui.Stack(8, text, Ui.Horizontal(8, keep, revert))));
        _confirm.IsVisible = true;
        _revertTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _revertTimer.Tick += (_, _) =>
        {
            _left--;
            text.Text = UiHelper.L("Safe.Text", Math.Max(0, _left));
            if (_left <= 0) FinishRevert(true);
        };
        _revertTimer.Start();
    }

    private void FinishRevert(bool revert)
    {
        _revertTimer?.Stop();
        _revertTimer = null;
        if (_confirm != null) _confirm.IsVisible = false;
        if (!revert) return;
        _ = RevertAsync();
    }

    private async Task RevertAsync()
    {
        ApplyReport report = _previous != null ? await Backend.ApplyAsync(_previous) : await Backend.ResetAsync();
        Backend.Store.Current.Tuning = _previous ?? new TuningSettings();
        Backend.Store.SaveCurrent();
        MainWindow.Toast(report.AnyOk ? UiHelper.L("Safe.Reverted") : report.Summary, !report.AnyOk);
        Dispatcher.UIThread.Post(Reload);
    }

    private async Task ResetAsync()
    {
        bool ok = await Dialogs.ConfirmAsync(UiHelper.L("Tuning.FactoryTitle"), UiHelper.L("Tuning.FactoryText"));
        if (!ok) return;
        var report = await Backend.ResetAsync();
        if (report.AnyOk)
        {
            Backend.Store.Current.Tuning = new TuningSettings();
            Backend.Store.SaveCurrent();
        }

        MainWindow.Toast(report.AnyOk ? UiHelper.L("Tuning.FactoryDone") : report.Summary, !report.AnyOk);
        Reload();
    }

    private void Reload()
    {
        if (Dialogs.Owner is MainWindow w) w.Navigate(4);
    }

    public override void Stop()
    {
        _revertTimer?.Stop();
    }
}
