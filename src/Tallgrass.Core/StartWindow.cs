namespace Tallgrass.Core;

/// <summary>The first window's scale (task V13-3): the preferred whole-number scale, stepped down until the window
/// plus its title bar fits the display's usable area (the desktop minus the taskbar), never below 1x. Two 3DS screens
/// stacked at 2x are 800x960, taller than a 1080p laptop's desktop at 125% or more.</summary>
public static class StartWindow
{
    /// <summary>Room left for the window's title bar and frame, in window coordinates.</summary>
    public const int FrameAllowance = 48;

    public static int Scale(int preferred, Func<int, (int Width, int Height)> sizeAt, int usableWidth, int usableHeight)
    {
        for (var scale = Math.Max(1, preferred); scale > 1; scale--)
        {
            var (w, h) = sizeAt(scale);
            if (w <= usableWidth && h + FrameAllowance <= usableHeight)
            {
                return scale;
            }
        }

        return 1;
    }
}
