namespace Tallgrass.Core;

/// <summary>How to arrange two emulated screens (DS: 256x192 each; 3DS: 400x240 top / 320x240 bottom) in
/// one player window (task 2.3; the brief's "Stacked, side-by-side, large-top or swap for DS and 3DS").
/// </summary>
public enum DualScreenLayout
{
    /// <summary>Screen 1 above screen 2, one shared integer scale, each centered horizontally.</summary>
    Vertical,

    /// <summary>Screen 1 left of screen 2, one shared integer scale, each centered vertically.</summary>
    SideBySide,

    /// <summary>Only one screen shown at a time (the brief's "swap"), full-window integer scaling — exactly
    /// <see cref="IntegerScaling"/>'s single-screen behavior.</summary>
    Swap,

    /// <summary>One screen fills the window (the brief's "large-top"), the other sits smaller in the
    /// bottom-right corner.</summary>
    Hybrid,
}

/// <summary>The whole layout's rotation (0/90/180/270) — one shared setting for both screens, the same
/// convention melonDS uses, not a per-screen setting. Applied before layout math: a rotated screen's
/// footprint swaps width and height.</summary>
public enum ScreenRotation
{
    None = 0,
    Clockwise90 = 90,
    UpsideDown = 180,
    CounterClockwise90 = 270,
}

/// <summary>Where one screen lands in window pixels: integer scale, top-left corner, size, and whether it's
/// drawn rotated (the renderer/blit step — not built yet — uses this to know whether to swap source
/// width/height when copying pixels).</summary>
public readonly record struct ScreenPlacement(int Scale, int X, int Y, int Width, int Height, bool Rotated);

/// <summary>Screen 1/2's placement, or null for whichever screen <see cref="DualScreenLayout.Swap"/> isn't
/// currently showing. Vertical/SideBySide/Hybrid always populate both.</summary>
public readonly record struct DualScreenPlacement(ScreenPlacement? Screen1, ScreenPlacement? Screen2);

public static class DualScreenLayoutEngine
{
    public const int DefaultGap = 8;

    /// <summary>Hybrid's secondary screen is sized to fit within roughly a third of the window in each
    /// dimension, then pinned to the bottom-right corner (a fixed fraction, not window-size-dependent
    /// beyond that — Citra's "Large Screen" layout follows the same shape).</summary>
    private const int HybridSecondaryDivisor = 3;

    public static DualScreenPlacement Compute(
        int screen1Width, int screen1Height,
        int screen2Width, int screen2Height,
        int windowWidth, int windowHeight,
        DualScreenLayout layout,
        ScreenRotation rotation = ScreenRotation.None,
        int gap = DefaultGap,
        int activeScreen = 1)
    {
        if (screen1Width <= 0 || screen1Height <= 0 || screen2Width <= 0 || screen2Height <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(screen1Width), "screen dimensions must be positive");
        }

        if (windowWidth <= 0 || windowHeight <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(windowWidth), "window dimensions must be positive");
        }

        if (gap < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(gap), "gap must not be negative");
        }

        if (activeScreen is not (1 or 2))
        {
            throw new ArgumentOutOfRangeException(nameof(activeScreen), "activeScreen must be 1 or 2");
        }

        var rotated = rotation != ScreenRotation.None;
        // Only a quarter-turn swaps the footprint's width/height; 180 degrees leaves it the same shape
        // (the content is upside down, not on its side).
        var swapsDimensions = rotation is ScreenRotation.Clockwise90 or ScreenRotation.CounterClockwise90;
        var (w1, h1) = swapsDimensions ? (screen1Height, screen1Width) : (screen1Width, screen1Height);
        var (w2, h2) = swapsDimensions ? (screen2Height, screen2Width) : (screen2Width, screen2Height);

        return layout switch
        {
            DualScreenLayout.Vertical => Vertical(w1, h1, w2, h2, windowWidth, windowHeight, gap, rotated),
            DualScreenLayout.SideBySide => SideBySide(w1, h1, w2, h2, windowWidth, windowHeight, gap, rotated),
            DualScreenLayout.Swap => Swap(w1, h1, w2, h2, windowWidth, windowHeight, activeScreen, rotated),
            DualScreenLayout.Hybrid => Hybrid(w1, h1, w2, h2, windowWidth, windowHeight, gap, activeScreen, rotated),
            _ => throw new ArgumentOutOfRangeException(nameof(layout)),
        };
    }

    private static DualScreenPlacement Vertical(int w1, int h1, int w2, int h2, int windowWidth, int windowHeight, int gap, bool rotated)
    {
        var scale = Math.Max(1, Math.Min(windowWidth / Math.Max(w1, w2), (windowHeight - gap) / (h1 + h2)));
        var combinedWidth = Math.Max(w1, w2) * scale;
        var totalHeight = (h1 * scale) + gap + (h2 * scale);
        var offsetX = (windowWidth - combinedWidth) / 2;
        var offsetY = (windowHeight - totalHeight) / 2;

        var screen1 = new ScreenPlacement(scale, offsetX + ((combinedWidth - (w1 * scale)) / 2), offsetY, w1 * scale, h1 * scale, rotated);
        var screen2 = new ScreenPlacement(scale, offsetX + ((combinedWidth - (w2 * scale)) / 2), offsetY + (h1 * scale) + gap, w2 * scale, h2 * scale, rotated);
        return new DualScreenPlacement(screen1, screen2);
    }

    private static DualScreenPlacement SideBySide(int w1, int h1, int w2, int h2, int windowWidth, int windowHeight, int gap, bool rotated)
    {
        var scale = Math.Max(1, Math.Min((windowWidth - gap) / (w1 + w2), windowHeight / Math.Max(h1, h2)));
        var totalWidth = (w1 * scale) + gap + (w2 * scale);
        var combinedHeight = Math.Max(h1, h2) * scale;
        var offsetX = (windowWidth - totalWidth) / 2;
        var offsetY = (windowHeight - combinedHeight) / 2;

        var screen1 = new ScreenPlacement(scale, offsetX, offsetY + ((combinedHeight - (h1 * scale)) / 2), w1 * scale, h1 * scale, rotated);
        var screen2 = new ScreenPlacement(scale, offsetX + (w1 * scale) + gap, offsetY + ((combinedHeight - (h2 * scale)) / 2), w2 * scale, h2 * scale, rotated);
        return new DualScreenPlacement(screen1, screen2);
    }

    private static DualScreenPlacement Swap(int w1, int h1, int w2, int h2, int windowWidth, int windowHeight, int activeScreen, bool rotated)
    {
        var (w, h) = activeScreen == 1 ? (w1, h1) : (w2, h2);
        var fit = IntegerScaling.Fit(w, h, windowWidth, windowHeight);
        var placement = new ScreenPlacement(fit.Scale, fit.X, fit.Y, fit.Width, fit.Height, rotated);
        return activeScreen == 1 ? new DualScreenPlacement(placement, null) : new DualScreenPlacement(null, placement);
    }

    private static DualScreenPlacement Hybrid(int w1, int h1, int w2, int h2, int windowWidth, int windowHeight, int gap, int activeScreen, bool rotated)
    {
        var (primaryW, primaryH) = activeScreen == 1 ? (w1, h1) : (w2, h2);
        var (secondaryW, secondaryH) = activeScreen == 1 ? (w2, h2) : (w1, h1);

        var primaryFit = IntegerScaling.Fit(primaryW, primaryH, windowWidth, windowHeight);
        var primary = new ScreenPlacement(primaryFit.Scale, primaryFit.X, primaryFit.Y, primaryFit.Width, primaryFit.Height, rotated);

        var cornerBoxWidth = Math.Max(1, windowWidth / HybridSecondaryDivisor);
        var cornerBoxHeight = Math.Max(1, windowHeight / HybridSecondaryDivisor);
        var secondaryFit = IntegerScaling.Fit(secondaryW, secondaryH, cornerBoxWidth, cornerBoxHeight);
        var secondary = new ScreenPlacement(
            secondaryFit.Scale,
            windowWidth - gap - secondaryFit.Width,
            windowHeight - gap - secondaryFit.Height,
            secondaryFit.Width,
            secondaryFit.Height,
            rotated);

        return activeScreen == 1 ? new DualScreenPlacement(primary, secondary) : new DualScreenPlacement(secondary, primary);
    }
}
