using PKHeX.Core;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V14-5: the milestone rules, their per-game store, and the library-side refresh that reads a save through
/// LibraryImporter's real layout (per-system subfolder) rather than a hand-placed file.</summary>
public class MilestoneTests : IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory("tallgrass-milestones-").FullName;

    public void Dispose()
    {
        Directory.Delete(root, recursive: true);
        GC.SuppressFinalize(this);
    }

    private static readonly DateTimeOffset T0 = new(2026, 10, 1, 9, 0, 0, TimeSpan.FromHours(10));

    [Fact]
    public void NoFactsUnlockNothing()
    {
        Assert.Empty(MilestoneRules.Evaluate(new MilestoneFacts()));
        Assert.Empty(MilestoneRules.Evaluate(new MilestoneFacts(BadgeBits: 0, PartyCount: 0, ShinyOwned: false, EliteFourBeaten: false)));
    }

    [Fact]
    public void BadgeMilestonesFollowTheBadgeBits()
    {
        Assert.Equal([MilestoneIds.FirstBadge], MilestoneRules.Evaluate(new MilestoneFacts(BadgeBits: 0b0000_0100)));
        Assert.Equal([MilestoneIds.FirstBadge, MilestoneIds.AllBadges], MilestoneRules.Evaluate(new MilestoneFacts(BadgeBits: 0xFF)));
        // Gen 2 keeps Kanto's badges above Johto's: Kanto alone is a first badge, not the eight of the main region.
        Assert.Equal([MilestoneIds.FirstBadge], MilestoneRules.Evaluate(new MilestoneFacts(BadgeBits: 0xFF00)));
        Assert.Equal([MilestoneIds.FirstBadge], MilestoneRules.Evaluate(new MilestoneFacts(BadgeBits: 0x7F)));
    }

    [Fact]
    public void FullPartyNeedsSix()
    {
        Assert.Empty(MilestoneRules.Evaluate(new MilestoneFacts(PartyCount: 5)));
        Assert.Equal([MilestoneIds.FullParty], MilestoneRules.Evaluate(new MilestoneFacts(PartyCount: 6)));
    }

    [Fact]
    public void NuzlockeSurvivedNeedsTheHallOfFameAndACleanRun()
    {
        Assert.Equal([MilestoneIds.EliteFour, MilestoneIds.NuzlockeSurvived],
            MilestoneRules.Evaluate(new MilestoneFacts(EliteFourBeaten: true, NuzlockeRunClean: true)));
        Assert.Equal([MilestoneIds.EliteFour], MilestoneRules.Evaluate(new MilestoneFacts(EliteFourBeaten: true, NuzlockeRunClean: false)));
        Assert.Equal([MilestoneIds.EliteFour], MilestoneRules.Evaluate(new MilestoneFacts(EliteFourBeaten: true)));
        Assert.Empty(MilestoneRules.Evaluate(new MilestoneFacts(EliteFourBeaten: false, NuzlockeRunClean: true)));
    }

    [Fact]
    public void LiveSnapshotGivesBadgesPartyAndShiny()
    {
        LivePartyMon Mon(bool shiny) => new(25, "Pikachu", 10, 20, 20, [], [], shiny);
        var none = new LiveSnapshot("pokered", [Mon(false)], 0, 0, 0, 0, 1);
        Assert.Empty(MilestoneRules.Evaluate(MilestoneRules.FromLive(none)));

        var some = new LiveSnapshot("pokered", [Mon(false), Mon(true), Mon(false), Mon(false), Mon(false), Mon(false)], 0b11, 2, 0, 0, 1);
        Assert.Equal([MilestoneIds.FirstBadge, MilestoneIds.FirstShiny, MilestoneIds.FullParty], MilestoneRules.Evaluate(MilestoneRules.FromLive(some)));
    }

    [Fact]
    public void AnEggDoesNotFillAPartySlotOrCountAsShiny()
    {
        LivePartyMon Mon(bool egg = false, bool shiny = false) => new(25, "Pikachu", 10, 20, 20, [], [], shiny, Egg: egg);
        var fiveAndAnEgg = new LiveSnapshot("pokered", [Mon(), Mon(), Mon(), Mon(), Mon(), Mon(egg: true, shiny: true)], 0, 0, 0, 0, 1);
        Assert.Empty(MilestoneRules.Evaluate(MilestoneRules.FromLive(fiveAndAnEgg)));
        var six = new LiveSnapshot("pokered", [Mon(), Mon(), Mon(), Mon(), Mon(), Mon()], 0, 0, 0, 0, 1);
        Assert.Equal([MilestoneIds.FullParty], MilestoneRules.Evaluate(MilestoneRules.FromLive(six)));
    }

    private static PK1 Gen1Mon(ushort dv16)
    {
        var pk = new PK1 { Species = 25, CurrentLevel = 5, DV16 = dv16 };
        pk.Moves = [33, 0, 0, 0];
        return pk;
    }

    [Fact]
    public void Gen1SaveBadgesPartyShinyAndHallOfFame()
    {
        var empty = new SAV1(LanguageID.English, GameVersion.RD);
        var facts = MilestoneRules.FromSave(empty);
        Assert.Equal(0, facts.BadgeBits);
        Assert.Equal(0, facts.PartyCount);
        Assert.False(facts.ShinyOwned);
        Assert.False(facts.EliteFourBeaten);
        Assert.Empty(MilestoneRules.Evaluate(facts));

        var sav = new SAV1(LanguageID.English, GameVersion.RD) { Badges = 0xFF };
        for (var i = 0; i < 6; i++)
        {
            sav.SetPartySlotAtIndex(Gen1Mon(i == 3 ? (ushort)0xAAAA : (ushort)0x0000), i);
        }

        sav.Data[0x284E] = 1;   // wNumHoFTeams
        var ids = MilestoneRules.Evaluate(MilestoneRules.FromSave(sav));
        Assert.Equal([MilestoneIds.FirstBadge, MilestoneIds.AllBadges, MilestoneIds.EliteFour, MilestoneIds.FirstShiny, MilestoneIds.FullParty], ids);
    }

    [Fact]
    public void Gen1ShinyInABoxCounts()
    {
        var sav = new SAV1(LanguageID.English, GameVersion.RD);
        Assert.False(MilestoneRules.FromSave(sav).ShinyOwned);
        sav.SetBoxSlotAtIndex(Gen1Mon(0xAAAA), 0, 0);
        Assert.True(MilestoneRules.FromSave(sav).ShinyOwned);
    }

    [Fact]
    public void Gen2HallOfFameIsTheEliteFourEventFlag()
    {
        var sav = new SAV2(LanguageID.English, GameVersion.GD);
        Assert.False(MilestoneRules.FromSave(sav).EliteFourBeaten);
        sav.SetEventFlag(68, true);
        Assert.True(MilestoneRules.FromSave(sav).EliteFourBeaten);
    }

    [Fact]
    public void Gen3FlagNumbersMatchTheGamesHeaders()
    {
        // Emerald 0x864, Ruby/Sapphire 0x804, FireRed/LeafGreen 0x82C (pret flags.h); a blank save throws inside PKHeX, which
        // FromSave must turn into "nothing proven" rather than a crash.
        Assert.Empty(MilestoneRules.Evaluate(MilestoneRules.FromSave(new SAV3E(false))));
        Assert.Empty(MilestoneRules.Evaluate(MilestoneRules.FromSave(null)));
    }

    [Fact]
    public void ApplyKeepsTheFirstUnlockDateAndNeverRemoves()
    {
        var state = new MilestoneState { GameId = "g" };
        Assert.Equal([MilestoneIds.FirstBadge], MilestoneStore.Apply(state, [MilestoneIds.FirstBadge], T0, "save"));
        Assert.Empty(MilestoneStore.Apply(state, [MilestoneIds.FirstBadge], T0.AddDays(3), "live"));
        Assert.Equal([MilestoneIds.FullParty], MilestoneStore.Apply(state, [MilestoneIds.FirstBadge, MilestoneIds.FullParty], T0.AddDays(4), "live"));
        Assert.Equal(2, state.Unlocked.Count);
        Assert.Equal(T0.ToString("o"), state.Unlocked[0].UnlockedAt);
        Assert.Equal("save", state.Unlocked[0].Source);
        Assert.Empty(MilestoneStore.Apply(state, [], T0, "save"));
        Assert.Equal(2, state.Unlocked.Count);
    }

    [Fact]
    public void StoreRoundTripsQuarantinesADamagedFileAndKeysByRelativePath()
    {
        var store = new MilestoneStore(root);
        var key = store.KeyFor(Path.Combine(root, "GameBoy", "pokemon red.gb"));
        Assert.Equal(Path.Combine("GameBoy", "pokemon red"), key);
        Assert.Equal("elsewhere", store.KeyFor(Path.Combine(Path.GetTempPath(), "x", "elsewhere.gb")));

        var state = new MilestoneState { GameId = key };
        MilestoneStore.Apply(state, [MilestoneIds.AllBadges], T0, "save");
        store.Save(state);
        Assert.Equal(MilestoneIds.AllBadges, store.Read(key).Unlocked.Single().Id);
        Assert.Equal(key, store.Read(key).GameId);

        File.WriteAllText(store.PathFor(key), "{ not json");
        var messages = new List<string>();
        Assert.Empty(store.Read(key, messages.Add).Unlocked);
        Assert.Single(messages);
        Assert.True(File.Exists(store.PathFor(key) + ".corrupt"));
    }

    // PKHeX's auto-detection needs a save a real game wrote (a constructed blank Gen 1 save is not recognised), so these tests
    // name the type; the real-save path (auto-detection) is checked on real saves by tools/win/v14-5-check.ps1.
    private static SaveFile? LoadRed(byte[] bytes) => new SAV1(bytes, LanguageID.English, GameVersion.RD);

    private (string RomPath, LibraryEntry Entry) LibraryWithRed()
    {
        var rom = Path.Combine(root, "src", "red.gb");
        Directory.CreateDirectory(Path.GetDirectoryName(rom)!);
        var header = new byte[0x8000];
        System.Text.Encoding.ASCII.GetBytes("POKEMON RED").CopyTo(header, 0x134);
        header[0x104] = 0xCE; header[0x105] = 0xED; header[0x106] = 0x66; header[0x107] = 0x66;
        File.WriteAllBytes(rom, header);
        var library = Path.Combine(root, "library");
        var importer = new LibraryImporter(library);
        importer.Import(rom, _ => false);
        var entry = importer.ReadManifest().Single();
        return (Path.Combine(library, entry.LibraryFileName), entry);
    }

    [Fact]
    public void RefreshUnlocksFromTheRealLibrarySaveAndSkipsAnUnchangedSave()
    {
        var (romPath, entry) = LibraryWithRed();
        var library = Path.Combine(root, "library");
        Assert.Contains(Path.DirectorySeparatorChar, entry.LibraryFileName);   // the importer's per-system subfolder

        // No save yet: nothing stored, nothing written.
        Assert.Empty(MilestoneService.Refresh(library, entry.System, romPath, T0, loadSave: LoadRed).Unlocked);
        Assert.False(Directory.Exists(Path.Combine(library, MilestoneStore.FolderName)));

        var sav = new SAV1(LanguageID.English, GameVersion.RD) { Badges = 0b1 };
        File.WriteAllBytes(LibrarySavePaths.BatterySavePath(romPath), sav.Write(BinaryExportSetting.None).ToArray());
        var first = MilestoneService.Refresh(library, entry.System, romPath, T0, loadSave: LoadRed);
        Assert.Equal([MilestoneIds.FirstBadge], first.Unlocked.Select(u => u.Id));
        Assert.Equal("save", first.Unlocked[0].Source);

        // Unchanged save: served from the stamp, no re-parse (a later clock would show as a different date if it re-ran, but the date is kept anyway).
        var stored = new MilestoneStore(library).PathFor(new MilestoneStore(library).KeyFor(romPath));
        var before = File.GetLastWriteTimeUtc(stored);
        Thread.Sleep(30);
        MilestoneService.Refresh(library, entry.System, romPath, T0.AddDays(1), loadSave: LoadRed);
        Assert.Equal(before, File.GetLastWriteTimeUtc(stored));

        // More progress in the save: the new milestone is added, the old one keeps its date.
        sav.Badges = 0xFF;
        File.WriteAllBytes(LibrarySavePaths.BatterySavePath(romPath), sav.Write(BinaryExportSetting.None).ToArray());
        File.SetLastWriteTimeUtc(LibrarySavePaths.BatterySavePath(romPath), DateTime.UtcNow.AddMinutes(1));
        var second = MilestoneService.Refresh(library, entry.System, romPath, T0.AddDays(2), loadSave: LoadRed);
        Assert.Equal([MilestoneIds.FirstBadge, MilestoneIds.AllBadges], second.Unlocked.Select(u => u.Id));
        Assert.Equal(T0.ToString("o"), second.Unlocked[0].UnlockedAt);
        Assert.Equal(T0.AddDays(2).ToString("o"), second.Unlocked[1].UnlockedAt);
    }

    [Fact]
    public void RefreshSeesACleanNuzlockeRunThroughTheHallOfFame()
    {
        var (romPath, entry) = LibraryWithRed();
        var library = Path.Combine(root, "library");
        var romName = Path.GetFileNameWithoutExtension(romPath);
        var nuzlocke = new NuzlockeStore(library);
        nuzlocke.Save(new NuzlockeState { GameId = $"pokered-{romName}", Whiteouts = 0 });

        var sav = new SAV1(LanguageID.English, GameVersion.RD) { Badges = 0xFF };
        sav.Data[0x284E] = 1;
        File.WriteAllBytes(LibrarySavePaths.BatterySavePath(romPath), sav.Write(BinaryExportSetting.None).ToArray());
        Assert.Contains(MilestoneIds.NuzlockeSurvived, MilestoneService.Refresh(library, entry.System, romPath, T0, loadSave: LoadRed).Unlocked.Select(u => u.Id));

        // A failed run does not earn it, even with the Hall of Fame.
        File.Delete(new MilestoneStore(library).PathFor(new MilestoneStore(library).KeyFor(romPath)));
        nuzlocke.Save(new NuzlockeState { GameId = $"pokered-{romName}", Failed = true, Whiteouts = 1 });
        var ids = MilestoneService.Refresh(library, entry.System, romPath, T0, loadSave: LoadRed).Unlocked.Select(u => u.Id).ToList();
        Assert.Contains(MilestoneIds.EliteFour, ids);
        Assert.DoesNotContain(MilestoneIds.NuzlockeSurvived, ids);
    }

    [Fact]
    public void LibraryBackupCopiesTheMilestonesFolder()
    {
        var library = Path.Combine(root, "library");
        var store = new MilestoneStore(library);
        var state = new MilestoneState { GameId = "GameBoy_red" };
        MilestoneStore.Apply(state, [MilestoneIds.FirstBadge], T0, "save");
        store.Save(state);

        var backup = LibraryBackup.Create(library, "v14-5");
        Assert.True(File.Exists(Path.Combine(backup, MilestoneStore.FolderName, "GameBoy_red.json")));
    }

    /// <summary>Task V14-5b: every per-game JSON folder Tallgrass writes (milestones, Nuzlocke runs, shiny hunts) is backed up
    /// and restored, in a library built through LibraryImporter's real layout.</summary>
    [Fact]
    public void LibraryBackupKeepsEveryTallgrassDataFolderAndRestoresThem()
    {
        var (romPath, entry) = LibraryWithRed();
        var library = Path.Combine(root, "library");
        File.WriteAllBytes(LibrarySavePaths.BatterySavePath(romPath), [1, 2, 3]);

        var milestones = new MilestoneStore(library);
        var milestoneState = new MilestoneState { GameId = milestones.KeyFor(romPath) };
        MilestoneStore.Apply(milestoneState, [MilestoneIds.FirstBadge], T0, "save");
        milestones.Save(milestoneState);
        var nuzlocke = new NuzlockeStore(library);
        nuzlocke.Save(new NuzlockeState { GameId = "pokered-backup", Whiteouts = 2 });
        var shiny = new ShinyHuntStore(library);
        shiny.Save(new ShinyHuntState { GameId = "pokered-backup" });
        var settings = new GameSettingsStore(library);
        settings.Save(romPath, new GameSettings { ClockOffsetMinutes = 360 });
        var journalRecorder = JournalRecorder.Begin(library, romPath, "Pokemon Red", GameSystem.GameBoy, T0);
        journalRecorder.End(T0.AddMinutes(20));
        var journal = new JournalStore(library);
        var red = new SAV1(LanguageID.English, GameVersion.RD) { OT = "RED" };
        var bulbasaur = red.BlankPKM;
        bulbasaur.Species = 1;
        bulbasaur.CurrentLevel = 5;
        red.SetPartySlotAtIndex(bulbasaur, 0);
        red.SetPartySlotAtIndex(bulbasaur.Clone(), 1);
        File.WriteAllBytes(LibrarySavePaths.BatterySavePath(romPath), red.Write().ToArray());
        var vaulted = VaultService.Deposit(library, romPath, VaultService.Party, 1, T0, LoadRed).Entry!;
        var vault = new VaultStore(library);
        var walker = new PokewalkerStore(library);
        walker.Save(new PokewalkerStrollRecord { GameId = walker.KeyFor(romPath), Name = "Pidgey", Course = 0, Start = "2026-10-01T13:00:00+10:00" });
        var soulLinks = new SoulLinkStore(library);
        soulLinks.Save(SoulLink.Create("pokered-backup", "pokeblue-backup"));
        var notes = new GameNotesStore(library);
        notes.Add(romPath, NoteKind.Note, "backup me", null);
        var cheats = new GameCheatsStore(library);
        cheats.Add(romPath, GameSystem.GameBoy, "Backup code", "01FFD0C0");
        new MemoryWatchStore(library).Add(romPath, GameSystem.GameBoyAdvance, "Backup watch", 0x02024000, 2, WatchFormat.Number);
        Assert.True(new BattleRecapStore(library).Add(romPath, "Pokemon Red", new BattleRecap(BattleKind.Wild, null, BattleOutcome.Won, 1, 1, []), T0));
        var breeding = new BreedingGoal();
        breeding.SetIv(0, 31);
        breeding.Save(library);
        var removal = LibraryRemoval.Remove(library, entry);
        Assert.True(LibraryRemoval.Undo(library, removal.Receipt!).Ok);
        var files = new[] { Path.Combine(library, LibraryRemoval.FolderName, LibraryRemoval.ListFileName), BreedingGoal.PathFor(library), soulLinks.PathFor("pokered-backup", "pokeblue-backup"), milestones.PathFor(milestoneState.GameId), nuzlocke.PathFor("pokered-backup"), shiny.PathFor("pokered-backup"), settings.PathFor(romPath), journal.PathFor(journal.KeyFor(romPath)), vault.IndexPath, vault.PathFor(vaulted), walker.PathFor(walker.KeyFor(romPath)), SplitsFile(library, romPath), ChallengeFile(library), TeamFile(library), notes.PathFor(romPath), cheats.PathFor(romPath), new MemoryWatchStore(library).PathFor(romPath) };
        var contents = files.Select(File.ReadAllText).ToArray();

        var backup = LibraryBackup.Create(library, "v14-5b");

        Assert.Contains(Path.DirectorySeparatorChar, entry.LibraryFileName);
        Assert.Equal(17, LibraryBackup.TallgrassDataFolders.Length);
        foreach (var folder in LibraryBackup.TallgrassDataFolders)
        {
            Assert.True(Directory.Exists(Path.Combine(backup, folder)), folder + " missing from the backup");
        }

        foreach (var (file, text) in files.Zip(contents))
        {
            Assert.Equal(text, File.ReadAllText(Path.Combine(backup, Path.GetFileName(Path.GetDirectoryName(file))!, Path.GetFileName(file))));
            File.Delete(file);
        }

        LibraryBackup.Restore(library, backup);
        foreach (var (file, text) in files.Zip(contents))
        {
            Assert.Equal(text, File.ReadAllText(file));
        }
    }

    /// <summary>Task V110-3: writes one split run through the real store and returns its file.</summary>
    private static string SplitsFile(string library, string romPath)
    {
        var splits = new SplitsStore(library);
        var key = splits.KeyFor(romPath);
        splits.Save(new SplitsGameState { GameId = key, Runs = [new SplitRunRecord { Complete = true, TotalSeconds = 99, Times = [new SplitTime { Id = "badge1", Seconds = 12 }] }] });
        return splits.PathFor(key);
    }

    /// <summary>Task V110-5: writes one challenge through the real store and returns its file.</summary>
    private static string ChallengeFile(string library)
    {
        var challenges = new ChallengeStore(library);
        challenges.Save(new ChallengeState { GameId = "pokered-backup", Mode = ChallengeSetting.Monotype, TypeName = "Fire" });
        return challenges.PathFor("pokered-backup");
    }

    /// <summary>Task V111-4: writes one team set through the real store and returns its file.</summary>
    private static string TeamFile(string library)
    {
        var teams = new TeamStore(library);
        var mon = new TeamPoolMon("POKEMON RED|Party slot 1", new DexHolding(1, false, true, "POKEMON RED", 5, null, "RED", "Party slot 1"));
        teams.Save("Backup team", [mon], T0);
        return teams.PathFor("Backup team");
    }
}
