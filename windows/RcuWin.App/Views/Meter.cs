using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace RedControlUtility.Desktop.Views;

public sealed class Meter : Grid
{
    private readonly ColumnDefinition _filled = new(0, GridUnitType.Star);
    private readonly ColumnDefinition _empty = new(100, GridUnitType.Star);
    private double _value;

    public Meter()
    {
        Height = 4;
        ClipToBounds = true;
        HorizontalAlignment = HorizontalAlignment.Stretch;
        ColumnDefinitions.Add(_filled);
        ColumnDefinitions.Add(_empty);
        var track = new Border { Background = Skin.Border, CornerRadius = new CornerRadius(2) };
        SetColumnSpan(track, 2);
        Children.Add(track);
        Children.Add(new Border { Background = Skin.Accent, CornerRadius = new CornerRadius(2) });
    }

    public double Value
    {
        get => _value;
        set
        {
            _value = Math.Clamp(double.IsFinite(value) ? value : 0, 0, 100);
            _filled.Width = new GridLength(_value, GridUnitType.Star);
            _empty.Width = new GridLength(100 - _value, GridUnitType.Star);
        }
    }
}
