using PKHeX.Core;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V135-3: the item finder's index and search (Core). Saves are blank in-memory PKHeX saves with items written in, handed to
/// the finder through its loadSave seam (PKHeX cannot re-read a blank Gen 3 or Game Boy save from bytes).</summary>
public class ItemFinderTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "tg-itemfinder-" + Guid.NewGuid().ToString("N"));

    public ItemFinderTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try
        {
            Directory.Delete(_dir, true);
        }
        catch (IOException)
        {
            // the temp folder is cleaned by the OS later
        }

        GC.SuppressFinalize(this);
    }

    /// <summary>A blank save with Potion x7 (and a second Potion stack x2 when asked) in Items, Antidote x3 in the PC box, and a Pikachu holding Potion.</summary>
    private static SaveFile SaveWith(GameVersion version, bool secondPotionStack = false)
    {
        var sav = BlankSaveFile.Get(version, "TALL");
        var names = GameInfo.Strings.GetItemStrings(sav.Context, sav.Version);
        var potion = Array.IndexOf(names, "Potion");
        var bag = sav.Inventory;
        var main = bag.Pouches.First(p => p.Type == InventoryType.Items);
        main.Items[0].Index = potion;
        main.Items[0].Count = 7;
        if (secondPotionStack)
        {
            main.Items[1].Index = potion;
            main.Items[1].Count = 2;
        }

        if (bag.Pouches.FirstOrDefault(p => p.Type == InventoryType.PCItems) is { } pc)
        {
            pc.Items[0].Index = Array.IndexOf(names, "Antidote");
            pc.Items[0].Count = 3;
        }

        bag.CopyTo(sav);
        if (version != GameVersion.RD)
        {
            var pk = sav.BlankPKM;
            pk.Species = 25;
            pk.CurrentLevel = 5;
            pk.HeldItem = Array.IndexOf(GameInfo.Strings.GetItemStrings(pk.Context, GameVersion.Any), "Potion");
            pk.ResetPartyStats();
            sav.SetPartySlotAtIndex(pk, 0);
        }

        return sav;
    }

    [Fact]
    public void ReadsBagPcAndHeldItemsWithPocketsHoldersAndCoverage()
    {
        var save = ItemFinder.Read(SaveWith(GameVersion.E), "Emerald", "emerald.sav");

        Assert.Contains(save.Entries, e => e is { Where: "bag", Pocket: "Items", Item: "Potion", Count: 7, Holder: null });
        Assert.Contains(save.Entries, e => e is { Where: "pc", Pocket: "PC items", Item: "Antidote", Count: 3 });
        Assert.Contains(save.Entries, e => e is { Where: "held", Item: "Potion", Count: 1, Holder: "Pikachu" });
        Assert.All(save.Entries, e => Assert.Equal(3, e.Generation));
        Assert.Equal(new ItemFinderCoverage("Emerald", 3, true, ItemFinderPc.Read, true), save.Coverage);
    }

    [Theory]
    [InlineData(GameVersion.RD, 1, ItemFinderPc.Read, false)]
    [InlineData(GameVersion.C, 2, ItemFinderPc.Read, true)]
    [InlineData(GameVersion.Pt, 4, ItemFinderPc.NotReadable, true)]
    [InlineData(GameVersion.B2, 5, ItemFinderPc.NotReadable, true)]
    [InlineData(GameVersion.AS, 6, ItemFinderPc.NoBox, true)]
    [InlineData(GameVersion.US, 7, ItemFinderPc.NoBox, true)]
    public void CoverageSaysWhatEachGenerationCannotShow(GameVersion version, int generation, ItemFinderPc pc, bool held)
    {
        var save = ItemFinder.Read(SaveWith(version), "Game", "game.sav");

        Assert.Equal(new ItemFinderCoverage("Game", generation, true, pc, held), save.Coverage);
        Assert.Contains(save.Entries, e => e is { Where: "bag", Item: "Potion", Count: 7 });
        Assert.Equal(held, save.Entries.Any(e => e.Where == "held"));
        Assert.Equal(pc == ItemFinderPc.Read, save.Entries.Any(e => e.Where == "pc"));
    }

    [Fact]
    public void SearchIsCaseInsensitiveTrimmedOrderedBestFirstAndSumsStacksInOnePocket()
    {
        var a = ItemFinder.Read(SaveWith(GameVersion.E, secondPotionStack: true), "Emerald", "e.sav");
        var b = ItemFinder.Read(SaveWith(GameVersion.GD), "Gold", "g.sav");
        var rows = a.Entries.Concat(b.Entries).ToList();

        var hits = ItemFinder.Search(rows, "  POTION ");
        var potion = Assert.Single(hits, h => h.Item == "Potion");
        Assert.Equal(7 + 2 + 1 + 7 + 1, potion.Total); // Emerald bag 9, held 1; Gold bag 7, held 1
        var emeraldBag = Assert.Single(potion.Places, p => p is { GameKey: "Emerald", Where: "bag" });
        Assert.Equal(9, emeraldBag.Count); // two stacks in one pocket are one line
        Assert.Contains(potion.Places, p => p is { GameKey: "Gold", Where: "held", Holder: "Pikachu" });
        Assert.Equal("Potion", hits[0].Item); // the exact name first, then names that start with it or only contain it

        Assert.Empty(ItemFinder.Search(rows, ""));
        Assert.Empty(ItemFinder.Search(rows, "   "));
        Assert.Empty(ItemFinder.Search(rows, "zzzz"));
        Assert.Contains(ItemFinder.Search(rows, "idote"), h => h.Item == "Antidote");
    }

    [Fact]
    public void SearchPutsExactThenPrefixThenContainsAndAlphabeticalWithinEach()
    {
        ItemFinderEntry Row(string item) => new("G", "g.sav", 3, "bag", "Items", item, 1, null);
        var rows = new[] { Row("Super Potion"), Row("Potion"), Row("Potion Plus"), Row("Hyper Potion"), Row("Ether") };

        Assert.Equal(["Potion", "Potion Plus", "Hyper Potion", "Super Potion"], ItemFinder.Search(rows, "potion").Select(h => h.Item));
    }

    [Fact]
    public void TheIndexReParsesOnlyASaveWhoseFileChangedAndDropsASaveThatWentAway()
    {
        var one = Path.Combine(_dir, "one.sav");
        var two = Path.Combine(_dir, "two.sav");
        File.WriteAllBytes(one, new byte[16]);
        File.WriteAllBytes(two, new byte[16]);
        var reads = 0;
        ItemFinderSource Source(string game, string path) => new(game, Path.GetFileName(path), path, () =>
        {
            reads++;
            return File.ReadAllBytes(path);
        });
        var index = new ItemFinderIndex(_ => SaveWith(GameVersion.E));

        index.Refresh([Source("One", one), Source("Two", two), Source("Missing", Path.Combine(_dir, "none.sav"))]);
        Assert.Equal(2, index.LastParsed);
        Assert.Equal(2, reads);
        Assert.Equal(["One", "Two"], index.Saves.Select(s => s.GameKey));

        index.Refresh([Source("One", one), Source("Two", two)]);
        Assert.Equal(0, index.LastParsed); // same time and length: straight from the cache
        Assert.Equal(2, reads);

        File.WriteAllBytes(two, new byte[24]); // the player saved again
        index.Refresh([Source("One", one), Source("Two", two)]);
        Assert.Equal(1, index.LastParsed);
        Assert.Equal(3, reads);

        index.Refresh([Source("Two", two)]); // One left the library
        Assert.Equal(["Two"], index.Saves.Select(s => s.GameKey));
        Assert.Equal(0, index.LastParsed);
        Assert.Single(index.Search("antidote"), h => h.Total == 3); // still searchable
    }

    [Fact]
    public void AnUnreadableSaveIsReportedByNameAndNeverThrows()
    {
        var path = Path.Combine(_dir, "junk.sav");
        File.WriteAllBytes(path, new byte[8]);
        var index = new ItemFinderIndex(_ => null);

        index.Refresh([new ItemFinderSource("Mystery", "junk.sav", path, () => File.ReadAllBytes(path))]);

        Assert.Equal(["Mystery"], index.Unreadable);
        Assert.Empty(index.Coverage);
        Assert.Empty(index.Search("potion"));
    }

    [Fact]
    public void ReadingNeverTouchesTheCallersBytesOrTheFile()
    {
        var path = Path.Combine(_dir, "keep.sav");
        var bytes = new byte[64];
        Array.Fill(bytes, (byte)0x5A);
        File.WriteAllBytes(path, bytes);
        var stamp = File.GetLastWriteTimeUtc(path);
        byte[]? parsed = null;

        ItemFinder.Read(bytes, "G", "keep.sav", b =>
        {
            parsed = b;
            b[0] = 0;
            return SaveWith(GameVersion.E);
        });

        Assert.NotSame(bytes, parsed); // a copy was parsed
        Assert.All(bytes, b => Assert.Equal(0x5A, b));
        Assert.Equal(stamp, File.GetLastWriteTimeUtc(path));
    }

    [Theory]
    [InlineData(typeof(InvalidCastException))]
    [InlineData(typeof(KeyNotFoundException))]
    public void ACorruptSaveThatMakesPkhexThrowIsReportedNotThrown(Type exception)
    {
        var save = ItemFinder.Read(new byte[64], "G", "bad.sav", _ => throw (Exception)Activator.CreateInstance(exception)!);

        Assert.Empty(save.Entries);
        Assert.Null(save.Coverage);
    }

    [Fact]
    public void SourcesCoverBatterySavesAndThreeDsPacksOfLibraryGames()
    {
        var root = Path.Combine(_dir, "lib");
        Directory.CreateDirectory(root);
        LibraryEntry Game(GameSystem system, string title, string file) => new(system, title, "X", "USA", 3, file, "00", DateTimeOffset.UnixEpoch, file);

        var sources = ItemFinder.Sources(root, [Game(GameSystem.GameBoyAdvance, "Emerald", "emerald.gba"), Game(GameSystem.Nintendo3DS, "Moon", "moon.3ds")]);

        Assert.Equal(["emerald.sav", "moon" + ThreeDsSaveSync.Extension], sources.Select(s => s.SaveFile));
        Assert.Null(sources[0].ReadBytes()); // no file yet: null, not an exception
        Assert.Null(sources[1].ReadBytes());
    }
}
