using Tallgrass.Core;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V17-6a: the library grid's card model (pills, sort, "saved 2 h ago").</summary>
public sealed class LibraryCardsTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 3, 12, 0, 0, TimeSpan.Zero);

    private static LibraryEntry Game(GameSystem system, string title, bool hack = false) =>
        new(system, title, "CODE", "USA", 3, title + ".rom", "00", DateTimeOffset.UnixEpoch, title + ".rom", hack);

    private static readonly LibraryEntry Emerald = Game(GameSystem.GameBoyAdvance, "Pokémon Emerald Version");
    private static readonly LibraryEntry Platinum = Game(GameSystem.NintendoDS, "Pokémon Platinum Version");
    private static readonly LibraryEntry Red = Game(GameSystem.GameBoy, "Pokémon Red Version");
    private static readonly LibraryEntry Radical = Game(GameSystem.GameBoyAdvance, "Radical Red", hack: true);
    private static readonly IReadOnlyList<LibraryEntry> Library = [Emerald, Platinum, Red, Radical];

    private static Func<LibraryEntry, DateTimeOffset?> Saves(params (LibraryEntry Entry, TimeSpan Ago)[] saves) =>
        e => saves.Where(s => s.Entry == e).Select(s => (DateTimeOffset?)(Now - s.Ago)).FirstOrDefault();

    [Fact]
    public void PillsListAllThenOnlyConsolesWithGames()
    {
        Assert.Equal([TvConsole.All, TvConsole.GB, TvConsole.GBA, TvConsole.DS, TvConsole.Hacks], LibraryCards.Pills(Library));
        Assert.Equal([TvConsole.All], LibraryCards.Pills([]));
    }

    [Fact]
    public void ConsolePillKeepsOnlyThatConsoleAndHacksPillKeepsHacks()
    {
        var gba = LibraryCards.Build(Library, TvConsole.GBA, LibrarySort.Title, Now, _ => null);
        Assert.Equal(["Pokémon Emerald Version", "Radical Red"], gba.Select(c => c.Entry.Title));
        var hacks = LibraryCards.Build(Library, TvConsole.Hacks, LibrarySort.Title, Now, _ => null);
        Assert.Equal(["Radical Red"], hacks.Select(c => c.Entry.Title));
    }

    [Fact]
    public void RecentlyPlayedPutsNewestSaveFirstAndUnplayedLastByTitle()
    {
        var cards = LibraryCards.Build(Library, TvConsole.All, LibrarySort.RecentlyPlayed, Now,
            Saves((Red, TimeSpan.FromDays(3)), (Emerald, TimeSpan.FromHours(2))));
        Assert.Equal(["Pokémon Emerald Version", "Pokémon Red Version", "Pokémon Platinum Version", "Radical Red"],
            cards.Select(c => c.Entry.Title));
    }

    [Fact]
    public void RecentlyPlayedUsesTheLastSessionWhenThereIsOneAndKeepsTheSavedLine()
    {
        var cards = LibraryCards.Build(Library, TvConsole.All, LibrarySort.RecentlyPlayed, Now,
            Saves((Red, TimeSpan.FromDays(3)), (Emerald, TimeSpan.FromHours(2))),
            e => e == Red ? Now - TimeSpan.FromMinutes(5) : e == Platinum ? Now - TimeSpan.FromHours(1) : null);
        Assert.Equal(["Pokémon Red Version", "Pokémon Platinum Version", "Pokémon Emerald Version", "Radical Red"],
            cards.Select(c => c.Entry.Title));
        Assert.Equal("saved 3 days ago", cards[0].SavedLine);
        Assert.Equal("not played yet", cards[1].SavedLine);
    }

    [Fact]
    public void TitleAndConsoleSortsOrderAsNamed()
    {
        Assert.Equal(["Pokémon Emerald Version", "Pokémon Platinum Version", "Pokémon Red Version", "Radical Red"],
            LibraryCards.Build(Library, TvConsole.All, LibrarySort.Title, Now, _ => null).Select(c => c.Entry.Title));
        Assert.Equal(["Pokémon Red Version", "Pokémon Emerald Version", "Radical Red", "Pokémon Platinum Version"],
            LibraryCards.Build(Library, TvConsole.All, LibrarySort.Console, Now, _ => null).Select(c => c.Entry.Title));
    }

    [Fact]
    public void CardCarriesLabelShortNameAccentAndSavedLine()
    {
        var card = LibraryCards.Build(Library, TvConsole.DS, LibrarySort.Title, Now, Saves((Platinum, TimeSpan.FromHours(5)))).Single();
        Assert.Equal("DS", card.ConsoleLabel);
        Assert.Equal("Platinum", card.ShortName);
        Assert.Equal(GameAccent.For(Platinum.Title), card.Accent);
        Assert.Equal("saved 5 h ago", card.SavedLine);
    }

    [Theory]
    [InlineData(-1, "not played yet")]
    [InlineData(30, "saved just now")]
    [InlineData(600, "saved 10 min ago")]
    [InlineData(7200, "saved 2 h ago")]
    [InlineData(100000, "saved yesterday")]
    [InlineData(259200, "saved 3 days ago")]
    [InlineData(8640000, "saved 3 months ago")]
    public void SavedLineReadsLikeTheBoard(int secondsAgo, string expected)
    {
        DateTimeOffset? at = secondsAgo < 0 ? null : Now - TimeSpan.FromSeconds(secondsAgo);
        Assert.Equal(expected, LibraryCards.SavedLine(at, Now));
    }

    [Fact]
    public void SavedAtOfReadsTheRealSaveFile()
    {
        var root = Path.Combine(Path.GetTempPath(), "tg-cards-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var played = Game(GameSystem.GameBoy, "Played");
            var fresh = Game(GameSystem.GameBoy, "Fresh");
            File.WriteAllBytes(Path.Combine(root, played.LibraryFileName), [1]);
            var sav = Path.ChangeExtension(Path.Combine(root, played.LibraryFileName), ".sav");
            File.WriteAllBytes(sav, [1]);
            var stamp = new DateTime(2026, 10, 1, 8, 0, 0, DateTimeKind.Utc);
            File.SetLastWriteTimeUtc(sav, stamp);
            Assert.Equal(new DateTimeOffset(stamp), LibraryCards.SavedAtOf(root, played));
            Assert.Null(LibraryCards.SavedAtOf(root, fresh));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }
}

/// <summary>Task V182-2 (2a): a game's versions (revisions, regions, copies) make one library tile when the comfort switch is on.</summary>
public sealed class RevisionGroupTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 1, 12, 0, 0, TimeSpan.Zero);

    private static LibraryEntry Game(GameSystem system, string title, string sha, string file, bool hack = false, string region = "USA") =>
        new(system, title, "", region, 2, file, sha, DateTimeOffset.UnixEpoch, file, hack);

    private static readonly LibraryEntry Crystal = Game(GameSystem.GameBoyColor, "Pokémon Crystal Version", "A1", "Crystal (USA).zip");
    private static readonly LibraryEntry CrystalRev1 =
        Game(GameSystem.GameBoyColor, "Pokémon Crystal Version (Rev 1)", "B2", "Crystal (USA, Europe) (Rev 1).zip");
    private static readonly LibraryEntry Gold = Game(GameSystem.GameBoyColor, "Pokémon Gold Version", "C3", "Gold.zip");
    private static readonly string[] CrystalZips = ["Pokemon - Crystal Version (USA).zip", "Pokemon - Crystal Version (USA, Europe) (Rev 1).zip"];

    private static IReadOnlyList<LibraryCard> Build(IReadOnlyList<LibraryEntry> library, bool group,
        Func<LibraryEntry, DateTimeOffset?>? lastPlayed = null, LibrarySort sort = LibrarySort.Title) =>
        LibraryCards.Build(library, TvConsole.All, sort, Now, _ => null, lastPlayed, groupRevisions: group);

    [Fact]
    public void TwoCrystalsMakeOneCardOfTwoVersions()
    {
        var cards = Build([Crystal, Gold, CrystalRev1], group: true);
        Assert.Equal(2, cards.Count);
        var crystal = cards.Single(c => c.Versions is not null);
        Assert.Equal("2 versions", crystal.VariantLabel);
        Assert.Equal([Crystal, CrystalRev1], crystal.Versions!);
        Assert.Contains(crystal.Entry, crystal.Versions!);
        var gold = cards.Single(c => c.Entry == Gold);
        Assert.Null(gold.Versions);
        Assert.Equal("", gold.VariantLabel);
    }

    [Fact]
    public void SwitchedOffKeepsTwoCardsLabelledOriginalAndRev1()
    {
        var cards = Build([Crystal, Gold, CrystalRev1], group: false);
        Assert.Equal(3, cards.Count);
        Assert.All(cards, c => Assert.Null(c.Versions));
        Assert.Equal("Original", cards.Single(c => c.Entry == Crystal).VariantLabel);
        Assert.Equal("Rev 1", cards.Single(c => c.Entry == CrystalRev1).VariantLabel);
        Assert.Equal(cards.Select(c => c.Entry), LibraryCards.Build([Crystal, Gold, CrystalRev1], TvConsole.All, LibrarySort.Title, Now, _ => null)
            .Select(c => c.Entry));
    }

    [Fact]
    public void TheFaceIsTheVersionPlayedMostRecently()
    {
        var card = Build([Crystal, CrystalRev1], group: true,
            e => e == Crystal ? Now - TimeSpan.FromHours(1) : e == CrystalRev1 ? Now - TimeSpan.FromDays(2) : null).Single();
        Assert.Same(Crystal, card.Entry);
        var bySave = LibraryCards.Build([Crystal, CrystalRev1], TvConsole.All, LibrarySort.Title, Now,
            e => e == Crystal ? Now - TimeSpan.FromDays(3) : null, groupRevisions: true).Single();
        Assert.Same(Crystal, bySave.Entry);
        Assert.Equal("saved 3 days ago", bySave.SavedLine);
    }

    [Fact]
    public void TheFaceIsTheHighestRevisionWhenNeitherWasPlayed()
    {
        Assert.Same(CrystalRev1, Build([Crystal, CrystalRev1], group: true).Single().Entry);
        Assert.Same(CrystalRev1, Build([CrystalRev1, Crystal], group: true).Single().Entry);
    }

    [Fact]
    public void AHackBesideItsBaseNeverGroups()
    {
        var hack = Game(GameSystem.GameBoyColor, "Pokémon Crystal Version", "D4", "Crystal Plus.gbc", hack: true);
        var cards = Build([Crystal, hack], group: true);
        Assert.Equal(2, cards.Count);
        Assert.All(cards, c => Assert.Null(c.Versions));
        Assert.Equal("Hack", cards.Single(c => c.Entry == hack).VariantLabel);
        Assert.Empty(LibraryCards.TwinsOf(hack, [Crystal, hack]));
    }

    [Fact]
    public void TwoCopiesOfPearlGroup()
    {
        var a = Game(GameSystem.NintendoDS, "Pokémon Pearl Version", "E5", "Pearl.nds");
        var b = Game(GameSystem.NintendoDS, "Pokémon Pearl Version", "F6", "Pearl (1).nds");
        var card = Build([a, b], group: true).Single();
        Assert.Equal("2 versions", card.VariantLabel);
        Assert.Same(a, card.Entry);
        Assert.Equal(["Copy 1", "Copy 2"], LibraryCards.VersionLabels(LibraryCards.VersionsOf(b, [a, b]), [a, b]));
    }

    [Fact]
    public void TwoCopiesOfOneRevisionGetDistinctPickerLabels()
    {
        var original = Game(GameSystem.NintendoDS, "Pokémon Pearl Version", "M1", "Pearl.nds");
        var rev5 = Game(GameSystem.NintendoDS, "Pokémon Pearl Version (Rev 5)", "N2", "Pearl (Rev 5).nds");
        var rev5Copy = Game(GameSystem.NintendoDS, "Pokémon Pearl Version (Rev 5)", "P3", "Pearl (Rev 5) (1).nds");
        IReadOnlyList<LibraryEntry> all = [original, rev5, rev5Copy];
        var copyOfRecord = rev5 with { };
        Assert.Equal(["Original", "Rev 5, copy 1", "Rev 5, copy 2"], LibraryCards.VersionLabels(LibraryCards.VersionsOf(copyOfRecord, all), all));
    }

    [Fact]
    public void ARemovedVersionLeavesAPlainCard()
    {
        var card = Build([CrystalRev1, Gold], group: true).Single(c => c.Entry == CrystalRev1);
        Assert.Null(card.Versions);
        Assert.Equal("", card.VariantLabel);
        Assert.Equal([CrystalRev1], LibraryCards.VersionsOf(CrystalRev1, [CrystalRev1, Gold]));
    }

    [Fact]
    public void TheSameNameOnAnotherConsoleIsNotAVersion()
    {
        var gb = Game(GameSystem.GameBoy, "Pokémon Red Version", "G7", "Red.gb");
        var gba = Game(GameSystem.GameBoyAdvance, "Pokémon Red Version", "H8", "Red.gba");
        var cards = Build([gb, gba], group: true);
        Assert.Equal(2, cards.Count);
        Assert.All(cards, c => Assert.Null(c.Versions));
    }

    [Fact]
    public void AGroupSortsByItsFaceUnderTitleSort()
    {
        // "Pokemon Red" < "Pokemon Ruby" < "Pokémon Red Version" (ordinal: e < é); both Reds share the short name "Red".
        var plain = Game(GameSystem.GameBoy, "Pokemon Red", "J1", "Red.gb");
        var full = Game(GameSystem.GameBoy, "Pokémon Red Version", "K2", "Red (USA).gb");
        var ruby = Game(GameSystem.GameBoyAdvance, "Pokemon Ruby", "L3", "Ruby.gba");
        var fullFace = Build([plain, full, ruby], group: true, e => e == full ? Now - TimeSpan.FromHours(1) : null);
        Assert.Equal([ruby, full], fullFace.Select(c => c.Entry));
        var plainFace = Build([plain, full, ruby], group: true, e => e == plain ? Now - TimeSpan.FromHours(1) : null);
        Assert.Equal([plain, ruby], plainFace.Select(c => c.Entry));
    }

    [Fact]
    public void EachVersionKeepsItsOwnSave()
    {
        var root = Path.Combine(Path.GetTempPath(), "tg-v182-sav-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var sav = Path.ChangeExtension(Path.Combine(root, Crystal.LibraryFileName), ".sav");
            File.WriteAllBytes(sav, [1]);
            var stamp = new DateTime(2026, 10, 30, 12, 0, 0, DateTimeKind.Utc);
            File.SetLastWriteTimeUtc(sav, stamp);
            Assert.Equal(new DateTimeOffset(stamp), LibraryCards.SavedAtOf(root, Crystal));
            Assert.Null(LibraryCards.SavedAtOf(root, CrystalRev1));
            var card = Build([Crystal, CrystalRev1], group: true).Single();
            Assert.Equal([Crystal, CrystalRev1], card.Versions!);
            Assert.Equal(["saved 2 days ago", "not played yet"],
                card.Versions!.Select(v => LibraryCards.SavedLine(LibraryCards.SavedAtOf(root, v), Now)));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void TheTwoRealCrystalDumpsImportAsOneCard()
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "Tallgrass.sln")))
        {
            dir = Path.GetDirectoryName(dir);
        }

        Assert.NotNull(dir);
        var zips = CrystalZips.Select(z => Path.Combine(dir, "test-games", z)).ToList();
        if (!zips.All(File.Exists))
        {
            return; // no real dumps on this machine
        }

        var root = Path.Combine(Path.GetTempPath(), "tg-v182-" + Guid.NewGuid().ToString("N"));
        try
        {
            var importer = new LibraryImporter(root);
            foreach (var zip in zips)
            {
                importer.Import(zip, _ => false);
            }

            var library = importer.ReadManifest();
            Assert.Equal(2, library.Count);
            var card = Build(library, group: true).Single();
            Assert.Equal("2 versions", card.VariantLabel);
            Assert.Contains("(Rev 1)", card.Entry.Title + " " + card.Entry.SourceFileName, StringComparison.Ordinal);
            Assert.Equal(2, Build(library, group: false).Count);
        }
        finally
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, recursive: true);
            }
        }
    }
}

public sealed class LibraryCardsSpeedTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 1, 12, 0, 0, TimeSpan.Zero);

    /// <summary>V182-RL minor 3: grouping and VariantLabel each compare short names across the library; a 300-game library with 100 twin pairs
    /// builds in tens of ms (54 ms cold, measured 1 Nov), so no cache is kept.</summary>
    [Fact]
    public void ABigLibraryGroupsQuickly()
    {
        var library = new List<LibraryEntry>();
        for (var i = 0; i < 100; i++)
        {
            library.Add(new(GameSystem.GameBoyColor, $"Pokémon Test{i} Version", "", "USA", 2, $"T{i}.zip", $"A{i}", DateTimeOffset.UnixEpoch, $"T{i}.zip", false));
            library.Add(new(GameSystem.GameBoyColor, $"Pokémon Test{i} Version (Rev 1)", "", "USA", 2, $"T{i}r.zip", $"B{i}", DateTimeOffset.UnixEpoch, $"T{i}r.zip", false));
            library.Add(new(GameSystem.GameBoyAdvance, $"Pokémon Solo{i}", "", "USA", 2, $"S{i}.zip", $"C{i}", DateTimeOffset.UnixEpoch, $"S{i}.zip", false));
        }

        var clock = System.Diagnostics.Stopwatch.StartNew();
        var cards = LibraryCards.Build(library, TvConsole.All, LibrarySort.Title, Now, _ => null, groupRevisions: true);
        clock.Stop();

        Assert.Equal(200, cards.Count);
        Assert.True(clock.ElapsedMilliseconds < 2000, $"took {clock.ElapsedMilliseconds} ms");
    }
}
