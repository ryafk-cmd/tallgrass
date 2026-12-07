using System.Buffers.Binary;
using Tallgrass.Core;

namespace Tallgrass.Player.Libretro;

/// <summary>
/// Converts a libretro framebuffer (0RGB1555 / XRGB8888 / RGB565) to RGB / PNG. PNG encoding itself is
/// Tallgrass.Core.PngWriter (shared with the cover compositor, task 1.9); this class only does the
/// pixel-format decode. Used for visual debugging of scripted input (0.5), the title-screen capture spike
/// (0.7) and cover generation (1.9).
/// </summary>
public static class FrameBufferPng
{
    public static byte[] Encode(ReadOnlySpan<byte> frame, uint width, uint height, nuint pitch, int pixelFormat)
        => PngWriter.Write(DecodeToRgb(frame, width, height, pitch, pixelFormat), width, height);

    public static byte[] DecodeToRgb(ReadOnlySpan<byte> frame, uint width, uint height, nuint pitch, int pixelFormat)
    {
        var rgb = new byte[width * height * 3];
        for (var y = 0; y < height; y++)
        {
            var row = frame.Slice(y * (int)pitch, (int)pitch);
            for (var x = 0; x < width; x++)
            {
                var (r, g, b) = PixelOf(row, x, pixelFormat);
                var o = ((y * (int)width) + x) * 3;
                rgb[o] = r;
                rgb[o + 1] = g;
                rgb[o + 2] = b;
            }
        }

        return rgb;
    }

    /// <summary>Verification (V118-3b, script `until:X:Y:RRGGBB:max`): the colour of one framebuffer pixel, or null
    /// when (x, y) is outside the frame.</summary>
    public static (byte R, byte G, byte B)? PixelAt(ReadOnlySpan<byte> frame, uint width, uint height, nuint pitch, int pixelFormat, int x, int y)
    {
        if (x < 0 || y < 0 || x >= width || y >= height || frame.Length < (y + 1) * (int)pitch)
        {
            return null;
        }

        return PixelOf(frame.Slice(y * (int)pitch, (int)pitch), x, pixelFormat);
    }

    private static (byte R, byte G, byte B) PixelOf(ReadOnlySpan<byte> row, int x, int pixelFormat) => pixelFormat switch
    {
        0 => FromRgb1555(BinaryPrimitives.ReadUInt16LittleEndian(row[(x * 2)..])),
        2 => FromRgb565(BinaryPrimitives.ReadUInt16LittleEndian(row[(x * 2)..])),
        _ => (row[(x * 4) + 2], row[(x * 4) + 1], row[x * 4]), // XRGB8888: bytes are B,G,R,X
    };

    private static (byte R, byte G, byte B) FromRgb565(ushort v)
    {
        var r5 = (v >> 11) & 0x1F;
        var g6 = (v >> 5) & 0x3F;
        var b5 = v & 0x1F;
        return ((byte)((r5 << 3) | (r5 >> 2)), (byte)((g6 << 2) | (g6 >> 4)), (byte)((b5 << 3) | (b5 >> 2)));
    }

    private static (byte R, byte G, byte B) FromRgb1555(ushort v)
    {
        var r5 = (v >> 10) & 0x1F;
        var g5 = (v >> 5) & 0x1F;
        var b5 = v & 0x1F;
        return ((byte)((r5 << 3) | (r5 >> 2)), (byte)((g5 << 3) | (g5 >> 2)), (byte)((b5 << 3) | (b5 >> 2)));
    }
}
