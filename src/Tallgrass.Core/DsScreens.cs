namespace Tallgrass.Core;

/// <summary>
/// The shape of the frame melonDS hands the player (task D1-3): both 256x192 screens stacked in one 256x384
/// image with no gap (MelonDsCoreOptions pins melonds_screen_layout=Top/Bottom, melonds_screen_gap=0). The
/// player cuts the two screens out of it and arranges them itself (DsViewState + DualScreenLayoutEngine).
/// </summary>
public static class DsScreens
{
    public const int ScreenWidth = 256;
    public const int ScreenHeight = 192;
    public const int FrameWidth = ScreenWidth;
    public const int FrameHeight = ScreenHeight * 2;

    /// <summary>Where screen 1 (top) or screen 2 (bottom, the touch screen) sits inside the stacked frame.</summary>
    public static (int X, int Y, int Width, int Height) SourceRect(int screen) => screen switch
    {
        1 => (0, 0, ScreenWidth, ScreenHeight),
        2 => (0, ScreenHeight, ScreenWidth, ScreenHeight),
        _ => throw new ArgumentOutOfRangeException(nameof(screen), "screen must be 1 or 2"),
    };

    /// <summary>True for a frame the player can split into two DS screens.</summary>
    public static bool IsStackedFrame(uint width, uint height) => width == FrameWidth && height == FrameHeight;

    /// <summary>
    /// The RETRO_DEVICE_POINTER x/y that lands on bottom-screen pixel (nativeX, nativeY). melonDS reads the pointer
    /// against its whole output frame, not the touch screen alone (src/libretro/input.cpp at the pinned commit:
    /// <c>x = (pointer_x + 0x8000) * buffer_width / 0x10000</c>, then minus touch_offset_y = 192 for Top/Bottom),
    /// so StylusMapping's touch-screen-relative PointerX/PointerY would land on the top screen. This aims at the
    /// centre of the frame pixel, so the core's integer division always gives back exactly that pixel. melonDS DS (V200-27) maps
    /// the same whole frame with a 65534 divisor and truncation (screenlayout.cpp:312, screenlayout.hpp:240-243): about 0.006 px
    /// from the centre, so this one formula serves both cores (DsScreensTests round-trips all 256x192 pixels through each).
    /// </summary>
    public static (short X, short Y) FramePointer(int nativeX, int nativeY)
    {
        var x = Math.Clamp(nativeX, 0, ScreenWidth - 1);
        var y = Math.Clamp(nativeY, 0, ScreenHeight - 1) + ScreenHeight;
        return (ToPointer(x, FrameWidth), ToPointer(y, FrameHeight));
    }

    private static short ToPointer(int coord, int size) =>
        (short)Math.Clamp((((2L * coord) + 1) * 0x10000 / (2L * size)) - 0x8000, StylusMapping.LibretroPointerMin, StylusMapping.LibretroPointerMax);
}
