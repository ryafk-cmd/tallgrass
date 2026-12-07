namespace Tallgrass.Core;

/// <summary>
/// The two screens a dual-screen core draws into one frame (task V13-3): each screen's size, where it sits in the
/// core's frame, and how that core reads RETRO_DEVICE_POINTER against the frame. DS (melonDS, task D1-3) stacks two
/// 256x192 screens in 256x384; 3DS (Azahar's default layout) puts the 400x240 top screen over the 320x240 bottom
/// screen, centred, in 400x480. Screen 1 is the top screen, screen 2 the bottom (touch) screen.
/// </summary>
public sealed class DualScreenGeometry
{
    private readonly Func<int, int, (short X, short Y)> framePointer;
    private readonly (int Width, int Height)? bottomShown;

    private readonly int scale;

    private DualScreenGeometry(int frameWidth, int frameHeight, (int X, int Y, int W, int H) top, (int X, int Y, int W, int H) bottom, Func<int, int, (short X, short Y)> framePointer, (int Width, int Height)? bottomShown = null, int scale = 1)
    {
        FrameWidth = frameWidth;
        FrameHeight = frameHeight;
        Top = top;
        Bottom = bottom;
        this.framePointer = framePointer;
        this.bottomShown = bottomShown;
        this.scale = scale;
    }

    /// <summary>Task V125-7: the same frame at N times the resolution (Azahar's citra_resolution_factor): every rect and the
    /// frame grow N times, the screens are still shown at their native size and the pointer (a share of the frame) is unchanged.</summary>
    private DualScreenGeometry Scaled(int factor) => factor <= 1 ? this : new(
        FrameWidth * factor, FrameHeight * factor,
        (Top.X * factor, Top.Y * factor, Top.W * factor, Top.H * factor),
        (Bottom.X * factor, Bottom.Y * factor, Bottom.W * factor, Bottom.H * factor),
        framePointer, bottomShown, factor);

    /// <summary>melonDS with MelonDsCoreOptions (Top/Bottom, no gap): see <see cref="DsScreens"/>.</summary>
    public static DualScreenGeometry Ds { get; } = new(
        DsScreens.FrameWidth, DsScreens.FrameHeight, DsScreens.SourceRect(1), DsScreens.SourceRect(2), DsScreens.FramePointer);

    /// <summary>Azahar with citra_layout_option=default: the bottom screen centred under the top one
    /// (Layout::DefaultFrameLayout at 1x; src/citra_libretro/emu_window/libretro_window.cpp at the pinned tag).</summary>
    public static DualScreenGeometry ThreeDs { get; } = new(
        ThreeDsScreens.FrameWidth, ThreeDsScreens.FrameHeight, ThreeDsScreens.SourceRect(1), ThreeDsScreens.SourceRect(2), ThreeDsScreens.FramePointer);

    /// <summary>Task V13-6: Azahar's half-width side-by-side 3D in the same 400x480 frame. The top 400x240 holds both eyes
    /// (left eye squeezed into x 0-199, right eye into 200-399) and is shown as it is, the half side-by-side picture a
    /// 3D TV or VR viewer splits; the touch screen is cut from the left eye's squeezed copy (160x240 at (20,240)) and
    /// shown at its real 320x240, so layouts, window sizes and stylus maths see the same screen sizes as 2D.</summary>
    public static DualScreenGeometry ThreeDsSideBySide3D { get; } = new(
        ThreeDsScreens.FrameWidth, ThreeDsScreens.FrameHeight, ThreeDsScreens.SourceRect(1), ThreeDsScreens.SideBySideBottomRect,
        ThreeDsScreens.SideBySideFramePointer, (ThreeDsScreens.BottomWidth, ThreeDsScreens.ScreenHeight));

    /// <summary>The 3DS geometry for a 3D mode: anaglyph keeps the 2D frame's shape, side by side has its own.</summary>
    public static DualScreenGeometry ThreeDsFor(StereoMode mode) => mode == StereoMode.SideBySide ? ThreeDsSideBySide3D : ThreeDs;

    private static readonly Dictionary<(StereoMode, int), DualScreenGeometry> ThreeDsScaledCache = [];

    /// <summary>Task V125-7: the 3DS geometry for a 3D mode at a resolution factor (1 is <see cref="ThreeDsFor(StereoMode)"/> itself).</summary>
    public static DualScreenGeometry ThreeDsFor(StereoMode mode, int resolutionFactor)
    {
        var factor = AzaharCoreOptions.ClampFactor(resolutionFactor);
        if (factor == 1)
        {
            return ThreeDsFor(mode);
        }

        lock (ThreeDsScaledCache)
        {
            var key = (mode == StereoMode.SideBySide ? StereoMode.SideBySide : StereoMode.Off, factor);
            if (!ThreeDsScaledCache.TryGetValue(key, out var geometry))
            {
                ThreeDsScaledCache[key] = geometry = ThreeDsFor(mode).Scaled(factor);
            }

            return geometry;
        }
    }

    public static DualScreenGeometry? For(GameSystem system) => system switch
    {
        GameSystem.NintendoDS => Ds,
        GameSystem.Nintendo3DS => ThreeDs,
        _ => null,
    };

    public int FrameWidth { get; }

    public int FrameHeight { get; }

    public (int X, int Y, int W, int H) Top { get; }

    public (int X, int Y, int W, int H) Bottom { get; }

    /// <summary>Where screen 1 (top) or 2 (bottom) sits inside the core's frame.</summary>
    public (int X, int Y, int Width, int Height) SourceRect(int screen) => screen switch
    {
        1 => Top,
        2 => Bottom,
        _ => throw new ArgumentOutOfRangeException(nameof(screen), "screen must be 1 or 2"),
    };

    /// <summary>The size screen 1 or 2 is shown at (its native size): the source rect's, except where the core squeezes
    /// a screen into the frame (3DS side-by-side 3D, task V13-6).</summary>
    public (int Width, int Height) Size(int screen)
    {
        if (screen == 2 && bottomShown is { } shown)
        {
            return shown;
        }

        var r = SourceRect(screen);
        return (r.Width / scale, r.Height / scale);
    }

    /// <summary>True for a frame the player can split into the two screens.</summary>
    public bool IsStackedFrame(uint width, uint height) => width == FrameWidth && height == FrameHeight;

    /// <summary>The RETRO_DEVICE_POINTER x/y this core turns back into bottom-screen pixel (nativeX, nativeY).</summary>
    public (short X, short Y) FramePointer(int nativeX, int nativeY) => framePointer(nativeX, nativeY);
}

/// <summary>
/// The 3DS frame Azahar hands the player (task V13-3; seen in V13-2): 400x480, top screen 400x240 at (0,0), bottom
/// (touch) screen 320x240 at (40,240).
/// </summary>
public static class ThreeDsScreens
{
    public const int TopWidth = 400;
    public const int BottomWidth = 320;
    public const int ScreenHeight = 240;
    public const int FrameWidth = TopWidth;
    public const int FrameHeight = ScreenHeight * 2;
    public const int BottomX = (TopWidth - BottomWidth) / 2;

    public static (int X, int Y, int Width, int Height) SourceRect(int screen) => screen switch
    {
        1 => (0, 0, TopWidth, ScreenHeight),
        2 => (BottomX, ScreenHeight, BottomWidth, ScreenHeight),
        _ => throw new ArgumentOutOfRangeException(nameof(screen), "screen must be 1 or 2"),
    };

    /// <summary>
    /// The pointer x/y that Azahar maps onto bottom-screen pixel (nativeX, nativeY). Azahar reads the pointer against
    /// its whole frame (input/mouse_tracker.cpp: <c>x = int((p + 0x7fff) / (0x7fff * 2.0f) * frameWidth)</c>, then
    /// subtracts the bottom screen's left/top), so this aims at the centre of that frame pixel. A pointer of exactly
    /// (0,0) is ignored by the core ("no pointer"); no bottom-screen pixel maps there.
    /// </summary>
    public static (short X, short Y) FramePointer(int nativeX, int nativeY)
    {
        var x = Math.Clamp(nativeX, 0, BottomWidth - 1) + BottomX;
        var y = Math.Clamp(nativeY, 0, ScreenHeight - 1) + ScreenHeight;
        return (ToPointer(x, FrameWidth), ToPointer(y, FrameHeight));
    }

    /// <summary>Task V13-6: the left eye's squeezed touch screen in side-by-side 3D (Azahar draws the bottom screen at
    /// half width in each eye's half: renderer_opengl.cpp DrawScreens, bottom_screen_left / 2).</summary>
    public static readonly (int X, int Y, int Width, int Height) SideBySideBottomRect = (BottomX / 2, ScreenHeight, BottomWidth / 2, ScreenHeight);

    /// <summary>
    /// Task V13-6: the pointer x/y that Azahar maps onto bottom-screen pixel (nativeX, nativeY) in side-by-side 3D.
    /// There a touch counts inside either eye's squeezed copy (x 20-179 or 220-379) and is scaled by half the screen's
    /// width (core/frontend/emu_window.cpp TouchPressed), but the libretro mouse tracker first clamps x to at least
    /// the 2D bottom screen's left edge (40; input/mouse_tracker.cpp), so the left copy cannot reach columns 0-39
    /// and the right copy (x - 200) cannot reach past 280. Left half of the screen: aim at the right eye's copy;
    /// right half: the left eye's copy. Columns land in steps of 2 (160 frame pixels for 320 columns).
    /// </summary>
    public static (short X, short Y) SideBySideFramePointer(int nativeX, int nativeY)
    {
        var nx = Math.Clamp(nativeX, 0, BottomWidth - 1);
        var squeezedLeft = BottomX / 2;
        var x = (nx < BottomWidth / 2 ? squeezedLeft + (FrameWidth / 2) : squeezedLeft) + (nx / 2);
        var y = Math.Clamp(nativeY, 0, ScreenHeight - 1) + ScreenHeight;
        return (ToPointer(x, FrameWidth), ToPointer(y, FrameHeight));
    }

    /// <summary>Azahar's own conversion (float maths, truncated), for tests and checks.</summary>
    public static int FramePixelOf(short value, int size) => (int)((value + 0x7fff) / (float)(0x7fff * 2) * size);

    private static short ToPointer(int coord, int size) =>
        (short)Math.Clamp((int)Math.Floor((coord + 0.5) * (0x7fff * 2) / size) - 0x7fff, -0x7fff, 0x7fff);
}
