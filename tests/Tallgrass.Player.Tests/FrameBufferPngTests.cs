using Tallgrass.Player.Libretro;
using Xunit;

namespace Tallgrass.Player.Tests;

public sealed class FrameBufferPngTests
{
    [Fact]
    public void PixelAtReturnsNullForOutOfBoundsCoordinates()
    {
        var buffer = new byte[16 * 16 * 4];
        var outLeft = FrameBufferPng.PixelAt(buffer, 16, 16, 16 * 4, 1, -1, 0);
        var outTop = FrameBufferPng.PixelAt(buffer, 16, 16, 16 * 4, 1, 0, -1);
        var outRight = FrameBufferPng.PixelAt(buffer, 16, 16, 16 * 4, 1, 16, 0);
        var outBottom = FrameBufferPng.PixelAt(buffer, 16, 16, 16 * 4, 1, 0, 16);

        Assert.Null(outLeft);
        Assert.Null(outTop);
        Assert.Null(outRight);
        Assert.Null(outBottom);
    }

    [Fact]
    public void DecodeToRgbHandlesXrgb8888Format()
    {
        // pixelFormat 1 is XRGB8888 (4 bytes per pixel: B, G, R, X in little endian)
        var buffer = new byte[4] { 0x30, 0x20, 0x10, 0xFF };
        var rgb = FrameBufferPng.DecodeToRgb(buffer, 1, 1, 4, 1);

        Assert.Equal(3, rgb.Length);
        Assert.Equal(0x10, rgb[0]); // R
        Assert.Equal(0x20, rgb[1]); // G
        Assert.Equal(0x30, rgb[2]); // B

        var pixel = FrameBufferPng.PixelAt(buffer, 1, 1, 4, 1, 0, 0);
        Assert.NotNull(pixel);
        Assert.Equal((0x10, 0x20, 0x30), pixel.Value);
    }

    [Fact]
    public void DecodeToRgbHandlesRgb565Format()
    {
        // pixelFormat 2 is RGB565 (2 bytes per pixel)
        // Red = 31 (full red, bits 15-11 -> 0xF800)
        ushort red565 = 0xF800;
        var buffer = BitConverter.GetBytes(red565);
        var rgb = FrameBufferPng.DecodeToRgb(buffer, 1, 1, 2, 2);

        Assert.Equal(3, rgb.Length);
        Assert.Equal(255, rgb[0]); // R: (31 * 255 + 15) / 31 = 255
        Assert.Equal(0, rgb[1]);   // G
        Assert.Equal(0, rgb[2]);   // B
    }

    [Fact]
    public void EncodeGeneratesValidPngMagicHeader()
    {
        var buffer = new byte[4 * 4 * 4];
        var png = FrameBufferPng.Encode(buffer, 4, 4, 4 * 4, 1);

        Assert.NotNull(png);
        Assert.True(png.Length > 8);
        // PNG magic: 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A
        Assert.Equal(0x89, png[0]);
        Assert.Equal((byte)'P', png[1]);
        Assert.Equal((byte)'N', png[2]);
        Assert.Equal((byte)'G', png[3]);
        Assert.Equal(0x0D, png[4]);
        Assert.Equal(0x0A, png[5]);
        Assert.Equal(0x1A, png[6]);
        Assert.Equal(0x0A, png[7]);
    }
}
