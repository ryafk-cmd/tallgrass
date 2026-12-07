using Avalonia;
using Avalonia.Controls;

namespace Tallgrass.App;

/// <summary>V200-13: a one-line row that shows as many of its children, in order, as fit whole in the width it is given; the rest step
/// aside (never wrapped, never drawn past the edge). The Home hero's save facts use it, so they never run over the capture beside the
/// text column (found when the hero first led with a game that has a save).</summary>
internal sealed class FitRowPanel : Panel
{
    /// <summary>V200-19 LF5 R1: far under one device pixel (0.8 DIP at 125 %), far over a double's rounding error at these widths.</summary>
    private const double FloatNoise = 0.001;

    private readonly Dictionary<Control, Size> _natural = [];

    /// <summary>The gap between two shown children.</summary>
    public double Spacing { get; set; }

    /// <summary>V200-19 LF A2: the gap between two neighbours that both carry the class "tight" (the hero's party chips, which then
    /// step aside one by one, last first).</summary>
    public double TightSpacing { get; set; }

    private double GapBefore(int index) =>
        index > 0 && Children[index].Classes.Contains("tight") && Children[index - 1].Classes.Contains("tight") ? TightSpacing : Spacing;

    protected override Size MeasureOverride(Size availableSize)
    {
        double width = 0, height = 0;
        var shown = 0;
        var at = -1;
        foreach (var child in Children)
        {
            at++;
            if (child.IsVisible)
            {
                child.Measure(Size.Infinity);
                _natural[child] = child.DesiredSize;
            }

            if (!_natural.TryGetValue(child, out var size))
            {
                continue;
            }

            // every child counts, shown or not, so a row that steps one aside gets the room back when it grows
            height = Math.Max(height, size.Height);
            width += (shown++ > 0 ? GapBefore(at) : 0) + size.Width;
        }

        return new Size(Math.Min(width, availableSize.Width), height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        double x = 0;
        var room = true;
        var at = -1;
        foreach (var child in Children)
        {
            at++;
            if (!_natural.TryGetValue(child, out var size))
            {
                continue;
            }

            var left = x > 0 ? x + GapBefore(at) : 0;
            // V200-19 LF5 R1: "close" counts as fitting. At 125 % every width is a multiple of 0.8 DIP, which a double cannot hold, so the
            // width this row is given (rounded on its own) can be a hair under the sum of its parts: Diamond lost "· not played yet".
            room = room && left + size.Width <= finalSize.Width + FloatNoise;
            // Showing a child again re-measures it in the next pass; its width is cached meanwhile, so this settles at once.
            if (child.IsVisible != room)
            {
                child.IsVisible = room;
            }

            if (room)
            {
                child.Arrange(new Rect(left, (finalSize.Height - size.Height) / 2, size.Width, size.Height));
                x = left + size.Width;
            }
        }

        return finalSize;
    }
}
