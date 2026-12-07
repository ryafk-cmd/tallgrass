namespace Tallgrass.Core;

/// <summary>Task V200-25: the LCD pass, written by us (no outside shader code). One cell is the mask over one game pixel drawn at
/// <c>s x s</c> window pixels; the Player tiles it over the picture with a multiply (MOD) blend in V200-25b. Each window pixel is
/// <c>band(x) * gap(x, y)</c>: band splits the cell into three vertical stripes (red, green, blue), the stripe's own channel 1.0 and
/// the other two <see cref="OtherChannel"/>; gap darkens the cell's last column and last row to <see cref="Gap"/> when s is 3 or more.
/// At s 1 and 2 there is no room for either, so the cell is all 1.0 (the picture is unchanged). The Player draws it since V200-25b.</summary>
public static class LcdMask
{
    /// <summary>Task V200-25b (D8): the LCD filter at whole scale <paramref name="unit"/> is the tiled mask from 3x up while the tiled
    /// texture fits the 4096 cap; at 2x and below, over the cap, and for the CRT filter the old rectangles stay.</summary>
    public static LcdPass PassFor(HandheldFilter effective, int unit, int gameW, int gameH) =>
        HandheldLook.LcdEffect(effective) && unit >= 3 && (long)gameW * unit <= DisplayScaling.MaxTextureSide && (long)gameH * unit <= DisplayScaling.MaxTextureSide
            ? LcdPass.Mask
            : LcdPass.Rects;

    /// <summary>Task V200-25b: the mask for a whole game picture at scale <paramref name="scale"/>: <see cref="Cell"/> repeated over
    /// <c>gameW * scale</c> x <c>gameH * scale</c> RGBA pixels, rows top to bottom.</summary>
    public static byte[] Tile(int scale, int gameW, int gameH)
    {
        var s = Math.Max(1, scale);
        var cell = Cell(s);
        var rowBytes = gameW * s * 4;
        var tile = new byte[rowBytes * gameH * s];
        for (var y = 0; y < gameH * s; y++)
        {
            var row = y * rowBytes;
            var cellRow = (y % s) * s * 4;
            for (var x = 0; x < gameW; x++)
            {
                Buffer.BlockCopy(cell, cellRow, tile, row + (x * s * 4), s * 4);
            }
        }

        return tile;
    }

    public const double OtherChannel = 0.80;
    public const double Gap = 0.70;

    /// <summary>The cell for a scale of <paramref name="scale"/> (read as at least 1): <c>scale * scale</c> RGBA pixels, rows top to
    /// bottom, alpha 255.</summary>
    public static byte[] Cell(int scale)
    {
        var s = Math.Max(1, scale);
        var cell = new byte[s * s * 4];
        for (var y = 0; y < s; y++)
        {
            for (var x = 0; x < s; x++)
            {
                var i = ((y * s) + x) * 4;
                for (var c = 0; c < 3; c++)
                {
                    cell[i + c] = ToByte(Value(s, x, y, c));
                }

                cell[i + 3] = 255;
            }
        }

        return cell;
    }

    /// <summary>The mask value (0..1) of channel <paramref name="channel"/> (0 red, 1 green, 2 blue) at (x, y) of an s x s cell.</summary>
    public static double Value(int s, int x, int y, int channel)
    {
        if (s <= 2)
        {
            return 1.0;
        }

        var stripe = x * 3 / s;
        var band = stripe == channel ? 1.0 : OtherChannel;
        var gap = (x == s - 1 ? Gap : 1.0) * (y == s - 1 ? Gap : 1.0);
        return band * gap;
    }

    private static byte ToByte(double value) => (byte)Math.Clamp(Math.Round(value * 255, MidpointRounding.AwayFromZero), 0, 255);
}

/// <summary>Task V200-25b: how the LCD/CRT filter is drawn: the old overlay rectangles, or the tiled LCD mask (MOD blend).</summary>
public enum LcdPass
{
    Rects,
    Mask,
}
