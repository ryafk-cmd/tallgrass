using PKHeX.Core;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V15-4: the Vault store and same-format moves. Libraries are built through LibraryImporter's real layout; Gen 1/2
/// saves are constructed with PKHeX (auto-detection needs a game-written save, so these tests pass the loader, as the milestone
/// tests do). The real-save round trips are in <see cref="VaultRealSaveTests"/>.</summary>
public class VaultTests : IDisposable
{
    private static readonly DateTimeOffset T0 = new(2026, 10, 1, 13, 0, 0, TimeSpan.FromHours(10));

    private readonly string root = Directory.CreateTempSubdirectory("tallgrass-vault-").FullName;

    private string Library => Path.Combine(root, "library");

    public void Dispose()
    {
        foreach (var file in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
        {
            File.SetAttributes(file, FileAttributes.Normal);
        }

        Directory.Delete(root, recursive: true);
        GC.SuppressFinalize(this);
    }

    private static SaveFile? Gen1(byte[] bytes) => new SAV1(bytes, LanguageID.English, GameVersion.RD);

    private static SaveFile? Gen2(byte[] bytes) => new SAV2(bytes, LanguageID.English, GameVersion.GD);

    /// <summary>A fake GB dump imported through the real importer; returns its library ROM path.</summary>
    internal static string Import(string root, string title)
    {
        var rom = Path.Combine(root, "src", title.Replace(' ', '_') + ".gb");
        Directory.CreateDirectory(Path.GetDirectoryName(rom)!);
        var header = new byte[0x8000];
        System.Text.Encoding.ASCII.GetBytes(title).CopyTo(header, 0x134);
        header[0x104] = 0xCE; header[0x105] = 0xED; header[0x106] = 0x66; header[0x107] = 0x66;
        File.WriteAllBytes(rom, header);
        var library = Path.Combine(root, "library");
        var importer = new LibraryImporter(library);
        var known = importer.ReadManifest().Select(e => e.LibraryFileName).ToHashSet();
        importer.Import(rom, _ => false);
        var entry = importer.ReadManifest().Single(e => !known.Contains(e.LibraryFileName));
        return Path.Combine(library, entry.LibraryFileName);
    }

    private static PKM Mon(SaveFile sav, ushort species, byte level, params ushort[] moves)
    {
        var pk = sav.BlankPKM;
        pk.Species = species;
        pk.CurrentLevel = level;
        pk.SetMoves(moves);
        pk.HealPP();
        pk.OriginalTrainerName = sav.OT;
        pk.TID16 = sav.TID16;
        pk.ClearNickname();
        pk.ResetPartyStats();
        return pk;
    }

    /// <summary>Red save: party Charmander + Pidgey, box 1 = Bulbasaur, Pidgey, Pikachu.</summary>
    private static string WriteRed(string romPath)
    {
        var sav = new SAV1(LanguageID.English, GameVersion.RD) { OT = "RED", TID16 = 17088 };
        sav.SetPartySlotAtIndex(Mon(sav, 4, 12, 10, 45, 52), 0);
        sav.SetPartySlotAtIndex(Mon(sav, 16, 8, 16, 28), 1);
        sav.SetBoxSlotAtIndex(Mon(sav, 1, 6, 33, 45), 0, 0);
        sav.SetBoxSlotAtIndex(Mon(sav, 16, 9, 16, 28), 0, 1);
        sav.SetBoxSlotAtIndex(Mon(sav, 25, 7, 84, 45), 0, 2);
        var path = LibrarySavePaths.BatterySavePath(romPath);
        File.WriteAllBytes(path, sav.Write().ToArray());
        return path;
    }

    private static string WriteEmptyGen1(string romPath, string ot)
    {
        var sav = new SAV1(LanguageID.English, GameVersion.RD) { OT = ot, TID16 = 4242 };
        sav.SetPartySlotAtIndex(Mon(sav, 7, 5, 33), 0);
        var path = LibrarySavePaths.BatterySavePath(romPath);
        File.WriteAllBytes(path, sav.Write().ToArray());
        return path;
    }

    private static List<ushort> BoxSpecies(SaveFile sav, int box) =>
        [.. Enumerable.Range(0, sav.BoxSlotCount).Select(s => sav.GetBoxSlotAtIndex(box, s).Species).Where(s => s != 0)];

    [Fact]
    public void DepositFromABoxBacksTheSaveUpThenMovesThePokemonIntoTheVault()
    {
        var rom = Import(root, "POKEMON RED");
        var save = WriteRed(rom);
        var original = File.ReadAllBytes(save);

        var result = VaultService.Deposit(Library, rom, 0, 1, T0, Gen1);

        Assert.True(result.Ok, result.Message);
        var entry = Assert.Single(VaultService.List(Library));
        Assert.Equal(16, entry.Species);
        Assert.Equal("Pidgey", entry.SpeciesName);
        Assert.Equal(9, entry.Level);
        Assert.Equal("RED", entry.OriginalTrainer);
        Assert.Equal(17088, entry.TrainerId);
        Assert.Equal([16, 28, 0, 0], entry.Moves);
        Assert.Equal("pk1", entry.Format);
        Assert.Equal(1, entry.Generation);
        Assert.False(string.IsNullOrWhiteSpace(entry.LegalityNote));
        Assert.True(File.Exists(Path.Combine(Library, VaultStore.FolderName, entry.FileName)));

        // The save lost exactly that Pokemon (Gen 1 boxes are lists: the rest stay packed in order) ...
        var after = Gen1(File.ReadAllBytes(save))!;
        Assert.Equal([1, 25], BoxSpecies(after, 0));
        Assert.Equal(2, after.PartyCount);

        // ... and the save as it was before is in its save history.
        var history = new SaveHistory(LibrarySavePaths.HistoryFolder(rom));
        var kept = Assert.Single(history.ListVersions());
        Assert.Equal(result.Backup, kept.FileName);
        Assert.Equal(original, File.ReadAllBytes(Path.Combine(history.HistoryFolder, kept.FileName)));
    }

    [Fact]
    public void TheLastPokemonInAnUninitialisedGen1BoxReallyLeaves()
    {
        var rom = Import(root, "POKEMON RED");
        var sav = new SAV1(LanguageID.English, GameVersion.RD) { OT = "RED" };
        sav.SetPartySlotAtIndex(Mon(sav, 4, 5, 10), 0);
        var save = LibrarySavePaths.BatterySavePath(rom);
        File.WriteAllBytes(save, sav.Write().ToArray());
        var withOne = (SAV1)Gen1(File.ReadAllBytes(save))!;
        withOne.BoxesInitialized = false;
        withOne.SetBoxSlotAtIndex(Mon(withOne, 7, 5, 33), withOne.CurrentBox, 0, EntityImportSettings.None);
        withOne.BoxesInitialized = false;
        File.WriteAllBytes(save, withOne.Write().ToArray());
        Assert.Equal([7], BoxSpecies(Gen1(File.ReadAllBytes(save))!, withOne.CurrentBox));

        var result = VaultService.Deposit(Library, rom, withOne.CurrentBox, 0, T0, Gen1);

        Assert.True(result.Ok, result.Message);
        Assert.Empty(BoxSpecies(Gen1(File.ReadAllBytes(save))!, withOne.CurrentBox));
    }

    [Fact]
    public void WithdrawPutsItIntoAnotherSaveOfTheSameFormatWithEverythingKept()
    {
        var red = Import(root, "POKEMON RED");
        var blue = Import(root, "POKEMON BLUE");
        WriteRed(red);
        var blueSave = WriteEmptyGen1(blue, "BLUE");
        var id = VaultService.Deposit(Library, red, 0, 2, T0, Gen1).Entry!.Id;

        var result = VaultService.Withdraw(Library, id, blue, loadSave: Gen1);

        Assert.True(result.Ok, result.Message);
        Assert.Equal((0, 0), (result.Box, result.Slot));
        var pk = Gen1(File.ReadAllBytes(blueSave))!.GetBoxSlotAtIndex(0, 0);
        Assert.Equal(25, pk.Species);
        Assert.Equal(7, pk.CurrentLevel);
        Assert.Equal("RED", pk.OriginalTrainerName);
        Assert.Equal(17088, pk.TID16);
        Assert.Equal([84, 45, 0, 0], pk.Moves.Select(m => (int)m));
        Assert.Empty(VaultService.List(Library));
        Assert.Empty(Directory.EnumerateFiles(Path.Combine(Library, VaultStore.FolderName), "*.pk*"));
        Assert.Single(new SaveHistory(LibrarySavePaths.HistoryFolder(blue)).ListVersions());
    }

    [Fact]
    public void Gen2PartyDepositAndWithdrawRoundTrip()
    {
        var gold = Import(root, "POKEMON_GLD");
        var silver = Import(root, "POKEMON_SLV");
        var g = new SAV2(LanguageID.English, GameVersion.GD) { OT = "GOLD", TID16 = 31337 };
        g.SetPartySlotAtIndex(Mon(g, 155, 14, 33, 43, 108, 52), 0);
        g.SetPartySlotAtIndex(Mon(g, 161, 6, 10, 111), 1);
        File.WriteAllBytes(LibrarySavePaths.BatterySavePath(gold), g.Write().ToArray());
        var s = new SAV2(LanguageID.English, GameVersion.GD) { OT = "SILVER", TID16 = 1 };
        s.SetPartySlotAtIndex(Mon(s, 158, 5, 10), 0);
        s.SetBoxSlotAtIndex(Mon(s, 19, 3, 33), 0, 0);
        File.WriteAllBytes(LibrarySavePaths.BatterySavePath(silver), s.Write().ToArray());

        var deposit = VaultService.Deposit(Library, gold, VaultService.Party, 0, T0, Gen2);
        Assert.True(deposit.Ok, deposit.Message);
        var goldAfter = Gen2(File.ReadAllBytes(LibrarySavePaths.BatterySavePath(gold)))!;
        Assert.Equal(1, goldAfter.PartyCount);
        Assert.Equal(161, goldAfter.GetPartySlotAtIndex(0).Species);

        var last = VaultService.Deposit(Library, gold, VaultService.Party, 0, T0, Gen2);
        Assert.False(last.Ok);
        Assert.Contains("last Pokémon", last.Message);

        var withdraw = VaultService.Withdraw(Library, deposit.Entry!.Id, silver, 0, 5, Gen2);
        Assert.True(withdraw.Ok, withdraw.Message);
        var silverAfter = Gen2(File.ReadAllBytes(LibrarySavePaths.BatterySavePath(silver)))!;
        Assert.Equal((0, 1), (withdraw.Box, withdraw.Slot));
        var pk = silverAfter.GetBoxSlotAtIndex(0, 1);
        Assert.Equal((155, 14, "GOLD", 31337), (pk.Species, pk.CurrentLevel, pk.OriginalTrainerName, pk.TID16));
        Assert.Equal([33, 43, 108, 52], pk.Moves.Select(m => (int)m));
    }

    [Fact]
    public void AFailedSaveWriteLeavesTheSaveByteIdenticalAndTheVaultEmpty()
    {
        var rom = Import(root, "POKEMON RED");
        var save = WriteRed(rom);
        var original = File.ReadAllBytes(save);

        VaultMoveResult result;
        using (new FileStream(save, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            // Another program holds the save open (no delete sharing): the atomic replace cannot happen.
            result = VaultService.Deposit(Library, rom, 0, 0, T0, Gen1);
        }

        Assert.False(result.Ok);
        Assert.Contains("not changed", result.Message);
        Assert.Equal(original, File.ReadAllBytes(save));
        Assert.False(File.Exists(save + ".tmp"));
        Assert.Empty(VaultService.List(Library));
    }

    [Fact]
    public void NoBackupMeansNothingIsMoved()
    {
        var rom = Import(root, "POKEMON RED");
        var save = WriteRed(rom);
        var original = File.ReadAllBytes(save);
        File.WriteAllText(LibrarySavePaths.HistoryFolder(rom), "a file where the history folder belongs");

        var result = VaultService.Deposit(Library, rom, 0, 0, T0, Gen1);

        Assert.False(result.Ok);
        Assert.Contains("backed up", result.Message);
        Assert.Equal(original, File.ReadAllBytes(save));
        Assert.Empty(VaultService.List(Library));
    }

    [Fact]
    public void AFailedWithdrawKeepsThePokemonInTheVaultAndTheTargetUnchanged()
    {
        var red = Import(root, "POKEMON RED");
        var blue = Import(root, "POKEMON BLUE");
        WriteRed(red);
        var blueSave = WriteEmptyGen1(blue, "BLUE");
        var id = VaultService.Deposit(Library, red, 0, 0, T0, Gen1).Entry!.Id;
        var original = File.ReadAllBytes(blueSave);

        VaultMoveResult result;
        using (new FileStream(blueSave, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            result = VaultService.Withdraw(Library, id, blue, loadSave: Gen1);
        }

        Assert.False(result.Ok);
        Assert.Equal(original, File.ReadAllBytes(blueSave));
        Assert.Equal(id, Assert.Single(VaultService.List(Library)).Id);
    }

    [Fact]
    public void AMoveTheGamesForbidIsRefusedWithAReasonAndNothingChanges()
    {
        // V15-5: Gen 1 <-> Gen 2 is allowed now (Time Capsule); a Gen 2-only species into Gen 1 is still refused.
        var red = Import(root, "POKEMON RED");
        var gold = Import(root, "POKEMON_GLD");
        var redSave = WriteRed(red);
        var g = new SAV2(LanguageID.English, GameVersion.GD) { OT = "GOLD" };
        g.SetPartySlotAtIndex(Mon(g, 155, 5, 33), 0);
        g.SetPartySlotAtIndex(Mon(g, 152, 5, 33), 1);
        File.WriteAllBytes(LibrarySavePaths.BatterySavePath(gold), g.Write().ToArray());
        var original = File.ReadAllBytes(redSave);
        var id = VaultService.Deposit(Library, gold, VaultService.Party, 0, T0, Gen2).Entry!.Id;

        var result = VaultService.Withdraw(Library, id, red, loadSave: Gen1);

        Assert.False(result.Ok);
        Assert.Contains("Gen 2", result.Message);
        Assert.Contains("Time Capsule", result.Message);
        Assert.Equal(original, File.ReadAllBytes(redSave));
        Assert.Single(VaultService.List(Library));
    }

    [Fact]
    public void AnOccupiedOrEmptySlotIsRefused()
    {
        var red = Import(root, "POKEMON RED");
        var blue = Import(root, "POKEMON BLUE");
        WriteRed(red);
        WriteRed(blue);
        Assert.Contains("empty", VaultService.Deposit(Library, red, 0, 5, T0, Gen1).Message);
        var id = VaultService.Deposit(Library, red, 0, 0, T0, Gen1).Entry!.Id;

        var result = VaultService.Withdraw(Library, id, blue, 0, 0, Gen1);

        Assert.False(result.Ok);
        Assert.Contains("already holds", result.Message);
        Assert.Single(VaultService.List(Library));
    }

    [Fact]
    public void LegalityIsAFlagNotABlock()
    {
        var red = Import(root, "POKEMON RED");
        var blue = Import(root, "POKEMON BLUE");
        WriteRed(red);
        var blueSave = WriteEmptyGen1(blue, "BLUE");
        var sav = Gen1(File.ReadAllBytes(LibrarySavePaths.BatterySavePath(red)))!;
        sav.SetBoxSlotAtIndex(Mon(sav, 1, 6, 57, 94), 0, 3); // Bulbasaur with Surf and Psychic: no game teaches it those
        File.WriteAllBytes(LibrarySavePaths.BatterySavePath(red), sav.Write().ToArray());

        var legal = VaultService.Deposit(Library, red, VaultService.Party, 0, T0, Gen1).Entry!;
        var flagged = VaultService.Deposit(Library, red, 0, 3, T0, Gen1).Entry!;

        Assert.True(legal.Legal, legal.LegalityNote);
        Assert.False(flagged.Legal);
        Assert.NotEqual("legal", flagged.LegalityNote);
        Assert.Contains("flag:", VaultService.Line(flagged));
        Assert.True(VaultService.Withdraw(Library, flagged.Id, blue, loadSave: Gen1).Ok);
        Assert.Equal(1, Gen1(File.ReadAllBytes(blueSave))!.GetBoxSlotAtIndex(0, 0).Species);
    }

    [Fact]
    public void APokemonFileWithNoIndexEntryIsListedAgain()
    {
        var rom = Import(root, "POKEMON RED");
        WriteRed(rom);
        var entry = VaultService.Deposit(Library, rom, 0, 0, T0, Gen1).Entry!;
        File.Delete(new VaultStore(Library).IndexPath);

        var listed = Assert.Single(VaultService.List(Library));

        Assert.Equal(entry.Id, listed.Id);
        Assert.Equal(1, listed.Species);
        Assert.Equal(6, listed.Level);
        Assert.True(File.Exists(new VaultStore(Library).IndexPath));
    }

    [Fact]
    public void AStarLivesInTheVaultIndexOnlyAndLeavesThePokemonFileAndSaveAlone()
    {
        var rom = Import(root, "POKEMON RED");
        var save = WriteRed(rom);
        var entry = VaultService.Deposit(Library, rom, 0, 0, T0, Gen1).Entry!;
        var store = new VaultStore(Library);
        var pkBefore = File.ReadAllBytes(store.PathFor(entry));
        var saveBefore = File.ReadAllBytes(save);

        var starred = VaultService.SetStarred(Library, entry.Id, true);

        Assert.True(starred.Ok, starred.Message);
        Assert.Contains("starred", starred.Message);
        Assert.True(Assert.Single(store.ReadIndex().Entries).Starred);
        Assert.Contains("\"Starred\": true", File.ReadAllText(store.IndexPath), StringComparison.OrdinalIgnoreCase);
        Assert.Equal(pkBefore, File.ReadAllBytes(store.PathFor(entry)));
        Assert.Equal(saveBefore, File.ReadAllBytes(save));

        Assert.True(VaultService.SetStarred(Library, entry.Id, false).Ok);
        Assert.False(Assert.Single(VaultService.List(Library)).Starred);
        Assert.False(VaultService.SetStarred(Library, "no-such-id", true).Ok);
    }

    [Fact]
    public void AStarStaysThroughARepairedReListingAndAFreshRead()
    {
        var rom = Import(root, "POKEMON RED");
        WriteRed(rom);
        var bulbasaur = VaultService.Deposit(Library, rom, 0, 0, T0, Gen1).Entry!;
        var pidgey = VaultService.Deposit(Library, rom, 0, 0, T0.AddMinutes(1), Gen1).Entry!;
        Assert.True(VaultService.SetStarred(Library, pidgey.Id, true).Ok);

        // Another entry's index line is lost; List re-lists its file and rewrites the index.
        var store = new VaultStore(Library);
        var index = store.ReadIndex();
        index.Entries.RemoveAll(e => e.Id == bulbasaur.Id);
        store.SaveIndex(index);
        var listed = VaultService.List(Library);

        Assert.Equal(2, listed.Count);
        Assert.True(listed.Single(e => e.Id == pidgey.Id).Starred);
        Assert.False(listed.Single(e => e.Id == bulbasaur.Id).Starred);
        Assert.True(new VaultStore(Library).ReadIndex().Entries.Single(e => e.Id == pidgey.Id).Starred);
    }

    [Fact]
    public void TheStarredFilterKeepsOrderAndAMergeKeepsARemoteStar()
    {
        var a = new VaultEntry { Id = "a", FileName = "a.pk1", DepositedAt = "2026-10-01T01:00:00Z" };
        var b = new VaultEntry { Id = "b", FileName = "b.pk1", DepositedAt = "2026-10-01T02:00:00Z", Starred = true };
        var c = new VaultEntry { Id = "c", FileName = "c.pk1", DepositedAt = "2026-10-01T03:00:00Z", Starred = true };

        Assert.Equal(["b", "c"], VaultPage.Starred([a, b, c], starredOnly: true).Select(e => e.Id));
        Assert.Equal(["a", "b", "c"], VaultPage.Starred([a, b, c], starredOnly: false).Select(e => e.Id));

        var merged = SaveSync.MergeVault(new VaultIndex { Entries = [a] }, new VaultIndex { Entries = [b, c] });
        Assert.Equal([false, true, true], merged.Entries.Select(e => e.Starred));
    }
}

/// <summary>Task V15-4: round trips on real game-written saves (Emerald to FireRed, Red to Yellow, Crystal to Gold) kept in
/// test-results/ by the V14-1 live checks. Each runs on scratch copies in a library built by LibraryImporter; a missing save
/// (fresh clone, no real check run yet) makes the test a no-op, and tools/win/v15-4-check.ps1 does the same moves through the
/// App verbs plus a --play run.</summary>
public class VaultRealSaveTests : IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory("tallgrass-vault-real-").FullName;

    public void Dispose()
    {
        Directory.Delete(root, recursive: true);
        GC.SuppressFinalize(this);
    }

    internal static string? RepoFile(string relative)
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "Tallgrass.sln")))
            {
                var path = Path.Combine(dir.FullName, relative);
                return File.Exists(path) ? path : null;
            }
        }

        return null;
    }

    [Theory]
    [InlineData("test-results/v14-1a/emerald.sav", "test-results/v14-1c/firered.sav", 3)]
    [InlineData("test-results/v14-1a/red.sav", "test-results/v14-1c/yellow.sav", 1)]
    [InlineData("test-results/v14-1a/crystal.sav", "test-results/v14-1c/gold.sav", 2)]
    public void RealSavesRoundTripThroughTheVault(string from, string to, int generation)
    {
        if (RepoFile(from) is not { } fromReal || RepoFile(to) is not { } toReal)
        {
            return;
        }

        var source = VaultTests.Import(root, "SOURCE GAME");
        var target = VaultTests.Import(root, "TARGET GAME");
        File.Copy(fromReal, LibrarySavePaths.BatterySavePath(source));
        File.Copy(toReal, LibrarySavePaths.BatterySavePath(target));
        var library = Path.Combine(root, "library");
        Assert.True(SaveUtil.TryGetSaveFile(File.ReadAllBytes(fromReal), out var before));
        Assert.Equal(generation, before!.Generation);
        var mon = before.GetPartySlotAtIndex(0);

        var deposit = VaultService.Deposit(library, source, VaultService.Party, 0, DateTimeOffset.Now);
        Assert.True(deposit.Ok, deposit.Message);
        var withdraw = VaultService.Withdraw(library, deposit.Entry!.Id, target);
        Assert.True(withdraw.Ok, withdraw.Message);

        Assert.True(SaveUtil.TryGetSaveFile(File.ReadAllBytes(LibrarySavePaths.BatterySavePath(source)), out var sourceAfter));
        Assert.Equal(before.PartyCount - 1, sourceAfter!.PartyCount);
        Assert.True(SaveUtil.TryGetSaveFile(File.ReadAllBytes(LibrarySavePaths.BatterySavePath(target)), out var targetAfter));
        Assert.True(targetAfter!.ChecksumsValid);
        var moved = targetAfter.GetBoxSlotAtIndex(withdraw.Box, withdraw.Slot);
        Assert.Equal((mon.Species, mon.CurrentLevel, mon.OriginalTrainerName, mon.TID16), (moved.Species, moved.CurrentLevel, moved.OriginalTrainerName, moved.TID16));
        Assert.Equal(mon.Moves.ToArray(), moved.Moves.ToArray());
        Assert.Empty(VaultService.List(library));
    }
}
