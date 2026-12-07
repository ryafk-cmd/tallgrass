using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V120-4: per-game controller and screen overrides (GameSettings fields, GameOverrides resolvers).</summary>
public class GameOverridesTests : IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory("tallgrass-overrides-").FullName;

    public void Dispose()
    {
        Directory.Delete(root, recursive: true);
        GC.SuppressFinalize(this);
    }

    private string Rom(string name, string ext = ".gba")
    {
        var path = Path.Combine(root, name + ext);
        File.WriteAllBytes(path, [9, 8, 7, (byte)name[0]]);
        return path;
    }

    private static Dictionary<GamepadButton, JoypadButton> Custom() => new()
    {
        [GamepadButton.South] = JoypadButton.B,
        [GamepadButton.East] = JoypadButton.A,
    };

    [Theory]
    [InlineData(ThreeDsQuality.Balanced, 1, false)]
    [InlineData(ThreeDsQuality.Performance, 1, true)]
    [InlineData(ThreeDsQuality.Quality, 2, false)]
    public void An3dsGameWithNoOwnChoiceFollowsThePreset(ThreeDsQuality quality, int factor, bool frameSkip)
    {
        var prefs = new DisplayPrefs().WithQuality3ds(quality);
        Assert.Equal(new PerformanceSettings(factor, frameSkip), GameOverrides.EffectivePerformance(prefs, new GameSettings(), GameSystem.Nintendo3DS));
        Assert.Equal(new PerformanceSettings(1, false), GameOverrides.EffectivePerformance(prefs, new GameSettings(), GameSystem.GameBoyAdvance));
        Assert.Equal(new PerformanceSettings(1, false), GameOverrides.EffectivePerformance(prefs, new GameSettings(), GameSystem.NintendoDS));
    }

    [Fact]
    public void AGamesOwnFactorAndFrameSkipWinOverThePreset()
    {
        var quality = new DisplayPrefs().WithQuality3ds(ThreeDsQuality.Quality);
        var performance = new DisplayPrefs().WithQuality3ds(ThreeDsQuality.Performance);
        Assert.Equal(new PerformanceSettings(1, false), GameOverrides.EffectivePerformance(quality, new GameSettings { ResolutionFactor = 1 }, GameSystem.Nintendo3DS));
        Assert.Equal(new PerformanceSettings(3, true), GameOverrides.EffectivePerformance(quality, new GameSettings { ResolutionFactor = 3, FrameSkip = true }, GameSystem.Nintendo3DS));
        Assert.Equal(new PerformanceSettings(1, false), GameOverrides.EffectivePerformance(performance, new GameSettings { FrameSkip = false }, GameSystem.Nintendo3DS));
        Assert.Equal(new PerformanceSettings(1, true), GameOverrides.EffectivePerformance(new DisplayPrefs(), new GameSettings { FrameSkip = true }, GameSystem.GameBoyAdvance));
        Assert.Equal(new PerformanceSettings(1, false), GameOverrides.EffectivePerformance(quality, new GameSettings { ResolutionFactor = 3 }, GameSystem.NintendoDS));
    }

    [Fact]
    public void UnsetGameUsesTheGlobalChoices()
    {
        var prefs = new DisplayPrefs { GameBoyAdvance = HandheldFilter.Crt, NintendoDS = ScreenSmoothing.Smooth };
        var settings = new GameSettings();
        Assert.False(GameOverrides.HasAny(settings));
        Assert.Equal(HandheldFilter.Crt, GameOverrides.EffectiveFilter(prefs, settings, GameSystem.GameBoyAdvance));
        Assert.Equal(ScreenSmoothing.Smooth, GameOverrides.EffectiveSmoothing(prefs, settings, GameSystem.NintendoDS));
        Assert.Equal(DsLayoutChoice.Stacked, GameOverrides.EffectiveLayout(settings));
        var pad = ControllerMapping.DefaultFor(GamepadKind.Xbox, GameSystem.GameBoyAdvance);
        Assert.Same(pad, GameOverrides.EffectiveMapping(pad, settings, GameSystem.GameBoyAdvance));
    }

    [Fact]
    public void OverrideWinsAndTheGlobalPrefsAreNotChanged()
    {
        var prefs = new DisplayPrefs { GameBoyAdvance = HandheldFilter.Crt };
        var before = prefs;
        var settings = new GameSettings { FilterOverride = HandheldFilter.None, SmoothingOverride = ScreenSmoothing.Smooth, DsLayoutOverride = DsLayoutChoice.SideBySide };
        Assert.Equal(HandheldFilter.None, GameOverrides.EffectiveFilter(prefs, settings, GameSystem.GameBoyAdvance));
        Assert.Equal(ScreenSmoothing.Smooth, GameOverrides.EffectiveSmoothing(prefs, settings, GameSystem.NintendoDS));
        Assert.Equal(DsLayoutChoice.SideBySide, GameOverrides.EffectiveLayout(settings));
        Assert.Equal(before, prefs);
        Assert.True(GameOverrides.HasAny(settings));
    }

    [Fact]
    public void ControllerOverrideReplacesThePadMappingAndKeepsGbaShoulders()
    {
        var pad = ControllerMapping.DefaultFor(GamepadKind.Xbox, GameSystem.GameBoyAdvance);
        var settings = new GameSettings { ControllerOverride = Custom() };
        var gba = GameOverrides.EffectiveMapping(pad, settings, GameSystem.GameBoyAdvance);
        Assert.True(gba.TryMap(GamepadButton.South, out var south));
        Assert.Equal(JoypadButton.B, south);
        Assert.False(gba.TryMap(GamepadButton.DpadUp, out _));
        Assert.True(gba.TryMap(GamepadButton.LeftShoulder, out var l));
        Assert.Equal(JoypadButton.L, l);
        var gb = GameOverrides.EffectiveMapping(pad, settings, GameSystem.GameBoy);
        Assert.False(gb.TryMap(GamepadButton.LeftShoulder, out _));
        var three = GameOverrides.EffectiveMapping(pad, settings, GameSystem.Nintendo3DS);
        Assert.True(three.TryMap(GamepadButton.LeftTrigger, out var zl));
        Assert.Equal(JoypadButton.L2, zl);
        Assert.Equal(JoypadButton.A, pad.Bindings[GamepadButton.South]);
    }

    [Fact]
    public void OverridesRoundTripAndResetLeavesNoOverrideFields()
    {
        var store = new GameSettingsStore(root);
        var rom = Rom("a");
        store.SaveOverrides(rom, Custom(), HandheldFilter.Lcd, ScreenSmoothing.Smooth, DsLayoutChoice.SingleScreen);
        var read = store.Read(rom);
        Assert.Equal(HandheldFilter.Lcd, read.FilterOverride);
        Assert.Equal(ScreenSmoothing.Smooth, read.SmoothingOverride);
        Assert.Equal(DsLayoutChoice.SingleScreen, read.DsLayoutOverride);
        Assert.Equal(JoypadButton.B, read.ControllerOverride![GamepadButton.South]);

        store.ResetOverrides(rom, controller: true, filter: true, smoothing: true, layout: true);
        Assert.False(GameOverrides.HasAny(store.Read(rom)));
        var json = File.ReadAllText(store.PathFor(rom));
        Assert.DoesNotContain("Override", json, StringComparison.Ordinal);
    }

    [Fact]
    public void SavingOneRowKeepsTheOthersAndTheGamesOtherSettings()
    {
        var store = new GameSettingsStore(root);
        var rom = Rom("b");
        store.SaveComfort(rom, new ComfortSwitches(true, false, false, false, false));
        store.SaveOverrides(rom, filter: HandheldFilter.Crt);
        store.SaveOverrides(rom, layout: DsLayoutChoice.SideBySide);
        var read = store.Read(rom);
        Assert.Equal(HandheldFilter.Crt, read.FilterOverride);
        Assert.Equal(DsLayoutChoice.SideBySide, read.DsLayoutOverride);
        Assert.True(read.ComfortInstantText);
        Assert.Null(read.ControllerOverride);
        Assert.Null(read.SmoothingOverride);
    }

    [Fact]
    public void ResetClearsOnlyTheRowsNamedAndANullArgumentLeavesARowAlone()
    {
        var store = new GameSettingsStore(root);
        var rom = Rom("r");
        store.SaveOverrides(rom, Custom(), HandheldFilter.Lcd, ScreenSmoothing.Smooth, DsLayoutChoice.SingleScreen);
        store.SaveOverrides(rom);
        Assert.NotNull(store.Read(rom).ControllerOverride);

        store.ResetOverrides(rom, controller: true);
        var read = store.Read(rom);
        Assert.Null(read.ControllerOverride);
        Assert.Equal(HandheldFilter.Lcd, read.FilterOverride);
        Assert.Equal(ScreenSmoothing.Smooth, read.SmoothingOverride);
        Assert.Equal(DsLayoutChoice.SingleScreen, read.DsLayoutOverride);

        store.ResetOverrides(rom, filter: true);
        read = store.Read(rom);
        Assert.Null(read.FilterOverride);
        Assert.Equal(ScreenSmoothing.Smooth, read.SmoothingOverride);
        Assert.Equal(DsLayoutChoice.SingleScreen, read.DsLayoutOverride);
    }

    [Fact]
    public void AnOldSettingsFileWithoutTheFieldsStillReadsAsUnset()
    {
        var store = new GameSettingsStore(root);
        var rom = Rom("c");
        store.SaveComfort(rom, new ComfortSwitches(false, true, false, false, false));
        var json = File.ReadAllText(store.PathFor(rom));
        Assert.DoesNotContain("Override", json, StringComparison.Ordinal);
        var read = store.Read(rom);
        Assert.False(GameOverrides.HasAny(read));
        Assert.True(read.ComfortRunAnywhere);
    }

    [Fact]
    public void OverridesAreKeptPerGameAndDoNotTouchControllersJson()
    {
        var store = new GameSettingsStore(root);
        var a = Rom("a");
        var b = Rom("b");
        store.SaveOverrides(a, Custom());
        Assert.NotNull(store.Read(a).ControllerOverride);
        Assert.Null(store.Read(b).ControllerOverride);
        Assert.False(File.Exists(Path.Combine(root, "controllers.json")));
        Assert.Contains(GameSettingsStore.FolderName, LibraryBackup.TallgrassDataFolders);
    }

    [Fact]
    public void StartingOnALayoutSetsItAndTheDefaultStaysStacked()
    {
        var state = new DsViewState();
        Assert.Equal(DsLayoutChoice.Stacked, state.Layout);
        state.StartOn(DsLayoutChoice.SideBySide);
        Assert.Equal(DsLayoutChoice.SideBySide, state.Layout);
        state.Cycle();
        Assert.Equal(DsLayoutChoice.SingleScreen, state.Layout);
    }

    [Fact]
    public void RowsAppearOnlyForSystemsTheyMeanSomethingFor()
    {
        Assert.True(GameOverrides.HasFilter(GameSystem.GameBoyColor));
        Assert.False(GameOverrides.HasFilter(GameSystem.NintendoDS));
        Assert.True(GameOverrides.HasScreens(GameSystem.Nintendo3DS));
        Assert.False(GameOverrides.HasScreens(GameSystem.GameBoyAdvance));
    }
}
