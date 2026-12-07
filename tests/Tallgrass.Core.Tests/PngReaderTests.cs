using System.Buffers.Binary;
using System.IO.Compression;
using Xunit;
using Tallgrass.Core;

namespace Tallgrass.Core.Tests;

public sealed class PngReaderTests
{
    [Fact]
    public void ReadsBackWhatPngWriterWrote()
    {
        var rgb = new byte[4 * 3 * 3];
        for (var i = 0; i < rgb.Length; i++)
        {
            rgb[i] = (byte)((i * 37) % 256);
        }

        var image = PngReader.Decode(PngWriter.Write(rgb, 4, 3));

        Assert.NotNull(image);
        Assert.Equal(4, image.Width);
        Assert.Equal(3, image.Height);
        for (var p = 0; p < 12; p++)
        {
            Assert.Equal(rgb[p * 3], image.Rgba[p * 4]);
            Assert.Equal(rgb[(p * 3) + 1], image.Rgba[(p * 4) + 1]);
            Assert.Equal(rgb[(p * 3) + 2], image.Rgba[(p * 4) + 2]);
            Assert.Equal(255, image.Rgba[(p * 4) + 3]);
        }
    }

    [Fact]
    public void UndoesSubUpAverageAndPaethFilters()
    {
        // 3x4 RGB picture; each row is stored with a different filter, then decoded back to the same pixels.
        var pixels = new byte[4][];
        for (var y = 0; y < 4; y++)
        {
            pixels[y] = new byte[9];
            for (var x = 0; x < 9; x++)
            {
                pixels[y][x] = (byte)((x * 29) + (y * 61) + 7);
            }
        }

        var raw = new List<byte>();
        for (var y = 0; y < 4; y++)
        {
            var filter = (byte)(y + 1); // Sub, Up, Average, Paeth
            raw.Add(filter);
            for (var x = 0; x < 9; x++)
            {
                int a = x >= 3 ? pixels[y][x - 3] : 0;
                int b = y > 0 ? pixels[y - 1][x] : 0;
                int c = x >= 3 && y > 0 ? pixels[y - 1][x - 3] : 0;
                var predictor = filter switch { 1 => a, 2 => b, 3 => (a + b) / 2, _ => Paeth(a, b, c) };
                raw.Add((byte)(pixels[y][x] - predictor));
            }
        }

        var image = PngReader.Decode(Build(3, 4, 2, raw.ToArray()));

        Assert.NotNull(image);
        for (var y = 0; y < 4; y++)
        {
            for (var x = 0; x < 3; x++)
            {
                Assert.Equal(pixels[y][x * 3], image.Rgba[((y * 3) + x) * 4]);
                Assert.Equal(pixels[y][(x * 3) + 2], image.Rgba[(((y * 3) + x) * 4) + 2]);
            }
        }
    }

    [Fact]
    public void ReadsRgbaWithItsAlpha()
    {
        var image = PngReader.Decode(Build(1, 1, 6, [0, 10, 20, 30, 40]));

        Assert.NotNull(image);
        Assert.Equal(new byte[] { 10, 20, 30, 40 }, image.Rgba);
    }

    [Fact]
    public void ReturnsNullForGarbageTruncatedAndUnsupportedPictures()
    {
        Assert.Null(PngReader.Decode([]));
        Assert.Null(PngReader.Decode([4]));
        var good = PngWriter.Write(new byte[2 * 2 * 3], 2, 2);
        Assert.Null(PngReader.Decode(good.AsSpan(0, good.Length / 2)));
        Assert.Null(PngReader.Decode(Build(1, 1, 0, [0, 9]))); // greyscale is not something Tallgrass writes
    }

    private static int Paeth(int a, int b, int c)
    {
        var p = a + b - c;
        var pa = Math.Abs(p - a);
        var pb = Math.Abs(p - b);
        var pc = Math.Abs(p - c);
        return pa <= pb && pa <= pc ? a : pb <= pc ? b : c;
    }

    private static byte[] Build(int width, int height, byte colour, byte[] raw)
    {
        using var output = new MemoryStream();
        output.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        var ihdr = new byte[13];
        BinaryPrimitives.WriteUInt32BigEndian(ihdr, (uint)width);
        BinaryPrimitives.WriteUInt32BigEndian(ihdr.AsSpan(4), (uint)height);
        ihdr[8] = 8;
        ihdr[9] = colour;
        Chunk(output, "IHDR", ihdr);
        using var compressed = new MemoryStream();
        using (var z = new ZLibStream(compressed, CompressionLevel.Optimal, leaveOpen: true))
        {
            z.Write(raw);
        }

        Chunk(output, "IDAT", compressed.ToArray());
        Chunk(output, "IEND", []);
        return output.ToArray();
    }

    // The reader does not check CRCs, so the test chunks carry zeros.
    private static void Chunk(Stream s, string type, byte[] data)
    {
        var len = new byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(len, (uint)data.Length);
        s.Write(len);
        s.Write(System.Text.Encoding.ASCII.GetBytes(type));
        s.Write(data);
        s.Write(new byte[4]);
    }
}
