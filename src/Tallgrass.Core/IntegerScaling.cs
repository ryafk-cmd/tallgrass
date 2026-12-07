namespace Tallgrass.Core;

/// <summary>The largest whole-number scale of the emulated frame that fits the player window, and the
/// centered destination rectangle at that scale (task 1.1's "window resizes with integer scaling" — pixel
/// art blurs under non-integer scaling, so the player never stretches to a fractional size).</summary>
public static class IntegerScaling
{
    public static IntegerScalingResult Fit(int baseWidth, int baseHeight, int windowWidth, int windowHeight)
    {
        if (baseWidth <= 0 || baseHeight <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(baseWidth), "base dimensions must be positive");
        }

        var scale = Math.Max(1, Math.Min(windowWidth / baseWidth, windowHeight / baseHeight));
        var width = baseWidth * scale;
        var height = baseHeight * scale;
        return new IntegerScalingResult(scale, (windowWidth - width) / 2, (windowHeight - height) / 2, width, height);
    }
}

public readonly record struct IntegerScalingResult(int Scale, int X, int Y, int Width, int Height);
