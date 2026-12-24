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
                var r = hw.SetExtra(s => s.SetPreset(id));
                Report(UiHelper.L("Extras.Preset"), r);
            };
            ready = true;
            card.Children.Add(Ui.Row(UiHelper.L("Extras.Preset"), combo, UiHelper.L("Extras.PresetTip")));
        }

        if (e.Sam)
        {
            var sam = Ui.Toggle(e.SamOn, on =>
            {
                var r = hw.SetSam(on);
                Report(UiHelper.L("Extras.Sam"), r);
                if (r.Succeeded()) MainWindow.Toast(UiHelper.L("Extras.RestartNeeded"));
            }, UiHelper.L("Extras.SamTip"));
            card.Children.Add(Ui.Row(UiHelper.L("Extras.Sam"), sam, UiHelper.L("Extras.SamTip")));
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
