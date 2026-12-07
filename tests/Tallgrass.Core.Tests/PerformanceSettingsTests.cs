using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V125-7a: the per-game 3D resolution and frame skip, and the 3DS frame at a higher resolution.</summary>
public class PerformanceSettingsTests : IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory("tallgrass-perf-").FullName;

    public void Dispose()
    {
        Directory.Delete(root, recursive: true);
        GC.SuppressFinalize(this);
    }

    [Fact]
    public void ASavedChoiceComesBackAndTheDefaultIsWrittenAsNothing()
    {
        var rom = Path.Combine(root, "game.3ds");
        File.WriteAllBytes(rom, [1, 2, 3, 4]);
        var store = new GameSettingsStore(root);
        Assert.Equal(new PerformanceSettings(1, false), store.Read(rom).Performance);

        store.SavePerformance(rom, new PerformanceSettings(2, true));
        Assert.Equal(new PerformanceSettings(2, true), new GameSettingsStore(root).Read(rom).Performance);

        store.SavePerformance(rom, new PerformanceSettings(1, false));
        Assert.DoesNotContain("ResolutionFactor", File.ReadAllText(store.PathFor(rom)), StringComparison.Ordinal);
        Assert.DoesNotContain("FrameSkip", File.ReadAllText(store.PathFor(rom)), StringComparison.Ordinal);
    }

    [Fact]
    public void EachPresetSetsItsOwnValuesAndBalancedAddsNothing()
    {
        Assert.Equal(new PerformanceSettings(1, false), AzaharCoreOptions.PresetPerformance(ThreeDsQuality.Balanced));
        Assert.Equal(new PerformanceSettings(1, true), AzaharCoreOptions.PresetPerformance(ThreeDsQuality.Performance));
        Assert.Equal(new PerformanceSettings(2, false), AzaharCoreOptions.PresetPerformance(ThreeDsQuality.Quality));

        Assert.Empty(AzaharCoreOptions.Preset(ThreeDsQuality.Balanced));
        Assert.Equal("disabled", AzaharCoreOptions.Preset(ThreeDsQuality.Performance)[AzaharCoreOptions.AccurateMulKey]);
        Assert.Equal("enabled", AzaharCoreOptions.Preset(ThreeDsQuality.Quality)[AzaharCoreOptions.AccurateMulKey]);
        Assert.Single(AzaharCoreOptions.Preset(ThreeDsQuality.Performance));
        Assert.Single(AzaharCoreOptions.Preset(ThreeDsQuality.Quality));
        Assert.DoesNotContain(AzaharCoreOptions.AccurateMulKey, AzaharCoreOptions.Variables.Keys);
        Assert.Equal("1", AzaharCoreOptions.Variables[AzaharCoreOptions.ResolutionKey]);
    }

    [Fact]
    public void AValueEqualToThePresetIsStoredAsNothingAndAnExplicitOffIsKept()
    {
        var rom = Path.Combine(root, "game.3ds");
        File.WriteAllBytes(rom, [1, 2, 3, 4]);
        var store = new GameSettingsStore(root);
        var performance = AzaharCoreOptions.PresetPerformance(ThreeDsQuality.Performance);

        // Under Performance (1x, frame skip on), choosing the same stores nothing; frame skip off is kept as the game's own.
        store.SavePerformance(rom, new PerformanceSettings(1, true), performance);
        Assert.Null(store.Read(rom).ResolutionFactor);
        Assert.Null(store.Read(rom).FrameSkip);
        store.SavePerformance(rom, new PerformanceSettings(1, false), performance);
        Assert.False(store.Read(rom).FrameSkip);
        Assert.Contains("FrameSkip", File.ReadAllText(store.PathFor(rom)), StringComparison.Ordinal);

        // Under Quality (2x), 1x is the game's own and stays 1x.
        store.SavePerformance(rom, new PerformanceSettings(1, false), AzaharCoreOptions.PresetPerformance(ThreeDsQuality.Quality));
        Assert.Equal(1, store.Read(rom).ResolutionFactor);
    }

    [Fact]
    public void AnOlderFileWithFrameSkipOnStillReadsOn()
    {
        var rom = Path.Combine(root, "game.3ds");
        File.WriteAllBytes(rom, [1, 2, 3, 4]);
        var store = new GameSettingsStore(root);
        store.SavePerformance(rom, new PerformanceSettings(2, true));
        var json = File.ReadAllText(store.PathFor(rom));
        Assert.Matches("\"FrameSkip\":\\s*true", json);
        Assert.Equal(new PerformanceSettings(2, true), new GameSettingsStore(root).Read(rom).Performance);
    }

    [Fact]
    public void SavingPerformanceKeepsTheOtherSettings()
    {
        var rom = Path.Combine(root, "game.3ds");
        File.WriteAllBytes(rom, [1, 2, 3, 4]);
        var store = new GameSettingsStore(root);
        store.SaveAccessibleInput(rom, holdToToggle: true, OneHandedSide.Left);
        store.SavePerformance(rom, new PerformanceSettings(3, false));
        var read = store.Read(rom);
        Assert.True(read.HoldToToggle);
        Assert.Equal(3, read.Performance.ResolutionFactor);
    }

    [Theory]
    [InlineData(-4, 1)]
    [InlineData(0, 1)]
    [InlineData(2, 2)]
    [InlineData(9, AzaharCoreOptions.MaxResolutionFactor)]
    public void TheFactorStaysInRange(int asked, int expected) => Assert.Equal(expected, AzaharCoreOptions.ClampFactor(asked));

    [Fact]
    public void OneTimesIsTheUsualGeometryItself()
    {
        Assert.Same(DualScreenGeometry.ThreeDs, DualScreenGeometry.ThreeDsFor(StereoMode.Off, 1));
        Assert.Same(DualScreenGeometry.ThreeDsSideBySide3D, DualScreenGeometry.ThreeDsFor(StereoMode.SideBySide, 1));
        Assert.Same(DualScreenGeometry.ThreeDs, DualScreenGeometry.ThreeDsFor(StereoMode.Anaglyph, 0));
    }

    [Fact]
    public void TwoTimesGrowsTheFrameButNotTheScreensTheyAreShownAt()
    {
        var g = DualScreenGeometry.ThreeDsFor(StereoMode.Off, 2);
        Assert.Equal((800, 960), (g.FrameWidth, g.FrameHeight));
        Assert.True(g.IsStackedFrame(800, 960));
        Assert.False(g.IsStackedFrame(400, 480));
        Assert.Equal((0, 0, 800, 480), g.SourceRect(1));
        Assert.Equal((80, 480, 640, 480), g.SourceRect(2));
        Assert.Equal((400, 240), g.Size(1));
        Assert.Equal((320, 240), g.Size(2));
        Assert.Same(g, DualScreenGeometry.ThreeDsFor(StereoMode.Anaglyph, 2));
    }

    [Fact]
    public void ThePointerIsTheSameShareOfTheFrameAtAnyResolution()
    {
        var one = DualScreenGeometry.ThreeDs.FramePointer(100, 50);
        Assert.Equal(one, DualScreenGeometry.ThreeDsFor(StereoMode.Off, 3).FramePointer(100, 50));
    }

    [Fact]
    public void SideBySideAtTwoTimesKeepsTheTouchScreenAtItsRealSize()
    {
        var g = DualScreenGeometry.ThreeDsFor(StereoMode.SideBySide, 2);
        Assert.Equal((800, 960), (g.FrameWidth, g.FrameHeight));
        Assert.Equal((320, 240), g.Size(2));
        Assert.Equal((40, 480, 320, 480), g.SourceRect(2));
    }
}
