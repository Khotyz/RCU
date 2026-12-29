using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Threading;
using RedControlUtility.Desktop.Services;
using RedControlUtility.Models;
using RedControlUtility.Services.Adlx;

namespace RedControlUtility.Desktop.Views;

public static class ExtrasCards
{
    private static void Report(string name, AdlxResult r)
    {
        bool ok = r.Succeeded();
        MainWindow.Toast(ok ? UiHelper.L("Extras.Applied", name) : UiHelper.L("Extras.Failed", name, r.Describe()), !ok);
    }

    public static Control? Tuning(AdlxExtras e)
    {
        if (!e.AnyTuning) return null;
        var card = Ui.Stack(8, Ui.Section(UiHelper.L("Extras.GroupSystem")));
        var hw = RedControlUtility.App.Hardware;

        if (e.Presets.Count > 0)
        {
            var names = e.Presets.Select(p => UiHelper.L("Extras.Preset." + p)).ToList();

            int selected = e.Presets.IndexOf(e.CurrentPreset);
            bool ready = false;
            var combo = new ComboBox { ItemsSource = names, SelectedIndex = selected, Width = 260, HorizontalAlignment = HorizontalAlignment.Left };
            if (selected < 0) combo.PlaceholderText = UiHelper.L("Extras.PresetCustom");
            combo.SelectionChanged += (_, _) =>
            {
                if (!ready || combo.SelectedIndex < 0) return;
                string id = e.Presets[combo.SelectedIndex];
                UiHelper.AutoTuneUntilUtc = DateTime.UtcNow.AddMinutes(2);
                var r = hw.SetExtra(s => s.SetPreset(id));
                if (r.Succeeded()) RedControlUtility.Services.TuningPersistenceService.Forget();
                else UiHelper.AutoTuneUntilUtc = DateTime.MinValue;
                Report(UiHelper.L("Extras.Preset"), r);
            };
            ready = true;
            card.Children.Add(Ui.Row(UiHelper.L("Extras.Preset"), combo, UiHelper.L("Extras.PresetTip")));
        }

        if (e.Vgm)
        {
            bool ready = false;
            var combo = new ComboBox { ItemsSource = e.VgmOptions.ToList(), SelectedIndex = e.VgmCurrent, Width = 260, HorizontalAlignment = HorizontalAlignment.Left };
            combo.SelectionChanged += (_, _) =>
            {
                if (!ready || combo.SelectedIndex < 0) return;
                var r = hw.SetExtra(s => s.SetVgm(combo.SelectedIndex));
                Report(UiHelper.L("Extras.Vgm"), r);
                if (r.Succeeded()) MainWindow.Toast(UiHelper.L("Extras.RestartNeeded"));
            };
            ready = true;
            card.Children.Add(Ui.Row(UiHelper.L("Extras.Vgm"), combo, UiHelper.L("Extras.VgmTip")));
        }

        if (e.SmartShiftMax)
        {
            bool auto = e.SmartShiftAuto;
            int bias = e.SmartShiftBias;
            var slider = new Slider { Minimum = e.SmartShiftMin, Maximum = e.SmartShiftHigh, Value = bias, Width = 260, IsEnabled = !auto, TickFrequency = 1, IsSnapToTickEnabled = true };
            var value = new TextBlock { Text = bias.ToString(), Foreground = Skin.Muted, VerticalAlignment = VerticalAlignment.Center, MinWidth = 28 };
            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
            timer.Tick += (_, _) => { timer.Stop(); Report(UiHelper.L("Extras.SmartShift"), hw.SetExtra(s => s.SetSmartShiftBias(bias))); };
            slider.ValueChanged += (_, args) =>
            {
                bias = (int)Math.Round(args.NewValue);
                value.Text = bias.ToString();
                timer.Stop();
                timer.Start();
            };
            var toggle = Ui.Toggle(auto, v =>
            {
                auto = v;
                slider.IsEnabled = !v;
                if (v) Report(UiHelper.L("Extras.SmartShift"), hw.SetExtra(s => s.SetSmartShiftMode(true)));
                else Report(UiHelper.L("Extras.SmartShift"), hw.SetExtra(s => s.SetSmartShiftBias(bias)));
            }, UiHelper.L("Extras.SmartShiftTip"));
            card.Children.Add(Ui.Row(UiHelper.L("Extras.SmartShift"), toggle, UiHelper.L("Extras.SmartShiftTip")));
            card.Children.Add(Ui.Row(UiHelper.L("Extras.SmartShiftBias"), Ui.Horizontal(8, slider, value), UiHelper.L("Extras.SmartShiftBiasTip")));
        }

        if (e.SmartShiftEco)
        {
            var t = Ui.Toggle(e.SmartShiftEcoOn, on => Report(UiHelper.L("Extras.SmartShiftEco"), hw.SetExtra(s => s.SetSmartShiftEco(on))), UiHelper.L("Extras.SmartShiftEcoTip"));
            card.Children.Add(Ui.Row(UiHelper.L("Extras.SmartShiftEco"), t, UiHelper.L("Extras.SmartShiftEcoTip")));
        }

        if (e.VariBright)
        {
            bool on = e.VariBrightOn;
            int level = e.VariBrightLevel;
            var names = Enumerable.Range(0, 5).Select(i => UiHelper.L("Extras.Vari." + i)).ToList();
            var combo = Ui.Combo(names, level, i => { level = i; Report(UiHelper.L("Extras.VariBright"), hw.SetExtra(s => s.SetVariBright(on, level))); });
            combo.IsEnabled = on;
            var toggle = Ui.Toggle(on, v =>
            {
                on = v;
                combo.IsEnabled = v;
                Report(UiHelper.L("Extras.VariBright"), hw.SetExtra(s => s.SetVariBright(on, level)));
            }, UiHelper.L("Extras.VariBrightTip"));
            card.Children.Add(Ui.Row(UiHelper.L("Extras.VariBright"), toggle, UiHelper.L("Extras.VariBrightTip")));
            card.Children.Add(Ui.Row(UiHelper.L("Extras.VariBrightLevel"), combo));
        }

        if (e.AnyAuto)
        {
            var buttons = new List<Control>();
            void Add(bool supported, int kind, string key)
            {
                if (!supported) return;
                buttons.Add(Ui.Button(UiHelper.L(key), async () =>
                {
                    if (!await Dialogs.ConfirmAsync(UiHelper.L(key), UiHelper.L("Extras.AutoConfirm"))) return;
                    UiHelper.AutoTuneUntilUtc = DateTime.UtcNow.AddMinutes(30);
                    RedControlUtility.Services.LogService.Info($"Automatic tuning started ({key}), saved tuning paused for 30 minutes");
                    var r = await Task.Run(() => hw.SetExtra(s => s.StartAutoTuning(kind)));
                    Report(UiHelper.L(key), r);
                    if (r.Succeeded())
                    {
                        RedControlUtility.Services.TuningPersistenceService.Forget();
                        MainWindow.Toast(UiHelper.L("Extras.AutoStarted"));
                    }
                    else
                    {
                        UiHelper.AutoTuneUntilUtc = DateTime.MinValue;
                    }
                }, false, UiHelper.L("Extras.AutoTip")));
            }

            Add(e.AutoUndervolt, 0, "Extras.AutoUv");
            Add(e.AutoOverclockGpu, 1, "Extras.AutoOcGpu");
            Add(e.AutoOverclockVram, 2, "Extras.AutoOcVram");
            card.Children.Add(Ui.Row(UiHelper.L("Extras.Auto"), Ui.Wrap(buttons.ToArray()), UiHelper.L("Extras.AutoTip")));
        }

        return Ui.Card(card);
    }

    public static Control? Video(AdlxExtras e)
    {
        if (!e.AnyVideo) return null;
        var card = Ui.Stack(8, Ui.Section(UiHelper.L("Extras.GroupVideo")));
        var hw = RedControlUtility.App.Hardware;

        if (e.VideoSuperResolution)
        {
            var t = Ui.Toggle(e.VideoSuperResolutionOn, on => Report(UiHelper.L("Extras.Vsr"), hw.SetExtra(s => s.SetVideoSuperResolution(on))), UiHelper.L("Extras.VsrTip"));
            card.Children.Add(Ui.Row(UiHelper.L("Extras.Vsr"), t, UiHelper.L("Extras.VsrTip")));
        }

        if (e.VideoUpscale)
        {
            bool on = e.VideoUpscaleOn;
            int sharp = e.Sharpness;
            var slider = new Slider { Minimum = e.SharpnessMin, Maximum = e.SharpnessMax, Value = sharp, Width = 260, IsEnabled = on, TickFrequency = 1, IsSnapToTickEnabled = true };
            var value = new TextBlock { Text = sharp.ToString(), Foreground = Skin.Muted, VerticalAlignment = VerticalAlignment.Center, MinWidth = 28 };
            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
            void Push() => Report(UiHelper.L("Extras.Upscale"), hw.SetExtra(s => s.SetVideoUpscale(on, sharp)));
            timer.Tick += (_, _) => { timer.Stop(); Push(); };
            slider.ValueChanged += (_, args) =>
            {
                sharp = (int)Math.Round(args.NewValue);
                value.Text = sharp.ToString();
                timer.Stop();
                timer.Start();
            };
            var toggle = Ui.Toggle(on, v =>
            {
                on = v;
                slider.IsEnabled = v;
                Push();
            }, UiHelper.L("Extras.UpscaleTip"));
            card.Children.Add(Ui.Row(UiHelper.L("Extras.Upscale"), toggle, UiHelper.L("Extras.UpscaleTip")));
            card.Children.Add(Ui.Row(UiHelper.L("Extras.UpscaleSharpness"), Ui.Horizontal(8, slider, value)));
        }

        return Ui.Card(card);
    }
}
