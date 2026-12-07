using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V200-11: the box blur behind the hero and page background (plans/V200-11.md).</summary>
public class BoxBlurTests
{
    private static byte[] Flat(int w, int h, byte value) => [.. Enumerable.Repeat(value, w * h * 4)];

    [Fact]
    public void AFlatPictureStaysExactlyFlat()
    {
        var pixels = Flat(48, 27, 137);
        BoxBlur.Apply(pixels, 48, 27, 2);
        Assert.All(pixels, b => Assert.Equal(137, b));
    }

    [Fact]
    public void AHardEdgeBecomesAGradientAndKeepsItsAverage()
    {
        const int w = 32, h = 4;
        var pixels = new byte[w * h * 4];
        for (var y = 0; y < h; y++)
        {
            for (var x = w / 2; x < w; x++)
            {
                for (var c = 0; c < 4; c++)
                {
                    pixels[((y * w) + x) * 4 + c] = 255;
                }
            }
        }

        var before = pixels.Sum(b => (long)b);
        BoxBlur.Apply(pixels, w, h, 2);
        byte At(int x) => pixels[x * 4];
        Assert.Equal(0, At(0));
        Assert.Equal(255, At(w - 1));
        Assert.InRange(At((w / 2) - 1), 40, 215); // the edge is spread over several pixels
        Assert.InRange(At(w / 2), 40, 215);
        for (var x = 1; x < w; x++)
        {
            Assert.True(At(x) >= At(x - 1), $"not monotonic at {x}");
        }

        Assert.InRange(pixels.Sum(b => (long)b), before * 0.97, before * 1.03);
    }

    [Fact]
    public void ABadSizeIsRefusedAndNoRadiusDoesNothing()
    {
        Assert.Throws<ArgumentException>(() => BoxBlur.Apply(new byte[10], 4, 4, 2));
        var pixels = new byte[] { 1, 2, 3, 4 };
        BoxBlur.Apply(pixels, 1, 1, 0);
        Assert.Equal(new byte[] { 1, 2, 3, 4 }, pixels);
    }
}
