namespace Tallgrass.Core;

/// <summary>
/// Builds a game cover from a title-screen capture (RGB pixels, e.g. from
/// Tallgrass.Player.Libretro.FrameBufferPng.DecodeToRgb): the capture centered on a canvas with a solid
/// border frame that Tallgrass renders itself (per DECISIONS.md: no box art, no scraping). The border
/// color is a dark grass green chosen by the Manager on 26 Sep 2026 (the brief has no brand hex values);
/// revisit only in the Figma design pass.
/// </summary>
public static class CoverCompositor
{
    public const int DefaultBorderWidth = 16;
    public static readonly (byte R, byte G, byte B) DefaultBorderColor = (0x2E, 0x4A, 0x2E);

    public static byte[] Compose(
        byte[] titleScreenRgb,
        int captureWidth,
        int captureHeight,
        int borderWidth = DefaultBorderWidth,
        (byte R, byte G, byte B)? borderColor = null)
    {
        if (captureWidth <= 0 || captureHeight <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(captureWidth), "capture dimensions must be positive");
        }

        if (titleScreenRgb.Length != captureWidth * captureHeight * 3)
        {
            throw new ArgumentException(
                $"titleScreenRgb length {titleScreenRgb.Length} does not match {captureWidth}x{captureHeight} RGB ({captureWidth * captureHeight * 3})",
                nameof(titleScreenRgb));
        }

        if (borderWidth < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(borderWidth), "border width cannot be negative");
        }

        var border = borderColor ?? DefaultBorderColor;
        var coverWidth = captureWidth + (borderWidth * 2);
        var coverHeight = captureHeight + (borderWidth * 2);
        var cover = new byte[coverWidth * coverHeight * 3];

        for (var y = 0; y < coverHeight; y++)
        {
            var inCaptureRow = y >= borderWidth && y < borderWidth + captureHeight;
            for (var x = 0; x < coverWidth; x++)
            {
                var o = ((y * coverWidth) + x) * 3;
                if (inCaptureRow && x >= borderWidth && x < borderWidth + captureWidth)
                {
                    var so = (((y - borderWidth) * captureWidth) + (x - borderWidth)) * 3;
                    cover[o] = titleScreenRgb[so];
                    cover[o + 1] = titleScreenRgb[so + 1];
                    cover[o + 2] = titleScreenRgb[so + 2];
                }
                else
                {
                    cover[o] = border.R;
                    cover[o + 1] = border.G;
                    cover[o + 2] = border.B;
                }
            }
        }

        return cover;
    }

    public static byte[] ComposeToPng(
        byte[] titleScreenRgb,
        int captureWidth,
        int captureHeight,
        int borderWidth = DefaultBorderWidth,
        (byte R, byte G, byte B)? borderColor = null)
    {
        var rgb = Compose(titleScreenRgb, captureWidth, captureHeight, borderWidth, borderColor);
        var coverWidth = (uint)(captureWidth + (borderWidth * 2));
        var coverHeight = (uint)(captureHeight + (borderWidth * 2));
        return PngWriter.Write(rgb, coverWidth, coverHeight);
    }
}
