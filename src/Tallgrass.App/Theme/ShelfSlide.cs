using Avalonia;
using Avalonia.Animation;
using Avalonia.Controls;
using Avalonia.Media;

namespace Tallgrass.App.Theme;

/// <summary>V200-18 (look rule 13, plans/V200-18-plan.md B4): the Big Picture shelf's slide. The row's render transform eases to its new
/// offset over the TgMotionFast token (150 ms, so Reduce motion makes it zero) with a decelerate curve, so a D-pad move glides instead
/// of jumping. The caller sets none when motion is off.</summary>
internal static class ShelfSlide
{
    internal static Transitions Transitions(Control row)
    {
        var slide = new TransformOperationsTransition { Property = Visual.RenderTransformProperty, Easing = HeroFlight.Decelerate(row) };
        slide.Bind(TransformOperationsTransition.DurationProperty,
            row.GetResourceObservable("TgMotionFast", value => value is TimeSpan span ? span : TimeSpan.Zero));
        return [slide];
    }

    /// <summary>V200-19 C1 (look rule 12): the Big Picture row's right edge, an opacity mask over a row host <paramref name="width"/> wide.
    /// Fully drawn up to <paramref name="opaqueTo"/> (the gap after the last whole cover), then a "more" peek: 45 % at
    /// <paramref name="peekFrom"/> (the next cover's left edge) fading to nothing at the screen edge, so no cover reads as hard-cut.
    /// V200-19 LF D7: in the host's own pixels (Absolute), not Relative: a relative mask spans the drawn content, which moves with the
    /// row's slide, so on the GBA row (slid one tile) the fade landed on Sapphire, the last whole cover, at x 1300 to 1400.</summary>
    internal static LinearGradientBrush EdgeFade(double width, double opaqueTo, double peekFrom) => new()
    {
        StartPoint = new RelativePoint(0, 0, RelativeUnit.Absolute),
        EndPoint = new RelativePoint(width, 0, RelativeUnit.Absolute),
        GradientStops =
        [
            new GradientStop(Color.FromArgb(0xFF, 0, 0, 0), 0),
            new GradientStop(Color.FromArgb(0xFF, 0, 0, 0), opaqueTo / width),
            new GradientStop(Color.FromArgb(PeekAlpha, 0, 0, 0), peekFrom / width),
            new GradientStop(Color.FromArgb(0, 0, 0, 0), 1),
        ],
    };

    /// <summary>The peek's opacity at its left edge (45 %).</summary>
    private const byte PeekAlpha = 0x73;
}
