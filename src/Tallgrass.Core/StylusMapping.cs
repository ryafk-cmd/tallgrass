namespace Tallgrass.Core;

/// <summary>Maps a mouse/pointer position in window pixels to a touch on the DS/3DS touch screen — task
/// 2.4, the inverse of 2.3's <see cref="DualScreenLayoutEngine"/>: given where a screen landed, where does
/// a window click land on it. A window point outside the touch screen's placement rectangle, or a null
/// placement (the touch screen isn't currently shown at all — e.g. <see cref="DualScreenLayout.Swap"/>
/// showing only the top screen), is "no touch".</summary>
public static class StylusMapping
{
    public const short LibretroPointerMin = -0x7fff;
    public const short LibretroPointerMax = 0x7fff;

    /// <summary>NativeX/NativeY are the raw 0-based touch-screen pixel the click landed on (useful for
    /// debugging/highlighting); PointerX/PointerY are the same point in libretro's pointer-device range,
    /// what actually gets sent to the core.</summary>
    public readonly record struct TouchPoint(int NativeX, int NativeY, short PointerX, short PointerY);

    /// <summary>Rotation must be the same value passed to DualScreenLayoutEngine.Compute when it produced
    /// touchScreenPlacement — the placement itself only flags whether it was rotated, not by how much (see
    /// DualScreenLayoutEngine's ScreenPlacement.Rotated doc).</summary>
    public static TouchPoint? MapWindowPointToTouch(
        int windowX, int windowY,
        ScreenPlacement? touchScreenPlacement,
        int nativeWidth, int nativeHeight,
        ScreenRotation rotation = ScreenRotation.None)
    {
        if (nativeWidth <= 0 || nativeHeight <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(nativeWidth), "native screen dimensions must be positive");
        }

        if (touchScreenPlacement is null)
        {
            return null;
        }

        var p = touchScreenPlacement.Value;
        if (windowX < p.X || windowX >= p.X + p.Width || windowY < p.Y || windowY >= p.Y + p.Height)
        {
            return null; // off the touch screen entirely
        }

        // Undo the placement's integer scale to get a pixel position in the (possibly rotated) footprint.
        var footprintWidth = p.Width / p.Scale;
        var footprintHeight = p.Height / p.Scale;
        var dx = Math.Clamp((windowX - p.X) / p.Scale, 0, footprintWidth - 1);
        var dy = Math.Clamp((windowY - p.Y) / p.Scale, 0, footprintHeight - 1);

        // Undo the rotation to recover the native (unrotated) pixel — the exact inverse of the forward
        // rotation DualScreenLayoutEngine assumes a renderer will draw with. Standard image-rotation math:
        // clockwise moves the native bottom-left to the display's top-left; counter-clockwise moves the
        // native top-right there; 180 degrees just mirrors both axes (no footprint swap, see 2.3's fix).
        var (nativeX, nativeY) = rotation switch
        {
            ScreenRotation.Clockwise90 => (dy, nativeHeight - 1 - dx),
            ScreenRotation.CounterClockwise90 => (nativeWidth - 1 - dy, dx),
            ScreenRotation.UpsideDown => (nativeWidth - 1 - dx, nativeHeight - 1 - dy),
            _ => (dx, dy),
        };

        nativeX = Math.Clamp(nativeX, 0, nativeWidth - 1);
        nativeY = Math.Clamp(nativeY, 0, nativeHeight - 1);

        return new TouchPoint(nativeX, nativeY, ToPointerRange(nativeX, nativeWidth), ToPointerRange(nativeY, nativeHeight));
    }

    /// <summary>Linearly scales a 0-based pixel index across [0, size) to libretro's pointer range, with
    /// the two edges landing exactly on LibretroPointerMin/Max (pixel 0 and pixel size-1).</summary>
    private static short ToPointerRange(int coord, int size)
    {
        if (size <= 1)
        {
            return 0;
        }

        const int span = LibretroPointerMax - LibretroPointerMin;
        var value = ((long)coord * span / (size - 1)) + LibretroPointerMin;
        return (short)Math.Clamp(value, LibretroPointerMin, LibretroPointerMax);
    }
}
