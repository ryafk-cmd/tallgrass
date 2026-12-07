using Avalonia;
using Avalonia.Controls;

namespace Tallgrass.App;

/// <summary>V200-13 (Manager, item A): holds the console pills in the All games row. It asks for no width of its own (the row gives it
/// what is left); when the pills do not all fit there they fold away whole (the Filter panel has the same consoles), never onto a
/// second row and never with a pill cut at the edge. While a console other than All is chosen (<see cref="KeepOpen"/>) the pills
/// stay, clipped at the edge, so a chosen console is never hidden.</summary>
internal sealed class FoldingStrip : Decorator
{
    private double _natural;
    private double _height;
    private bool _keepOpen;

    public FoldingStrip() => ClipToBounds = true;

    /// <summary>True while the pills are folded away.</summary>
    internal bool Folded => Child is { IsVisible: false };

    /// <summary>Keeps the pills shown even when they do not fit (a console other than All is chosen).</summary>
    internal bool KeepOpen
    {
        get => _keepOpen;
        set
        {
            if (_keepOpen != value)
            {
                _keepOpen = value;
                Refold();
            }
        }
    }

    /// <summary>The pills changed: show them again so the next layout measures them.</summary>
    internal void Refold()
    {
        if (Child is { IsVisible: false } child)
        {
            child.IsVisible = true;
        }

        InvalidateMeasure();
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        if (Child is not { } child)
        {
            return default;
        }

        if (child.IsVisible)
        {
            child.Measure(Size.Infinity);
            _natural = child.DesiredSize.Width;
            _height = child.DesiredSize.Height;
        }

        return new Size(0, _height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        if (Child is not { } child)
        {
            return finalSize;
        }

        // Folding only flips the child's visibility; the width it is given never depends on it, so this settles in one more pass.
        var show = _keepOpen || _natural <= finalSize.Width;
        if (child.IsVisible != show)
        {
            child.IsVisible = show;
        }

        if (show)
        {
            child.Arrange(new Rect(0, 0, _natural, finalSize.Height));
        }

        return finalSize;
    }
}
