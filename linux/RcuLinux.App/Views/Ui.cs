using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace RedControlUtility.Linux.App.Views;

public static class Ui
{
    public static TextBlock PageTitle(string text) => new() { Text = text, FontSize = 20, FontWeight = FontWeight.SemiBold, Foreground = Theme.Text, Margin = new Thickness(0, 0, 0, 8) };

    public static TextBlock Section(string text) => new() { Text = text, FontSize = 14, FontWeight = FontWeight.SemiBold, Foreground = Theme.Text };

    public static TextBlock Label(string text) => new() { Text = text, Foreground = Theme.Text, VerticalAlignment = VerticalAlignment.Center };

    public static TextBlock Muted(string text) => new() { Text = text, FontSize = 12, Foreground = Theme.Muted, TextWrapping = TextWrapping.Wrap };

    public static Border Card(Control child) => new()
    {
        Background = Theme.Panel,
        BorderBrush = Theme.Border,
        BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(8),
        Padding = new Thickness(12, 10),
        Child = child
    };

    public static StackPanel Stack(double spacing, params Control[] children)
    {
        var p = new StackPanel { Spacing = spacing };
        foreach (var c in children) p.Children.Add(c);
        return p;
    }

    public static StackPanel Horizontal(double spacing, params Control[] children)
    {
        var p = new StackPanel { Orientation = Orientation.Horizontal, Spacing = spacing };
        foreach (var c in children) p.Children.Add(c);
        return p;
    }

    public static WrapPanel Wrap(params Control[] children)
    {
        var p = new WrapPanel();
        foreach (var c in children)
        {
            c.Margin = new Thickness(0, 0, 8, 8);
            p.Children.Add(c);
        }

        return p;
    }

    public static Button Button(string text, Action click, bool accent = false, string? tip = null)
    {
        var b = new Button { Content = text };
        if (accent)
        {
            b.Background = Theme.Accent;
            b.Foreground = Brushes.White;
        }

        b.Click += (_, _) => click();
        if (tip != null) ToolTip.SetTip(b, tip);
        return b;
    }

    public static Control Row(string label, Control input, string? tip = null, double labelWidth = 220)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions { new ColumnDefinition(labelWidth, GridUnitType.Pixel), new ColumnDefinition(1, GridUnitType.Star) } };
        var text = Label(label);
        text.TextWrapping = TextWrapping.Wrap;
        input.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(input, 1);
        grid.Children.Add(text);
        grid.Children.Add(input);
        if (tip != null) ToolTip.SetTip(grid, tip);
        return grid;
    }

    public static Border Banner(string text, bool error = false)
    {
        var brush = error ? new SolidColorBrush(Color.Parse("#E5252A")) : Theme.Accent;
        return new Border
        {
            Background = Theme.Panel,
            BorderBrush = brush,
            BorderThickness = new Thickness(2),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(12, 8),
            Child = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, Foreground = Theme.Text }
        };
    }

    public static ToggleSwitch Toggle(bool value, Action<bool> changed, string? tip = null)
    {
        var t = new ToggleSwitch { IsChecked = value, OnContent = UiHelper.L("Common.On"), OffContent = UiHelper.L("Common.Off") };
        t.IsCheckedChanged += (_, _) => changed(t.IsChecked == true);
        if (tip != null) ToolTip.SetTip(t, tip);
        return t;
    }

    public static ComboBox Combo(IEnumerable<string> items, int selected, Action<int> changed, double width = 260)
    {
        var c = new ComboBox { ItemsSource = items.ToList(), SelectedIndex = selected, Width = width };
        c.SelectionChanged += (_, _) => { if (c.SelectedIndex >= 0) changed(c.SelectedIndex); };
        return c;
    }
}

public abstract class PageBase
{
    public abstract Control Build();

    public virtual void Stop() { }
}
