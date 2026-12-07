using Xunit;

namespace Tallgrass.Core.Tests;

public class ControllerProfileStoreTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("tallgrass-controllers-").FullName;

    public void Dispose()
    {
        Directory.Delete(_root, recursive: true);
        GC.SuppressFinalize(this);
    }

    [Fact]
    public void GetMappingReturnsTheDefaultWhenNothingWasEverSaved()
    {
        var store = new ControllerProfileStore(_root);

        var mapping = store.GetMapping("device-1", GameSystem.GameBoy, GamepadKind.Xbox);

        Assert.True(mapping.TryMap(GamepadButton.South, out var south));
        Assert.Equal(JoypadButton.A, south);
        Assert.False(store.HasSavedMapping("device-1", GameSystem.GameBoy));
    }

    [Fact]
    public void SaveThenGetRoundTripsACustomMapping()
    {
        var store = new ControllerProfileStore(_root);
        var custom = new ControllerMapping(new Dictionary<GamepadButton, JoypadButton>
        {
            [GamepadButton.South] = JoypadButton.Start,
        });

        store.SaveMapping("device-1", GameSystem.GameBoy, custom);
        var loaded = store.GetMapping("device-1", GameSystem.GameBoy, GamepadKind.Xbox);

        Assert.True(loaded.TryMap(GamepadButton.South, out var south));
        Assert.Equal(JoypadButton.Start, south);
    }

    [Fact]
    public void ASavedGbaMappingWithoutLAndRKeepsThemOnTheShoulders()
    {
        var store = new ControllerProfileStore(_root);
        var custom = new ControllerMapping(new Dictionary<GamepadButton, JoypadButton>
        {
            [GamepadButton.South] = JoypadButton.B,
        });
        store.SaveMapping("device-1", GameSystem.GameBoyAdvance, custom);
        store.SaveMapping("device-1", GameSystem.GameBoy, custom);

        var gba = store.GetMapping("device-1", GameSystem.GameBoyAdvance, GamepadKind.Xbox);
        Assert.True(gba.TryMap(GamepadButton.LeftShoulder, out var left));
        Assert.Equal(JoypadButton.L, left);
        Assert.True(gba.TryMap(GamepadButton.RightShoulder, out var right));
        Assert.Equal(JoypadButton.R, right);
        Assert.True(gba.TryMap(GamepadButton.South, out var south));
        Assert.Equal(JoypadButton.B, south);

        // Game Boy has no L/R, and a shoulder the player already bound to something else stays theirs.
        Assert.False(store.GetMapping("device-1", GameSystem.GameBoy, GamepadKind.Xbox).TryMap(GamepadButton.LeftShoulder, out _));
        store.SaveMapping("device-1", GameSystem.GameBoyAdvance, new ControllerMapping(new Dictionary<GamepadButton, JoypadButton>
        {
            [GamepadButton.LeftShoulder] = JoypadButton.Start,
        }));
        var kept = store.GetMapping("device-1", GameSystem.GameBoyAdvance, GamepadKind.Xbox);
        Assert.True(kept.TryMap(GamepadButton.LeftShoulder, out var keptLeft));
        Assert.Equal(JoypadButton.Start, keptLeft);
    }

    [Fact]
    public void MappingsAreIndependentPerGameSystem()
    {
        var store = new ControllerProfileStore(_root);
        store.SaveMapping("device-1", GameSystem.GameBoy, new ControllerMapping(
            new Dictionary<GamepadButton, JoypadButton> { [GamepadButton.South] = JoypadButton.Start }));

        var gbcMapping = store.GetMapping("device-1", GameSystem.GameBoyColor, GamepadKind.Xbox);

        Assert.False(store.HasSavedMapping("device-1", GameSystem.GameBoyColor));
        Assert.True(gbcMapping.TryMap(GamepadButton.South, out var south));
        Assert.Equal(JoypadButton.A, south); // untouched default, not device-1's GameBoy override
    }

    [Fact]
    public void MappingsAreIndependentPerDevice()
    {
        var store = new ControllerProfileStore(_root);
        store.SaveMapping("device-1", GameSystem.GameBoy, new ControllerMapping(
            new Dictionary<GamepadButton, JoypadButton> { [GamepadButton.South] = JoypadButton.Start }));

        Assert.False(store.HasSavedMapping("device-2", GameSystem.GameBoy));
    }

    [Fact]
    public void SavingAgainOverwritesThePreviousMappingForTheSameDeviceAndSystem()
    {
        var store = new ControllerProfileStore(_root);
        store.SaveMapping("device-1", GameSystem.GameBoy, new ControllerMapping(
            new Dictionary<GamepadButton, JoypadButton> { [GamepadButton.South] = JoypadButton.Start }));
        store.SaveMapping("device-1", GameSystem.GameBoy, new ControllerMapping(
            new Dictionary<GamepadButton, JoypadButton> { [GamepadButton.South] = JoypadButton.Select }));

        var loaded = store.GetMapping("device-1", GameSystem.GameBoy, GamepadKind.Xbox);

        Assert.True(loaded.TryMap(GamepadButton.South, out var south));
        Assert.Equal(JoypadButton.Select, south);
    }
}
