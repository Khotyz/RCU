using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using RedControlUtility.Services;

namespace RedControlUtility.Desktop.Views;

public sealed class HotkeyPicker : StackPanel
{
    private readonly Button _button = new() { Width = 170, HorizontalContentAlignment = HorizontalAlignment.Center };
    private readonly Button _suggest = new();
    private bool _capturing;

    public uint Mods { get; private set; }
    public uint Key { get; private set; }
    public event Action? Changed;

    public new bool IsEnabled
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
        var menu = new ContextMenu();
        var items = new List<Control>();
        string? group = null;
        foreach (var (g, m, k) in HotkeyService.Suggestions)
        {
            if (g != group)
            {
                if (group != null) items.Add(new Separator());
                items.Add(new MenuItem { Header = g == "ref" ? UiHelper.L("Hotkey.GroupRef") : UiHelper.L("Hotkey.GroupOther"), IsEnabled = false });
                group = g;
            }

            var item = new MenuItem { Header = HotkeyService.Format(m, k) };
            uint mm = m, kk = k;
            item.Click += (_, _) => Apply(mm, kk);
            items.Add(item);
        }

        menu.ItemsSource = items;
        _suggest.ContextMenu = menu;
        _suggest.Click += (_, _) => menu.Open(_suggest);
        Children.Add(_button);
        Children.Add(_suggest);

        _button.Click += (_, _) => BeginCapture();
        _button.AddHandler(KeyDownEvent, OnKeyDown, Avalonia.Interactivity.RoutingStrategies.Tunnel);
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

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (!_capturing) return;
        e.Handled = true;
        if (e.Key == Avalonia.Input.Key.Escape)
        {
            EndCapture();
            return;
        }

        if (e.Key is Avalonia.Input.Key.LeftCtrl or Avalonia.Input.Key.RightCtrl or Avalonia.Input.Key.LeftAlt or Avalonia.Input.Key.RightAlt or Avalonia.Input.Key.LeftShift or Avalonia.Input.Key.RightShift or Avalonia.Input.Key.LWin or Avalonia.Input.Key.RWin) return;
        if (e.KeyModifiers.HasFlag(KeyModifiers.Meta)) return;
        uint vk = (uint)Avalonia.Win32.Input.KeyInterop.VirtualKeyFromKey(e.Key);
        if (!HotkeyService.IsAllowedKey(vk)) return;
        uint mods = 0;
        if (e.KeyModifiers.HasFlag(KeyModifiers.Control)) mods |= HotkeyService.ModCtrl;
        if (e.KeyModifiers.HasFlag(KeyModifiers.Alt)) mods |= HotkeyService.ModAlt;
        if (e.KeyModifiers.HasFlag(KeyModifiers.Shift)) mods |= HotkeyService.ModShift;
        _capturing = false;
        Apply(mods, vk);
    }
}
