using Xunit;

namespace Tallgrass.Core.Tests;

public class ControllerMappingTests
{
    [Theory]
    [InlineData(GamepadKind.Xbox)]
    [InlineData(GamepadKind.PlayStation)]
    [InlineData(GamepadKind.Other)]
    public void XboxPlayStationAndOtherMapSouthToAAndEastToB(GamepadKind kind)
    {
        var mapping = ControllerMapping.DefaultFor(kind);

        Assert.True(mapping.TryMap(GamepadButton.South, out var south));
        Assert.Equal(JoypadButton.A, south);
        Assert.True(mapping.TryMap(GamepadButton.East, out var east));
        Assert.Equal(JoypadButton.B, east);
    }

    [Fact]
    public void SwitchProFlipsSouthAndEastToMatchThePrintedLabel()
    {
        var mapping = ControllerMapping.DefaultFor(GamepadKind.SwitchPro);

        Assert.True(mapping.TryMap(GamepadButton.South, out var south));
        Assert.Equal(JoypadButton.B, south);
        Assert.True(mapping.TryMap(GamepadButton.East, out var east));
        Assert.Equal(JoypadButton.A, east);
    }

    [Theory]
    [InlineData(GamepadKind.Xbox)]
    [InlineData(GamepadKind.PlayStation)]
    [InlineData(GamepadKind.SwitchPro)]
    [InlineData(GamepadKind.Other)]
    public void EveryDefaultMapsAllFourDirectionsStartAndSelect(GamepadKind kind)
    {
        var mapping = ControllerMapping.DefaultFor(kind);

        Assert.True(mapping.TryMap(GamepadButton.DpadUp, out var up));
        Assert.Equal(JoypadButton.Up, up);
        Assert.True(mapping.TryMap(GamepadButton.DpadDown, out var down));
        Assert.Equal(JoypadButton.Down, down);
        Assert.True(mapping.TryMap(GamepadButton.DpadLeft, out var left));
        Assert.Equal(JoypadButton.Left, left);
        Assert.True(mapping.TryMap(GamepadButton.DpadRight, out var right));
        Assert.Equal(JoypadButton.Right, right);
        Assert.True(mapping.TryMap(GamepadButton.Start, out var start));
        Assert.Equal(JoypadButton.Start, start);
        Assert.True(mapping.TryMap(GamepadButton.Back, out var back));
        Assert.Equal(JoypadButton.Select, back);
    }

    [Fact]
    public void TryMapReturnsFalseForAnUnboundPhysicalButton()
    {
        var mapping = ControllerMapping.DefaultFor(GamepadKind.Xbox);

        Assert.False(mapping.TryMap(GamepadButton.LeftShoulder, out _));
    }

    [Fact]
    public void BindingsIsACopyNotALiveViewOfTheConstructorArgument()
    {
        var source = new Dictionary<GamepadButton, JoypadButton> { [GamepadButton.South] = JoypadButton.A };
        var mapping = new ControllerMapping(source);

        source[GamepadButton.South] = JoypadButton.B;

        Assert.True(mapping.TryMap(GamepadButton.South, out var stillA));
        Assert.Equal(JoypadButton.A, stillA);
    }
}
