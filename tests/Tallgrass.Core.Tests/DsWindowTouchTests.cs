using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task D1-10: a click on the window lands on the right touch-screen pixel, and from there on the pointer
/// value melonDS reads, for every layout the player offers (the golden suite covers the default one against the real core).</summary>
public class DsWindowTouchTests
{
    private static StylusMapping.TouchPoint? Click(DsViewState view, int windowWidth, int windowHeight, int x, int y) =>
        StylusMapping.MapWindowPointToTouch(x, y, view.Place(windowWidth, windowHeight).Screen2, DsScreens.ScreenWidth, DsScreens.ScreenHeight);

    [Fact]
    public void StackedWindowClickOnYesIsTouchPixel120x82()
    {
        var hit = Click(new DsViewState(), 512, 768, 241, 549);

        Assert.Equal((120, 82), (hit!.Value.NativeX, hit.Value.NativeY));
    }

    [Fact]
    public void ClickOnTheTopScreenIsNotATouch()
    {
        Assert.Null(Click(new DsViewState(), 512, 768, 241, 100));
    }

    [Fact]
    public void SideBySideWindowClickHitsTheRightHandScreen()
    {
        var view = new DsViewState();
        view.Cycle();
        var (w, h) = view.WindowSize(2);

        var hit = Click(view, w, h, DsScreens.ScreenWidth * 2 + 241, 165);

        Assert.Equal((120, 82), (hit!.Value.NativeX, hit.Value.NativeY));
    }

    [Fact]
    public void SwappedWindowPutsTheTouchScreenOnTop()
    {
        var view = new DsViewState();
        view.Swap();

        var hit = Click(view, 512, 768, 241, 165);

        Assert.Equal((120, 82), (hit!.Value.NativeX, hit.Value.NativeY));
        Assert.Null(Click(view, 512, 768, 241, 549));
    }
}
