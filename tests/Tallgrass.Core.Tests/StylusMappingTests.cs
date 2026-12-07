using Xunit;

namespace Tallgrass.Core.Tests;

public class StylusMappingTests
{
    private const int NativeWidth = 256;
    private const int NativeHeight = 192;

    [Fact]
    public void ReturnsNullWhenTheTouchScreenIsNotShown()
    {
        var result = StylusMapping.MapWindowPointToTouch(100, 100, null, NativeWidth, NativeHeight);
        Assert.Null(result);
    }

    [Theory]
    [InlineData(99, 150)] // left of the placement
    [InlineData(613, 150)] // right of the placement (100 + 512 + 1)
    [InlineData(150, 49)] // above the placement
    [InlineData(150, 435)] // below the placement (50 + 384 + 1)
    public void ReturnsNullForAWindowPointOutsideThePlacement(int windowX, int windowY)
    {
        var placement = new ScreenPlacement(2, 100, 50, 512, 384, Rotated: false);
        var result = StylusMapping.MapWindowPointToTouch(windowX, windowY, placement, NativeWidth, NativeHeight);
        Assert.Null(result);
    }

    [Fact]
    public void MapsTheTopLeftPixelToTheMinimumPointerCoordinates()
    {
        var placement = new ScreenPlacement(2, 100, 50, 512, 384, Rotated: false);
        var result = StylusMapping.MapWindowPointToTouch(100, 50, placement, NativeWidth, NativeHeight);

        Assert.NotNull(result);
        Assert.Equal(0, result!.Value.NativeX);
        Assert.Equal(0, result.Value.NativeY);
        Assert.Equal(StylusMapping.LibretroPointerMin, result.Value.PointerX);
        Assert.Equal(StylusMapping.LibretroPointerMin, result.Value.PointerY);
    }

    [Fact]
    public void MapsTheBottomRightPixelToTheMaximumPointerCoordinates()
    {
        var placement = new ScreenPlacement(2, 100, 50, 512, 384, Rotated: false);
        // Last displayed column/row: X = 100 + 512 - 1, Y = 50 + 384 - 1.
        var result = StylusMapping.MapWindowPointToTouch(611, 433, placement, NativeWidth, NativeHeight);

        Assert.NotNull(result);
        Assert.Equal(NativeWidth - 1, result!.Value.NativeX);
        Assert.Equal(NativeHeight - 1, result.Value.NativeY);
        Assert.Equal(StylusMapping.LibretroPointerMax, result.Value.PointerX);
        Assert.Equal(StylusMapping.LibretroPointerMax, result.Value.PointerY);
    }

    [Fact]
    public void MapsTheCenterNearZeroPointerCoordinates()
    {
        var placement = new ScreenPlacement(1, 0, 0, NativeWidth, NativeHeight, Rotated: false);
        var result = StylusMapping.MapWindowPointToTouch(NativeWidth / 2, NativeHeight / 2, placement, NativeWidth, NativeHeight);

        Assert.NotNull(result);
        // Not required to be exactly 0 (integer scaling), but must be close to center and within range.
        Assert.InRange(result!.Value.PointerX, -2000, 2000);
        Assert.InRange(result.Value.PointerY, -2000, 2000);
    }

    [Fact]
    public void Clockwise90MapsTheDisplayedTopLeftToTheNativeBottomLeft()
    {
        // Footprint after a 90-degree clockwise rotation of a 256x192 screen is 192x256.
        var placement = new ScreenPlacement(1, 0, 0, NativeHeight, NativeWidth, Rotated: true);
        var result = StylusMapping.MapWindowPointToTouch(0, 0, placement, NativeWidth, NativeHeight, ScreenRotation.Clockwise90);

        Assert.NotNull(result);
        Assert.Equal(0, result!.Value.NativeX);
        Assert.Equal(NativeHeight - 1, result.Value.NativeY);
    }

    [Fact]
    public void Clockwise90MapsTheDisplayedTopRightToTheNativeTopLeft()
    {
        var placement = new ScreenPlacement(1, 0, 0, NativeHeight, NativeWidth, Rotated: true);
        var result = StylusMapping.MapWindowPointToTouch(NativeHeight - 1, 0, placement, NativeWidth, NativeHeight, ScreenRotation.Clockwise90);

        Assert.NotNull(result);
        Assert.Equal(0, result!.Value.NativeX);
        Assert.Equal(0, result.Value.NativeY);
    }

    [Fact]
    public void CounterClockwise90MapsTheDisplayedTopLeftToTheNativeTopRight()
    {
        var placement = new ScreenPlacement(1, 0, 0, NativeHeight, NativeWidth, Rotated: true);
        var result = StylusMapping.MapWindowPointToTouch(0, 0, placement, NativeWidth, NativeHeight, ScreenRotation.CounterClockwise90);

        Assert.NotNull(result);
        Assert.Equal(NativeWidth - 1, result!.Value.NativeX);
        Assert.Equal(0, result.Value.NativeY);
    }

    [Fact]
    public void UpsideDownMapsTheDisplayedTopLeftToTheNativeBottomRight()
    {
        // 180 degrees keeps the same footprint shape (no width/height swap).
        var placement = new ScreenPlacement(1, 0, 0, NativeWidth, NativeHeight, Rotated: true);
        var result = StylusMapping.MapWindowPointToTouch(0, 0, placement, NativeWidth, NativeHeight, ScreenRotation.UpsideDown);

        Assert.NotNull(result);
        Assert.Equal(NativeWidth - 1, result!.Value.NativeX);
        Assert.Equal(NativeHeight - 1, result.Value.NativeY);
    }

    [Fact]
    public void WorksTogetherWithDualScreenLayoutEngineForARealVerticalLayout()
    {
        // End-to-end: compute a real dual-screen layout, then click on the bottom (touch) screen's top-left
        // corner through the same placement the layout engine produced.
        var layout = DualScreenLayoutEngine.Compute(256, 192, 256, 192, 1024, 800, DualScreenLayout.Vertical, gap: 8);
        var result = StylusMapping.MapWindowPointToTouch(layout.Screen2!.Value.X, layout.Screen2.Value.Y, layout.Screen2, NativeWidth, NativeHeight);

        Assert.NotNull(result);
        Assert.Equal(0, result!.Value.NativeX);
        Assert.Equal(0, result.Value.NativeY);
    }

    [Fact]
    public void ReturnsNullWhenSwapIsShowingOnlyTheTopScreen()
    {
        var layout = DualScreenLayoutEngine.Compute(256, 192, 256, 192, 1024, 768, DualScreenLayout.Swap, activeScreen: 1);

        // The touch screen is conventionally screen 2 (bottom); Swap with activeScreen 1 leaves it null.
        var result = StylusMapping.MapWindowPointToTouch(500, 400, layout.Screen2, NativeWidth, NativeHeight);

        Assert.Null(result);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(-1, 192)]
    [InlineData(256, 0)]
    public void RejectsNonPositiveNativeDimensions(int width, int height)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            StylusMapping.MapWindowPointToTouch(0, 0, new ScreenPlacement(1, 0, 0, 256, 192, false), width, height));
    }
}
