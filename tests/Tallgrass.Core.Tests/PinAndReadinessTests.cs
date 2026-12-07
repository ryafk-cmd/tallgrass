using Tallgrass.Core;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V119-2: pinned games (Shelves.json in the library root) and the Ready-to-play state.</summary>
public sealed class PinAndReadinessTests : IDisposable
{
    private readonly string _library = Path.Combine(Path.GetTempPath(), "tg-pins-" + Guid.NewGuid().ToString("N"));
    private readonly string _cores = Path.Combine(Path.GetTempPath(), "tg-pins-cores-" + Guid.NewGuid().ToString("N"));

    public PinAndReadinessTests()
    {
        Directory.CreateDirectory(_library);
        Directory.CreateDirectory(_cores);
    }

    public void Dispose()
    {
        foreach (var dir in new[] { _library, _cores })
        {
            try
            {
                Directory.Delete(dir, true);
            }
            catch (IOException)
            {
            }
        }
    }

    private static LibraryEntry Game(string title, string file, GameSystem system = GameSystem.GameBoy) =>
        new(system, title, "", "USA", 1, file, "sha-" + file, DateTimeOffset.UnixEpoch, file);

    [Fact]
    public void PinningIsKeyedByGameAndSurvivesAReload()
    {
        var red = Game("Red", Path.Combine("Game Boy", "red.gb"));
        var blue = Game("Blue", Path.Combine("Game Boy", "blue.gb"));
        var store = new PinStore(_library);
        Assert.Empty(store.Read());
        Assert.False(store.IsPinned(red));

        Assert.True(store.Toggle(red));
        Assert.True(store.Toggle(blue));
        var again = new PinStore(_library);
        Assert.True(again.IsPinned(red));
        Assert.Equal([red, blue], again.PinnedEntries([blue, red]));
        Assert.True(File.Exists(Path.Combine(_library, PinStore.FileName)));

        Assert.False(again.Toggle(red));
        Assert.False(new PinStore(_library).IsPinned(red));
        Assert.Equal([blue], new PinStore(_library).PinnedEntries([red, blue]));
    }

    [Fact]
    public void APinForAGameNoLongerInTheLibraryIsSkippedAndAnUnreadableFileIsQuarantined()
    {
        var red = Game("Red", "red.gb");
        var store = new PinStore(_library);
        store.Toggle(red);
        Assert.Empty(store.PinnedEntries([Game("Blue", "blue.gb")]));

        File.WriteAllText(store.FilePath, "{ not json");
        var quarantined = new List<string>();
        Assert.Empty(store.Read(quarantined.Add));
        Assert.Single(quarantined);
    }

    [Fact]
    public void ReadinessNamesTheFirstThingMissingInTheOrderAPlayerFixesIt()
    {
        var game = Game("Red", "red.gb");
        var coreDirs = new[] { _cores };
        Assert.Equal(ReadinessState.MissingRom, GameReadiness.For(game, _library, coreDirs).State);
        Assert.Equal("ROM file missing", GameReadiness.For(game, _library, coreDirs).Text);

        File.WriteAllBytes(Path.Combine(_library, "red.gb"), new byte[0x8000]);
        Assert.Equal(ReadinessState.MissingCore, GameReadiness.For(game, _library, coreDirs).State);
        Assert.Equal("Core missing", GameReadiness.For(game, _library, coreDirs).Text);

        File.WriteAllBytes(Path.Combine(_cores, SystemCores.CoreFileName(GameSystem.GameBoy)!), [1]);
        var noSave = GameReadiness.For(game, _library, coreDirs);
        Assert.Equal(ReadinessState.NoSave, noSave.State);
        Assert.Equal("No save yet", noSave.Text);
        Assert.True(noSave.CanPlay);

        var save = new byte[0x8000];
        save[10] = 7;
        File.WriteAllBytes(LibrarySavePaths.BatterySavePath(Path.Combine(_library, "red.gb")), save);
        var ready = GameReadiness.For(game, _library, coreDirs);
        Assert.Equal(ReadinessState.Ready, ready.State);
        Assert.Equal("Ready", ready.Text);
        Assert.True(ready.CanPlay);
    }

    [Fact]
    public void AMissingRomOrCoreCannotBePlayed()
    {
        Assert.False(new GameReadiness(ReadinessState.MissingRom).CanPlay);
        Assert.False(new GameReadiness(ReadinessState.MissingCore).CanPlay);
    }
}
