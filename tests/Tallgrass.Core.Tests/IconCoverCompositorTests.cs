using Xunit;

namespace Tallgrass.Core.Tests;

public class IconCoverCompositorTests
{
    /// <summary>A 2x1 icon: left pixel one color, right pixel another — enough to prove the upscale
    /// produces solid factor-by-factor blocks (nearest-neighbor), not a blend.</summary>
    private static byte[] TwoColorIcon((byte R, byte G, byte B) left, (byte R, byte G, byte B) right) =>
    [
        left.R, left.G, left.B,
        right.R, right.G, right.B,
    ];

    [Fact]
    public void UpscalesEachSourcePixelIntoASolidFactorByFactorBlock()
    {
        var icon = TwoColorIcon((10, 20, 30), (40, 50, 60));

        var cover = IconCoverCompositor.Compose(icon, 2, 1, upscale: 3, borderWidth: 0);
        const int width = 6; // 2 * 3

        for (var y = 0; y < 3; y++)
        {
            for (var x = 0; x < 3; x++)
            {
                var o = ((y * width) + x) * 3;
                Assert.Equal(10, cover[o]);
                Assert.Equal(20, cover[o + 1]);
                Assert.Equal(30, cover[o + 2]);
            }

            for (var x = 3; x < 6; x++)
            {
                var o = ((y * width) + x) * 3;
                Assert.Equal(40, cover[o]);
                Assert.Equal(50, cover[o + 1]);
                Assert.Equal(60, cover[o + 2]);
            }
        }
    }

    [Fact]
    public void ComposeSizesTheCanvasForTheUpscaledIconPlusTheBorder()
    {
        var icon = new byte[32 * 32 * 3];

        var cover = IconCoverCompositor.Compose(icon, 32, 32, upscale: 5, borderWidth: 16);

        // (32*5 + 16*2) in each dimension, same shape CoverCompositor.Compose already guarantees.
        Assert.Equal(((32 * 5) + 32) * ((32 * 5) + 32) * 3, cover.Length);
    }

    [Fact]
    public void ComposeUsesCoverCompositorsBorderColorAndFraming()
    {
        var icon = TwoColorIcon((1, 1, 1), (2, 2, 2));

        var cover = IconCoverCompositor.Compose(icon, 2, 1, upscale: 2, borderWidth: 3, borderColor: (9, 8, 7));

        // Top-left corner sits in the border, outside the upscaled icon entirely.
        Assert.Equal(9, cover[0]);
        Assert.Equal(8, cover[1]);
        Assert.Equal(7, cover[2]);
    }

    [Fact]
    public void ComposeToPngProducesAValidPngSizedForTheUpscaledIconAndBorder()
    {
        var icon = new byte[32 * 32 * 3];

        var png = IconCoverCompositor.ComposeToPng(icon, 32, 32, upscale: 5, borderWidth: 16);

        Assert.Equal(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }, png[..8]);
        var width = System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(png.AsSpan(16));
        var height = System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(png.AsSpan(20));
        Assert.Equal((32u * 5) + 32, width);
        Assert.Equal((32u * 5) + 32, height);
    }

    [Fact]
    public void RejectsNonPositiveUpscale()
    {
        var icon = new byte[32 * 32 * 3];

        Assert.Throws<ArgumentOutOfRangeException>(() => IconCoverCompositor.Compose(icon, 32, 32, upscale: 0));
    }

    [Fact]
    public void RejectsMismatchedIconBufferLength()
    {
        var tooShort = new byte[10];

        Assert.Throws<ArgumentException>(() => IconCoverCompositor.Compose(tooShort, 32, 32));
    }

    [Fact]
    public void DefaultUpscaleMatchesTheDocumentedConstant()
    {
        Assert.Equal(5, IconCoverCompositor.DefaultUpscale);
    }
}
