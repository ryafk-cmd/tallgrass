using PKHeX.Core;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V15-7: the Living Dex read model (pure counting and filters) and the service that reads two saves plus the Vault.
/// Libraries come through LibraryImporter's real layout; Gen 1 saves are constructed with PKHeX (the loader is passed in).</summary>
public class LivingDexTests : IDisposable
{
    private static readonly DateTimeOffset T0 = new(2026, 10, 1, 15, 0, 0, TimeSpan.FromHours(10));

    private readonly string root = Directory.CreateTempSubdirectory("tallgrass-livingdex-").FullName;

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

    private static DexHolding H(int species, bool shiny = false, bool legal = true, string where = "RED") => new(species, shiny, legal, where);

    private static LivingDexInput Input(IEnumerable<DexHolding> holdings, params (string Where, int[] Species)[] caught) =>
        new([.. holdings], [.. caught.Select(c => new DexCaught(c.Where, c.Species.ToHashSet()))]);

    [Fact]
    public void ScopesAreTheFiveGenerationsAndNational()
    {
        var reports = LivingDex.Build(Input([]));

        Assert.Equal(["Gen 1 (Kanto)", "Gen 2 (Johto)", "Gen 3 (Hoenn)", "Gen 4 (Sinnoh)", "Gen 5 (Unova)", "National"], reports.Select(r => r.Scope.Name));
        Assert.Equal([151, 100, 135, 107, 156, 649], reports.Select(r => r.Scope.Total));
        Assert.All(reports, r => Assert.Equal(r.Scope.Total, r.Missing));
    }

    [Fact]
    public void OwnedCaughtButGoneAndMissingAreCountedPerGenerationAndNational()
    {
        var input = Input(
            [H(1), H(25), H(25, where: "Vault"), H(152), H(252)],
            ("RED", [1, 19, 25]), ("CRYSTAL", [152, 200]));

        var reports = LivingDex.Build(input);

        var gen1 = reports[0];
        Assert.Equal(2, gen1.Owned);
        Assert.Equal(1, gen1.CaughtGone); // Rattata (19): caught, not held
        Assert.Equal(148, gen1.Missing);
        Assert.Equal(1, gen1.Percent); // 2 of 151 = 1.3%
        var gen2 = reports[1];
        Assert.Equal(1, gen2.Owned);
        Assert.Equal(1, gen2.CaughtGone); // Misdreavus (200): caught, not held
        var national = reports[5];
        Assert.Equal(4, national.Owned);
        Assert.Equal(2, national.CaughtGone);
        Assert.Equal(649 - 6, national.Missing);
        Assert.Equal("Gen 1 (Kanto): 2 of 151 (1%) - caught but not held 1, missing 148", gen1.Summary);
    }

    [Fact]
    public void ARowNamesEveryPlaceTheSpeciesIsHeldOnce()
    {
        var input = Input([H(25, where: "RED"), H(25, where: "RED"), H(25, where: "Vault"), H(25, where: "BLUE")]);

        var row = LivingDex.Build(input)[0].Rows.Single(r => r.Species == 25);

        Assert.Equal(DexState.Owned, row.State);
        Assert.Equal("#025 Pikachu - owned (BLUE, RED, Vault)", row.Text);
    }

    [Fact]
    public void ShinyOnlyCountsOnlyShinyPokemonAndLeavesTheRestAsCaughtOrMissing()
    {
        var input = Input([H(25, shiny: true), H(4), H(1, shiny: true, where: "Vault")], ("RED", [4, 25, 1]));

        var reports = LivingDex.Build(input, shinyOnly: true);

        Assert.Equal(2, reports[0].Owned);
        Assert.Equal(DexState.CaughtGone, reports[0].Rows.Single(r => r.Species == 4).State);
        Assert.Equal(DexState.Owned, reports[0].Rows.Single(r => r.Species == 25).State);
    }

    [Fact]
    public void LegalOnlyIgnoresPokemonPkhexFlagged()
    {
        var input = Input([H(25, legal: false), H(25, legal: false, where: "Vault"), H(4), H(1, legal: false)], ("RED", [25]));

        var legal = LivingDex.Build(input, legalOnly: true);
        var all = LivingDex.Build(input);

        Assert.Equal(1, legal[0].Owned);
        Assert.Equal(DexState.CaughtGone, legal[0].Rows.Single(r => r.Species == 25).State);
        Assert.Equal(DexState.Missing, legal[0].Rows.Single(r => r.Species == 1).State);
        Assert.Equal(3, all[0].Owned);
    }

    [Fact]
    public void BothFiltersTogetherNeedAShinyThatIsAlsoLegal()
    {
        var input = Input([H(25, shiny: true, legal: false), H(4, shiny: true), H(7, legal: true)]);

        var reports = LivingDex.Build(input, shinyOnly: true, legalOnly: true);

        Assert.Equal(1, reports[0].Owned);
        Assert.Equal(DexState.Owned, reports[0].Rows.Single(r => r.Species == 4).State);
    }

    [Fact]
    public void NationalIsFoundByScopeNameAndCoversEverySpecies()
    {
        var reports = LivingDex.Build(Input([]));

        Assert.Equal("National", LivingDex.National(reports).Scope.Name);
        Assert.Equal(649, LivingDex.National(reports).Rows.Count);
    }

    [Theory]
    [InlineData("Gen 3", 2)]
    [InlineData("gen3", 2)]
    [InlineData("3", 2)]
    [InlineData("national", 5)]
    [InlineData("National", 5)]
    public void PickFindsAScopeByName(string text, int index)
    {
        var reports = LivingDex.Build(Input([]));

        Assert.Same(reports[index], LivingDex.Pick(reports, text));
    }

    [Theory]
    [InlineData("gen9")]
    [InlineData("gen0")]
    [InlineData("hoenn")]
    public void PickReturnsNullForAScopeThatDoesNotExist(string text) => Assert.Null(LivingDex.Pick(LivingDex.Build(Input([])), text));

    [Fact]
    public void LinesStartWithOneSummaryPerScopeThenTheChosenScopesRows()
    {
        var reports = LivingDex.Build(Input([H(1)], ("RED", [19])));

        var lines = LivingDex.Lines(reports, reports[0]).ToList();
        var missingOnly = LivingDex.Lines(reports, reports[0], missingOnly: true).ToList();

        Assert.StartsWith("Gen 1 (Kanto): 1 of 151", lines[0]);
        Assert.StartsWith("National: 1 of 649", lines[5]);
        Assert.Equal("", lines[6]);
        Assert.Equal("Gen 1 (Kanto)", lines[7]);
        Assert.Equal("#001 Bulbasaur - owned (RED)", lines[8]);
        Assert.Equal(6 + 2 + 151, lines.Count);
        Assert.Equal("Gen 1 (Kanto) - not owned", missingOnly[7]);
        Assert.Equal(6 + 2 + 150, missingOnly.Count);
        Assert.Equal(6, LivingDex.Lines(reports, null).Count());
    }

    [Fact]
    public void TheServiceReadsTwoSavesAndTheVaultAndMarksIllegalAndShinyPokemon()
    {
        var red = VaultTests.Import(root, "POKEMON RED");
        var blue = VaultTests.Import(root, "POKEMON BLUE");
        var redSave = new SAV1(LanguageID.English, GameVersion.RD) { OT = "RED", TID16 = 17088 };
        redSave.SetPartySlotAtIndex(Mon(redSave, 4, 12, 10, 45), 0);
        redSave.SetBoxSlotAtIndex(Mon(redSave, 25, 7, 84, 45), 0, 0);
        var surfer = Mon(redSave, 1, 6, 57, 45); // a Bulbasaur that knows Surf: PKHeX does not call it legal
        redSave.SetBoxSlotAtIndex(surfer, 0, 1);
        var shiny = Mon(redSave, 16, 9, 16, 28);
        shiny.IV_ATK = 14;
        shiny.IV_DEF = 10;
        shiny.IV_SPE = 10;
        shiny.IV_SPA = 10;
        shiny.IV_SPD = 10;
        redSave.SetBoxSlotAtIndex(shiny, 0, 2);
        redSave.SetCaught(19, true); // Rattata: in the Pokedex, not in any box
        File.WriteAllBytes(LibrarySavePaths.BatterySavePath(red), redSave.Write().ToArray());
        var blueSave = new SAV1(LanguageID.English, GameVersion.RD) { OT = "BLUE", TID16 = 4242 };
        blueSave.SetPartySlotAtIndex(Mon(blueSave, 7, 5, 33), 0);
        File.WriteAllBytes(LibrarySavePaths.BatterySavePath(blue), blueSave.Write().ToArray());
        Assert.True(VaultService.Deposit(Library, red, 0, 0, T0, Gen1).Ok); // Pikachu goes into the Vault

        var games = LivingDexService.Games(Library, new LibraryImporter(Library).ReadManifest());
        var input = LivingDexService.Load(Library, games, Gen1);

        Assert.Equal(2, games.Count);
        Assert.Equal(["POKEMON_BLUE", "POKEMON_RED"], games.Select(g => g.Title));
        Assert.Contains(input.Holdings, h => h.Species == 7 && h.Where == "POKEMON_BLUE");
        Assert.Contains(input.Holdings, h => h.Species == 25 && h.Where == "Vault");
        Assert.DoesNotContain(input.Holdings, h => h.Species == 25 && h.Where == "POKEMON_RED");
        Assert.False(input.Holdings.Single(h => h.Species == 1).Legal);
        Assert.True(input.Holdings.Single(h => h.Species == 4).Legal);
        Assert.True(input.Holdings.Single(h => h.Species == 16).Shiny);
        Assert.False(input.Holdings.Single(h => h.Species == 4).Shiny);
        Assert.Contains(19, input.Caught.Single(c => c.Where == "POKEMON_RED").Species);

        // V17-4e1: the details the Collection page's detail panel shows.
        var charmander = input.Holdings.Single(h => h.Species == 4);
        Assert.Equal((12, "Party slot 1", "RED", null), (charmander.Level, charmander.Spot, charmander.Ot, charmander.Nature));
        Assert.Equal("Box 1, slot 2", input.Holdings.Single(h => h.Species == 16).Spot);
        Assert.Equal(("Vault", "RED"), (input.Holdings.Single(h => h.Species == 25).Spot, input.Holdings.Single(h => h.Species == 25).Ot));
        Assert.All(input.Caught, c => Assert.Equal(151, c.MaxSpecies));

        var gen1 =LivingDex.Build(input)[0];
        Assert.Equal(5, gen1.Owned); // Bulbasaur, Charmander, Squirtle, Pidgey, Pikachu (Vault)
        Assert.Equal(1, gen1.CaughtGone); // Rattata
        var legalOnly = LivingDex.Build(input, legalOnly: true)[0];
        Assert.Equal(4, legalOnly.Owned);
        Assert.Equal(1, LivingDex.Build(input, shinyOnly: true)[0].Owned);
    }

    [Fact]
    public void ASaveTheServiceCannotReadIsSkippedNotFatal()
    {
        var red = VaultTests.Import(root, "POKEMON RED");
        File.WriteAllBytes(LibrarySavePaths.BatterySavePath(red), [1, 2, 3]);

        var input = LivingDexService.Load(Library, LivingDexService.Games(Library, new LibraryImporter(Library).ReadManifest()));

        Assert.Empty(input.Holdings);
        Assert.Empty(input.Caught);
    }

    [Fact]
    public void AGameWithoutASaveIsNotListed()
    {
        VaultTests.Import(root, "POKEMON RED");

        Assert.Empty(LivingDexService.Games(Library, new LibraryImporter(Library).ReadManifest()));
    }

    [Fact]
    public void ReadingTheLivingDexChangesNoSave()
    {
        var red = VaultTests.Import(root, "POKEMON RED");
        var sav = new SAV1(LanguageID.English, GameVersion.RD) { OT = "RED", TID16 = 17088 };
        sav.SetPartySlotAtIndex(Mon(sav, 4, 12, 10, 45), 0);
        var path = LibrarySavePaths.BatterySavePath(red);
        File.WriteAllBytes(path, sav.Write().ToArray());
        var before = File.ReadAllBytes(path);

        LivingDexService.Load(Library, LivingDexService.Games(Library, new LibraryImporter(Library).ReadManifest()), Gen1);

        Assert.Equal(before, File.ReadAllBytes(path));
        Assert.False(Directory.Exists(LibrarySavePaths.HistoryFolder(red)) && Directory.EnumerateFileSystemEntries(LibrarySavePaths.HistoryFolder(red)).Any());
    }
}
