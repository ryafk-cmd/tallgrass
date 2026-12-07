using PKHeX.Core;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V111-4: the team builder's pool (every Pokemon in the saves and the Vault, read only) and its saved sets.
/// Libraries come through LibraryImporter's real layout; Gen 1 saves are constructed with PKHeX (the loader is passed in).</summary>
public class TeamBuilderTests : IDisposable
{
    private static readonly DateTimeOffset T0 = new(2026, 10, 4, 7, 0, 0, TimeSpan.FromHours(10));

    private readonly string root = Directory.CreateTempSubdirectory("tallgrass-teams-").FullName;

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

    private static TeamPoolMon Held(int species, int level = 5, string where = "RED", string spot = "Party slot 1", bool legal = true, string ot = "RED") =>
        new(where + "|" + spot, new DexHolding(species, false, legal, where, level, null, ot, spot));

    /// <summary>A Red save with Charmander (party), Pikachu (box 1 slot 1) and a Surf-knowing Bulbasaur (box 1 slot 2, flagged); Pikachu is then vaulted
    /// and Pidgey stays in the box.</summary>
    private (string Rom, string SavePath) BuildLibrary()
    {
        var rom = VaultTests.Import(root, "POKEMON RED");
        var sav = new SAV1(LanguageID.English, GameVersion.RD) { OT = "RED", TID16 = 17088 };
        sav.SetPartySlotAtIndex(Mon(sav, 4, 12, 10, 45), 0);
        sav.SetBoxSlotAtIndex(Mon(sav, 25, 7, 84, 45), 0, 0);
        sav.SetBoxSlotAtIndex(Mon(sav, 1, 6, 57, 45), 0, 1);
        sav.SetBoxSlotAtIndex(Mon(sav, 16, 9, 16, 28), 0, 2);
        var path = LibrarySavePaths.BatterySavePath(rom);
        File.WriteAllBytes(path, sav.Write().ToArray());
        Assert.True(VaultService.Deposit(Library, rom, 0, 0, T0, Gen1).Ok);
        return (rom, path);
    }

    private IReadOnlyList<TeamPoolMon> LoadPool() => TeamPool.Load(Library, new LibraryImporter(Library).ReadManifest(), Gen1);

    [Fact]
    public void ThePoolListsEverySaveAndVaultPokemonInSpeciesOrderAndChangesNoSave()
    {
        var (_, savePath) = BuildLibrary();
        var before = File.ReadAllBytes(savePath);

        var pool = LoadPool();

        Assert.Equal(["Bulbasaur", "Charmander", "Pidgey", "Pikachu"], pool.Select(p => p.Name));
        Assert.Equal("Vault", pool.Single(p => p.Species == 25).Holding.Where);
        Assert.StartsWith("vault|", pool.Single(p => p.Species == 25).Key);
        Assert.Equal("POKEMON_RED|Party slot 1", pool.Single(p => p.Species == 4).Key);
        Assert.Equal(pool.Count, pool.Select(p => p.Key).Distinct().Count());
        Assert.Equal(before, File.ReadAllBytes(savePath));
        Assert.False(Directory.Exists(new TeamStore(Library).FolderPath));
    }

    [Fact]
    public void PoolLegalityIsPkhexsAndShownInTheText()
    {
        BuildLibrary();

        var pool = LoadPool();

        Assert.False(pool.Single(p => p.Species == 1).Holding.Legal); // Bulbasaur knowing Surf
        Assert.EndsWith(" - not legal", pool.Single(p => p.Species == 1).Text);
        Assert.DoesNotContain("legal", pool.Single(p => p.Species == 1).Label); // V200-19 LF B2: the row's badge carries it
        Assert.True(pool.Single(p => p.Species == 4).Holding.Legal);
        Assert.Contains("Charmander Lv12 (POKEMON_RED, Party slot 1)", pool.Single(p => p.Species == 4).Text);
        Assert.Contains("Pikachu Lv7 (Vault)", pool.Single(p => p.Species == 25).Text);
    }

    [Fact]
    public void ASavedSetComesBackWithItsNameMembersAndTime()
    {
        BuildLibrary();
        var pool = LoadPool();
        var store = new TeamStore(Library);

        var message = store.Save("  My   first team ", [pool[1], pool[3]], T0);

        Assert.Equal("Saved team \"My first team\" (2 Pokémon).", message);
        var set = Assert.Single(store.List());
        Assert.Equal("My first team", set.Name);
        Assert.Equal([pool[1].Key, pool[3].Key], set.Members.Select(m => m.Key));
        Assert.Equal([4, 25], set.Members.Select(m => m.Species));
        Assert.Equal(12, set.Members[0].Level);
        Assert.Equal(T0, DateTimeOffset.Parse(set.SavedAt, System.Globalization.CultureInfo.InvariantCulture));
        Assert.Equal("My first team", store.Read("MY FIRST TEAM")!.Name);
        Assert.Null(store.Read("another"));
    }

    [Fact]
    public void SavingTheSameNameReplacesAndDifferentNamesStayApart()
    {
        BuildLibrary();
        var pool = LoadPool();
        var store = new TeamStore(Library);

        store.Save("Team 1", [pool[0]], T0);
        store.Save("Team_1", [pool[1]], T0);
        store.Save("team 1", [pool[2], pool[3]], T0);

        var sets = store.List();
        Assert.Equal(["team 1", "Team_1"], sets.Select(s => s.Name));
        Assert.Equal(2, sets.Single(s => s.Name == "team 1").Members.Count);
        Assert.Single(sets.Single(s => s.Name == "Team_1").Members);
    }

    [Fact]
    public void ASetNeedsANameOneToSixMembersAndNothingIsWrittenOtherwise()
    {
        BuildLibrary();
        var pool = LoadPool();
        var store = new TeamStore(Library);
        var seven = Enumerable.Range(0, 7).Select(i => Held(10 + i, spot: "Box 1, slot " + (i + 1))).ToList();

        Assert.Equal("Give the team a name first.", store.Save("   ", [pool[0]], T0));
        Assert.Equal("Add at least one Pokémon to the team first.", store.Save("Empty", [], T0));
        Assert.Equal("A team holds at most 6 Pokémon.", store.Save("Seven", seven, T0));
        Assert.Equal("Saved team \"Six\" (6 Pokémon).", store.Save("Six", [.. seven.Take(6)], T0));

        Assert.Equal(["Six"], store.List().Select(s => s.Name));
    }

    [Fact]
    public void NamesAreCleanedAndCapped()
    {
        Assert.Equal("A B", TeamStore.CleanName(" A \t  B\n"));
        Assert.Equal("", TeamStore.CleanName(null));
        Assert.Equal(TeamStore.MaxNameLength, TeamStore.CleanName(new string('x', 100)).Length);
        var store = new TeamStore(Library);
        Assert.StartsWith(store.FolderPath, store.PathFor("..\\..\\evil/name"));
        Assert.Equal(store.FolderPath, Path.GetDirectoryName(store.PathFor("..\\..\\evil/name")));
    }

    [Fact]
    public void ADeletedSetIsGoneAndDeletingAnUnknownOneSaysSo()
    {
        BuildLibrary();
        var store = new TeamStore(Library);
        store.Save("Gone soon", [LoadPool()[0]], T0);

        Assert.True(store.Delete("gone soon"));
        Assert.False(store.Delete("gone soon"));
        Assert.Empty(store.List());
    }

    [Fact]
    public void ADamagedSetFileIsMovedAsideAndOthersStillLoad()
    {
        BuildLibrary();
        var pool = LoadPool();
        var store = new TeamStore(Library);
        store.Save("Good", [pool[0]], T0);
        File.WriteAllText(Path.Combine(store.FolderPath, "broken-aaaaaa.json"), "{ not json");
        var moved = new List<string>();

        var sets = store.List(moved.Add);

        Assert.Equal(["Good"], sets.Select(s => s.Name));
        Assert.Single(moved);
        Assert.False(File.Exists(Path.Combine(store.FolderPath, "broken-aaaaaa.json")));
    }

    [Fact]
    public void ALoadedSetFindsItsPokemonEvenAfterABoxShuffleAndSaysWhenOneIsGone()
    {
        var (rom, savePath) = BuildLibrary();
        var store = new TeamStore(Library);
        var pool = LoadPool();
        var pidgey = pool.Single(p => p.Species == 16);
        store.Save("Trio", [pool.Single(p => p.Species == 4), pidgey, pool.Single(p => p.Species == 25)], T0);

        // Bulbasaur is released from the box, so a Gen 1 box closes the gap and Pidgey moves up one slot; Charmander is released too.
        var sav = new SAV1(File.ReadAllBytes(savePath), LanguageID.English, GameVersion.RD);
        var bulbasaur = Enumerable.Range(0, sav.BoxSlotCount).First(s => sav.GetBoxSlotAtIndex(0, s).Species == 1);
        sav.SetBoxSlotAtIndex(sav.BlankPKM, 0, bulbasaur);
        sav.DeletePartySlot(0);
        File.WriteAllBytes(savePath, sav.Write().ToArray());
        Assert.True(File.Exists(rom));

        var resolved = TeamSets.Resolve(store.Read("Trio")!, LoadPool());

        Assert.Null(resolved[0].Mon);
        Assert.Equal("Charmander Lv12 (POKEMON_RED): not held any more", resolved[0].Text);
        Assert.NotEqual(pidgey.Key, resolved[1].Mon!.Key);
        Assert.Equal(pidgey.Species, resolved[1].Mon!.Species);
        Assert.StartsWith("Pidgey Lv9 (POKEMON_RED, Box 1, slot", resolved[1].Text);
        Assert.EndsWith(" - legal", resolved[1].Text);
        Assert.Equal("Vault", resolved[2].Mon!.Holding.Where);
        Assert.Equal("3 Pokémon: 2 legal, 0 not legal, 1 not held any more", TeamSets.Summary(resolved));
    }

    [Fact]
    public void OneHeldPokemonFillsOnlyOneSlotOfASetAndFlaggedOnesAreCounted()
    {
        var set = new TeamSet
        {
            Name = "Twins",
            Members =
            [
                new TeamSetMember { Key = "RED|Box 1, slot 1", Species = 19, Level = 4, Where = "RED", Ot = "RED" },
                new TeamSetMember { Key = "RED|Box 1, slot 2", Species = 19, Level = 4, Where = "RED", Ot = "RED" },
                new TeamSetMember { Key = "RED|Box 1, slot 3", Species = 1, Level = 6, Where = "RED", Ot = "RED" },
            ],
        };
        var pool = new[] { Held(19, 4, spot: "Box 3, slot 1"), Held(1, 6, spot: "Box 1, slot 3", legal: false) };

        var resolved = TeamSets.Resolve(set, pool);

        Assert.NotNull(resolved[0].Mon);
        Assert.Null(resolved[1].Mon);
        Assert.EndsWith("- not legal", resolved[2].Text);
        Assert.Equal("3 Pokémon: 1 legal, 1 not legal, 1 not held any more", TeamSets.Summary(resolved));
    }

    [Fact]
    public void ASetExportsAsShowdownTextFromSavesAndTheVault()
    {
        BuildLibrary();
        var pool = LoadPool();

        var text = TeamSets.Showdown(Library, [pool.Single(p => p.Species == 4), pool.Single(p => p.Species == 25)]);

        Assert.NotNull(text);
        Assert.Contains("Charmander", text);
        Assert.Contains("Pikachu", text);
        Assert.Contains(Environment.NewLine + Environment.NewLine, text);
        Assert.Null(TeamSets.Showdown(Library, []));
        Assert.Null(TeamSets.Showdown(Library, [Held(25)])); // no data and no vault file: nothing to export
    }

    [Fact]
    public void TheTeamsFolderIsBackedUpAndSynced()
    {
        Assert.Contains(TeamStore.FolderName, LibraryBackup.TallgrassDataFolders);
        Assert.Contains(TeamStore.FolderName, SaveSync.DataFolders);
    }
}
