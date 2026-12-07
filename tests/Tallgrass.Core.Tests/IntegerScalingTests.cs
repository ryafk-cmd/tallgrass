using Xunit;

namespace Tallgrass.Core.Tests;

public class IntegerScalingTests
{
    [Fact]
    public void PicksTheLargestWholeScaleThatFits()
    {
        var result = IntegerScaling.Fit(baseWidth: 160, baseHeight: 144, windowWidth: 640, windowHeight: 576);

        Assert.Equal(4, result.Scale);
        Assert.Equal(640, result.Width);
        Assert.Equal(576, result.Height);
    }

    [Fact]
    public void IsLimitedByTheShorterDimension()
    {
        // 3x fits width (480 <= 500) but only 2x fits height (288 <= 300, 432 > 300).
        var result = IntegerScaling.Fit(160, 144, 500, 300);

        Assert.Equal(2, result.Scale);
    }

    [Fact]
    public void NeverGoesBelowScale1EvenWhenTheWindowIsSmallerThanTheFrame()
    {
        var result = IntegerScaling.Fit(160, 144, 100, 100);

        Assert.Equal(1, result.Scale);
        Assert.Equal(160, result.Width);
        Assert.Equal(144, result.Height);
    }

    [Fact]
    public void CentersTheScaledFrameInsideTheWindow()
    {
        var result = IntegerScaling.Fit(160, 144, 640, 600);

        Assert.Equal(4, result.Scale); // width-limited: 640/160=4, height 600/144=4.16 -> 4
        Assert.Equal((640 - 640) / 2, result.X);
        Assert.Equal((600 - 576) / 2, result.Y);
    }

    [Fact]
    public void RejectsNonPositiveBaseDimensions()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => IntegerScaling.Fit(0, 144, 640, 480));
        Assert.Throws<ArgumentOutOfRangeException>(() => IntegerScaling.Fit(160, -1, 640, 480));
    }
}
