using Avalonia;
using Avalonia.Controls;

namespace Tallgrass.App;

/// <summary>V150-5: a field row that wraps like <see cref="Ui.FieldRow"/>, but its last child stretches to the end of its line, so a
/// row of pickers ends flush with the card edge (the Event gallery Filter stopped 90 px short). Children are 16 apart, lines 8 apart.</summary>
internal sealed class FillWrapPanel : Panel
{
    private const double ItemSpacing = 16;
    private const double LineSpacing = 8;

    protected override Size MeasureOverride(Size availableSize)
    {
        var kids = Children.Where(c => c.IsVisible).ToList();
        if (kids.Count == 0)
        {
            return default;
        }

        foreach (var kid in kids)
        {
            kid.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        }

        var rows = Lay(kids, availableSize.Width);
        var width = double.IsInfinity(availableSize.Width) ? rows.Max(r => r.Right) : availableSize.Width;
        return new Size(width, rows[^1].Y + rows[^1].Height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var kids = Children.Where(c => c.IsVisible).ToList();
        foreach (var (kid, x, y, height) in Lay(kids, finalSize.Width).SelectMany(r => r.Kids))
        {
            // A child wider than the row shrinks to what is left of it instead of overflowing.
            var left = Math.Max(0, finalSize.Width - x);
            var width = ReferenceEquals(kid, kids[^1]) ? left : Math.Min(kid.DesiredSize.Width, left);
            kid.Arrange(new Rect(x, y, width, height));
        }

        return finalSize;
    }

    private sealed record Row(double Y, double Height, double Right, List<(Control Kid, double X, double Y, double Height)> Kids);

    /// <summary>Greedy lines at the children's desired widths.</summary>
    private static List<Row> Lay(List<Control> kids, double limit)
    {
        var rows = new List<Row>();
        var line = new List<Control>();
        var y = 0.0;
        void Close()
        {
            var height = line.Max(c => c.DesiredSize.Height);
            var placed = new List<(Control, double, double, double)>();
            var x = 0.0;
            foreach (var kid in line)
            {
                placed.Add((kid, x, y, height));
                x += kid.DesiredSize.Width + ItemSpacing;
            }

            rows.Add(new Row(y, height, x - ItemSpacing, placed));
            y += height + LineSpacing;
            line = [];
        }

        var used = 0.0;
        foreach (var kid in kids)
        {
            var w = kid.DesiredSize.Width;
            if (line.Count > 0 && used + ItemSpacing + w > limit)
            {
                Close();
                used = 0;
            }

            used = line.Count == 0 ? w : used + ItemSpacing + w;
            line.Add(kid);
        }

        if (line.Count > 0)
        {
            Close();
        }

        return rows;
    }
}
