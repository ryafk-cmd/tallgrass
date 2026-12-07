using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>V200-18 A2 (look rule 11): sprites at a whole number of device pixels per game pixel, at least 96 epx on a party card,
/// never outgrowing a Dex cell's 64 epx box, at every common Windows display scale.</summary>
public class PixelScaleTests
{
    private const int Front = 64, Icon = 32;

    public static TheoryData<double> Scales => [1.0, 1.1, 1.25, 1.4, 1.49, 1.5, 1.75, 2.0, 2.25, 2.5, 3.0];

    [Theory]
    [MemberData(nameof(Scales))]
    public void APartyCardFrontIsAtLeast96AndAWholeMultipleAtEveryScale(double scale)
    {
        var k = PixelScale.Multiple(Front, 128, scale, roundDown: true, minEpx: 96);
        var side = PixelScale.Side(Front, k, scale);

        Assert.True(side >= 96 - 1e-9, $"{side} epx at {scale}");
        Assert.Equal(Front * k, side * scale, 6); // whole device pixels per game pixel
        Assert.True(k >= 2, $"{k}x at {scale}");
    }

    [Theory]
    [InlineData(1.0, 2)]
    [InlineData(1.25, 2)]
    [InlineData(1.5, 3)]
    [InlineData(1.75, 3)]
    [InlineData(2.0, 4)]
    [InlineData(1.4, 3)] // the floor alone gave 2 (91 epx), under the 96 px rule
    public void ThePartyFloorOnlyRaisesScalesThatFellUnder96(double scale, int expected) =>
        Assert.Equal(expected, PixelScale.Multiple(Front, 128, scale, roundDown: true, minEpx: 96));

    [Theory]
    [MemberData(nameof(Scales))]
    public void ADexCellIconNeverOutgrowsItsBoxAndIsAtLeastTwoDevicePixelsPerGamePixel(double scale)
    {
        var k = PixelScale.Multiple(Icon, 64, scale, roundDown: true);

        Assert.True(PixelScale.Side(Icon, k, scale) <= 64 + 1e-9);
        Assert.True(k >= 2);
    }

    [Theory]
    [InlineData(1.25, 3)] // rounding to nearest outgrows a 64 epx box at 125 % (76.8 epx): the reason Dex cells now round down
    [InlineData(1.0, 2)]
    public void RoundingToNearestKeepsItsOldAnswer(double scale, int expected) =>
        Assert.Equal(expected, PixelScale.Multiple(Icon, 64, scale, roundDown: false));

    [Theory]
    [InlineData(200, 2)]
    [InlineData(64, 2)]
    [InlineData(63, 1)]
    [InlineData(10, 1)] // never below 1x
    public void RoomCapsTheMultiple(double room, int expected) =>
        Assert.Equal(expected, PixelScale.Multiple(Icon, 64, 1.0, roundDown: true, roomEpx: room));

    [Fact]
    public void ABadSourceOrScaleStillGivesOneTimes()
    {
        Assert.Equal(1, PixelScale.Multiple(0, 64, 1.0, roundDown: true));
        Assert.Equal(2, PixelScale.Multiple(Icon, 64, 0, roundDown: true));
        Assert.Equal(64, PixelScale.Side(Icon, 2, 0));
    }
}
