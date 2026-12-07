using Xunit;

namespace Tallgrass.Core.Tests;

public class CoverCompositorTests
{
    private static byte[] SyntheticTitleScreen(int width, int height, byte r, byte g, byte b)
    {
        var rgb = new byte[width * height * 3];
        for (var i = 0; i < rgb.Length; i += 3)
        {
            rgb[i] = r;
            rgb[i + 1] = g;
            rgb[i + 2] = b;
        }

        return rgb;
    }

    [Fact]
    public void ComposeGrowsCanvasByBorderOnEachSide()
    {
        var capture = SyntheticTitleScreen(20, 10, 200, 30, 40);

        var cover = CoverCompositor.Compose(capture, 20, 10, borderWidth: 5);

        Assert.Equal((20 + 10) * (10 + 10) * 3, cover.Length);
    }

    [Fact]
    public void ComposePreservesEveryCapturePixelUnchanged()
    {
        var capture = SyntheticTitleScreen(8, 6, 11, 22, 33);
        const int border = 4;
        const int width = 8;
        const int height = 6;

        var cover = CoverCompositor.Compose(capture, width, height, border);
        var coverWidth = width + (border * 2);

        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var o = (((y + border) * coverWidth) + (x + border)) * 3;
                Assert.Equal(11, cover[o]);
                Assert.Equal(22, cover[o + 1]);
                Assert.Equal(33, cover[o + 2]);
            }
        }
    }

    [Fact]
    public void ComposeFillsTheBorderWithTheBorderColorNotTheCapture()
    {
        var capture = SyntheticTitleScreen(8, 6, 11, 22, 33);
        const int border = 4;

        var cover = CoverCompositor.Compose(capture, 8, 6, border, borderColor: (99, 100, 101));
        var coverWidth = 8 + (border * 2);

        // Top-left corner and a mid-top-edge pixel: both outside the capture rectangle.
        Assert.Equal(99, cover[0]);
        Assert.Equal(100, cover[1]);
        Assert.Equal(101, cover[2]);

        var midTopEdge = (((coverWidth / 2)) * 3);
        Assert.Equal(99, cover[midTopEdge]);
    }

    [Fact]
    public void ComposeUsesDefaultBorderColorWhenNoneGiven()
    {
        var capture = SyntheticTitleScreen(4, 4, 5, 5, 5);

        var cover = CoverCompositor.Compose(capture, 4, 4);

        Assert.Equal(CoverCompositor.DefaultBorderColor.R, cover[0]);
        Assert.Equal(CoverCompositor.DefaultBorderColor.G, cover[1]);
        Assert.Equal(CoverCompositor.DefaultBorderColor.B, cover[2]);
    }

    [Fact]
    public void ComposeWithZeroBorderReturnsTheCaptureUnchanged()
    {
        var capture = SyntheticTitleScreen(3, 3, 1, 2, 3);

        var cover = CoverCompositor.Compose(capture, 3, 3, borderWidth: 0);

        Assert.Equal(capture, cover);
    }

    [Fact]
    public void ComposeRejectsMismatchedBufferLength()
    {
        var tooShort = new byte[10];

        Assert.Throws<ArgumentException>(() => CoverCompositor.Compose(tooShort, 4, 4));
    }

    [Fact]
    public void ComposeRejectsNegativeBorderWidth()
    {
        var capture = SyntheticTitleScreen(2, 2, 0, 0, 0);

        Assert.Throws<ArgumentOutOfRangeException>(() => CoverCompositor.Compose(capture, 2, 2, borderWidth: -1));
    }

    [Fact]
    public void ComposeToPngProducesAValidPngSizedForCaptureAndBorder()
    {
        var capture = SyntheticTitleScreen(16, 16, 40, 60, 80);

        var png = CoverCompositor.ComposeToPng(capture, 16, 16, borderWidth: 8);

        Assert.Equal(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }, png[..8]);
        var width = System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(png.AsSpan(16));
        var height = System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(png.AsSpan(20));
        Assert.Equal(32u, width);
        Assert.Equal(32u, height);
    }
}
