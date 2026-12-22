using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace RedControlUtility.Desktop.Views;

public sealed class ValueEditor : StackPanel
{
    private readonly Slider _slider = new() { Width = 200, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _label = new() { MinWidth = 64, VerticalAlignment = VerticalAlignment.Center, FontWeight = FontWeight.SemiBold, Foreground = Skin.Text };
    private readonly Button _presets = new() { Width = 28, Height = 28, Padding = new Thickness(0), VerticalAlignment = VerticalAlignment.Center, IsVisible = false, Content = "\u25BE" };
    private readonly MenuFlyout _menu = new();
    private string _unit = string.Empty;
    private int _suppress;

    public event Action? ValueChanged;

    public Func<int, string>? Format { get; set; }

    public ValueEditor()
    {
        Orientation = Orientation.Horizontal;
        Spacing = 8;
        Children.Add(_slider);
        Children.Add(_label);
        Children.Add(_presets);
        _presets.Flyout = _menu;
        _slider.ValueChanged += (_, _) =>
        {
            UpdateLabel();
            if (_suppress == 0) ValueChanged?.Invoke();
        };
    }

    public int Value => (int)Math.Round(_slider.Value);

    public void Configure(int min, int max, int step, string unit, IEnumerable<int>? presets = null)
    {
        if (max <= min) max = min + 1;
        _unit = unit;
        _suppress++;
        try
        {
            _slider.Minimum = min;
            _slider.Maximum = max;
            _slider.TickFrequency = Math.Max(1, step);
            _slider.IsSnapToTickEnabled = true;
        }
        finally
        {
            _suppress--;
        }

        _menu.Items.Clear();
        if (presets != null)
        {
            foreach (int p in presets.Where(p => p >= min && p <= max))
            {
                int value = p;
                var item = new MenuItem { Header = Format?.Invoke(p) ?? $"{p} {_unit}".Trim() };
                item.Click += (_, _) => _slider.Value = value;
                _menu.Items.Add(item);
            }
        }

        _presets.IsVisible = _menu.Items.Count > 0;
        UpdateLabel();
    }

    public void SetValue(int value)
    {
        _suppress++;
        try
        {
            _slider.Value = Math.Clamp(value, _slider.Minimum, _slider.Maximum);
        }
        finally
        {
            _suppress--;
        }

        UpdateLabel();
    }

    private void UpdateLabel()
    {
        int v = Value;
        _label.Text = Format?.Invoke(v) ?? $"{v} {_unit}".Trim();
    }
}
