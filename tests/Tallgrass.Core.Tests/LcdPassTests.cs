using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V200-25b S4: when the Player draws the LCD filter as the tiled mask, and the mask it tiles (plans/V200-25.md D4, D8).</summary>
public sealed class LcdPassTests
{
    [Fact]
    public void LcdUsesMaskFromThree()
    {
        for (var k = 3; k <= 17; k++)
        {
            Assert.Equal(LcdPass.Mask, LcdMask.PassFor(HandheldFilter.Lcd, k, 240, 160));
        }
    }

    [Fact]
    public void LcdTwoKeepsRects()
    {
        Assert.Equal(LcdPass.Rects, LcdMask.PassFor(HandheldFilter.Lcd, 2, 240, 160));
        Assert.Equal(LcdPass.Rects, LcdMask.PassFor(HandheldFilter.Lcd, 1, 240, 160));
        // Over the 4096 cap (a huge whole-pixel window) the mask falls back to the old rectangles.
        Assert.Equal(LcdPass.Rects, LcdMask.PassFor(HandheldFilter.Lcd, 18, 240, 160));
        Assert.Equal(LcdPass.Mask, LcdMask.PassFor(HandheldFilter.Lcd, 17, 240, 160));
    }

    [Fact]
    public void CrtKeepsRects()
    {
        foreach (var k in new[] { 1, 2, 3, 4, 8 })
        {
            Assert.Equal(LcdPass.Rects, LcdMask.PassFor(HandheldFilter.Crt, k, 240, 160));
            Assert.Equal(LcdPass.Rects, LcdMask.PassFor(HandheldFilter.None, k, 240, 160));
        }
    }

    [Fact]
    public void LookFollowsGameOverrideFilter()
    {
        var prefs = new DisplayPrefs();
        var lcdHere = GameOverrides.EffectiveFilter(prefs, new GameSettings { FilterOverride = HandheldFilter.Lcd }, GameSystem.GameBoyColor);
        Assert.Equal(LcdPass.Mask, LcdMask.PassFor(lcdHere, 4, 160, 144));
        var lcdEverywhere = prefs.WithFilter(GameSystem.GameBoyColor, HandheldFilter.Lcd);
        var noneHere = GameOverrides.EffectiveFilter(lcdEverywhere, new GameSettings { FilterOverride = HandheldFilter.None }, GameSystem.GameBoyColor);
        Assert.Equal(LcdPass.Rects, LcdMask.PassFor(noneHere, 4, 160, 144));
    }

    [Fact]
    public void TileRepeatsTheCell()
    {
        const int k = 4, w = 3, h = 2;
        var cell = LcdMask.Cell(k);
        var tile = LcdMask.Tile(k, w, h);
        Assert.Equal(w * k * h * k * 4, tile.Length);
        for (var y = 0; y < h * k; y++)
        {
            for (var x = 0; x < w * k; x++)
            {
                for (var c = 0; c < 4; c++)
                {
                    Assert.Equal(cell[(((y % k) * k) + (x % k)) * 4 + c], tile[((y * w * k) + x) * 4 + c]);
                }
            }
        }
    }
}
