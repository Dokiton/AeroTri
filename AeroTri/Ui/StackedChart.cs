using System.Windows;
using System.Windows.Controls;
using System.Windows.Shapes;
using AeroTri.Core;

namespace AeroTri.Ui;

internal sealed record ChartSeries(string Name, string Brush, double[] Values);

/// <summary>Столбчатая диаграмма с накоплением (значения в часах), перерисовывается по ширине.</summary>
internal static class StackedChart
{
    public static FrameworkElement Build(IReadOnlyList<string> labels, IReadOnlyList<ChartSeries> series)
    {
        var canvas = new Canvas { Height = 230, ClipToBounds = true };
        canvas.SizeChanged += (_, e) => { if (e.WidthChanged) Draw(canvas, labels, series); };

        var legend = new WrapPanel();
        foreach (var s in series)
            legend.Children.Add(U.Row(6,
                new Border { Width = 10, Height = 10, CornerRadius = new CornerRadius(3), VerticalAlignment = VerticalAlignment.Center }.Res(Border.BackgroundProperty, s.Brush),
                U.Muted(s.Name, 12)).Margin(0, 0, 14, 4));

        return U.Stack(8, canvas, legend);
    }

    private static double NiceMax(double v)
    {
        var p = Math.Pow(10, Math.Floor(Math.Log10(v)));
        var f = v / p;
        return (f <= 1 ? 1 : f <= 2 ? 2 : f <= 5 ? 5 : 10) * p;
    }

    private static void Draw(Canvas canvas, IReadOnlyList<string> labels, IReadOnlyList<ChartSeries> series)
    {
        canvas.Children.Clear();
        const double left = 30, right = 4, top = 20, bottom = 24;
        var width = canvas.ActualWidth - left - right;
        var height = canvas.Height - top - bottom;
        if (width <= 0 || labels.Count == 0) return;

        var totals = Enumerable.Range(0, labels.Count).Select(i => series.Sum(s => s.Values[i])).ToArray();
        var max = NiceMax(Math.Max(totals.Max(), 0.5));

        for (var i = 0; i <= 4; i++)
        {
            var value = max / 4 * i;
            var y = top + height - value / max * height;
            Place(new Rectangle { Width = width, Height = 1 }.Res(Shape.FillProperty, "Line"), left, y);
            Place(Label(value.ToString("0.#"), left - 6, TextAlignment.Right), 0, y - 8);
        }

        var slot = width / labels.Count;
        var barWidth = Math.Min(40, slot * 0.62);
        for (var i = 0; i < labels.Count; i++)
        {
            var x = left + slot * i + (slot - barWidth) / 2;
            var y = top + height;
            foreach (var s in series)
            {
                var v = s.Values[i];
                if (v <= 0) continue;
                var h = v / max * height;
                y -= h;
                var rect = new Rectangle
                {
                    Width = barWidth, Height = Math.Max(h - 1, 0.5), RadiusX = 2, RadiusY = 2,
                    ToolTip = $"{labels[i]} · {s.Name}: {Engine.Decimal1(v)} ч",
                }.Res(Shape.FillProperty, s.Brush);
                Place(rect, x, y);
            }
            if (totals[i] > 0)
                Place(Label(Engine.Decimal1(totals[i]), slot, TextAlignment.Center, "Text"), left + slot * i, y - 17);
            Place(Label(labels[i], slot, TextAlignment.Center), left + slot * i, canvas.Height - bottom + 4);
        }

        void Place(UIElement element, double x, double y)
        {
            Canvas.SetLeft(element, x);
            Canvas.SetTop(element, y);
            canvas.Children.Add(element);
        }
    }

    private static TextBlock Label(string text, double width, TextAlignment align, string brush = "Muted")
    {
        var block = U.Text(text, 11, brush);
        block.Width = width;
        block.TextAlignment = align;
        block.TextWrapping = TextWrapping.NoWrap;
        return block;
    }
}
