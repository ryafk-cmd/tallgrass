namespace Tallgrass.Core;

/// <summary>Task V200-11: a box blur over 4-byte pixels (any channel order, premultiplied or not), run on a small copy of a picture so
/// the hero and page background can show a blurred, darkened copy of the game's art. Three passes of a box blur come close to a
/// Gaussian; edges repeat the border pixel, so a flat picture stays exactly flat and nothing darkens at the edges.</summary>
public static class BoxBlur
{
    /// <summary>Blurs <paramref name="pixels"/> (width x height x 4 bytes, rows packed) in place: <paramref name="passes"/> times a
    /// horizontal then a vertical box of 2 x <paramref name="radius"/> + 1 pixels.</summary>
    public static void Apply(byte[] pixels, int width, int height, int radius, int passes = 3)
    {
        ArgumentNullException.ThrowIfNull(pixels);
        if (width <= 0 || height <= 0 || radius <= 0 || passes <= 0)
        {
            return;
        }

        if (pixels.Length < width * height * 4)
        {
            throw new ArgumentException("pixels shorter than width x height x 4", nameof(pixels));
        }

        var scratch = new byte[width * height * 4];
        for (var p = 0; p < passes; p++)
        {
            Pass(pixels, scratch, width, height, radius, horizontal: true);
            Pass(scratch, pixels, width, height, radius, horizontal: false);
        }
    }

    private static void Pass(byte[] source, byte[] target, int width, int height, int radius, bool horizontal)
    {
        var lines = horizontal ? height : width;
        var length = horizontal ? width : height;
        var window = 2 * radius + 1;
        Span<int> sum = stackalloc int[4];
        for (var line = 0; line < lines; line++)
        {
            int Index(int i)
            {
                var at = Math.Clamp(i, 0, length - 1);
                return horizontal ? ((line * width) + at) * 4 : ((at * width) + line) * 4;
            }

            sum.Clear();
            for (var i = -radius; i <= radius; i++)
            {
                var s = Index(i);
                for (var c = 0; c < 4; c++)
                {
                    sum[c] += source[s + c];
                }
            }

            for (var i = 0; i < length; i++)
            {
                var t = Index(i);
                for (var c = 0; c < 4; c++)
                {
                    target[t + c] = (byte)((sum[c] + (window / 2)) / window);
                }

                var leaving = Index(i - radius);
                var entering = Index(i + radius + 1);
                for (var c = 0; c < 4; c++)
                {
                    sum[c] += source[entering + c] - source[leaving + c];
                }
            }
        }
    }
}
