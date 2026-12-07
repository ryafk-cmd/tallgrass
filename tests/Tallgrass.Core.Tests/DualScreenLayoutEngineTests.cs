using Xunit;

namespace Tallgrass.Core.Tests;

public class DualScreenLayoutEngineTests
{
    [Fact]
    public void VerticalStacksScreen2BelowScreen1AtASharedScale()
    {
        var result = DualScreenLayoutEngine.Compute(256, 192, 256, 192, 1024, 800, DualScreenLayout.Vertical, gap: 8);

        Assert.NotNull(result.Screen1);
        Assert.NotNull(result.Screen2);
        var s1 = result.Screen1!.Value;
        var s2 = result.Screen2!.Value;

        Assert.Equal(2, s1.Scale);
        Assert.Equal(512, s1.Width);
        Assert.Equal(384, s1.Height);
        Assert.Equal(256, s1.X);
        Assert.Equal(12, s1.Y);

        Assert.Equal(2, s2.Scale);
        Assert.Equal(256, s2.X);
        Assert.Equal(404, s2.Y); // s1.Y + s1.Height + gap
        Assert.False(s1.Rotated);
    }

    [Fact]
    public void VerticalCentersANarrowerSecondScreenWithinTheCombinedWidth()
    {
        // 3DS-shaped: top screen wider (400) than bottom (320); at scale 1 the narrower bottom screen
        // should sit centered within the 400px-wide column, not flush left.
        var result = DualScreenLayoutEngine.Compute(400, 240, 320, 240, 400, 481, DualScreenLayout.Vertical, gap: 1);

        var s1 = result.Screen1!.Value;
        var s2 = result.Screen2!.Value;
        Assert.Equal(1, s1.Scale);
        Assert.Equal(0, s1.X);
        Assert.Equal(40, s2.X); // (400 - 320) / 2
    }

    [Fact]
    public void SideBySidePlacesScreen2RightOfScreen1AtASharedScale()
    {
        var result = DualScreenLayoutEngine.Compute(256, 192, 256, 192, 1032, 500, DualScreenLayout.SideBySide, gap: 8);

        var s1 = result.Screen1!.Value;
        var s2 = result.Screen2!.Value;

        Assert.Equal(2, s1.Scale);
        Assert.Equal(0, s1.X);
        Assert.Equal(58, s1.Y);
        Assert.Equal(520, s2.X); // s1.X + s1.Width + gap
        Assert.Equal(58, s2.Y);
    }

    [Fact]
    public void SideBySideCentersEachScreenVerticallyWhenTheyDifferInHeight()
    {
        var result = DualScreenLayoutEngine.Compute(100, 50, 80, 100, 200, 100, DualScreenLayout.SideBySide, gap: 0);

        var s1 = result.Screen1!.Value;
        var s2 = result.Screen2!.Value;

        Assert.Equal(1, s1.Scale);
        Assert.Equal(10, s1.X);
        Assert.Equal(25, s1.Y); // centered within the combined 100px height
        Assert.Equal(110, s2.X);
        Assert.Equal(0, s2.Y);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void SingleShowsExactlyOneScreenFitToTheWholeWindow(int activeScreen)
    {
        var result = DualScreenLayoutEngine.Compute(256, 192, 256, 192, 1024, 768, DualScreenLayout.Swap, activeScreen: activeScreen);

        var shown = activeScreen == 1 ? result.Screen1 : result.Screen2;
        var hidden = activeScreen == 1 ? result.Screen2 : result.Screen1;

        Assert.NotNull(shown);
        Assert.Null(hidden);
        Assert.Equal(4, shown!.Value.Scale); // IntegerScaling.Fit(256,192,1024,768) -> scale 4, fills exactly
        Assert.Equal(1024, shown.Value.Width);
        Assert.Equal(768, shown.Value.Height);
    }

    [Fact]
    public void HybridFillsTheWindowWithThePrimaryAndPinsTheSecondaryToTheBottomRightCorner()
    {
        var result = DualScreenLayoutEngine.Compute(256, 192, 256, 192, 1024, 768, DualScreenLayout.Hybrid, gap: 8, activeScreen: 1);

        var primary = result.Screen1!.Value;
        var secondary = result.Screen2!.Value;

        Assert.Equal(4, primary.Scale);
        Assert.Equal(1024, primary.Width);
        Assert.Equal(768, primary.Height);

        // Corner box is windowWidth/3 x windowHeight/3 = 341x256; the largest integer fit for a 256x192
        // screen inside that is scale 1 (a 2x fit would be 512x384, too big for the 341-wide box).
        Assert.Equal(1, secondary.Scale);
        Assert.Equal(256, secondary.Width);
        Assert.Equal(192, secondary.Height);
        Assert.Equal(1024 - 8 - 256, secondary.X);
        Assert.Equal(768 - 8 - 192, secondary.Y);
    }

    [Fact]
    public void HybridWithActiveScreen2SwapsWhichScreenIsLarge()
    {
        var result = DualScreenLayoutEngine.Compute(256, 192, 256, 192, 1024, 768, DualScreenLayout.Hybrid, activeScreen: 2);

        Assert.Equal(4, result.Screen2!.Value.Scale); // screen 2 is now the primary, filling the window
        Assert.Equal(1, result.Screen1!.Value.Scale); // screen 1 is now the small corner screen
    }

    [Fact]
    public void RotationSwapsEachScreensEffectiveWidthAndHeightAndFlagsThePlacement()
    {
        // A 256x192 screen rotated 90 degrees has a 192x256 footprint; fit into a 192-wide, 256-tall
        // window and it should fill it exactly at scale 1 (fitting it un-rotated would not).
        var result = DualScreenLayoutEngine.Compute(256, 192, 256, 192, 192, 256, DualScreenLayout.Swap, rotation: ScreenRotation.Clockwise90);

        var s1 = result.Screen1!.Value;
        Assert.True(s1.Rotated);
        Assert.Equal(1, s1.Scale);
        Assert.Equal(192, s1.Width);
        Assert.Equal(256, s1.Height);
    }

    [Fact]
    public void UpsideDownRotationDoesNotSwapWidthAndHeight()
    {
        // 180 degrees flips the content but keeps the same footprint shape (256 wide, 192 tall) — only a
        // quarter turn (90/270) should swap the two, since only then is the screen "on its side".
        var result = DualScreenLayoutEngine.Compute(256, 192, 256, 192, 256, 192, DualScreenLayout.Swap, rotation: ScreenRotation.UpsideDown);

        var s1 = result.Screen1!.Value;
        Assert.True(s1.Rotated);
        Assert.Equal(1, s1.Scale);
        Assert.Equal(256, s1.Width);
        Assert.Equal(192, s1.Height);
    }

    [Fact]
    public void CounterClockwise90AlsoSwapsWidthAndHeight()
    {
        var result = DualScreenLayoutEngine.Compute(256, 192, 256, 192, 192, 256, DualScreenLayout.Swap, rotation: ScreenRotation.CounterClockwise90);

        var s1 = result.Screen1!.Value;
        Assert.True(s1.Rotated);
        Assert.Equal(192, s1.Width);
        Assert.Equal(256, s1.Height);
    }

    [Fact]
    public void NoRotationNeverFlagsThePlacementAsRotated()
    {
        var result = DualScreenLayoutEngine.Compute(256, 192, 256, 192, 1024, 768, DualScreenLayout.Vertical);

        Assert.False(result.Screen1!.Value.Rotated);
        Assert.False(result.Screen2!.Value.Rotated);
    }

    [Theory]
    [InlineData(0, 192, 256, 192)]
    [InlineData(256, 0, 256, 192)]
    [InlineData(256, 192, 0, 192)]
    [InlineData(256, 192, 256, 0)]
    public void RejectsNonPositiveScreenDimensions(int w1, int h1, int w2, int h2)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            DualScreenLayoutEngine.Compute(w1, h1, w2, h2, 1024, 768, DualScreenLayout.Vertical));
    }

    [Theory]
    [InlineData(0, 768)]
    [InlineData(1024, 0)]
    public void RejectsNonPositiveWindowDimensions(int windowWidth, int windowHeight)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            DualScreenLayoutEngine.Compute(256, 192, 256, 192, windowWidth, windowHeight, DualScreenLayout.Vertical));
    }

    [Fact]
    public void RejectsANegativeGap()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            DualScreenLayoutEngine.Compute(256, 192, 256, 192, 1024, 768, DualScreenLayout.Vertical, gap: -1));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(3)]
    public void RejectsAnActiveScreenOtherThan1Or2(int activeScreen)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            DualScreenLayoutEngine.Compute(256, 192, 256, 192, 1024, 768, DualScreenLayout.Swap, activeScreen: activeScreen));
    }

    [Fact]
    public void EveryScaleIsAtLeastOneEvenWhenTheWindowIsSmallerThanTheScreens()
    {
        var result = DualScreenLayoutEngine.Compute(256, 192, 256, 192, 100, 100, DualScreenLayout.Vertical);

        Assert.Equal(1, result.Screen1!.Value.Scale);
        Assert.Equal(1, result.Screen2!.Value.Scale);
    }
}
