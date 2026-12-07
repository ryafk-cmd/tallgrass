using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V200-19 LF3 (look rules 4 and 5): the colour steps on the hero's blurred copy and the page ground's tint.</summary>
public class ArtColourTests
{
    private static byte[] Pixels(params (byte A, byte B, byte C)[] colours) =>
        [.. colours.SelectMany(c => new byte[] { c.A, c.B, c.C, 255 })];

    [Fact]
    public void SaturateKeepsGreyAndTheMeanAndPushesColourFromGrey()
    {
        var pixels = Pixels((128, 128, 128), (200, 150, 100));
        ArtColour.Saturate(pixels, 1.5);
        Assert.Equal(new byte[] { 128, 128, 128, 255 }, pixels[..4]);
        Assert.Equal(new byte[] { 225, 150, 75, 255 }, pixels[4..]); // mean 150 kept, each channel 1.5 x as far from it

        var bright = Pixels((250, 250, 10));
        ArtColour.Saturate(bright, 2);
        Assert.Equal(new byte[] { 255, 255, 0, 255 }, bright); // clamped, never past the pixel's alpha
    }

    [Fact]
    public void GroundTintIsClearForGreyWhiteAndBlackAndCarriesTheHueOfAColour()
    {
        var layer = ArtColour.GroundTint(Pixels((255, 255, 255), (90, 90, 90), (0, 0, 0), (0, 0, 200), (100, 200, 200)), 0.5);
        Assert.All(layer[..12], b => Assert.Equal(0, b)); // white, grey, black: the dark ground shows through unchanged

        // Fully saturated blue: its hue at full brightness, half opaque (premultiplied: 255 x 0.5).
        Assert.Equal(new byte[] { 0, 0, 128, 128 }, layer[12..16]);

        // Half saturated (max 200, min 100): a quarter opaque, the hue scaled to full brightness first.
        Assert.Equal(new byte[] { 32, 64, 64, 64 }, layer[16..20]);
        for (var i = 0; i < layer.Length; i += 4)
        {
            Assert.True(layer[i] <= layer[i + 3] && layer[i + 1] <= layer[i + 3] && layer[i + 2] <= layer[i + 3]); // valid premultiplied
        }
    }
}
