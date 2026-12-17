using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Media;
using AeroTri.Core;

namespace AeroTri.Ui;

/// <summary>Короткие фабрики элементов интерфейса.</summary>
internal static class U
{
    public static T Res<T>(this T element, DependencyProperty property, string key) where T : FrameworkElement
    {
        element.SetResourceReference(property, key);
        return element;
    }

    public static T Margin<T>(this T element, double left, double top = 0, double right = 0, double bottom = 0) where T : FrameworkElement
    {
        element.Margin = new Thickness(left, top, right, bottom);
        return element;
    }

    public static TextBlock Text(string text, double size = 14, string brush = "Text", bool bold = false) =>
        new TextBlock
        {
            Text = text, FontSize = size, TextWrapping = TextWrapping.Wrap,
            FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal,
        }.Res(TextBlock.ForegroundProperty, brush);

    public static TextBlock Muted(string text, double size = 13) => Text(text, size, "Muted");
    public static TextBlock H1(string text) => Text(text, 26, bold: true);
    public static TextBlock H2(string text) => Text(text, 19, bold: true);
    public static TextBlock H3(string text) => Text(text, 15, bold: true);

    /// <summary>Текст с выделением **жирным**.</summary>
    public static TextBlock Rich(string text, double size = 14, string brush = "Text")
    {
        var block = new TextBlock { FontSize = size, TextWrapping = TextWrapping.Wrap }.Res(TextBlock.ForegroundProperty, brush);
        var parts = text.Split("**");
        for (var i = 0; i < parts.Length; i++)
        {
            if (parts[i].Length == 0) continue;
            block.Inlines.Add(new Run(parts[i]) { FontWeight = i % 2 == 1 ? FontWeights.Bold : FontWeights.Normal });
        }
        return block;
    }

    public static Border Box(UIElement child, string background = "Surface2", double padding = 12, double radius = 12) =>
        new Border { Child = child, Padding = new Thickness(padding), CornerRadius = new CornerRadius(radius) }
            .Res(Border.BackgroundProperty, background);

    public static Border Card(UIElement child)
    {
        var card = new Border { Child = child, Padding = new Thickness(18), CornerRadius = new CornerRadius(14), BorderThickness = new Thickness(1) };
        return card.Res(Border.BackgroundProperty, "Surface").Res(Border.BorderBrushProperty, "Line");
    }

    private static T Fill<T>(T panel, double gap, bool horizontal, IEnumerable<UIElement?> children) where T : Panel
    {
        var list = children.OfType<UIElement>().ToList();
        for (var i = 0; i < list.Count; i++)
        {
            if (list[i] is FrameworkElement fe && i < list.Count - 1)
            {
                var m = fe.Margin;
                fe.Margin = horizontal ? new Thickness(m.Left, m.Top, m.Right + gap, m.Bottom) : new Thickness(m.Left, m.Top, m.Right, m.Bottom + gap);
            }
            panel.Children.Add(list[i]);
        }
        return panel;
    }

    public static StackPanel Stack(double gap, params UIElement?[] children) => Fill(new StackPanel(), gap, false, children);

    public static StackPanel Row(double gap, params UIElement?[] children) =>
        Fill(new StackPanel { Orientation = Orientation.Horizontal }, gap, true, children);

    public static WrapPanel Wrap(double gap, params UIElement?[] children)
    {
        var panel = new WrapPanel();
        foreach (var child in children.OfType<FrameworkElement>())
        {
            child.Margin = new Thickness(0, 0, gap, gap);
            panel.Children.Add(child);
        }
        return panel;
    }

    /// <summary>Колонки с заданными ширинами (например, "*", "2*", "auto", "96").</summary>
    public static Grid Columns(double gap, params (string Width, UIElement Element)[] columns)
    {
        var grid = new Grid();
        var converter = new GridLengthConverter();
        for (var i = 0; i < columns.Length; i++)
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = (GridLength)converter.ConvertFromInvariantString(columns[i].Width)! });
            var element = columns[i].Element;
            if (element is FrameworkElement fe && i < columns.Length - 1)
                fe.Margin = new Thickness(fe.Margin.Left, fe.Margin.Top, fe.Margin.Right + gap, fe.Margin.Bottom);
            Grid.SetColumn(element, i);
            grid.Children.Add(element);
        }
        return grid;
    }

    public static Grid Even(double gap, params UIElement[] children) => Columns(gap, children.Select(c => ("*", c)).ToArray());

    public static Button Button(string text, Action click, bool primary = false, bool small = false)
    {
        var button = new Button { Content = text }.Res(FrameworkElement.StyleProperty, primary ? "PrimaryButton" : "AppButton");
        if (small)
        {
            button.Padding = new Thickness(10, 4, 10, 4);
            button.FontSize = 12.5;
        }
        button.Click += (_, _) => click();
        return button;
    }

    public static Button Link(string text, Action click)
    {
        var button = new Button { Content = text }.Res(FrameworkElement.StyleProperty, "LinkButton");
        button.Click += (_, _) => click();
        return button;
    }

    public static ToggleButton Chip(string text, bool isChecked, Action<ToggleButton>? click = null)
    {
        var chip = new ToggleButton { Content = text, IsChecked = isChecked }.Res(FrameworkElement.StyleProperty, "Chip");
        if (click is not null) chip.Click += (_, _) => click(chip);
        return chip;
    }

    public static ComboBox Combo(IEnumerable<(string Key, string Name)> items, string selected)
    {
        var combo = new ComboBox { MinHeight = 34 };
        foreach (var (key, name) in items)
        {
            var item = new ComboBoxItem { Content = name, Tag = key };
            combo.Items.Add(item);
            if (key == selected) combo.SelectedItem = item;
        }
        if (combo.SelectedIndex < 0 && combo.Items.Count > 0) combo.SelectedIndex = 0;
        return combo;
    }

    public static string Value(this ComboBox combo) => (string)((ComboBoxItem)combo.SelectedItem).Tag;

    public static TextBox Input(string value, string? hint = null)
    {
        var box = new TextBox { Text = value, MinHeight = 34 };
        if (hint is not null) box.ToolTip = hint;
        return box;
    }

    public static StackPanel Field(string label, UIElement input, string? hint = null) =>
        Stack(4, Muted(label, 12.5), input, hint is null ? null : Muted(hint, 11.5));

    public static Border ZoneChip(int z, bool withName = true)
    {
        var text = new TextBlock
        {
            Text = withName ? $"Z{z} {Engine.ZoneName(z)}" : $"Z{z}",
            FontSize = 12, FontWeight = FontWeights.SemiBold,
            Foreground = z == 5 ? Brushes.White : new SolidColorBrush(Color.FromRgb(0x11, 0x11, 0x11)),
        };
        return new Border
        {
            Child = text, CornerRadius = new CornerRadius(10), Padding = new Thickness(9, 2, 9, 3),
            VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left,
            ToolTip = Engine.ZoneRpe(z),
        }.Res(Border.BackgroundProperty, "Z" + z);
    }

    /// <summary>Метрика вида «ЧСС 134–147».</summary>
    public static Border Metric(string label, string value, string? tooltip = null)
    {
        var row = Row(6, Muted(label, 11.5), Text(value, 13, bold: true));
        var border = new Border
        {
            Child = row, CornerRadius = new CornerRadius(8), Padding = new Thickness(9, 2, 9, 3),
            BorderThickness = new Thickness(1), VerticalAlignment = VerticalAlignment.Center, ToolTip = tooltip,
        };
        return border.Res(Border.BackgroundProperty, "Surface").Res(Border.BorderBrushProperty, "Line");
    }

    public static Border Badge(string text, string brush = "Muted") =>
        new Border
        {
            Child = Text(text, 12, brush), CornerRadius = new CornerRadius(10), Padding = new Thickness(10, 2, 10, 3),
            BorderThickness = new Thickness(1), VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left,
        }.Res(Border.BorderBrushProperty, brush == "Muted" ? "Line" : brush).Res(Border.BackgroundProperty, "Surface2");

    public static Grid ProgressBar(double percent)
    {
        var grid = new Grid { Height = 8 };
        var track = new Border { CornerRadius = new CornerRadius(4) }.Res(Border.BackgroundProperty, "Surface2");
        var p = Math.Clamp(percent, 0, 100);
        var fill = new Grid();
        fill.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(p, GridUnitType.Star) });
        fill.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(100 - p, GridUnitType.Star) });
        if (p > 0) fill.Children.Add(new Border { CornerRadius = new CornerRadius(4) }.Res(Border.BackgroundProperty, "Accent"));
        grid.Children.Add(track);
        grid.Children.Add(fill);
        return grid;
    }
}
