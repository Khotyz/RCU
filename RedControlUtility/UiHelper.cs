using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using RedControlUtility.Models;
using RedControlUtility.Services;
using RedControlUtility.Services.Adlx;

namespace RedControlUtility;

public static class UiHelper
{
    private static long _lastTuningApplyTicks;
    public static DateTime LastTuningApplyUtc
    {
        get => new(Interlocked.Read(ref _lastTuningApplyTicks), DateTimeKind.Utc);
        set => Interlocked.Exchange(ref _lastTuningApplyTicks, value.Ticks);
    }

    private static NumberBox? OwnerBox(DependencyObject? d)
    {
        while (d != null)
        {
            if (d is NumberBox nb) return nb;
            d = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetParent(d);
        }

        return null;
    }

    private static T? FindNamed<T>(DependencyObject root, string name) where T : FrameworkElement
    {
        int n = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChildrenCount(root);
        for (int i = 0; i < n; i++)
        {
            var c = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChild(root, i);
            if (c is T fe && fe.Name == name) return fe;
            var r = FindNamed<T>(c, name);
            if (r != null) return r;
        }

        return null;
    }

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<TextBox, object> TrimmedBoxes = new();

    public static void OnFocusIn(object sender, RoutedEventArgs e)
    {
        if (e.OriginalSource is not TextBox tb || TrimmedBoxes.TryGetValue(tb, out _) || OwnerBox(tb) == null) return;
        TrimmedBoxes.Add(tb, new object());
        try
        {
            tb.ApplyTemplate();
            var del = FindNamed<Button>(tb, "DeleteButton");
            if (del == null) return;
            del.Width = 0;
            del.MinWidth = 0;
            del.Padding = new Thickness(0);
            del.Margin = new Thickness(0);
            del.Opacity = 0;
            del.IsHitTestVisible = false;
            del.IsTabStop = false;
        }
        catch
        {
        }
    }

    private static ContentControl? _sink;
    private static Panel? _sinkRoot;

    private static bool IsInside(DependencyObject? d, DependencyObject root)
    {
        while (d != null)
        {
            if (ReferenceEquals(d, root)) return true;
            d = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetParent(d);
        }

        return false;
    }

    private static bool ReleaseFocus()
    {
        if (_sink == null) return false;
        if (_sink.Focus(FocusState.Programmatic)) return true;
        _sink.IsTabStop = true;
        bool ok = _sink.Focus(FocusState.Programmatic);
        _sink.IsTabStop = false;
        return ok;
    }

    public static void OnEnterKey(object sender, Microsoft.UI.Xaml.Input.KeyRoutedEventArgs e)
    {
        if (e.Key != Windows.System.VirtualKey.Enter) return;
        if (e.OriginalSource is not TextBox tb || tb.AcceptsReturn || tb.IsReadOnly) return;
        var owner = OwnerBox(tb);
        var root = tb.XamlRoot;
        bool useSink = _sinkRoot != null && IsInside(tb, _sinkRoot);
        tb.DispatcherQueue.TryEnqueue(() =>
        {
            try
            {
                if (useSink && ReleaseFocus()) return;
                for (int i = 0; i < 4; i++)
                {
                    Microsoft.UI.Xaml.Input.FocusManager.TryMoveFocus(Microsoft.UI.Xaml.Input.FocusNavigationDirection.Next);
                    var f = Microsoft.UI.Xaml.Input.FocusManager.GetFocusedElement(root) as DependencyObject;
                    if (owner == null || f == null || !ReferenceEquals(OwnerBox(f), owner)) break;
                }
            }
            catch
            {
            }
        });
    }

    public static void HookEnter(UIElement root)
    {
        if (root is Panel panel && _sink == null)
        {
            _sink = new ContentControl
            {
                Width = 1,
                Height = 1,
                Opacity = 0,
                IsTabStop = false,
                IsHitTestVisible = false,
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Top,
                UseSystemFocusVisuals = false,
                FocusVisualPrimaryThickness = new Thickness(0),
                FocusVisualSecondaryThickness = new Thickness(0)
            };
            panel.Children.Add(_sink);
            _sinkRoot = panel;
        }

        root.AddHandler(UIElement.KeyDownEvent, new Microsoft.UI.Xaml.Input.KeyEventHandler(OnEnterKey), true);
        root.GotFocus += OnFocusIn;
    }

    public static void PaintTip(ToolTip tip)
    {
        var c = ThemeService.Colors;
        tip.Background = new Microsoft.UI.Xaml.Media.SolidColorBrush(c.Surface);
        tip.Foreground = new Microsoft.UI.Xaml.Media.SolidColorBrush(c.Text);
        tip.BorderBrush = new Microsoft.UI.Xaml.Media.SolidColorBrush(c.ControlBorder);
        tip.BorderThickness = new Thickness(1);
    }

    public static void SetTip(DependencyObject target, string text)
    {
        var tip = new ToolTip { Content = text };
        PaintTip(tip);
        tip.Opened += (s, _) => PaintTip((ToolTip)s);
        ToolTipService.SetToolTip(target, tip);
    }

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<DependencyObject, object> OriginalTips = new();

    public static void SetDisabledReason(FrameworkElement control, string? localeKey)
    {
        if (localeKey != null)
        {
            if (!OriginalTips.TryGetValue(control, out _)) OriginalTips.Add(control, ToolTipService.GetToolTip(control) ?? string.Empty);
            SetTip(control, L(localeKey));
        }
        else if (OriginalTips.TryGetValue(control, out var original))
        {
            ToolTipService.SetToolTip(control, original is string { Length: 0 } ? null : original);
            OriginalTips.Remove(control);
        }
    }

    public static string L(string key) => App.Localization.Get(key);
    public static string L(string key, params object[] args) => App.Localization.Get(key, args);

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<RedControlUtility.Controls.Banner, DispatcherQueueTimer> BarTimers = new();

    public static void Show(RedControlUtility.Controls.Banner bar, InfoBarSeverity severity, string title, string message = "", int seconds = 0)
    {
        bool same = bar.IsOpen && bar.Severity == severity && bar.Title == title && bar.Message == message;
        if (!same)
        {
            bar.Severity = severity;
            bar.Title = title;
            bar.Message = message;
            if (!bar.IsOpen) bar.IsOpen = true;
        }

        try
        {
            if (!BarTimers.TryGetValue(bar, out var timer))
            {
                timer = bar.DispatcherQueue.CreateTimer();
                timer.IsRepeating = false;
                timer.Tick += (t, _) =>
                {
                    t.Stop();
                    bar.IsOpen = false;
                };
                BarTimers.Add(bar, timer);
            }

            timer.Stop();
            timer.Interval = TimeSpan.FromSeconds(seconds > 0 ? seconds : severity is InfoBarSeverity.Error or InfoBarSeverity.Warning ? 14 : 5);
            timer.Start();
        }
        catch
        {
        }
    }

    public static void ShowReport(RedControlUtility.Controls.Banner bar, ApplyReport report)
    {
        if (report.Empty)
        {
            Show(bar, InfoBarSeverity.Informational, L("Msg.NothingToApply"));
        }
        else if (report.AllOk)
        {
            Show(bar, InfoBarSeverity.Success, L("Msg.Applied"), report.Changes.Length > 0 ? report.Changes : report.Detail);
        }
        else if (report.AnyOk)
        {
            Show(bar, InfoBarSeverity.Warning, L("Msg.AppliedPartial"), report.Changes.Length > 0 ? report.Changes + "\n" + report.Detail : report.Detail);
        }
        else
        {
            Show(bar, InfoBarSeverity.Error, L("Msg.ApplyFailed"), report.Detail);
        }
    }

    public static async Task<ContentDialogResult> ConfirmAsync(XamlRoot root, string title, string message, string primary, string close)
    {
        var dlg = new ContentDialog
        { RequestedTheme = ThemeService.Element,
            XamlRoot = root,
            Title = title,
            Content = new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap },
            PrimaryButtonText = primary,
            CloseButtonText = close,
            DefaultButton = ContentDialogButton.Close
        };
        return await ThemeService.ShowAsync(dlg);
    }

    public static async Task RunUpdateAsync(XamlRoot root, UpdateInfo info)
    {
        var lines = new StackPanel { Spacing = 8 };
        var bar = new ProgressBar { Minimum = 0, Maximum = 100, Value = 0, Margin = new Thickness(0, 4, 0, 0) };
        var body = new StackPanel { Spacing = 12, MinWidth = 380 };
        body.Children.Add(lines);
        body.Children.Add(bar);

        var dlg = new ContentDialog
        {
            RequestedTheme = ThemeService.Element,
            XamlRoot = root,
            Title = L("Update.Title", info.Version.ToString(3)),
            Content = body
        };

        TextBlock? current = null;
        bool closing = false;
        TextBlock Line(string text)
        {
            var t = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, FontSize = 15 };
            lines.Children.Add(t);
            return t;
        }

        static string Mb(long bytes) => (bytes / 1048576.0).ToString("0.0");

        var progress = new Progress<UpdateProgress>(p =>
        {
            switch (p.Stage)
            {
                case UpdateService.StageDownload:
                    current ??= Line(string.Empty);
                    current.Text = "… " + L("Update.Step.Download", p.Percent, Mb(p.Bytes), Mb(p.Total));
                    bar.Value = p.Percent;
                    break;
                case UpdateService.StageDownloaded:
                    if (current != null) current.Text = "✓ " + L("Update.Step.Downloaded");
                    current = null;
                    bar.Value = 100;
                    break;
                case UpdateService.StageLaunch:
                    current = Line("… " + L("Update.Step.Install"));
                    bar.IsIndeterminate = true;
                    break;
                case UpdateService.StageLaunched:
                    if (current != null) current.Text = "✓ " + L("Update.Step.Installed");
                    current = null;
                    break;
                case UpdateService.StageClosing:
                    closing = true;
                    current = Line("… " + L("Update.Step.Closing"));
                    break;
                case UpdateService.StagePage:
                    current = Line("… " + L("Update.Step.OpenPage"));
                    bar.IsIndeterminate = true;
                    break;
            }
        });

        var shown = ThemeService.ShowAsync(dlg).AsTask();
        var (ok, message) = await UpdateService.InstallAsync(info, progress);
        bar.IsIndeterminate = false;
        if (!ok)
        {
            bar.Visibility = Visibility.Collapsed;
            Line("✗ " + L("Update.Step.Failed", message));
        }
        else if (!closing)
        {
            bar.Value = 100;
            Line("✓ " + L("Update.Step.Done"));
        }

        if (!ok || !closing)
        {
            dlg.CloseButtonText = L("Common.Ok");
            await shown;
        }
    }

    public static async Task<bool> ConfirmKeepAsync(XamlRoot root, int seconds)
    {
        var text = new TextBlock { TextWrapping = TextWrapping.Wrap };
        int left = seconds;
        void Update() => text.Text = L("Safe.Text", left);
        Update();
        var dlg = new ContentDialog
        { RequestedTheme = ThemeService.Element,
            XamlRoot = root,
            Title = L("Safe.Title"),
            Content = text,
            PrimaryButtonText = L("Safe.Keep"),
            CloseButtonText = L("Safe.Revert"),
            DefaultButton = ContentDialogButton.Close
        };
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        timer.Tick += (_, _) =>
        {
            left--;
            if (left <= 0) { timer.Stop(); dlg.Hide(); }
            else Update();
        };
        timer.Start();
        var r = await ThemeService.ShowAsync(dlg);
        timer.Stop();
        return r == ContentDialogResult.Primary;
    }

    public static async Task<(ApplyReport Report, bool Kept)> ApplyTuningSafeAsync(XamlRoot root, TuningSettings settings)
    {
        var hw = App.Hardware;
        var before = await Task.Run(() => hw.ReadTuning());
        try { File.WriteAllText(AppPaths.PendingFlag, DateTime.Now.ToString("o")); } catch { }

        UiHelper.LastTuningApplyUtc = DateTime.UtcNow;
        var report = await Task.Run(() => hw.ApplyTuning(settings));
        UiHelper.LastTuningApplyUtc = DateTime.UtcNow;
        bool kept = true;
        if (report.AnyOk && App.Settings.Current.AutoRevertTuning)
        {
            kept = await ConfirmKeepAsync(root, 15);
            if (!kept)
            {
                var back = await Task.Run(() => hw.ApplyTuning(before, "revert"));
                LogService.Info($"Ajuste revertido: {back.Summary}");
                LastTuningApplyUtc = DateTime.UtcNow;
            }
        }

        try { File.Delete(AppPaths.PendingFlag); } catch { }
        if (kept && report.AnyOk)
        {
            TuningPersistenceService.Remember(settings);
            try
            {
                var after = await Task.Run(() => hw.ReadTuning());
                report.Changes = TuningDiff.Describe(before, after, settings);
            }
            catch (Exception ex)
            {
                LogService.Warn($"Tuning diff: {ex.Message}");
            }
        }

        return (report, kept);
    }

    public static async Task<string?> PromptNameAsync(XamlRoot root, string title, string initial, string primary, string close)
    {
        var box = new TextBox { Text = initial, MinWidth = 320, MaxLength = 60 };
        box.SelectAll();
        var dlg = new ContentDialog
        {
            RequestedTheme = ThemeService.Element,
            XamlRoot = root,
            Title = title,
            Content = box,
            PrimaryButtonText = primary,
            CloseButtonText = close,
            DefaultButton = ContentDialogButton.Primary
        };
        var result = await ThemeService.ShowAsync(dlg);
        string text = box.Text.Trim();
        return result == ContentDialogResult.Primary && text.Length > 0 ? text : null;
    }

    public static async Task<ApplyReport?> OfferRestoreBaselineAsync(XamlRoot root)
    {
        var baseline = DriverBaselineService.Load();
        if (baseline == null || !baseline.Tuning.HasValues()) return null;
        var answer = await ConfirmAsync(root, L("Baseline.Title"), L("Baseline.Text", baseline.CapturedUtc.ToLocalTime().ToString("g")), L("Baseline.Restore"), L("Common.Cancel"));
        if (answer != ContentDialogResult.Primary) return null;
        var (report, _) = await ApplyTuningSafeAsync(root, baseline.Tuning);
        return report;
    }

    public static ComboBoxItem Item(string text, object? tag = null) => new() { Content = text, Tag = tag };

    public static bool? TriToBool(int selectedIndex) => selectedIndex switch { 1 => true, 2 => false, _ => null };
    public static int BoolToTri(bool? v) => v switch { true => 1, false => 2, _ => 0 };
}

public sealed class Debouncer
{
    private readonly DispatcherQueueTimer _timer;

    public Debouncer(DispatcherQueue queue, int milliseconds, Action action)
    {
        _timer = queue.CreateTimer();
        _timer.Interval = TimeSpan.FromMilliseconds(milliseconds);
        _timer.IsRepeating = false;
        _timer.Tick += (_, _) => action();
    }

    public void Trigger()
    {
        _timer.Stop();
        _timer.Start();
    }

    public void Cancel() => _timer.Stop();
}
