using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Threading;
using RedControlUtility.Desktop.Services;
using RedControlUtility.Models;
using RedControlUtility.Services;
using RedControlUtility.Services.Adlx;

namespace RedControlUtility.Desktop.Views;

public sealed class TuningPage : PageBase
{
    private const int MinBelowMaxMhz = 100;
    private const int MmChartLastIndex = 8;

    private TuningCapabilities _caps = new();
    private TuningSettings _current = new();
    private List<VfCurvePoint> _states = new();
    private List<VfCurvePoint> _baseStates = new();
    private readonly List<NumericUpDown> _stateBoxes = new();
    private List<FanCurvePoint>? _driverFan;
    private NumericUpDown? _min, _max, _vram, _fanMin, _fanTarget;
    private Slider? _volt, _power;

    private TextBlock? _voltText, _powerText, _pending;
    private ToggleSwitch? _keepMin, _zero;
    private ComboBox? _timing, _fanPreset;
    private CurveChart? _mmChart, _vfChart, _fanChart;
    private List<FanCurvePoint> _fan = new();
    private readonly List<NumericUpDown> _fanBoxes = new();
    private double _ghostMax, _ghostVolt;
    private VStack? _fanRows;
    private int _baseVoltage;
    private bool _loading;
    private bool _busy;
    private Control? _footer;

    private static bool IsPolaris => RedControlUtility.App.Hardware.CurrentGpu.Architecture == GpuArchitecture.Polaris;

    private static bool Adv => Backend.Settings.Current.AdvancedMode;

    public override Control? Footer => _footer;

    public override Control Build()
    {
        _caps = Backend.Caps;
        var t = _caps;
        var root = Ui.Stack(10, Ui.PageTitle(UiHelper.L("Tuning.Title")));
        _footer = null;
        if (Backend.Gpu == null)
        {
            root.Children.Add(Ui.Banner(UiHelper.L("Linux.Gpu.None"), true));
            return root;
        }

        var extras = ExtrasCards.Tuning(RedControlUtility.App.Hardware.ReadExtras());
        if (!t.AnyTuning)
        {
            root.Children.Add(Ui.Banner(UiHelper.L("Tuning.Unsupported")));
            if (extras != null) root.Children.Add(extras);
            return root;
        }

        _loading = true;
        _current = RedControlUtility.App.Hardware.ReadTuning();
        var s = _current;

        bool minMax = t.GfxMode == GfxTuningMode.MinMaxVoltage;
        if (minMax || t.PowerSupported) root.Children.Add(CoreCard(t, s, minMax));

        bool stateList = t.GfxMode == GfxTuningMode.StateList && s.VfStates is { Count: > 0 } && (Adv || IsPolaris);
        if (stateList)
        {
            _states = s.VfStates!.Select(p => p.Clone()).ToList();
            _baseStates = s.VfStates!.Select(p => p.Clone()).ToList();
            root.Children.Add(StatesCard(t));
        }

        if (Adv && t.VramSupported) root.Children.Add(VramCard(t, s));
        root.Children.Add(FanCard(t, s));
        if (extras != null) root.Children.Add(extras);
        _loading = false;
        _footer = BuildFooter();
        HookUndo();
        return root;
    }

    private Control CoreCard(TuningCapabilities t, TuningSettings s, bool minMax)
    {
        var card = new VStack { Spacing = 12 };
        card.Children.Add(Ui.Section(UiHelper.L("Tuning.GroupCore")));
        if (minMax)
        {
            _min = Num(t.MinFreqRange, s.GpuMinMhz ?? t.DefaultMinFreq ?? t.MinFreqRange.Min);
            _max = Num(t.MaxFreqRange, s.GpuMaxMhz ?? t.DefaultMaxFreq ?? t.MaxFreqRange.Max);
            _keepMin = new ToggleSwitch { IsChecked = Backend.Settings.Current.KeepMinClockBelowMax, OnContent = UiHelper.L("Common.On"), OffContent = UiHelper.L("Common.Off") };
            card.Children.Add(Ui.Horizontal(12, Field(UiHelper.L("Tuning.GpuMin"), UiHelper.L("Tuning.GpuMinTip"), _min), Field(UiHelper.L("Tuning.GpuMax"), UiHelper.L("Tuning.GpuMaxTip"), _max)));
            _min.IsEnabled = _keepMin.IsChecked != true;
            _max.ValueChanged += (_, _) =>
            {
                if (_loading) return;
                if (_keepMin?.IsChecked == true) SyncMin();
                RefreshMm();
            };
            _keepMin.IsCheckedChanged += (_, _) =>
            {
                if (_loading) return;
                Backend.Settings.Current.KeepMinClockBelowMax = _keepMin.IsChecked == true;
                Backend.Settings.Save();
                _min.IsEnabled = _keepMin.IsChecked != true;
                if (_keepMin.IsChecked == true) SyncMin();
                MarkPending();
            };
            if (_keepMin.IsChecked == true) SyncMin();

            if (t.VoltageRange.IsValid)
            {
                _volt = new Slider { Minimum = t.VoltageRange.Min, Maximum = t.VoltageRange.Max, TickFrequency = Math.Max(1, t.VoltageRange.Step), IsSnapToTickEnabled = true, Value = Math.Clamp(s.VoltageMv ?? t.DefaultVoltage ?? t.VoltageRange.Max, t.VoltageRange.Min, t.VoltageRange.Max) };
                _baseVoltage = t.DefaultVoltage ?? (int)_volt.Value;
                _voltText = new TextBlock { Foreground = Skin.Text, VerticalAlignment = VerticalAlignment.Center, MinWidth = 150 };
                _volt.ValueChanged += (_, _) =>
                {
                    UpdateVoltText();
                    RefreshMm();
                    MarkPending();
                    LiveTrigger();
                };
                UpdateVoltText();
                card.Children.Add(SliderRow(UiHelper.L("Tuning.Voltage"), UiHelper.L("Tuning.VoltageTip"), _volt, _voltText));
                var offsets = new List<Control>();
                foreach (int d in new[] { -10, -25, -50 })
                {
                    int delta = d;
                    offsets.Add(Ui.Button($"{delta} mV", () => _volt.Value = Math.Clamp(_baseVoltage + delta, _volt.Minimum, _volt.Maximum), false, UiHelper.L("Tuning.OffsetTip")));
                }

                offsets.Add(Ui.Button(UiHelper.L("Tuning.OffsetReset"), () => _volt.Value = Math.Clamp(_baseVoltage, _volt.Minimum, _volt.Maximum)));
                var offsetRow = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
                foreach (var b in offsets)
                {
                    b.Margin = new Thickness(0, 0, 8, 0);
                    offsetRow.Children.Add(b);
                }

                card.Children.Add(Ui.Row(UiHelper.L("Tuning.UniformOffset"), offsetRow, UiHelper.L("Tuning.UniformOffsetTip")));
            }

            card.Children.Add(Ui.Row(UiHelper.L("Tuning.KeepMin"), _keepMin, UiHelper.L("Tuning.KeepMinTip"), 380));
        }

        if (t.PowerSupported)
        {
            _power = new Slider { Minimum = t.PowerRange.Min, Maximum = t.PowerRange.Max, TickFrequency = Math.Max(1, t.PowerRange.Step), IsSnapToTickEnabled = true, Value = Math.Clamp(s.PowerLimitPercent ?? t.PowerDefault ?? 0, t.PowerRange.Min, t.PowerRange.Max) };
            _powerText = new TextBlock { Foreground = Skin.Text, VerticalAlignment = VerticalAlignment.Center, MinWidth = 150 };
            _power.ValueChanged += (_, _) =>
            {
                UpdatePowerText();
                MarkPending();
                LiveTrigger();
            };
            UpdatePowerText();
            card.Children.Add(SliderRow(UiHelper.L("Tuning.PowerLimit"), UiHelper.L("Tuning.PowerLimitTip"), _power, _powerText));
        }

        if (minMax && t.VoltageRange.IsValid && _volt != null && _max != null)
        {
            _ghostVolt = _volt.Value;
            _ghostMax = (double)(_max.Value ?? 0);
            _mmChart = new CurveChart { Selectable = true, Height = 260, CanMoveFreely = i => i == MmChartLastIndex };
            _mmChart.SelectionShifted += (_, dy) => MmShifted(dy);
            _mmChart.PointMoved += MmMovedFree;
            ToolTip.SetTip(_mmChart, UiHelper.L("Tuning.MmChartTip"));
            card.Children.Add(_mmChart);
            card.Children.Add(Ui.Muted(UiHelper.L("Tuning.MmChartNote")));
            RefreshMm();
        }

        return Ui.Card(card);
    }

    private Control StatesCard(TuningCapabilities t)
    {
        var card = new VStack { Spacing = 8 };
        card.Children.Add(Ui.Section(UiHelper.L("Tuning.GroupStates")));
        var offsets = new WrapPanel();
        foreach (int d in new[] { -10, -25, -50 })
        {
            int delta = d;
            var b = Ui.Button($"{delta} mV", () => ShiftStates(delta), false, UiHelper.L("Tuning.OffsetTip"));
            b.Margin = new Thickness(0, 0, 8, 0);
            offsets.Children.Add(b);
        }

        var reset = Ui.Button(UiHelper.L("Tuning.OffsetReset"), () => ShiftStates(0));
        offsets.Children.Add(reset);
        card.Children.Add(Ui.Row(UiHelper.L("Tuning.UniformOffset"), offsets, UiHelper.L("Tuning.UniformOffsetTip")));
        _vfChart = new CurveChart { Selectable = true, Height = 260, CanMoveFreely = _ => true };
        _vfChart.SelectionShifted += StatesShifted;
        _vfChart.PointMoved += StateMovedFree;
        ToolTip.SetTip(_vfChart, UiHelper.L("Tuning.VfChartTip"));
        _vfChart.SetAxes(
            t.StateFreqRange.IsValid ? t.StateFreqRange.Min : 0, t.StateFreqRange.IsValid ? t.StateFreqRange.Max : 3000,
            t.StateVoltageRange.IsValid ? t.StateVoltageRange.Min : 600, t.StateVoltageRange.IsValid ? t.StateVoltageRange.Max : 1300,
            "MHz", "mV");
        card.Children.Add(_vfChart);
        RefreshVf();
        for (int i = 0; i < _states.Count; i++)
        {
            int idx = i;
            var p = _states[i];
            var f = Num(t.StateFreqRange, p.FrequencyMHz);
            var v = Num(t.StateVoltageRange, p.VoltageMv);
            f.ValueChanged += (_, _) => { if (_loading) return; _states[idx].FrequencyMHz = (int)(f.Value ?? 0); RefreshVf(); };
            v.ValueChanged += (_, _) => { if (_loading) return; _states[idx].VoltageMv = (int)(v.Value ?? 0); RefreshVf(); };
            _stateBoxes.Add(f);
            _stateBoxes.Add(v);
            var row = Ui.Horizontal(12, new TextBlock { Text = UiHelper.L("Tuning.State", p.Index), Width = 80, VerticalAlignment = VerticalAlignment.Center, Foreground = Skin.Text }, f, Ui.Muted("MHz"), v, Ui.Muted("mV"));
            card.Children.Add(row);
        }

        return Ui.Card(card);
    }

    private void ShiftStates(int delta)
    {
        if (_baseStates.Count == 0) return;
        double lo = _caps.StateVoltageRange.IsValid ? _caps.StateVoltageRange.Min : 0;
        double hi = _caps.StateVoltageRange.IsValid ? _caps.StateVoltageRange.Max : 2000;
        _loading = true;
        for (int i = 0; i < _states.Count && i < _baseStates.Count; i++)
        {
            _states[i].VoltageMv = (int)Math.Clamp(_baseStates[i].VoltageMv + delta, lo, hi);
            _states[i].FrequencyMHz = _baseStates[i].FrequencyMHz;
            if (_stateBoxes.Count > 2 * i + 1)
            {
                _stateBoxes[2 * i].Value = _states[i].FrequencyMHz;
                _stateBoxes[2 * i + 1].Value = _states[i].VoltageMv;
            }
        }

        _loading = false;
        RefreshVf();
        MarkPending();
    }

    private void RefreshVf()
    {
        _vfChart?.SetPoints(_states.Select(p => ((double)p.FrequencyMHz, (double)p.VoltageMv)));
        _vfChart?.SetGhost(_baseStates.Select(p => ((double)p.FrequencyMHz, (double)p.VoltageMv)));
    }

    private void StatesShifted(IReadOnlyList<int> indices, double dy)
    {
        double lo = _caps.StateVoltageRange.IsValid ? _caps.StateVoltageRange.Min : 0;
        double hi = _caps.StateVoltageRange.IsValid ? _caps.StateVoltageRange.Max : 2000;
        double fLo = _caps.StateFreqRange.IsValid ? _caps.StateFreqRange.Min : 0;
        double fHi = _caps.StateFreqRange.IsValid ? _caps.StateFreqRange.Max : 5000;
        bool was = _loading;
        _loading = true;
        foreach (int i in indices)
        {
            if (i < 0 || i >= _states.Count) continue;
            double oldV = _states[i].VoltageMv;
            int newV = (int)Math.Clamp(oldV + dy, lo, hi);
            double ratio = oldV > 0 ? newV / oldV : 1;
            int newF = (int)Math.Clamp(Math.Round(_states[i].FrequencyMHz * ratio), fLo, fHi);
            _states[i].VoltageMv = newV;
            _states[i].FrequencyMHz = newF;
            if (_stateBoxes.Count > 2 * i + 1)
            {
                _stateBoxes[2 * i].Value = newF;
                _stateBoxes[2 * i + 1].Value = newV;
            }
        }

        _loading = was;
        RefreshVf();
        MarkPending();
    }

    private void StateMovedFree(int i, double x, double y)
    {
        if (i < 0 || i >= _states.Count) return;
        _states[i].FrequencyMHz = (int)Math.Round(x);
        _states[i].VoltageMv = (int)Math.Round(y);
        bool was = _loading;
        _loading = true;
        if (_stateBoxes.Count > 2 * i + 1)
        {
            _stateBoxes[2 * i].Value = _states[i].FrequencyMHz;
            _stateBoxes[2 * i + 1].Value = _states[i].VoltageMv;
        }

        _loading = was;
        RefreshVf();
        MarkPending();
    }

    private static List<(double X, double Y)> CurvePoints(double fStart, double fmax, double vLo, double vlim)
    {
        var pts = new List<(double X, double Y)>();
        if (fmax <= fStart) fmax = fStart + 1;
        for (int i = 0; i <= MmChartLastIndex; i++)
        {
            double k = i / (double)MmChartLastIndex;
            pts.Add((fStart + (fmax - fStart) * k, vLo + (vlim - vLo) * Math.Pow(k, 1.6)));
        }

        return pts;
    }

    private void RefreshMm()
    {
        var t = _caps;
        if (_mmChart == null || _volt == null || _max == null) return;
        double fLo = t.MinFreqRange.IsValid ? t.MinFreqRange.Min : 500;
        double fHi = t.MaxFreqRange.IsValid ? t.MaxFreqRange.Max : 3000;
        double vLo = t.VoltageRange.Min, vHi = t.VoltageRange.Max;
        double fmax = _max.Value == null ? fHi : (double)_max.Value.Value;
        double vlim = _volt.Value;
        _mmChart.SetAxes(fLo, fHi, vLo, vHi, "MHz", "mV");
        _mmChart.SetPoints(CurvePoints(fLo, fmax, vLo, vlim));
        double gmax = _ghostMax > 0 ? _ghostMax : fmax;
        double gv = _ghostVolt > 0 ? _ghostVolt : vlim;
        _mmChart.SetGhost(CurvePoints(fLo, gmax, vLo, gv));
    }

    private void MmShifted(double dy)
    {
        if (_volt == null) return;
        double oldV = _volt.Value;
        double newV = Math.Clamp(oldV + dy, _volt.Minimum, _volt.Maximum);
        if (oldV > 0 && _max?.Value != null)
            _max.Value = Math.Clamp(Math.Round(_max.Value.Value * (decimal)(newV / oldV)), _max.Minimum, _max.Maximum);
        _volt.Value = newV;
    }

    private void MmMovedFree(int i, double x, double y)
    {
        if (_max != null) _max.Value = Math.Clamp((decimal)Math.Round(x), _max.Minimum, _max.Maximum);
        if (_volt != null) _volt.Value = Math.Clamp(Math.Round(y), _volt.Minimum, _volt.Maximum);
    }

    private Control VramCard(TuningCapabilities t, TuningSettings s)
    {
        var card = new VStack { Spacing = 10 };
        card.Children.Add(Ui.Section(UiHelper.L("Tuning.GroupVram")));
        var row = Ui.Horizontal(12);
        if (t.VramFreqSupported && t.VramFreqRange.IsValid)
        {
            _vram = Num(t.VramFreqRange, s.VramMaxMhz ?? t.VramFreqRange.Max);
            row.Children.Add(Field(UiHelper.L("Tuning.VramClock"), UiHelper.L("Tuning.VramClockTip"), _vram));
        }

        if (t.VramTimingSupported && t.VramTimings.Count > 0)
        {
            var list = t.VramTimings.ToList();
            int sel = Math.Max(0, s.VramTiming == null ? 0 : list.IndexOf(s.VramTiming.Value));
            _timing = Ui.Combo(list.Select(tm => UiHelper.L($"Timing.{tm}")), sel, _ => MarkPending(), 240);
            row.Children.Add(Field(UiHelper.L("Tuning.VramTiming"), UiHelper.L("Tuning.VramTimingTip"), _timing));
        }

        card.Children.Add(row);
        return Ui.Card(card);
    }

    private Control FanCard(TuningCapabilities t, TuningSettings s)
    {
        var card = new VStack { Spacing = 10 };
        card.Children.Add(Ui.Section(UiHelper.L("Tuning.GroupFan")));
        bool hasCurve = t.FanCurveSupported && s.FanCurve is { Count: > 0 };
        bool hasZero = s.ZeroRpm != null && t.ZeroRpmSupported;
        bool hasMin = t.FanMinRpmRange.IsValid && s.FanMinRpm != null;
        bool hasTarget = t.FanTargetRpmRange.IsValid && s.FanTargetRpm != null;
        if (!hasCurve && !hasZero && !hasMin && !hasTarget)
        {
            card.Children.Add(Ui.Muted(UiHelper.L("Tuning.FanUnsupported")));
            return Ui.Card(card);
        }

        if (hasCurve)
        {
            _driverFan = (RedControlUtility.App.Hardware.TuningBaseline?.FanCurve ?? s.FanCurve!).Select(p => p.Clone()).ToList();
            _fan = s.FanCurve!.Select(p => p.Clone()).ToList();
            _fanPreset = Ui.Combo(new[] { UiHelper.L("Tuning.FanPresetDriver"), UiHelper.L("Tuning.FanPresetOptimized"), UiHelper.L("Tuning.FanPresetCustom") }, MatchPreset(_fan), FanPresetChanged, 300);
            card.Children.Add(Ui.Row(UiHelper.L("Tuning.FanPreset"), _fanPreset, UiHelper.L("Tuning.FanPresetTip")));
        }

        if (hasZero)
        {
            _zero = new ToggleSwitch { IsChecked = s.ZeroRpm == true, OnContent = UiHelper.L("Common.On"), OffContent = UiHelper.L("Common.Off") };
            _zero.IsCheckedChanged += (_, _) =>
            {
                RefreshFan();
                MarkPending();
            };
            card.Children.Add(Ui.Row(UiHelper.L("Tuning.ZeroRpm"), _zero, UiHelper.L("Tuning.ZeroRpmTip")));
        }

        double tMin = t.FanTempRange.IsValid ? t.FanTempRange.Min : 0, tMax = t.FanTempRange.IsValid ? t.FanTempRange.Max : 110;
        double sMin = t.FanSpeedRange.IsValid ? t.FanSpeedRange.Min : 0, sMax = t.FanSpeedRange.IsValid ? t.FanSpeedRange.Max : 100;
        if (hasCurve)
        {
            _fanChart = new CurveChart { Draggable = true, Height = 240 };
            _fanChart.PointDragged += FanDragged;
            ToolTip.SetTip(_fanChart, UiHelper.L("Tuning.FanChartTip"));
            _fanChart.SetAxes(tMin, tMax, sMin, sMax, "\u00B0C", "%");
            card.Children.Add(_fanChart);
        }

        if (hasMin || hasTarget)
        {
            var row = Ui.Wrap();
            if (hasMin)
            {
                _fanMin = Num(t.FanMinRpmRange, s.FanMinRpm ?? t.FanMinRpmRange.Min);
                var f = Field(UiHelper.L("Tuning.FanMinRpm"), null, _fanMin);
                f.Margin = new Thickness(0, 0, 12, 0);
                row.Children.Add(f);
            }

            if (hasTarget)
            {
                _fanTarget = Num(t.FanTargetRpmRange, s.FanTargetRpm ?? t.FanTargetRpmRange.Min);
                row.Children.Add(Field(UiHelper.L("Tuning.FanTargetRpm"), null, _fanTarget));
            }

            card.Children.Add(row);
        }

        if (hasCurve)
        {
            _fanRows = new VStack { Spacing = 4 };
            _fanBoxes.Clear();
            for (int i = 0; i < _fan.Count; i++)
            {
                int idx = i;
                var tb = FanBox(tMin, tMax, _fan[i].TemperatureC);
                var sb = FanBox(sMin, sMax, _fan[i].FanSpeedPercent);
                tb.ValueChanged += (_, _) =>
                {
                    if (_loading || tb.Value == null) return;
                    _fan[idx].TemperatureC = (int)tb.Value.Value;
                    NormalizeFan(idx);
                    MarkPending();
                };
                sb.ValueChanged += (_, _) =>
                {
                    if (_loading || sb.Value == null) return;
                    _fan[idx].FanSpeedPercent = (int)sb.Value.Value;
                    NormalizeFan(idx);
                    MarkPending();
                };
                _fanBoxes.Add(tb);
                _fanBoxes.Add(sb);
                _fanRows.Children.Add(Ui.Horizontal(12, new TextBlock { Text = UiHelper.L("Tuning.Point", idx + 1), Width = 80, VerticalAlignment = VerticalAlignment.Center, Foreground = Skin.Text }, tb, Ui.Muted("\u00B0C"), sb, Ui.Muted("%")));
            }

            card.Children.Add(_fanRows);
            RefreshFan();
        }

        return Ui.Card(card);
    }

    private static readonly (int Temp, int Speed)[] OptimizedAnchors = { (30, 0), (40, 30), (50, 40), (60, 55), (70, 75), (80, 100), (110, 100) };

    private List<FanCurvePoint> OptimizedFan()
    {
        var t = _caps;
        int n = Math.Max(2, t.FanPointCount > 0 ? t.FanPointCount : 5);
        int tMin = t.FanTempRange.IsValid ? t.FanTempRange.Min : 25;
        int tMax = t.FanTempRange.IsValid ? t.FanTempRange.Max : 100;
        int sMin = t.FanSpeedRange.IsValid ? t.FanSpeedRange.Min : 0;
        int sMax = t.FanSpeedRange.IsValid ? t.FanSpeedRange.Max : 100;
        int first = Math.Clamp(40, tMin, tMax), last = Math.Clamp(80, tMin, tMax);
        var list = new List<FanCurvePoint>();
        for (int i = 0; i < n; i++)
        {
            int temp = n == 1 ? last : (int)Math.Round(first + (last - first) * i / (double)(n - 1));
            if (i > 0 && temp <= list[i - 1].TemperatureC) temp = list[i - 1].TemperatureC + 1;
            double speed = OptimizedAnchors[^1].Speed;
            for (int k = 1; k < OptimizedAnchors.Length; k++)
            {
                var (t0, s0) = OptimizedAnchors[k - 1];
                var (t1, s1) = OptimizedAnchors[k];
                if (temp <= t1)
                {
                    speed = s0 + (s1 - s0) * (temp - t0) / (double)(t1 - t0);
                    break;
                }
            }

            int sp = (int)Math.Clamp(Math.Round(speed), sMin, sMax);
            if (i > 0 && sp < list[i - 1].FanSpeedPercent) sp = list[i - 1].FanSpeedPercent;
            list.Add(new FanCurvePoint { TemperatureC = temp, FanSpeedPercent = sp });
        }

        return list;
    }

    private static bool SameCurve(IReadOnlyList<FanCurvePoint> a, IReadOnlyList<FanCurvePoint>? b)
    {
        if (b == null || a.Count != b.Count) return false;
        for (int i = 0; i < a.Count; i++)
        {
            if (a[i].TemperatureC != b[i].TemperatureC || a[i].FanSpeedPercent != b[i].FanSpeedPercent) return false;
        }

        return true;
    }

    private int MatchPreset(IReadOnlyList<FanCurvePoint> points) => SameCurve(points, _driverFan) ? 0 : SameCurve(points, OptimizedFan()) ? 1 : 2;

    private void SyncFanPreset()
    {
        if (_fanPreset == null || _fan.Count == 0) return;
        int idx = MatchPreset(_fan);
        if (_fanPreset.SelectedIndex == idx) return;
        _loading = true;
        _fanPreset.SelectedIndex = idx;
        _loading = false;
    }

    private void FanPresetChanged(int index)
    {
        if (_loading || _fan.Count == 0 || index == 2) return;
        var source = index == 1 ? OptimizedFan() : _driverFan?.Select(p => p.Clone()).ToList();
        if (source == null) return;
        for (int i = 0; i < _fan.Count && i < source.Count; i++)
        {
            _fan[i].TemperatureC = source[i].TemperatureC;
            _fan[i].FanSpeedPercent = source[i].FanSpeedPercent;
        }

        bool was = _loading;
        _loading = true;
        for (int j = 0; j < _fan.Count && _fanBoxes.Count > 2 * j + 1; j++)
        {
            _fanBoxes[2 * j].Value = _fan[j].TemperatureC;
            _fanBoxes[2 * j + 1].Value = _fan[j].FanSpeedPercent;
        }

        _loading = was;
        RefreshFan();
        MarkPending();
    }

    private NumericUpDown FanBox(double min, double max, int value)
    {
        return new NumericUpDown { Minimum = (decimal)min, Maximum = (decimal)Math.Max(max, min + 1), Increment = 1, Value = (decimal)Math.Clamp(value, min, Math.Max(max, min + 1)), Width = 150, FormatString = "0" };
    }

    private void RefreshFan()
    {
        _fanChart?.SetZeroZone(_zero?.IsChecked == true, UiHelper.L("Tuning.ZeroRpmZone"));
        _fanChart?.SetPoints(_fan.Select(p => ((double)p.TemperatureC, (double)p.FanSpeedPercent)));
    }

    private void FanDragged(int i, double x, double y)
    {
        if (i < 0 || i >= _fan.Count) return;
        _fan[i].TemperatureC = (int)Math.Round(x);
        _fan[i].FanSpeedPercent = (int)Math.Round(y);
        NormalizeFan(i);
        MarkPending();
    }

    private void NormalizeFan(int pivot)
    {
        int n = _fan.Count;
        double tMin = _fanBoxes.Count > 0 ? (double)_fanBoxes[0].Minimum : 0, tMax = _fanBoxes.Count > 0 ? (double)_fanBoxes[0].Maximum : 110;
        double sMin = _fanBoxes.Count > 1 ? (double)_fanBoxes[1].Minimum : 0, sMax = _fanBoxes.Count > 1 ? (double)_fanBoxes[1].Maximum : 100;
        _fan[pivot].TemperatureC = (int)Math.Clamp(_fan[pivot].TemperatureC, tMin + pivot, tMax - (n - 1 - pivot));
        _fan[pivot].FanSpeedPercent = (int)Math.Clamp(_fan[pivot].FanSpeedPercent, sMin, sMax);
        for (int j = pivot + 1; j < n; j++)
        {
            if (_fan[j].TemperatureC <= _fan[j - 1].TemperatureC) _fan[j].TemperatureC = _fan[j - 1].TemperatureC + 1;
            if (_fan[j].FanSpeedPercent < _fan[j - 1].FanSpeedPercent) _fan[j].FanSpeedPercent = _fan[j - 1].FanSpeedPercent;
        }

        for (int j = pivot - 1; j >= 0; j--)
        {
            if (_fan[j].TemperatureC >= _fan[j + 1].TemperatureC) _fan[j].TemperatureC = _fan[j + 1].TemperatureC - 1;
            if (_fan[j].FanSpeedPercent > _fan[j + 1].FanSpeedPercent) _fan[j].FanSpeedPercent = _fan[j + 1].FanSpeedPercent;
        }

        bool was = _loading;
        _loading = true;
        for (int j = 0; j < n && _fanBoxes.Count > 2 * j + 1; j++)
        {
            _fanBoxes[2 * j].Value = _fan[j].TemperatureC;
            _fanBoxes[2 * j + 1].Value = _fan[j].FanSpeedPercent;
        }

        _loading = was;
        RefreshFan();
        SyncFanPreset();
    }

    private static Control Field(string header, string? tip, Control input)
    {
        var panel = new StackPanel { Spacing = 4 };
        panel.Children.Add(new TextBlock { Text = header, FontSize = 12, Foreground = Skin.Muted });
        panel.Children.Add(input);
        if (tip != null) ToolTip.SetTip(panel, tip);
        return panel;
    }

    private static Control SliderRow(string label, string tip, Slider slider, TextBlock value)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("220,*,Auto") };
        var text = Ui.Label(label);
        text.TextWrapping = Avalonia.Media.TextWrapping.Wrap;
        slider.VerticalAlignment = VerticalAlignment.Center;
        slider.Margin = new Thickness(0, 0, 12, 0);
        Grid.SetColumn(slider, 1);
        Grid.SetColumn(value, 2);
        grid.Children.Add(text);
        grid.Children.Add(slider);
        grid.Children.Add(value);
        ToolTip.SetTip(grid, tip);
        return grid;
    }

    private NumericUpDown Num(AdlxRange range, int value)
    {
        int min = range.IsValid ? range.Min : 0;
        int max = range.IsValid ? range.Max : 100000;
        var n = new NumericUpDown { Minimum = min, Maximum = Math.Max(max, min + 1), Increment = Math.Max(1, range.Step), Value = Math.Clamp(value, min, Math.Max(max, min + 1)), Width = 170, FormatString = "0", HorizontalAlignment = HorizontalAlignment.Left };
        n.ValueChanged += (_, _) => MarkPending();
        return n;
    }

    private void SyncMin()
    {
        if (_min == null || _max == null || _max.Value == null) return;
        _loading = true;
        _min.Value = Math.Clamp((decimal)(_max.Value.Value - MinBelowMaxMhz), _min.Minimum, _min.Maximum);
        _loading = false;
    }

    private void UpdateVoltText()
    {
        if (_volt == null || _voltText == null) return;
        int v = (int)_volt.Value;
        int? def = _caps.DefaultVoltage;
        _voltText.Text = def.HasValue ? $"{v} mV  ({v - def.Value:+0;-0;0} mV)" : $"{v} mV";
    }

    private void UpdatePowerText()
    {
        if (_power != null && _powerText != null) _powerText.Text = $"{(int)_power.Value:+0;-0;0} %";
    }

    private void MarkPending()
    {
        if (_loading || _pending == null) return;
        _pending.Text = UiHelper.L("Common.PendingChanges");
    }

    private Control BuildFooter()
    {
        _pending = new TextBlock { Foreground = Skin.Muted, VerticalAlignment = VerticalAlignment.Center };
        var buttons = Ui.Horizontal(8,
            Ui.Button(UiHelper.L("Tuning.ResetFactory"), () => _ = ResetAsync(), false, UiHelper.L("Tuning.ResetFactoryTip")),
            Ui.Button(UiHelper.L("Common.ReloadFromDriver"), Reload, false, UiHelper.L("Common.ReloadFromDriverTip")),
            Ui.Button(UiHelper.L("Common.Apply"), () => _ = ApplyAsync(), true, UiHelper.L("Common.ApplyTip")));
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        grid.Children.Add(_pending);
        Grid.SetColumn(buttons, 1);
        grid.Children.Add(buttons);
        return grid;
    }

    private TuningSettings Collect()
    {
        var t = _caps;
        var s = new TuningSettings();
        if (t.GfxMode == GfxTuningMode.MinMaxVoltage)
        {
            if (_min?.Value != null) s.GpuMinMhz = (int)_min.Value.Value;
            if (_max?.Value != null) s.GpuMaxMhz = (int)_max.Value.Value;
            if (_volt != null) s.VoltageMv = (int)_volt.Value;
        }
        else if (t.GfxMode == GfxTuningMode.StateList && _states.Count > 0 && (Adv || IsPolaris))
        {
            s.VfStates = _states.Select(p => p.Clone()).ToList();
        }

        if (_power != null) s.PowerLimitPercent = (int)_power.Value;
        if (Adv && _vram?.Value != null) s.VramMaxMhz = (int)_vram.Value.Value;
        if (Adv && _timing != null && _timing.SelectedIndex >= 0) s.VramTiming = t.VramTimings.ElementAt(_timing.SelectedIndex);
        if (t.FanSupported)
        {
            if (_zero != null) s.ZeroRpm = _zero.IsChecked == true;
            if (_fanChart != null) s.FanCurve = _fan.Select(p => p.Clone()).ToList();
            if (_fanMin?.Value != null) s.FanMinRpm = (int)_fanMin.Value.Value;
            if (_fanTarget?.Value != null) s.FanTargetRpm = (int)_fanTarget.Value.Value;
        }

        return s;
    }

    private static bool Ne(int? cur, int? want) => want.HasValue && cur != want;

    private static TuningSettings Diff(TuningSettings cur, TuningSettings want)
    {
        var r = new TuningSettings();
        if (Ne(cur.GpuMinMhz, want.GpuMinMhz)) r.GpuMinMhz = want.GpuMinMhz;
        if (Ne(cur.GpuMaxMhz, want.GpuMaxMhz)) r.GpuMaxMhz = want.GpuMaxMhz;
        if (Ne(cur.VoltageMv, want.VoltageMv)) r.VoltageMv = want.VoltageMv;
        if (Ne(cur.PowerLimitPercent, want.PowerLimitPercent)) r.PowerLimitPercent = want.PowerLimitPercent;
        if (Ne(cur.VramMaxMhz, want.VramMaxMhz)) r.VramMaxMhz = want.VramMaxMhz;
        if (want.VramTiming != null && cur.VramTiming != want.VramTiming) r.VramTiming = want.VramTiming;
        if (want.ZeroRpm != null && cur.ZeroRpm != want.ZeroRpm) r.ZeroRpm = want.ZeroRpm;
        if (Ne(cur.FanMinRpm, want.FanMinRpm)) r.FanMinRpm = want.FanMinRpm;
        if (Ne(cur.FanTargetRpm, want.FanTargetRpm)) r.FanTargetRpm = want.FanTargetRpm;
        if (want.FanCurve is { Count: > 0 } && !SameCurve(want.FanCurve, cur.FanCurve)) r.FanCurve = want.FanCurve;
        if (want.VfStates is { Count: > 0 } && !(cur.VfStates != null && cur.VfStates.Count == want.VfStates.Count &&
            cur.VfStates.Zip(want.VfStates).All(p => p.First.Index == p.Second.Index && p.First.FrequencyMHz == p.Second.FrequencyMHz && p.First.VoltageMv == p.Second.VoltageMv)))
            r.VfStates = want.VfStates;
        return r;
    }

    private async Task ApplyAsync()
    {
        if (_busy || _loading) return;
        var settings = Diff(_current, Collect());
        if (!settings.HasValues())
        {
            MainWindow.Toast(UiHelper.L("Msg.NothingToApply"));
            if (_pending != null) _pending.Text = string.Empty;
            return;
        }

        if (Backend.Settings.Current.ConfirmTuning)
        {
            bool ok = await Dialogs.ConfirmAsync(UiHelper.L("Tuning.ConfirmTitle"), UiHelper.L("Tuning.ConfirmText"), UiHelper.L("Common.Apply"));
            if (!ok) return;
        }

        _busy = true;
        try
        {
            var (report, kept) = await Safety.ApplyTuningSafeAsync(settings);
            Backend.Refresh();
            Safety.Report(report);
            if (!kept) MainWindow.Toast(UiHelper.L("Safe.Reverted"));
            Reload();
        }
        catch (Exception ex)
        {
            LogService.Error($"Tuning: {ex.Message}");
            MainWindow.Toast(UiHelper.L("Msg.ApplyFailed") + " " + ex.Message, true);
        }
        finally
        {
            _busy = false;
        }
    }

    private DispatcherTimer? _liveTimer;

    private void LiveTrigger()
    {
        if (_loading || !Backend.Settings.Current.LiveApplyUndervolt) return;
        _liveTimer?.Stop();
        _liveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(600) };
        _liveTimer.Tick += async (_, _) =>
        {
            _liveTimer?.Stop();
            if (_busy || _loading) return;
            var settings = Diff(_current, Collect());
            if (!settings.HasValues()) return;
            _busy = true;
            try
            {
                var report = await Task.Run(() => RedControlUtility.App.Hardware.ApplyTuning(settings, "live"));
                if (report.AnyOk) await Task.Run(() => TuningPersistenceService.Remember(settings));
                else MainWindow.Toast(report.Summary, true);
            }
            catch (Exception ex)
            {
                LogService.Error($"Live tuning: {ex.Message}");
            }
            finally
            {
                _busy = false;
            }
        };
        _liveTimer.Start();
    }

    private async Task ResetAsync()
    {
        bool ok = await Dialogs.ConfirmAsync(UiHelper.L("Tuning.FactoryTitle"), UiHelper.L("Tuning.FactoryText"), UiHelper.L("Common.Yes"));
        if (!ok) return;
        var res = await Task.Run(() => RedControlUtility.App.Hardware.ResetTuningToFactory());
        if (res.Succeeded())
        {
            TuningPersistenceService.Forget();
            Backend.Store.Current.Tuning = new TuningSettings();
            Backend.Store.SaveCurrent();
            MainWindow.Toast(UiHelper.L("Tuning.FactoryDone"));
        }
        else
        {
            MainWindow.Toast(UiHelper.L("Msg.ApplyFailed") + " " + res.Describe(), true);
            if (RedControlUtility.App.Hardware.LastResetFailed && await Safety.OfferRestoreBaselineAsync() is { } restored) Safety.Report(restored);
        }

        Reload();
    }

    private void Reload()
    {
        if (Dialogs.Owner is MainWindow w) w.Navigate(4);
    }

    private EventHandler<KeyEventArgs>? _undoHandler;

    private void HookUndo()
    {
        if (Dialogs.Owner == null) return;
        _undoHandler = (_, e) =>
        {
            if (e.Key == Key.Enter && e.KeyModifiers.HasFlag(KeyModifiers.Control))
            {
                e.Handled = true;
                _ = ApplyAsync();
                return;
            }

            if (e.Key != Key.Z || !e.KeyModifiers.HasFlag(KeyModifiers.Control)) return;
            if (Dialogs.Owner?.FocusManager?.GetFocusedElement() is TextBox) return;
            e.Handled = true;
            _ = UndoAsync();
        };
        Dialogs.Owner.AddHandler(InputElement.KeyDownEvent, _undoHandler, Avalonia.Interactivity.RoutingStrategies.Tunnel);
    }

    private async Task UndoAsync()
    {
        if (_busy || _loading) return;
        if (!TuningPersistenceService.CanUndo)
        {
            MainWindow.Toast(UiHelper.L("Tuning.UndoEmpty"));
            return;
        }

        _busy = true;
        try
        {
            var report = await Task.Run(() => TuningPersistenceService.Undo());
            if (report == null) MainWindow.Toast(UiHelper.L("Tuning.UndoEmpty"));
            else if (report.AnyOk) MainWindow.Toast(UiHelper.L("Tuning.UndoDone"));
            else MainWindow.Toast(report.Summary, true);
        }
        catch (Exception ex)
        {
            LogService.Error($"Undo: {ex.Message}");
            MainWindow.Toast(UiHelper.L("Msg.ApplyFailed") + " " + ex.Message, true);
        }
        finally
        {
            _busy = false;
        }

        Reload();
    }

    public override void Stop()
    {
        _liveTimer?.Stop();
        if (_undoHandler != null) Dialogs.Owner?.RemoveHandler(InputElement.KeyDownEvent, _undoHandler);
        _undoHandler = null;
    }
}
