using Tallgrass.Core;
using Xunit;

namespace Tallgrass.Core.Tests;

public sealed class GamepadNavigatorTests
{
    private static HashSet<GamepadButton> Held(params GamepadButton[] buttons) => [.. buttons];

    [Fact]
    public void DpadFiresOnPressThenRepeatsAfterTheDelay()
    {
        var nav = new GamepadNavigator(TimeSpan.FromMilliseconds(400), TimeSpan.FromMilliseconds(100));
        Assert.Equal([NavAction.Down], nav.Update(Held(GamepadButton.DpadDown), TimeSpan.Zero));
        Assert.Empty(nav.Update(Held(GamepadButton.DpadDown), TimeSpan.FromMilliseconds(200)));
        Assert.Equal([NavAction.Down], nav.Update(Held(GamepadButton.DpadDown), TimeSpan.FromMilliseconds(400)));
        Assert.Empty(nav.Update(Held(GamepadButton.DpadDown), TimeSpan.FromMilliseconds(450)));
        Assert.Equal([NavAction.Down], nav.Update(Held(GamepadButton.DpadDown), TimeSpan.FromMilliseconds(500)));
    }

    [Fact]
    public void ReleasingAndPressingAgainFiresImmediately()
    {
        var nav = new GamepadNavigator();
        Assert.Equal([NavAction.Up], nav.Update(Held(GamepadButton.DpadUp), TimeSpan.Zero));
        Assert.Empty(nav.Update(Held(), TimeSpan.FromMilliseconds(10)));
        Assert.Equal([NavAction.Up], nav.Update(Held(GamepadButton.DpadUp), TimeSpan.FromMilliseconds(20)));
    }

    [Fact]
    public void AcceptBackAndShouldersFireOncePerPress()
    {
        var nav = new GamepadNavigator();
        Assert.Equal([NavAction.Accept], nav.Update(Held(GamepadButton.South), TimeSpan.Zero));
        Assert.Empty(nav.Update(Held(GamepadButton.South), TimeSpan.FromSeconds(5)));
        Assert.Equal([NavAction.Back], nav.Update(Held(GamepadButton.East), TimeSpan.FromSeconds(6)));
        Assert.Equal([NavAction.PreviousHub, NavAction.NextHub],
            nav.Update(Held(GamepadButton.LeftShoulder, GamepadButton.RightShoulder), TimeSpan.FromSeconds(7)));
    }

    [Fact]
    public void YButtonOpensSearchOncePerPress()
    {
        var nav = new GamepadNavigator();
        Assert.Equal([NavAction.Search], nav.Update(Held(GamepadButton.North), TimeSpan.Zero));
        Assert.Empty(nav.Update(Held(GamepadButton.North), TimeSpan.FromSeconds(5)));
    }

    [Fact]
    public void XButtonIsTheOptionActionOncePerPress()
    {
        var nav = new GamepadNavigator();
        Assert.Equal([NavAction.Option], nav.Update(Held(GamepadButton.West), TimeSpan.Zero));
        Assert.Empty(nav.Update(Held(GamepadButton.West), TimeSpan.FromSeconds(5)));
    }

    [Fact]
    public void AButtonHeldWhilePressingDpadStillMovesFocus()
    {
        var nav = new GamepadNavigator();
        nav.Update(Held(GamepadButton.South), TimeSpan.Zero);
        Assert.Equal([NavAction.Left], nav.Update(Held(GamepadButton.South, GamepadButton.DpadLeft), TimeSpan.FromMilliseconds(16)));
    }
}
