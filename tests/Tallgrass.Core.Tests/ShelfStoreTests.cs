using Tallgrass.Core;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V119-3: Ryan's own shelves (manual and saved-filter) in Shelves.json, beside the pins.</summary>
public sealed class ShelfStoreTests : IDisposable
{
    private readonly string _library = Path.Combine(Path.GetTempPath(), "tg-shelves-" + Guid.NewGuid().ToString("N"));

    public ShelfStoreTests() => Directory.CreateDirectory(_library);

    public void Dispose()
    {
        try
        {
            Directory.Delete(_library, true);
        }
        catch (IOException)
        {
        }
    }

    private static LibraryEntry Game(string title, string file, GameSystem system = GameSystem.GameBoy, bool hack = false) =>
        new(system, title, "", "USA", 1, file, "sha-" + file, DateTimeOffset.UnixEpoch, file, hack);

    [Fact]
    public void CreateRenameAndDeleteSurviveAReload()
    {
        var store = new ShelfStore(_library);
        Assert.Empty(store.Read());
        var made = store.Create("  Favourites ", ShelfKind.Manual);
        Assert.Equal("Favourites", made.Name);
        Assert.False(string.IsNullOrEmpty(made.Id));

        store.Rename(made.Id, "Best of");
        var again = new ShelfStore(_library).Read();
        Assert.Equal(["Best of"], again.Select(s => s.Name));
        Assert.Equal(ShelfKind.Manual, again[0].Kind);

        store.Delete(made.Id);
        Assert.Empty(new ShelfStore(_library).Read());
        Assert.True(File.Exists(Path.Combine(_library, PinStore.FileName)));
    }

    [Theory]
    [InlineData("", "Give the shelf a name.")]
    [InlineData("   ", "Give the shelf a name.")]
    [InlineData("Taken", "A shelf with that name already exists.")]
    [InlineData("tAKEN", "A shelf with that name already exists.")]
    [InlineData("0123456789012345678901234567890123456789X", "Use 40 characters or fewer.")]
    public void BadNamesAreRefusedWithOnePlainLine(string name, string line)
    {
        var store = new ShelfStore(_library);
        store.Create("Taken", ShelfKind.Manual);
        Assert.Equal(line, store.NameProblem(name));
        Assert.Equal(line, Assert.Throws<ArgumentException>(() => store.Create(name, ShelfKind.Manual)).Message.Split(" (")[0]);
        Assert.Single(store.Read());
    }

    [Fact]
    public void ARenameMayKeepItsOwnNameButNotTakeAnothers()
    {
        var store = new ShelfStore(_library);
        var a = store.Create("A", ShelfKind.Manual);
        store.Create("B", ShelfKind.Manual);
        Assert.Null(store.NameProblem("a", a.Id));
        Assert.NotNull(store.NameProblem("b", a.Id));
        Assert.Throws<ArgumentException>(() => store.Rename(a.Id, "B"));
        Assert.Throws<ArgumentException>(() => store.Rename("no-such-shelf", "C"));
    }

    [Fact]
    public void AManualShelfKeepsTheOrderGamesWereAddedAndSkipsGamesGoneFromTheLibrary()
    {
        var red = Game("Red", Path.Combine("Game Boy", "red.gb"));
        var blue = Game("Blue", Path.Combine("Game Boy", "blue.gb"));
        var gold = Game("Gold", Path.Combine("Game Boy Color", "gold.gbc"), GameSystem.GameBoyColor);
        var store = new ShelfStore(_library);
        var shelf = store.Create("Kanto", ShelfKind.Manual);

        Assert.True(store.Add(shelf.Id, blue));
        Assert.True(store.Add(shelf.Id, red));
        Assert.False(store.Add(shelf.Id, blue));
        Assert.True(store.Add(shelf.Id, gold));

        var fresh = new ShelfStore(_library);
        var read = fresh.Read()[0];
        Assert.True(fresh.Contains(read, red));
        Assert.Equal([blue, red, gold], fresh.GamesOf(read, [red, blue, gold]));
        Assert.Equal([blue, red], fresh.GamesOf(read, [red, blue]));

        fresh.Remove(shelf.Id, red);
        Assert.Equal([blue, gold], fresh.GamesOf(fresh.Read()[0], [red, blue, gold]));
    }

    [Fact]
    public void AFilterShelfEvaluatesItsFilterEachTimeAndNeverStoresGames()
    {
        var red = Game("Red", "red.gb");
        var gold = Game("Gold", "gold.gbc", GameSystem.GameBoyColor);
        var hack = Game("Hack", "hack.gba", GameSystem.GameBoyAdvance, hack: true);
        var store = new ShelfStore(_library);

        var handheld = store.Create("Colour", ShelfKind.Filter, new ShelfFilter { Systems = [GameSystem.GameBoyColor, GameSystem.GameBoyAdvance] });
        var hacks = store.Create("Hacks", ShelfKind.Filter, new ShelfFilter { Hack = HackFacet.HacksOnly });
        var runs = store.Create("Runs", ShelfKind.Filter, new ShelfFilter { HasNuzlockeRun = true });
        var all = new[] { red, gold, hack };

        var read = store.Read();
        Assert.All(read, s => Assert.Empty(s.Games));
        Assert.Equal([gold, hack], store.GamesOf(read.Single(s => s.Id == handheld.Id), all));
        Assert.Equal([hack], store.GamesOf(read.Single(s => s.Id == hacks.Id), all));
        Assert.Empty(store.GamesOf(read.Single(s => s.Id == runs.Id), all));
        Assert.Equal([red], store.GamesOf(read.Single(s => s.Id == runs.Id), all, e => e == red));

        // Add is for manual shelves only.
        Assert.False(store.Add(handheld.Id, red));

        // A shelf with no part set matches every game, and the shelves come back in order with their games.
        var everything = store.Create("Everything", ShelfKind.Filter);
        Assert.True(everything.Filter.IsEmpty);
        var resolved = store.Resolve(all);
        Assert.Equal(["Colour", "Hacks", "Runs", "Everything"], resolved.Select(r => r.Shelf.Name));
        Assert.Equal(3, resolved[3].Games.Count);
    }

    [Fact]
    public void PinsAndShelvesShareTheFileAndNeitherDropsTheOther()
    {
        var red = Game("Red", "red.gb");
        var blue = Game("Blue", "blue.gb");
        var shelves = new ShelfStore(_library);
        var pins = new PinStore(_library);

        var shelf = shelves.Create("Mine", ShelfKind.Manual);
        shelves.Add(shelf.Id, red);
        Assert.True(pins.Toggle(blue));
        Assert.Equal(["Mine"], new ShelfStore(_library).Read().Select(s => s.Name));
        Assert.Equal([red], shelves.GamesOf(new ShelfStore(_library).Read()[0], [red, blue]));

        shelves.Create("Another", ShelfKind.Manual);
        Assert.True(new PinStore(_library).IsPinned(blue));

        Assert.False(pins.Toggle(blue));
        Assert.Equal(2, new ShelfStore(_library).Read().Count);
    }

    [Fact]
    public void ADamagedFileIsQuarantinedAndReadsAsNoShelves()
    {
        File.WriteAllText(Path.Combine(_library, PinStore.FileName), "{ not json");
        var moved = new List<string>();
        var store = new ShelfStore(_library);
        Assert.Empty(store.Read(moved.Add));
        Assert.Single(moved);
        store.Create("After", ShelfKind.Manual);
        Assert.Equal(["After"], new ShelfStore(_library).Read().Select(s => s.Name));
    }

    [Fact]
    public void HasNuzlockeRunFindsARunFileByRomName()
    {
        var red = Game("Red", Path.Combine("Game Boy", "red.gb"));
        var store = new ShelfStore(_library);
        Assert.False(store.HasNuzlockeRun(red));

        var folder = new NuzlockeStore(_library).FolderPath;
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "map37-red.json"), "{}");
        Assert.True(store.HasNuzlockeRun(red));
        Assert.False(store.HasNuzlockeRun(Game("Blue", "blue.gb")));
    }
}
