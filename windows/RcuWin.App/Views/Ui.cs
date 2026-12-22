using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace RedControlUtility.Desktop.Views;

public static class Ui
{
    public static TextBlock PageTitle(string text) => new() { Text = text, FontSize = 20, FontWeight = FontWeight.SemiBold, Foreground = Skin.Text, Margin = new Thickness(0, 0, 0, 8) };

    public static TextBlock Section(string text) => new() { Text = text, FontSize = 14, FontWeight = FontWeight.SemiBold, Foreground = Skin.Text };

    public static TextBlock Label(string text) => new() { Text = text, Foreground = Skin.Text, VerticalAlignment = VerticalAlignment.Center };

    public static TextBlock Muted(string text) => new() { Text = text, FontSize = 12, Foreground = Skin.Muted, TextWrapping = TextWrapping.Wrap };

    public static Border Card(Control child) => new()
    {
        Background = Skin.Panel,
        BorderBrush = Skin.Border,
        BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(8),
        Padding = new Thickness(12, 10),
        Child = child
    };

    public static StackPanel Stack(double spacing, params Control[] children)
    {
        var p = new VStack { Spacing = spacing };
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
            b.Background = Skin.Accent;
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
        text.Margin = new Thickness(0, 2, 12, 2);
        text.VerticalAlignment = VerticalAlignment.Center;
        input.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(input, 1);
        grid.Children.Add(text);
        grid.Children.Add(input);
        if (tip != null) ToolTip.SetTip(grid, tip);
        return grid;
    }

    public static Border Banner(string text, bool error = false)
    {
        var brush = error ? new SolidColorBrush(Color.Parse("#E5252A")) : Skin.Accent;
        return new Border
        {
            Background = Skin.Panel,
            BorderBrush = brush,
            BorderThickness = new Thickness(2),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(12, 8),
            Child = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, Foreground = Skin.Text }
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

    public virtual Control? Footer => null;

    public virtual void Stop() { }
}

public sealed class VStack : StackPanel
{
    protected override Size MeasureOverride(Size availableSize)
    {
        double width = 0, height = 0;
        bool first = true;
        foreach (var child in Children)
        {
            if (!child.IsVisible) continue;
            child.Measure(new Size(availableSize.Width, double.PositiveInfinity));
            if (!first) height += Spacing;
            first = false;
            height += child.DesiredSize.Height;
            width = Math.Max(width, child.DesiredSize.Width);
        }

        if (!double.IsInfinity(availableSize.Width)) width = Math.Min(width, availableSize.Width);
        return new Size(width, height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        double y = 0;
        bool first = true;
        foreach (var child in Children)
        {
            if (!child.IsVisible) continue;
            if (!first) y += Spacing;
            first = false;
            child.Arrange(new Rect(0, y, finalSize.Width, child.DesiredSize.Height));
            y += child.DesiredSize.Height;
        }

        return new Size(finalSize.Width, y);
    }
}
