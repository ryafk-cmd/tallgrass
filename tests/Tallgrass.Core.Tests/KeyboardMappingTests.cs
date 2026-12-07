using Xunit;

namespace Tallgrass.Core.Tests;

public class KeyboardMappingTests
{
    [Theory]
    [InlineData(PlayerKey.Up, JoypadButton.Up)]
    [InlineData(PlayerKey.Down, JoypadButton.Down)]
    [InlineData(PlayerKey.Left, JoypadButton.Left)]
    [InlineData(PlayerKey.Right, JoypadButton.Right)]
    [InlineData(PlayerKey.X, JoypadButton.A)]
    [InlineData(PlayerKey.Z, JoypadButton.B)]
    [InlineData(PlayerKey.Enter, JoypadButton.Start)]
    [InlineData(PlayerKey.Backspace, JoypadButton.Select)]
    public void DefaultMapsEveryKeyToTheExpectedAction(PlayerKey key, JoypadButton expected)
    {
        Assert.True(KeyboardMapping.Default.TryMap(key, out var action));
        Assert.Equal(expected, action);
    }

    [Fact]
    public void CustomMappingOnlyKnowsWhatItWasGiven()
    {
        var mapping = new KeyboardMapping(new Dictionary<PlayerKey, JoypadButton> { [PlayerKey.Up] = JoypadButton.Start });

        Assert.True(mapping.TryMap(PlayerKey.Up, out var up));
        Assert.Equal(JoypadButton.Start, up);
        Assert.False(mapping.TryMap(PlayerKey.Down, out _));
    }
}
