namespace Tallgrass.Core;

/// <summary>Task V200-19 LF3 (look rules 4 and 5): colour steps on the small blurred copy of a game's art (4-byte pixels, alpha last,
/// colour channels in any order, opaque). <see cref="Saturate"/> keeps the hero's blurred fill reading as the art's own colours (a box
/// blur averages a logo's yellow and blue towards grey-olive); <see cref="GroundTint"/> turns it into a layer for the dark page ground
/// that carries the art's hue but not its brightness, so a white title screen leaves the ground dark instead of a flat mid grey.</summary>
public static class ArtColour
{
    /// <summary>Pushes each pixel's colour channels away from their mean by <paramref name="factor"/> (1 = unchanged), in place; the
    /// mean (and so the brightness) stays, a grey pixel stays grey. A channel never passes its pixel's alpha (premultiplied stays valid).</summary>
    public static void Saturate(byte[] pixels, double factor)
    {
        ArgumentNullException.ThrowIfNull(pixels);
        for (var i = 0; i + 3 < pixels.Length; i += 4)
        {
            var mean = (pixels[i] + pixels[i + 1] + pixels[i + 2]) / 3.0;
            for (var c = 0; c < 3; c++)
            {
                pixels[i + c] = (byte)Math.Clamp(Math.Round(mean + ((pixels[i + c] - mean) * factor)), 0, pixels[i + 3]);
            }
        }
    }

    /// <summary>A premultiplied layer to lay over the dark ground: each pixel's hue at full brightness, its opacity
    /// <paramref name="strength"/> times its saturation (max - min) / max. Grey, white and black pixels give a clear pixel, so the
    /// ground shows through unchanged; a strongly coloured one tints it by up to <paramref name="strength"/>.</summary>
    public static byte[] GroundTint(byte[] pixels, double strength)
    {
        ArgumentNullException.ThrowIfNull(pixels);
        var layer = new byte[pixels.Length];
        for (var i = 0; i + 3 < pixels.Length; i += 4)
        {
            var max = Math.Max(pixels[i], Math.Max(pixels[i + 1], pixels[i + 2]));
            var min = Math.Min(pixels[i], Math.Min(pixels[i + 1], pixels[i + 2]));
            if (max == 0)
            {
                continue;
            }

            var alpha = Math.Clamp(strength * (max - min) / max, 0, 1);
            for (var c = 0; c < 3; c++)
            {
                layer[i + c] = (byte)Math.Round(pixels[i + c] * 255.0 / max * alpha);
            }

            layer[i + 3] = (byte)Math.Round(alpha * 255);
        }

        return layer;
    }
}
