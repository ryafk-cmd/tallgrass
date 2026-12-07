using System.Buffers.Binary;
using System.IO.Compression;
using Xunit;

namespace Tallgrass.Core.Tests;

public class PngWriterTests
{
    [Fact]
    public void WriteRoundTripsPixelsThroughRealZlibInflate()
    {
        const int width = 4;
        const int height = 3;
        var rgb = new byte[width * height * 3];
        for (var i = 0; i < rgb.Length; i++)
        {
            rgb[i] = (byte)(i * 7);
        }

        var png = PngWriter.Write(rgb, width, height);

        Assert.Equal(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }, png[..8]);

        var decoded = DecodeMinimalPng(png, out var decodedWidth, out var decodedHeight);
        Assert.Equal((uint)width, decodedWidth);
        Assert.Equal((uint)height, decodedHeight);
        Assert.Equal(rgb, decoded);
    }

    [Fact]
    public void WriteProducesExpectedSizeForOnePixel()
    {
        var png = PngWriter.Write([10, 20, 30], 1, 1);

        var decoded = DecodeMinimalPng(png, out var w, out var h);
        Assert.Equal(1u, w);
        Assert.Equal(1u, h);
        Assert.Equal(new byte[] { 10, 20, 30 }, decoded);
    }

    /// Decodes only what this project's own encoder produces: one IHDR (8-bit truecolor RGB, no
    /// interlacing) and one IDAT holding filter-type-0 (none) scanlines. Enough to prove the real
    /// zlib-compressed bytes decompress back to the exact pixels PngWriter was given.
    private static byte[] DecodeMinimalPng(byte[] png, out uint width, out uint height)
    {
        var pos = 8; // past signature
        width = 0;
        height = 0;
        byte[]? idat = null;
        while (pos < png.Length)
        {
            var length = BinaryPrimitives.ReadUInt32BigEndian(png.AsSpan(pos));
            var type = System.Text.Encoding.ASCII.GetString(png, pos + 4, 4);
            var dataStart = pos + 8;
            if (type == "IHDR")
            {
                width = BinaryPrimitives.ReadUInt32BigEndian(png.AsSpan(dataStart));
                height = BinaryPrimitives.ReadUInt32BigEndian(png.AsSpan(dataStart + 4));
            }
            else if (type == "IDAT")
            {
                idat = png[dataStart..(dataStart + (int)length)];
            }

            pos = dataStart + (int)length + 4; // skip CRC
        }

        Assert.NotNull(idat);

        using var compressed = new MemoryStream(idat!);
        using var z = new ZLibStream(compressed, CompressionMode.Decompress);
        using var raw = new MemoryStream();
        z.CopyTo(raw);
        var rawBytes = raw.ToArray();

        var stride = (int)width * 3;
        var rgb = new byte[width * height * 3];
        for (var y = 0; y < height; y++)
        {
            var rowStart = y * (stride + 1);
            Assert.Equal(0, rawBytes[rowStart]); // filter type: none
            Array.Copy(rawBytes, rowStart + 1, rgb, y * stride, stride);
        }

        return rgb;
    }
}
