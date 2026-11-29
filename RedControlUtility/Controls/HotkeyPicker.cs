using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using RedControlUtility.Services;
using Windows.System;
using Windows.UI.Core;

namespace RedControlUtility.Controls;

public sealed class HotkeyPicker : StackPanel
{
    private readonly Button _button = new() { Width = 170, HorizontalContentAlignment = HorizontalAlignment.Center };
    private readonly DropDownButton _suggest = new();
    private bool _capturing;

    public uint Mods { get; private set; }
    public uint Key { get; private set; }
    public event Action? Changed;

    public bool IsEnabled
    {
        get => _button.IsEnabled;
        set
        {
            _button.IsEnabled = value;
            _suggest.IsEnabled = value;
        }
    }

    public HotkeyPicker()
    {
        Orientation = Orientation.Horizontal;
        Spacing = 8;
        _suggest.Content = UiHelper.L("Hotkey.Suggestions");
        var menu = new MenuFlyout();
        string? group = null;
        foreach (var (g, m, k) in HotkeyService.Suggestions)
        {
            if (g != group)
            {
                if (group != null) menu.Items.Add(new MenuFlyoutSeparator());
                menu.Items.Add(new MenuFlyoutItem { Text = g == "ref" ? UiHelper.L("Hotkey.GroupRef") : UiHelper.L("Hotkey.GroupOther"), IsEnabled = false });
                group = g;
            }

            var item = new MenuFlyoutItem { Text = HotkeyService.Format(m, k) };
            uint mm = m, kk = k;
            item.Click += (_, _) => Apply(mm, kk);
            menu.Items.Add(item);
        }

        _suggest.Flyout = menu;
        Children.Add(_button);
        Children.Add(_suggest);

        _button.Click += (_, _) => BeginCapture();
        _button.PreviewKeyDown += OnPreviewKeyDown;
        _button.LostFocus += (_, _) => EndCapture();
    }

    public void Set(uint mods, uint key)
    {
        Mods = mods;
        Key = key;
        _capturing = false;
        Refresh();
    }

    private void Apply(uint mods, uint key)
    {
        Set(mods, key);
        Changed?.Invoke();
    }

    private void Refresh() => _button.Content = _capturing ? UiHelper.L("Hotkey.Press") : HotkeyService.Format(Mods, Key);

    private void BeginCapture()
    {
        _capturing = true;
        Refresh();
    }

    private void EndCapture()
    {
        if (!_capturing) return;
        _capturing = false;
        Refresh();
    }

    private static bool Down(VirtualKey k) => InputKeyboardSource.GetKeyStateForCurrentThread(k).HasFlag(CoreVirtualKeyStates.Down);

    private void OnPreviewKeyDown(object sender, Microsoft.UI.Xaml.Input.KeyRoutedEventArgs e)
    {
        if (!_capturing) return;
        e.Handled = true;
        uint vk = (uint)e.Key;
        if (vk == 0x1B)
        {
            EndCapture();
            return;
        }

        if (vk is 0x10 or 0x11 or 0x12 or 0x5B or 0x5C or >= 0xA0 and <= 0xA5) return;
        if (Down(VirtualKey.LeftWindows) || Down(VirtualKey.RightWindows)) return;
        if (!HotkeyService.IsAllowedKey(vk)) return;

        uint mods = 0;
        if (Down(VirtualKey.Control)) mods |= HotkeyService.ModCtrl;
        if (Down(VirtualKey.Menu)) mods |= HotkeyService.ModAlt;
        if (Down(VirtualKey.Shift)) mods |= HotkeyService.ModShift;
        _capturing = false;
        Apply(mods, vk);
    }
}
