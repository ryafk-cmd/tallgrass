using Tallgrass.Core;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V115-8: the accent sampled from a cover picture for a game the catalogue has no colour for.</summary>
public sealed class CoverAccentTests
{
    private static PngReader.Image Solid(int w, int h, byte r, byte g, byte b, Func<int, int, bool>? paint = null)
    {
        var rgba = new byte[w * h * 4];
        for (var y = 0; y < h; y++)
        {
            for (var x = 0; x < w; x++)
            {
                var i = (y * w + x) * 4;
                var on = paint is null || paint(x, y);
                rgba[i] = on ? r : (byte)20;
                rgba[i + 1] = on ? g : (byte)20;
                rgba[i + 2] = on ? b : (byte)20;
                rgba[i + 3] = 255;
            }
        }

        return new PngReader.Image(w, h, rgba);
    }

    [Fact]
    public void TheDominantColourWinsOverTheDarkBackground()
    {
        // A mostly black picture with a red band: the accent is red, and it reads on the dark surface.
        var hex = CoverAccent.Sample(Solid(160, 144, 220, 30, 30, (x, _) => x < 50));
        Assert.NotNull(hex);
        var (_, r, g, b) = Contrast.Parse(hex);
        Assert.True(r > g + 80 && r > b + 80, hex);
        Assert.True(Contrast.Ratio(hex, CoverAccent.Surface) >= CoverAccent.MinRatio);
    }

    [Fact]
    public void ADarkColourIsLiftedUntilItContrasts()
    {
        var lifted = CoverAccent.Lift("#101060");
        Assert.True(Contrast.Ratio(lifted, CoverAccent.Surface) >= CoverAccent.MinRatio, lifted);
    }

    [Fact]
    public void AGreyOrBlackPictureHasNoAccent()
    {
        Assert.Null(CoverAccent.Sample(Solid(160, 144, 90, 90, 90)));
        Assert.Null(CoverAccent.Sample(Solid(160, 144, 0, 0, 0)));
    }

    [Fact]
    public void TwoDifferentlyColouredHacksGetDifferentAccents()
    {
        var a = CoverAccent.Sample(Solid(160, 144, 200, 40, 40));
        var b = CoverAccent.Sample(Solid(160, 144, 40, 80, 220));
        Assert.NotNull(a);
        Assert.NotNull(b);
        Assert.NotEqual(a, b);
    }
}
