namespace Tallgrass.Core;

/// <summary>
/// Builds a DS game's cover from its cartridge icon (NdsBanner.Locate's 32x32 RGB24 bitmap, task 2.1) —
/// the brief's "icon inside the ROM -> DS... tiles" half of "Tallgrass cover design" (3DS is Phase 3, out
/// of scope here). A bare 32x32 image would look tiny and inconsistent next to GB/GBA covers (a title-screen
/// capture at their native resolution, then CoverCompositor's border added), so the icon is upscaled first —
/// nearest-neighbor (pixel-doubling), never blurry interpolation, to keep its pixel art crisp — then handed
/// to CoverCompositor.Compose exactly as any other capture would be, reusing its border/frame logic rather
/// than duplicating it.
/// </summary>
public static class IconCoverCompositor
{
    /// <summary>32x32 upscaled by 5 gives a 160x160 cover before the border — roughly GB's own capture
    /// width (160px), so a DS tile's cover reads at a similar size to its GB/GBA neighbors on a shelf.
    /// </summary>
    public const int DefaultUpscale = 5;

    public static byte[] Compose(
        byte[] iconRgb,
        int iconWidth,
        int iconHeight,
        int upscale = DefaultUpscale,
        int borderWidth = CoverCompositor.DefaultBorderWidth,
        (byte R, byte G, byte B)? borderColor = null)
    {
        if (upscale <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(upscale), "upscale must be positive");
        }

        var upscaled = UpscaleNearestNeighbor(iconRgb, iconWidth, iconHeight, upscale);
        return CoverCompositor.Compose(upscaled, iconWidth * upscale, iconHeight * upscale, borderWidth, borderColor);
    }

    public static byte[] ComposeToPng(
        byte[] iconRgb,
        int iconWidth,
        int iconHeight,
        int upscale = DefaultUpscale,
        int borderWidth = CoverCompositor.DefaultBorderWidth,
        (byte R, byte G, byte B)? borderColor = null)
    {
        var rgb = Compose(iconRgb, iconWidth, iconHeight, upscale, borderWidth, borderColor);
        var coverWidth = (uint)((iconWidth * upscale) + (borderWidth * 2));
        var coverHeight = (uint)((iconHeight * upscale) + (borderWidth * 2));
        return PngWriter.Write(rgb, coverWidth, coverHeight);
    }

    private static byte[] UpscaleNearestNeighbor(byte[] rgb, int width, int height, int factor)
    {
        if (width <= 0 || height <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(width), "icon dimensions must be positive");
        }

        if (rgb.Length != width * height * 3)
        {
            throw new ArgumentException(
                $"iconRgb length {rgb.Length} does not match {width}x{height} RGB ({width * height * 3})",
                nameof(rgb));
        }

        var outWidth = width * factor;
        var outHeight = height * factor;
        var result = new byte[outWidth * outHeight * 3];
        for (var y = 0; y < outHeight; y++)
        {
            var srcY = y / factor;
            for (var x = 0; x < outWidth; x++)
            {
                var srcX = x / factor;
                var so = ((srcY * width) + srcX) * 3;
                var o = ((y * outWidth) + x) * 3;
                result[o] = rgb[so];
                result[o + 1] = rgb[so + 1];
                result[o + 2] = rgb[so + 2];
            }
        }

        return result;
    }
}
