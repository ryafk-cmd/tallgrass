using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V125-4: hold-to-toggle latch and one-handed layouts.</summary>
public class AccessibleInputTests : IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory("tallgrass-accessible-").FullName;

    public void Dispose()
    {
        Directory.Delete(root, recursive: true);
        GC.SuppressFinalize(this);
    }

    private static HashSet<JoypadButton> Held(params JoypadButton[] buttons) => [.. buttons];

    [Fact]
    public void OnePressLatchesAndTheNextPressReleases()
    {
        var latch = new ButtonLatch();
        Assert.Empty(latch.Step(Held()));
        Assert.Equal(Held(JoypadButton.A), latch.Step(Held(JoypadButton.A)));
        Assert.Equal(Held(JoypadButton.A), latch.Step(Held()));
        Assert.Empty(latch.Step(Held(JoypadButton.A)));
        Assert.Empty(latch.Step(Held()));
    }

    [Fact]
    public void HoldingAButtonIsOneEdgeNotARepeat()
    {
        var latch = new ButtonLatch();
        latch.Step(Held(JoypadButton.B));
        Assert.Equal(Held(JoypadButton.B), latch.Step(Held(JoypadButton.B)));
        Assert.Equal(Held(JoypadButton.B), latch.Step(Held(JoypadButton.B)));
    }

    [Fact]
    public void ANewDirectionReplacesTheLatchedOneAndOtherButtonsStay()
    {
        var latch = new ButtonLatch();
        latch.Step(Held(JoypadButton.Up));
        latch.Step(Held());
        latch.Step(Held(JoypadButton.B));
        latch.Step(Held());
        Assert.Equal(Held(JoypadButton.Up, JoypadButton.B), latch.Step(Held()));

        Assert.Equal(Held(JoypadButton.Left, JoypadButton.B), latch.Step(Held(JoypadButton.Left)));
        latch.Step(Held());
        Assert.Equal(Held(JoypadButton.B), latch.Step(Held(JoypadButton.Left)));
    }

    [Fact]
    public void StartAndSelectStayMomentary()
    {
        var latch = new ButtonLatch();
        Assert.False(ButtonLatch.Latches(JoypadButton.Start));
        Assert.False(ButtonLatch.Latches(JoypadButton.Select));
        Assert.Equal(Held(JoypadButton.Start), latch.Step(Held(JoypadButton.Start)));
        Assert.Empty(latch.Step(Held()));
    }

    [Fact]
    public void ResetLetsGoOfEverything()
    {
        var latch = new ButtonLatch();
        latch.Step(Held(JoypadButton.Right, JoypadButton.A));
        latch.Reset();
        Assert.Empty(latch.Step(Held()));
    }

    [Theory]
    [InlineData(OneHandedSide.Left)]
    [InlineData(OneHandedSide.Right)]
    public void KeyLayoutsGiveEveryButtonItsOwnKeyAndNoKeyTwice(OneHandedSide side)
    {
        var expected = new Dictionary<GameSystem, int>
        {
            [GameSystem.GameBoy] = 8,
            [GameSystem.GameBoyColor] = 8,
            [GameSystem.GameBoyAdvance] = 10,
            [GameSystem.NintendoDS] = 12,
            [GameSystem.Nintendo3DS] = 10,
        };

        foreach (var (system, count) in expected)
        {
            var map = OneHandedLayouts.Keys(side, system);
            var buttons = map.Bindings.Values.ToList();
            Assert.Equal(buttons.Count, buttons.Distinct().Count());
            Assert.Equal(count, map.Bindings.Count);
            Assert.Equal(system == GameSystem.Nintendo3DS ? 4 : 0, map.StickKeys.Count);
            var all = map.Bindings.Keys.Concat(map.StickKeys.Keys).ToList();
            Assert.Equal(all.Count, all.Distinct().Count());
        }
    }

    [Fact]
    public void TheTwoHalvesShareNoKeyOnOneSystem()
    {
        var left = OneHandedLayouts.Keys(OneHandedSide.Left, GameSystem.NintendoDS).Bindings.Keys.ToHashSet();
        var right = OneHandedLayouts.Keys(OneHandedSide.Right, GameSystem.NintendoDS).Bindings.Keys.ToHashSet();
        Assert.Empty(left.Intersect(right));
    }

    [Theory]
    [InlineData(OneHandedSide.Left)]
    [InlineData(OneHandedSide.Right)]
    public void PadLayoutsHaveNoDuplicateButtonsAndKeepStartAndSelect(OneHandedSide side)
    {
        var pad = OneHandedLayouts.Pad(side);
        var actions = pad.Bindings.Values.ToList();
        Assert.Equal(actions.Count, actions.Distinct().Count());
        Assert.Contains(JoypadButton.Start, actions);
        Assert.Contains(JoypadButton.Select, actions);
        Assert.Contains(JoypadButton.A, actions);
        Assert.Contains(JoypadButton.B, actions);
        Assert.Equal(4, actions.Count(a => a is JoypadButton.Up or JoypadButton.Down or JoypadButton.Left or JoypadButton.Right));
    }

    [Fact]
    public void LabelsNameTheHand()
    {
        Assert.Equal("Left hand", OneHandedLayouts.Label(OneHandedSide.Left));
        Assert.Equal("Right hand", OneHandedLayouts.Label(OneHandedSide.Right));
    }

    [Fact]
    public void OneHandedWinsOverTheGameOwnPadMappingAndTheUsualKeys()
    {
        var pad = ControllerMapping.DefaultFor(GamepadKind.Xbox, GameSystem.GameBoyAdvance);
        var settings = new GameSettings
        {
            OneHandedLayout = OneHandedSide.Right,
            ControllerOverride = new Dictionary<GamepadButton, JoypadButton> { [GamepadButton.South] = JoypadButton.A },
        };
        Assert.Same(pad, GameOverrides.EffectiveMapping(pad, new GameSettings(), GameSystem.GameBoyAdvance));
        var mapped = GameOverrides.EffectiveMapping(pad, settings, GameSystem.GameBoyAdvance);
        Assert.True(mapped.TryMap(GamepadButton.North, out var up));
        Assert.Equal(JoypadButton.Up, up);
        Assert.False(mapped.TryMap(GamepadButton.South, out var south) && south == JoypadButton.A);

        Assert.Same(KeyboardMapping.For(GameSystem.GameBoy), GameOverrides.EffectiveKeyboard(null, GameSystem.GameBoy));
        Assert.Same(KeyboardMapping.For(GameSystem.GameBoy), GameOverrides.EffectiveKeyboard(new GameSettings(), GameSystem.GameBoy));
        var keys = GameOverrides.EffectiveKeyboard(settings, GameSystem.GameBoy);
        Assert.True(keys.TryMap(PlayerKey.O, out var a));
        Assert.Equal(JoypadButton.A, a);
    }

    [Fact]
    public void SettingsRoundTripAndStayOffByDefault()
    {
        var rom = Path.Combine(root, "game.gba");
        File.WriteAllBytes(rom, [1, 2, 3, 4]);
        var store = new GameSettingsStore(root);
        var fresh = store.Read(rom);
        Assert.False(fresh.HoldToToggle);
        Assert.Null(fresh.OneHandedLayout);

        store.SaveAccessibleInput(rom, holdToToggle: true, OneHandedSide.Left);
        var saved = new GameSettingsStore(root).Read(rom);
        Assert.True(saved.HoldToToggle);
        Assert.Equal(OneHandedSide.Left, saved.OneHandedLayout);

        store.SaveAccessibleInput(rom, holdToToggle: false, oneHanded: null);
        var cleared = new GameSettingsStore(root).Read(rom);
        Assert.False(cleared.HoldToToggle);
        Assert.Null(cleared.OneHandedLayout);
    }
}
