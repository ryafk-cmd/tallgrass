using PKHeX.Core;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V16-3: the Link Room's rules in Core: which games are offered, the inline refusals and notes, and the trade summary
/// read from two Gen 1 saves with PKHeX. Libraries are built through LibraryImporter's real layout (VaultTests.Import).</summary>
public class LinkRoomTests : IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory("tallgrass-link-room-").FullName;

    private string Library => Path.Combine(root, "library");

    public void Dispose()
    {
        Directory.Delete(root, recursive: true);
        GC.SuppressFinalize(this);
    }

    private static SaveFile? Gen1(byte[] bytes) => new SAV1(bytes, LanguageID.English, GameVersion.RD);

    private static LibraryEntry Entry(string title, GameSystem system, int generation) =>
        new(system, title, "", "USA", generation, title.Replace(' ', '_') + ".gb", "", DateTimeOffset.UnixEpoch, title);

    private static PKM Mon(SaveFile sav, ushort species, byte level)
    {
        var pk = sav.BlankPKM;
        pk.Species = species;
        pk.CurrentLevel = level;
        pk.SetMoves([33]);
        pk.HealPP();
        pk.OriginalTrainerName = sav.OT;
        pk.TID16 = sav.TID16;
        pk.ClearNickname();
        pk.ResetPartyStats();
        return pk;
    }

    private static void WriteSave(string rom, string ot, int tid, params (ushort Species, byte Level)[] party)
    {
        var sav = new SAV1(LanguageID.English, GameVersion.RD) { OT = ot, TID16 = (ushort)tid };
        for (var i = 0; i < party.Length; i++)
        {
            sav.SetPartySlotAtIndex(Mon(sav, party[i].Species, party[i].Level), i);
        }

        File.WriteAllBytes(LibrarySavePaths.BatterySavePath(rom), sav.Write().ToArray());
    }

    [Fact]
    public void OnlyGameBoyAndAdvancePokemonGamesOfGenerationOneToThreeAreOffered()
    {
        var games = new[]
        {
            Entry("POKEMON RED", GameSystem.GameBoy, 1),
            Entry("POKEMON CRYSTAL", GameSystem.GameBoyColor, 2),
            Entry("POKEMON EMERALD", GameSystem.GameBoyAdvance, 3),
            Entry("POKEMON PLATINUM", GameSystem.NintendoDS, 4),
            Entry("TETRIS", GameSystem.GameBoy, 0),
            Entry("POKEMON SUN", GameSystem.Nintendo3DS, 7),
        };

        Assert.Equal(["POKEMON CRYSTAL", "POKEMON EMERALD", "POKEMON RED"], LinkRoom.Candidates(games).Select(g => g.Title));
    }

    [Fact]
    public void DsGenerationFourAndFiveGamesAreOfferedOnlyWhenAsked()
    {
        var games = new[]
        {
            Entry("POKEMON RED", GameSystem.GameBoy, 1),
            Entry("POKEMON PLATINUM", GameSystem.NintendoDS, 4),
            Entry("POKEMON WHITE", GameSystem.NintendoDS, 5),
            Entry("NINTENDOGS", GameSystem.NintendoDS, 0),
            Entry("POKEMON SUN", GameSystem.Nintendo3DS, 7),
        };

        Assert.Equal(["POKEMON RED"], LinkRoom.Candidates(games).Select(g => g.Title));
        Assert.Equal(["POKEMON PLATINUM", "POKEMON RED", "POKEMON WHITE"], LinkRoom.Candidates(games, includeDs: true).Select(g => g.Title));
    }

    [Fact]
    public void ADsPairTradesButIsRefusedForBattleAndTheHintNamesTheUnionRoom()
    {
        var a = Entry("PLATINUM A", GameSystem.NintendoDS, 4);
        var b = Entry("PLATINUM B", GameSystem.NintendoDS, 4);
        Directory.CreateDirectory(Library);
        foreach (var game in new[] { a, b })
        {
            File.WriteAllBytes(LibrarySavePaths.BatterySavePath(Path.Combine(Library, game.LibraryFileName)), [0]);
        }

        Assert.Null(LinkRoom.PairRefusal(a, b, Library, _ => false));
        Assert.Equal(LinkRoom.DsBattleRefusal, LinkRoom.PairRefusal(a, b, Library, _ => false, LinkMode.Battle));
        Assert.Contains("Union Room", LinkRoom.Hint(LinkMode.Trade, 4));
        Assert.Contains("not been tried", LinkRoom.Hint(LinkMode.Trade, 5));
    }

    [Fact]
    public void DefaultPairSkipsPairsThatCannotShareACable()
    {
        var games = new[] { Entry("Crystal", GameSystem.GameBoyColor, 2), Entry("Emerald", GameSystem.GameBoyAdvance, 3), Entry("Red", GameSystem.GameBoy, 1) };
        Assert.NotNull(LinkRoute.For(games[0].System, games[1].System).Refusal); // the old default pair, which cannot link
        Assert.Equal((0, 2), LinkRoom.DefaultPair(games, Library)); // none has a save, so the first routable pair
        Assert.Equal((0, 1), LinkRoom.DefaultPair([games[0], Entry("Silver", GameSystem.GameBoyColor, 2)], Library));
    }

    [Fact]
    public void ARememberedPairIsFoundByFileNameAndFallsBackWhenNothingIsRememberedOrAGameIsGone()
    {
        var games = new[] { Entry("Crystal", GameSystem.GameBoyColor, 2), Entry("Emerald", GameSystem.GameBoyAdvance, 3), Entry("Red", GameSystem.GameBoy, 1) };

        Assert.Equal((2, 0), LinkRoom.RememberedPair(games, new LinkPairMemory("Red.gb", "crystal.gb", false)));
        Assert.Null(LinkRoom.RememberedPair(games, null));
        Assert.Null(LinkRoom.RememberedPair(games, new LinkPairMemory("Red.gb", "Gone.gb", false)));
        Assert.Null(LinkRoom.RememberedPair(games, new LinkPairMemory("Red.gb", "Red.gb", false)));
        Assert.Null(LinkRoom.RememberedPair([], new LinkPairMemory("Red.gb", "Crystal.gb", true)));
    }

    [Fact]
    public void ARefusedPairSaysWhyBeforeAnythingStarts()
    {
        var red = VaultTests.Import(root, "LINK RED");
        var yellow = VaultTests.Import(root, "LINK YELLOW");
        var entries = new LibraryImporter(Library).ReadManifest();
        var a = entries.Single(e => e.Title.Contains("RED", StringComparison.OrdinalIgnoreCase));
        var b = entries.Single(e => e.Title.Contains("YELLOW", StringComparison.OrdinalIgnoreCase));

        // No saves yet.
        Assert.Contains("has no save yet", LinkRoom.PairRefusal(a, b, Library, _ => false));

        WriteSave(red, "RED", 1, (4, 12));
        WriteSave(yellow, "YEL", 2, (25, 8));
        Assert.Null(LinkRoom.PairRefusal(a, b, Library, _ => false));

        // The same game twice.
        Assert.Contains("two different games", LinkRoom.PairRefusal(a, a, Library, _ => false));

        // A game open elsewhere.
        Assert.Contains("is open in a game window", LinkRoom.PairRefusal(a, b, Library, rom => rom == yellow));

        // A Game Boy game with a Game Boy Advance game.
        var emerald = Entry("POKEMON EMERALD", GameSystem.GameBoyAdvance, 3);
        Assert.Contains("different link cables", LinkRoom.PairRefusal(a, emerald, Library, _ => false));

        // A DS game.
        var platinum = Entry("POKEMON PLATINUM", GameSystem.NintendoDS, 4);
        Assert.Contains("can't link here yet", LinkRoom.PairRefusal(a, platinum, Library, _ => false));
    }

    [Fact]
    public void AGenerationOneAndTwoPairIsAllowedWithATimeCapsuleNote()
    {
        var red = Entry("POKEMON RED", GameSystem.GameBoy, 1);
        var yellow = Entry("POKEMON YELLOW", GameSystem.GameBoyColor, 1);
        var crystal = Entry("POKEMON CRYSTAL", GameSystem.GameBoyColor, 2);
        var emerald = Entry("POKEMON EMERALD", GameSystem.GameBoyAdvance, 3);
        var ruby = Entry("POKEMON RUBY", GameSystem.GameBoyAdvance, 3);

        Assert.Null(LinkRoom.PairNote(red, yellow));
        Assert.Null(LinkRoom.PairNote(emerald, ruby));
        Assert.Contains("Time Capsule", LinkRoom.PairNote(red, crystal));
    }

    [Fact]
    public void ABattleNeedsTwoGamesOfTheSameGenerationAndSaysSoBeforeStarting()
    {
        var red = VaultTests.Import(root, "LINK RED");
        var yellow = VaultTests.Import(root, "LINK YELLOW");
        WriteSave(red, "RED", 1, (4, 12));
        WriteSave(yellow, "YEL", 2, (25, 8));
        var entries = new LibraryImporter(Library).ReadManifest();
        var a = entries.Single(e => e.Title.Contains("RED", StringComparison.OrdinalIgnoreCase)) with { Generation = 1 };
        var b = entries.Single(e => e.Title.Contains("YELLOW", StringComparison.OrdinalIgnoreCase)) with { Generation = 1 };
        var crystal = b with { Generation = 2 };

        // Same generation: a battle is fine; Generation 1 with Generation 2 trades (Time Capsule) but cannot battle.
        Assert.Null(LinkRoom.PairRefusal(a, b, Library, _ => false, LinkMode.Battle));
        Assert.Null(LinkRoom.PairRefusal(a, crystal, Library, _ => false, LinkMode.Trade));
        Assert.Contains("can't battle each other", LinkRoom.PairRefusal(a, crystal, Library, _ => false, LinkMode.Battle));

        // The other refusals still apply in Battle mode, and the Time Capsule note belongs to Trade only.
        Assert.Contains("two different games", LinkRoom.PairRefusal(a, a, Library, _ => false, LinkMode.Battle));
        Assert.Contains("Time Capsule", LinkRoom.PairNote(a, crystal, LinkMode.Trade));
        Assert.Null(LinkRoom.PairNote(a, crystal, LinkMode.Battle));

        // Two Generation 3 games battle too.
        var emerald = Entry("POKEMON EMERALD", GameSystem.GameBoyAdvance, 3);
        var ruby = Entry("POKEMON RUBY", GameSystem.GameBoyAdvance, 3);
        Assert.Null(LinkRoom.PairNote(emerald, ruby, LinkMode.Battle));
    }

    [Fact]
    public void TheHintAndTheSummaryUseBattleWordsInBattleMode()
    {
        Assert.Contains("trade in the games", LinkRoom.Hint(LinkMode.Trade, 3));
        Assert.Contains("pick a battle", LinkRoom.Hint(LinkMode.Battle, 3));
        Assert.Contains("Colosseum", LinkRoom.Hint(LinkMode.Battle, 1));

        var red = VaultTests.Import(root, "LINK RED");
        var yellow = VaultTests.Import(root, "LINK YELLOW");
        WriteSave(red, "RED", 17088, (4, 12));
        WriteSave(yellow, "YEL", 4242, (25, 5));
        var before = new[] { LinkRoom.Snapshot(red, Gen1), LinkRoom.Snapshot(yellow, Gen1) };
        var result = new LinkSessionResult(LinkOutcome.Finished, "ok", [new LinkSaveReport(red, "r.sav", false, ""), new LinkSaveReport(yellow, "y.sav", false, "")]);
        var trades = LinkRoom.Summarise(result, before, Gen1);

        Assert.Contains("no Pokémon moved", LinkRoom.Lines(result, trades)[1]);
        Assert.Contains("no Pokémon changed hands (a battle doesn't move any)", LinkRoom.Lines(result, trades, LinkMode.Battle)[1]);
    }

    [Fact]
    public void TheSnapshotListsPartyAndBoxesAndAMissingSaveHasNoList()
    {
        var red = VaultTests.Import(root, "LINK RED");
        Assert.Null(LinkRoom.Snapshot(red, Gen1).Held);

        WriteSave(red, "RED", 17088, (4, 12), (16, 8));
        var snap = LinkRoom.Snapshot(red, Gen1);
        Assert.Equal(["Charmander Lv12", "Pidgey Lv8"], snap.Held!.Select(m => m.Text));
        Assert.All(snap.Held!, m => Assert.Equal("RED", m.Trainer));

        File.WriteAllText(LibrarySavePaths.BatterySavePath(red), "not a save");
        Assert.Null(LinkRoom.Snapshot(red).Held);
    }

    [Fact]
    public void ADiffIgnoresAPokemonThatOnlyMovedAndShowsWhatLeftAndArrived()
    {
        HeldMon Held(int s, string n, int lv, string ot) => new(s, n, lv, ot, 1, "");
        var before = new[] { Held(64, "Kadabra", 30, "RED"), Held(16, "Pidgey", 8, "RED"), Held(16, "Pidgey", 8, "RED") };
        var after = new[] { Held(16, "Pidgey", 8, "RED"), Held(25, "Pikachu", 5, "BLUE"), Held(16, "Pidgey", 8, "RED") };

        var (sent, received) = LinkRoom.Diff(before, after);

        Assert.Equal(["Kadabra Lv30"], sent.Select(m => m.Text));
        Assert.Equal(["Pikachu Lv5"], received.Select(m => m.Text));
        var (none, same) = LinkRoom.Diff(before, before.Reverse().ToArray());
        Assert.Empty(none);
        Assert.Empty(same);
    }

    [Fact]
    public void TheSummaryShowsWhatMovedInEachSaveAndItsBackup()
    {
        var red = VaultTests.Import(root, "LINK RED");
        var yellow = VaultTests.Import(root, "LINK YELLOW");
        WriteSave(red, "RED", 17088, (4, 12), (64, 30));
        WriteSave(yellow, "YEL", 4242, (25, 5));
        var before = new[] { LinkRoom.Snapshot(red, Gen1), LinkRoom.Snapshot(yellow, Gen1) };

        // The "trade": Red's Kadabra goes to Yellow's save (as Alakazam, evolved by the trade), Yellow's Pikachu comes to Red's.
        File.WriteAllBytes(LibrarySavePaths.BatterySavePath(red), SaveBytes("RED", 17088, [(4, 12, "RED", 17088), (25, 5, "YEL", 4242)]));
        File.WriteAllBytes(LibrarySavePaths.BatterySavePath(yellow), SaveBytes("YEL", 4242, [(65, 30, "RED", 17088)]));
        var result = new LinkSessionResult(LinkOutcome.Finished, "The link session ended normally; both games saved.",
        [
            new LinkSaveReport(red, "red-backup.sav", false, "backed up"),
            new LinkSaveReport(yellow, "yellow-backup.sav", false, "backed up"),
        ]);

        var trades = LinkRoom.Summarise(result, before, Gen1);
        var lines = LinkRoom.Lines(result, trades);

        Assert.Equal("The link session ended normally; both games saved.", lines[0]);
        Assert.StartsWith("LINK_RED: sent Kadabra Lv30; received Pikachu Lv5. Backup: red-backup.sav.", lines[1]);
        Assert.StartsWith("LINK_YELLOW: sent Pikachu Lv5; received Alakazam Lv30. Backup: yellow-backup.sav.", lines[2]);
        // V16-4: the trade evolution is named on the side it arrived, and every arrival carries a legality verdict.
        Assert.DoesNotContain("Evolved", lines[1]);
        Assert.Contains("Evolved: Kadabra became Alakazam in the trade.", lines[2]);
        Assert.Contains("Legality: Pikachu Lv5", lines[1]);
        Assert.Contains("Legality: Alakazam Lv30", lines[2]);
        Assert.Equal(["Pikachu Lv5"], trades[0].Legality!.Select(l => l.Text));
        Assert.Equal(["Kadabra became Alakazam in the trade"], trades[1].Evolutions);
    }

    [Fact]
    public void ATradeThatMovedNothingOrSwappedPlainlyReportsNoEvolution()
    {
        var red = VaultTests.Import(root, "LINK RED");
        var yellow = VaultTests.Import(root, "LINK YELLOW");
        WriteSave(red, "RED", 17088, (4, 12), (64, 30));
        WriteSave(yellow, "YEL", 4242, (25, 5));
        var before = new[] { LinkRoom.Snapshot(red, Gen1), LinkRoom.Snapshot(yellow, Gen1) };

        // A plain swap: Red's Charmander for Yellow's Pikachu, same species and level on arrival.
        File.WriteAllBytes(LibrarySavePaths.BatterySavePath(red), SaveBytes("RED", 17088, [(25, 5, "YEL", 4242), (64, 30, "RED", 17088)]));
        File.WriteAllBytes(LibrarySavePaths.BatterySavePath(yellow), SaveBytes("YEL", 4242, [(4, 12, "RED", 17088)]));
        var result = new LinkSessionResult(LinkOutcome.Finished, "ok", [new LinkSaveReport(red, "r.sav", false, ""), new LinkSaveReport(yellow, "y.sav", false, "")]);

        var trades = LinkRoom.Summarise(result, before, Gen1);

        Assert.All(trades, t => Assert.Empty(t.Evolutions!));
        Assert.DoesNotContain("Evolved", string.Join("\n", LinkRoom.Lines(result, trades)));
    }

    [Fact]
    public void TwoEntriesSharingOneSaveFileAreRefusedInline()
    {
        var a = Entry("POKEMON RED", GameSystem.GameBoy, 1) with { LibraryFileName = "Red.gb" };
        var b = a with { LibraryFileName = "Red.zip" };

        Assert.True(LinkRoom.SharesSave("C:\\lib\\GB\\Red.gb", "C:\\lib\\GB\\Red.zip"));
        Assert.False(LinkRoom.SharesSave("C:\\lib\\GB\\Red.gb", "C:\\lib\\GB\\Blue.gb"));
        Assert.Contains("share one save file", LinkRoom.PairRefusal(a, b, Library, _ => false), StringComparison.Ordinal);
    }

    [Fact]
    public void TheDefaultSaveCheckWantsValidChecksumsNotJustARecognisedFile()
    {
        var good = SaveBytes("RED", 17088, [(4, 12, "RED", 17088)]);
        var goodPath = Path.Combine(root, "good.sav");
        File.WriteAllBytes(goodPath, good);
        Assert.True(LinkSession.IsReadableSave(goodPath, Gen1));

        var bad = (byte[])good.Clone();
        bad[0x2598 + 20] ^= 0xFF; // inside the checksummed main block
        Assert.False(Gen1(bad)!.ChecksumsValid, "precondition: the damaged save is still loadable but its checksum is bad");
        var badPath = Path.Combine(root, "bad.sav");
        File.WriteAllBytes(badPath, bad);
        Assert.False(LinkSession.IsReadableSave(badPath, Gen1));
        Assert.False(LinkSession.IsReadableSave(Path.Combine(root, "missing.sav"), Gen1));
    }

    [Fact]
    public void ASaveThatMakesPkhexThrowAnythingGivesAnUnreadSnapshotNotACrash()
    {
        var red = VaultTests.Import(root, "LINK RED");
        WriteSave(red, "RED", 17088, (4, 12));

        var snapshot = LinkRoom.Snapshot(red, _ => throw new InvalidCastException("corrupt save"));

        Assert.Null(snapshot.Held);
    }

    [Fact]
    public void ASessionWhereNothingMovedAndASaveThatNoLongerReadsAreBothSaid()
    {
        var red = VaultTests.Import(root, "LINK RED");
        var yellow = VaultTests.Import(root, "LINK YELLOW");
        WriteSave(red, "RED", 17088, (4, 12));
        WriteSave(yellow, "YEL", 4242, (25, 5));
        var before = new[] { LinkRoom.Snapshot(red, Gen1), LinkRoom.Snapshot(yellow, Gen1) };
        File.WriteAllText(LibrarySavePaths.BatterySavePath(yellow), "garbage");
        var result = new LinkSessionResult(LinkOutcome.Crashed, "The link player stopped unexpectedly (exit code 3).",
        [
            new LinkSaveReport(red, "red-backup.sav", false, "intact"),
            new LinkSaveReport(yellow, "yellow-backup.sav", false, "checked"),
        ]);

        var lines = LinkRoom.Lines(result, LinkRoom.Summarise(result, before, bytes => bytes.Length == 32768 ? Gen1(bytes) : null));

        Assert.Equal("LINK_RED: no Pokémon moved. Backup: red-backup.sav.", lines[1]);
        Assert.Contains("its save does not read now", lines[2]);
        Assert.Contains("yellow-backup.sav", lines[2]);
    }

    private (string Red, string Yellow, LinkSnapshot[] Before) TwoSaves()
    {
        var red = VaultTests.Import(root, "LINK RED");
        var yellow = VaultTests.Import(root, "LINK YELLOW");
        WriteSave(red, "RED", 17088, (4, 12), (64, 30));
        WriteSave(yellow, "YEL", 4242, (25, 5));
        return (red, yellow, [LinkRoom.Snapshot(red, Gen1), LinkRoom.Snapshot(yellow, Gen1)]);
    }

    private static LinkSessionResult ResultFor(LinkOutcome outcome, string red, string yellow) =>
        new(outcome, "result", [new LinkSaveReport(red, "r.sav", false, ""), new LinkSaveReport(yellow, "y.sav", false, "")]);

    [Fact]
    public void ALevelUpInOneSaveIsNotCalledATradeAndSaysTheListChanged()
    {
        var (red, yellow, before) = TwoSaves();
        // Charmander levels 12 -> 13 in Red's own save while Yellow is untouched: no cable traffic at all.
        File.WriteAllBytes(LibrarySavePaths.BatterySavePath(red), SaveBytes("RED", 17088, [(4, 13, "RED", 17088), (64, 30, "RED", 17088)]));
        var result = ResultFor(LinkOutcome.Finished, red, yellow);

        var trades = LinkRoom.Summarise(result, before, Gen1);
        var lines = LinkRoom.Lines(result, trades);

        Assert.Empty(trades[0].Sent);
        Assert.Empty(trades[0].Received);
        Assert.Equal(["Charmander Lv12 is now Lv13"], trades[0].Changed);
        Assert.Contains("no Pokémon moved", lines[1], StringComparison.Ordinal);
        Assert.Contains("Pokémon list changed without a trade: Charmander Lv12 is now Lv13", lines[1], StringComparison.Ordinal);
        Assert.DoesNotContain("sent Charmander", lines[1], StringComparison.Ordinal);
    }

    [Fact]
    public void ASwapBetweenTwoSavesOfOneTrainerIsStillATradeNotALevelUp()
    {
        var red = VaultTests.Import(root, "LINK RED");
        var yellow = VaultTests.Import(root, "LINK YELLOW");
        WriteSave(red, "ASH", 1000, (16, 5));
        WriteSave(yellow, "ASH", 1000, (16, 6));
        var before = new[] { LinkRoom.Snapshot(red, Gen1), LinkRoom.Snapshot(yellow, Gen1) };
        File.WriteAllBytes(LibrarySavePaths.BatterySavePath(red), SaveBytes("ASH", 1000, [(16, 6, "ASH", 1000)]));
        File.WriteAllBytes(LibrarySavePaths.BatterySavePath(yellow), SaveBytes("ASH", 1000, [(16, 5, "ASH", 1000)]));
        var result = ResultFor(LinkOutcome.Finished, red, yellow);

        var trades = LinkRoom.Summarise(result, before, Gen1);

        Assert.All(trades, t => Assert.Empty(t.Changed!));
        Assert.Equal(["Pidgey Lv5"], trades[0].Sent.Select(m => m.Text));
        Assert.Equal(["Pidgey Lv6"], trades[0].Received.Select(m => m.Text));
    }

    [Fact]
    public void AfterACrashASaveThatLostAPokemonTheOtherNeverReceivedIsSaid()
    {
        var (red, yellow, before) = TwoSaves();
        // Red's Kadabra left its save, Yellow's save never got it: the trade was cut off after one side wrote.
        File.WriteAllBytes(LibrarySavePaths.BatterySavePath(red), SaveBytes("RED", 17088, [(4, 12, "RED", 17088)]));

        var crashed = ResultFor(LinkOutcome.Crashed, red, yellow);
        var lines = LinkRoom.Lines(crashed, LinkRoom.Summarise(crashed, before, Gen1));
        var mirror = lines.Single(l => l.Contains("do not mirror", StringComparison.Ordinal));
        Assert.Contains("Kadabra Lv30 left LINK_RED's save with no match in the other save", mirror, StringComparison.Ordinal);
        Assert.Contains("save history", mirror, StringComparison.Ordinal);

        // The same files after a normal end are not second-guessed (the player closed cleanly), and a complete trade is never flagged.
        var finished = ResultFor(LinkOutcome.Finished, red, yellow);
        Assert.DoesNotContain(LinkRoom.Lines(finished, LinkRoom.Summarise(finished, before, Gen1)), l => l.Contains("mirror", StringComparison.Ordinal));
        File.WriteAllBytes(LibrarySavePaths.BatterySavePath(yellow), SaveBytes("YEL", 4242, [(25, 5, "YEL", 4242), (64, 30, "RED", 17088)]));
        Assert.DoesNotContain(LinkRoom.Lines(crashed, LinkRoom.Summarise(crashed, before, Gen1)), l => l.Contains("mirror", StringComparison.Ordinal));
    }

    [Fact]
    public void TheMirrorCheckStaysQuietWhenASaveCannotBeReadAtAll()
    {
        var (red, yellow, before) = TwoSaves();
        File.WriteAllText(LibrarySavePaths.BatterySavePath(yellow), "garbage");
        var crashed = ResultFor(LinkOutcome.Crashed, red, yellow);

        var lines = LinkRoom.Lines(crashed, LinkRoom.Summarise(crashed, before, bytes => bytes.Length == 32768 ? Gen1(bytes) : null));

        Assert.DoesNotContain(lines, l => l.Contains("mirror", StringComparison.Ordinal));
    }

    [Fact]
    public void TheLinkScratchFolderIsTheFirstPlainAsciiCandidate()
    {
        Assert.Equal(Path.Combine("C:\\Temp", "tallgrass-link"), LinkScratch.Folder(["C:\\Temp", "C:\\ProgramData"], null));
        Assert.Equal(Path.Combine("C:\\ProgramData", "tallgrass-link"), LinkScratch.Folder(["C:\\Users\\Zo\u00eb\\AppData\\Local\\Temp\\", "C:\\ProgramData", "C:\\"], null));
        Assert.Equal(Path.Combine("C:\\Users\\Zo\u00eb\\Temp", "tallgrass-link"), LinkScratch.Folder(["C:\\Users\\Zo\u00eb\\Temp", "D:\\Zo\u00eb"], null));
        Assert.Throws<ArgumentException>(() => LinkScratch.Folder([], null));
    }

    [Fact]
    public void ATrackRunsLinkScratchFolderIsKeyedByItsInstance()
    {
        // V200 S0: a worktree track's link run (TALLGRASS_INSTANCE=track-P) gets its own folder, so it never deletes Ryan's link files.
        Assert.Equal(Path.Combine("C:\\Temp", "tallgrass-link-track-P"), LinkScratch.Folder(["C:\\Temp"], TempScratch.InstanceKey("track-P")));
        Assert.Equal(Path.Combine("C:\\Temp", "tallgrass-link-track-__"), LinkScratch.Folder(["C:\\Temp"], TempScratch.InstanceKey(" track-\u00eb\u00e9 ")));
        Assert.Equal(Path.Combine("C:\\Temp", "tallgrass-link"), LinkScratch.Folder(["C:\\Temp"], TempScratch.InstanceKey("  ")));
    }

    [Fact]
    public void EachSidesSaveWriteFailsOnItsOwnAndIsReportedOnce()
    {
        var writes = new LinkSaveWrites();
        var done = new List<int>();

        Assert.Equal("disk full", writes.Try(1, () => throw new IOException("disk full")));
        Assert.Null(writes.Try(0, () => done.Add(0)));      // the other side still writes
        Assert.Null(writes.Try(1, () => throw new IOException("disk full"))); // a repeat is not reported again
        Assert.Null(writes.Try(1, () => done.Add(1)));       // and a later success does not clear the failure

        Assert.Equal([0, 1], done);
        Assert.Equal([1], writes.FailedSides);
        Assert.True(writes.HasFailed(1));
        Assert.False(writes.HasFailed(0));
    }

    private static byte[] SaveBytes(string ot, int tid, (int Species, int Level, string Ot, int Tid)[] party)
    {
        var sav = new SAV1(LanguageID.English, GameVersion.RD) { OT = ot, TID16 = (ushort)tid };
        for (var i = 0; i < party.Length; i++)
        {
            var pk = Mon(sav, (ushort)party[i].Species, (byte)party[i].Level);
            pk.OriginalTrainerName = party[i].Ot;
            pk.TID16 = (ushort)party[i].Tid;
            sav.SetPartySlotAtIndex(pk, i);
        }

        return sav.Write().ToArray();
    }
}
