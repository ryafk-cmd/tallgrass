using Avalonia;
using Avalonia.Controls;

namespace Tallgrass.App;

/// <summary>V137-4: a WrapPanel that does not leave orphans. It wraps like a WrapPanel, but once it needs two or more rows it deals the children
/// out evenly across those rows (10 chips that wrap 8 + 2 sit 5 + 5). If an even row would not fit the width it keeps the plain greedy wrap.
/// Children keep their own size and margin; rows are left-aligned and as tall as their tallest child.</summary>
internal sealed class BalancedWrapPanel : Panel
{
    private readonly List<List<Control>> _rows = [];
    private readonly List<double> _rowHeights = [];

    protected override Size MeasureOverride(Size availableSize)
    {
        var limit = double.IsInfinity(availableSize.Width) ? double.PositiveInfinity : availableSize.Width;
        var kids = Children.Where(c => c.IsVisible).ToList();
        foreach (var kid in kids)
        {
            kid.Measure(new Size(limit, double.PositiveInfinity));
        }

        _rows.Clear();
        _rowHeights.Clear();
        var greedy = Deal(kids, limit, null);
        var rows = greedy;
        if (greedy.Count > 1)
        {
            var even = Deal(kids, limit, (int)Math.Ceiling(kids.Count / (double)greedy.Count));
            if (even.All(row => RowWidth(row) <= limit))
            {
                rows = even;
            }
        }

        var width = 0.0;
        var height = 0.0;
        foreach (var row in rows)
        {
            _rows.Add(row);
            var rowHeight = row.Max(c => c.DesiredSize.Height);
            _rowHeights.Add(rowHeight);
            width = Math.Max(width, RowWidth(row));
            height += rowHeight;
        }

        return new Size(width, height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var y = 0.0;
        for (var r = 0; r < _rows.Count; r++)
        {
            var x = 0.0;
            foreach (var kid in _rows[r])
            {
                kid.Arrange(new Rect(x, y, kid.DesiredSize.Width, _rowHeights[r]));
                x += kid.DesiredSize.Width;
            }

            y += _rowHeights[r];
        }

        return finalSize;
    }

    private static double RowWidth(List<Control> row) => row.Sum(c => c.DesiredSize.Width);

    /// <summary>Greedy rows when <paramref name="perRow"/> is null, else that many children per row.</summary>
    private static List<List<Control>> Deal(List<Control> kids, double limit, int? perRow)
    {
        var rows = new List<List<Control>>();
        var row = new List<Control>();
        var used = 0.0;
        foreach (var kid in kids)
        {
            var w = kid.DesiredSize.Width;
            var full = perRow is { } n ? row.Count >= n : row.Count > 0 && used + w > limit;
            if (full)
            {
                rows.Add(row);
                row = [];
                used = 0;
            }

            row.Add(kid);
            used += w;
        }

        if (row.Count > 0)
        {
            rows.Add(row);
        }

        return rows;
    }
}
