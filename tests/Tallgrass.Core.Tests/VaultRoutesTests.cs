using PKHeX.Core;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V15-5: the Vault's move table and each rule, on Pokemon built with PKHeX. The real-save moves through
/// VaultService are in <see cref="VaultRoutesRealSaveTests"/>.</summary>
public class VaultRoutesTests
{
    private static T Make<T>(T pk, ushort species, byte level, params ushort[] moves)
        where T : PKM
    {
        pk.Species = species;
        pk.CurrentLevel = level;
        pk.SetMoves(moves);
        pk.HealPP();
        pk.OriginalTrainerName = "TEST";
        pk.TID16 = 12345;
        pk.Language = (int)LanguageID.English;
        pk.ClearNickname();
        pk.ResetPartyStats();
        return pk;
    }

    private static PK3 Gen3(ushort species, params ushort[] moves)
    {
        var pk = Make(new PK3(), species, 15, moves);
        pk.PID = 0x1234ABCD;
        pk.Version = GameVersion.E;
        return pk;
    }

    private static PK4 Gen4(ushort species, params ushort[] moves)
    {
        var pk = Make(new PK4(), species, 20, moves);
        pk.PID = 0x1234ABCD;
        pk.Version = GameVersion.Pt;
        return pk;
    }

    [Fact]
    public void TheTableListsEveryPairOfGen1To5WithARule()
    {
        var table = VaultRoutes.Table;

        Assert.Equal(20, table.Count);
        Assert.Equal(20, table.Select(r => (r.From, r.To)).Distinct().Count());
        Assert.All(table, r => Assert.False(string.IsNullOrWhiteSpace(r.Rule)));
        Assert.Equal([(1, 2), (2, 1), (3, 4), (3, 5), (4, 5)], table.Where(r => r.Allowed).Select(r => (r.From, r.To)).Order().ToArray());
        Assert.Equal("Time Capsule", VaultRoutes.Find(2, 1)!.Name);
        Assert.Equal("Pal Park", VaultRoutes.Find(3, 4)!.Name);
        Assert.Equal("Poke Transfer", VaultRoutes.Find(4, 5)!.Name);
        Assert.Contains("one-way", VaultRoutes.Find(4, 3)!.Rule);
        Assert.Contains("one-way", VaultRoutes.Find(5, 4)!.Rule);
        Assert.Contains("Game Boy", VaultRoutes.Find(1, 3)!.Rule);
        Assert.Contains("Game Boy", VaultRoutes.Find(5, 2)!.Rule);
    }

    [Fact]
    public void TimeCapsuleLetsGen1PokemonIntoGen2AsTheyAre()
    {
        var target = new SAV2(LanguageID.English, GameVersion.C);
        var pk = Make(new PK1(), 25, 7, 84, 45);

        var result = VaultRoutes.Convert(pk, target);

        Assert.True(result.Ok, result.Refusal);
        var moved = Assert.IsType<PK2>(result.Pokemon);
        Assert.Equal((25, 7, "TEST", 12345), (moved.Species, moved.CurrentLevel, moved.OriginalTrainerName, moved.TID16));
        Assert.Equal(pk.Moves.ToArray(), moved.Moves.ToArray());
        Assert.Equal("Time Capsule", result.Route);
    }

    [Fact]
    public void TimeCapsuleBackToGen1RefusesGen2SpeciesAndGen2Moves()
    {
        var target = new SAV1(LanguageID.English, GameVersion.RD);

        var ok = VaultRoutes.Convert(Make(new PK2(), 25, 7, 84, 45), target);
        var species = VaultRoutes.Convert(Make(new PK2(), 155, 5, 33, 43), target);
        var move = VaultRoutes.Convert(Make(new PK2(), 25, 7, 84, 204), target);

        Assert.True(ok.Ok, ok.Refusal);
        Assert.IsType<PK1>(ok.Pokemon);
        Assert.Contains("Cyndaquil", species.Refusal);
        Assert.Contains("151", species.Refusal);
        Assert.Contains("Charm", move.Refusal);
        Assert.Contains("Time Capsule", move.Refusal);
    }

    [Fact]
    public void TimeCapsuleSaysAHeldItemIsOnlyKeptAsGen1Data()
    {
        var pk = Make(new PK2(), 25, 7, 84, 45);
        pk.HeldItem = 0x52; // a Gen 2 item index

        var result = VaultRoutes.Convert(pk, new SAV1(LanguageID.English, GameVersion.RD));

        Assert.True(result.Ok, result.Refusal);
        Assert.Contains(result.Notes, n => n.Contains("catch-rate", StringComparison.Ordinal));
    }

    [Fact]
    public void JapaneseAndInternationalGameBoyGamesCannotTrade()
    {
        var result = VaultRoutes.Convert(Make(new PK1(true), 25, 7, 84, 45), new SAV2(LanguageID.English, GameVersion.C));

        Assert.False(result.Ok);
        Assert.Contains("Japanese", result.Refusal);
    }

    [Fact]
    public void PalParkConvertsGen3ToGen4AndRefusesHmMovesAndEggs()
    {
        var target = new SAV4Pt();
        var treecko = Gen3(252, 1, 43, 71, 98);
        treecko.HeldItem = 13; // Gen 3 index of a Potion

        var ok = VaultRoutes.Convert(treecko, target);
        var surf = VaultRoutes.Convert(Gen3(258, 33, 57), target);
        var egg = Gen3(258, 33);
        egg.IsEgg = true;
        var eggResult = VaultRoutes.Convert(egg, target);

        Assert.True(ok.Ok, ok.Refusal);
        var moved = Assert.IsType<PK4>(ok.Pokemon);
        Assert.Equal((252, 15, 0x1234ABCDu), (moved.Species, moved.CurrentLevel, moved.PID));
        Assert.Equal(treecko.Moves.ToArray(), moved.Moves.ToArray());
        Assert.Equal(55, moved.MetLocation); // Pal Park
        Assert.NotEqual(0, moved.HeldItem); // items go along through Pal Park
        Assert.Contains("Surf", surf.Refusal);
        Assert.Contains("Pal Park", surf.Refusal);
        Assert.Contains("Egg", eggResult.Refusal);
        Assert.Equal(13, treecko.HeldItem); // the source is never changed
    }

    [Fact]
    public void PalParkRefusesAPokemonHoldingMailInsteadOfSilentlyLosingIt()
    {
        var target = new SAV4Pt();
        var treecko = Gen3(252, 1, 43);
        treecko.HeldItem = 121; // Gen 3 Orange Mail: PKHeX's converter would blank it

        var result = VaultRoutes.Convert(treecko, target);

        Assert.False(result.Ok);
        Assert.Contains("Mail", result.Refusal);
        Assert.Contains("Pal Park", result.Refusal);
        Assert.Equal(121, treecko.HeldItem);
    }

    [Fact]
    public void PokeTransferDropsAFormGivingItemAndTheResultIsStillAValidSpeciesForm()
    {
        var target = new SAV5BW();
        var giratina = Gen4(487, 33, 45);
        giratina.Form = 1; // Origin Forme, which in Gen 4 needs the Griseous Orb
        giratina.HeldItem = 112; // Griseous Orb

        var result = VaultRoutes.Convert(giratina, target);

        Assert.True(result.Ok, result.Refusal);
        var moved = Assert.IsType<PK5>(result.Pokemon);
        Assert.Equal(0, moved.HeldItem);
        Assert.Contains(result.Notes, n => n.Contains("held item", StringComparison.Ordinal));
        Assert.True(moved.Form < PersonalTable.BW[moved.Species].FormCount, "form must exist in Gen 5");
        Assert.Equal(112, giratina.HeldItem);
    }

    [Fact]
    public void PokeTransferConvertsGen4ToGen5WithoutItsItemAndRefusesHmMovesAndSpikyEaredPichu()
    {
        var target = new SAV5BW();
        var turtwig = Gen4(387, 33, 45);
        turtwig.HeldItem = 17;

        var ok = VaultRoutes.Convert(turtwig, target);
        var defog = VaultRoutes.Convert(Gen4(396, 33, 432), target);
        var pichu = Gen4(172, 84);
        pichu.Form = 1;
        var pichuResult = VaultRoutes.Convert(pichu, target);

        Assert.True(ok.Ok, ok.Refusal);
        var moved = Assert.IsType<PK5>(ok.Pokemon);
        Assert.Equal((387, 20), (moved.Species, moved.CurrentLevel));
        Assert.Equal(0, moved.HeldItem);
        Assert.Contains(ok.Notes, n => n.Contains("held item", StringComparison.Ordinal));
        Assert.Equal(30001, moved.MetLocation); // Poke Transfer
        Assert.Contains("Defog", defog.Refusal);
        Assert.Contains("Poke Transfer", defog.Refusal);
        Assert.Contains("Spiky-eared", pichuResult.Refusal);
        Assert.Equal(17, turtwig.HeldItem);
    }

    [Fact]
    public void Gen3ToGen5GoesThroughPalParkThenPokeTransferWithBothRuleSets()
    {
        var target = new SAV5BW();

        var ok = VaultRoutes.Convert(Gen3(252, 1, 43), target);
        var flash = VaultRoutes.Convert(Gen3(252, 1, 148), target); // Flash: a Gen 3 HM, Pal Park's rule

        Assert.True(ok.Ok, ok.Refusal);
        Assert.IsType<PK5>(ok.Pokemon);
        Assert.Equal("Pal Park, then Poke Transfer", ok.Route);
        Assert.Contains("Flash", flash.Refusal);
        Assert.Contains("Pal Park", flash.Refusal);
    }

    [Fact]
    public void BackwardAndUnlinkedMovesAreRefusedWithTheGamesRule()
    {
        Assert.Contains("one-way", VaultRoutes.Check(Gen4(387, 33), new SAV3E(false)));
        Assert.Contains("one-way", VaultRoutes.Check(Make(new PK5(), 495, 5, 33), new SAV4Pt()));
        Assert.Contains("Game Boy", VaultRoutes.Check(Make(new PK1(), 25, 5, 84), new SAV4Pt()));
        Assert.Contains("Game Boy", VaultRoutes.Check(Gen3(252, 1), new SAV2(LanguageID.English, GameVersion.C)));
        Assert.Null(VaultRoutes.Check(Gen3(252, 1), new SAV3E(false)));
    }
}

/// <summary>Task V15-5: cross-generation moves through VaultService on real game-written saves (V14-1 live checks' Red, Crystal,
/// Emerald; D1-4's Platinum). A missing save makes the test a no-op; tools/win/v15-5-check.ps1 does the same through the App verbs
/// and plays the edited saves.</summary>
public class VaultRoutesRealSaveTests : IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory("tallgrass-vault-routes-").FullName;

    private string Library => Path.Combine(root, "library");

    public void Dispose()
    {
        Directory.Delete(root, recursive: true);
        GC.SuppressFinalize(this);
    }

    private string Game(string title, string realSave)
    {
        var rom = VaultTests.Import(root, title);
        File.Copy(realSave, LibrarySavePaths.BatterySavePath(rom));
        return rom;
    }

    private static SaveFile Read(string rom)
    {
        Assert.True(SaveUtil.TryGetSaveFile(File.ReadAllBytes(LibrarySavePaths.BatterySavePath(rom)), out var sav));
        Assert.True(sav!.ChecksumsValid);
        return sav;
    }

    [Fact]
    public void ARedPokemonGoesToCrystalAndARedSpeciesFromCrystalComesBackToRed()
    {
        if (VaultRealSaveTests.RepoFile("test-results/v14-1a/red.sav") is not { } redReal
            || VaultRealSaveTests.RepoFile("test-results/v14-1a/crystal.sav") is not { } crystalReal)
        {
            return;
        }

        var red = Game("POKEMON RED", redReal);
        var crystal = Game("PM_CRYSTAL", crystalReal);
        var pikachu = Read(red).GetPartySlotAtIndex(2);

        var deposit = VaultService.Deposit(Library, red, VaultService.Party, 2, DateTimeOffset.Now);
        var toCrystal = VaultService.Withdraw(Library, deposit.Entry!.Id, crystal);

        Assert.True(toCrystal.Ok, toCrystal.Message);
        Assert.Contains("Time Capsule", toCrystal.Message);
        var inCrystal = Read(crystal).GetBoxSlotAtIndex(toCrystal.Box, toCrystal.Slot);
        Assert.IsType<PK2>(inCrystal);
        Assert.Equal((pikachu.Species, pikachu.CurrentLevel, pikachu.OriginalTrainerName, pikachu.TID16), (inCrystal.Species, inCrystal.CurrentLevel, inCrystal.OriginalTrainerName, inCrystal.TID16));
        Assert.Equal(pikachu.Moves.ToArray(), inCrystal.Moves.ToArray());
        Assert.True(new LegalityAnalysis(inCrystal).Valid);

        var back = VaultService.Deposit(Library, crystal, toCrystal.Box, toCrystal.Slot, DateTimeOffset.Now);
        var toRed = VaultService.Withdraw(Library, back.Entry!.Id, red);

        Assert.True(toRed.Ok, toRed.Message);
        var inRed = Read(red).GetBoxSlotAtIndex(toRed.Box, toRed.Slot);
        Assert.IsType<PK1>(inRed);
        Assert.Equal((pikachu.Species, pikachu.CurrentLevel, pikachu.OriginalTrainerName), (inRed.Species, inRed.CurrentLevel, inRed.OriginalTrainerName));
        Assert.True(new LegalityAnalysis(inRed).Valid);
        Assert.Empty(VaultService.List(Library));
    }

    [Fact]
    public void ACrystalOnlySpeciesIsRefusedForRedAndRedIsUnchanged()
    {
        if (VaultRealSaveTests.RepoFile("test-results/v14-1a/red.sav") is not { } redReal
            || VaultRealSaveTests.RepoFile("test-results/v14-1a/crystal.sav") is not { } crystalReal)
        {
            return;
        }

        var red = Game("POKEMON RED", redReal);
        var crystal = Game("PM_CRYSTAL", crystalReal);
        var before = File.ReadAllBytes(LibrarySavePaths.BatterySavePath(red));
        var deposit = VaultService.Deposit(Library, crystal, VaultService.Party, 0, DateTimeOffset.Now); // Cyndaquil

        var result = VaultService.Withdraw(Library, deposit.Entry!.Id, red);

        Assert.False(result.Ok);
        Assert.Contains("Cyndaquil", result.Message);
        Assert.Contains("Time Capsule", result.Message);
        Assert.Equal(before, File.ReadAllBytes(LibrarySavePaths.BatterySavePath(red)));
        Assert.Single(VaultService.List(Library));
    }

    [Fact]
    public void AnEmeraldPokemonGoesToPlatinumByPalParkThenToGen5ByPokeTransfer()
    {
        if (VaultRealSaveTests.RepoFile("test-results/v14-1a/emerald.sav") is not { } emeraldReal
            || VaultRealSaveTests.RepoFile("test-results/d1-4/scratch/Pokemon - Platinum Version (USA).sav") is not { } platinumReal)
        {
            return;
        }

        var emerald = Game("POKEMON EMER", emeraldReal);
        var platinum = Game("POKEMON PL", platinumReal);
        var white = VaultTests.Import(root, "POKEMON W");
        File.WriteAllBytes(LibrarySavePaths.BatterySavePath(white), new SAV5BW { OT = "WHITE" }.Write().ToArray());
        var treecko = Read(emerald).GetPartySlotAtIndex(0);

        var deposit = VaultService.Deposit(Library, emerald, VaultService.Party, 0, DateTimeOffset.Now);
        var toPlatinum = VaultService.Withdraw(Library, deposit.Entry!.Id, platinum);

        Assert.True(toPlatinum.Ok, toPlatinum.Message);
        Assert.Contains("Pal Park", toPlatinum.Message);
        var inPlatinum = Assert.IsType<PK4>(Read(platinum).GetBoxSlotAtIndex(toPlatinum.Box, toPlatinum.Slot));
        Assert.Equal((treecko.Species, treecko.CurrentLevel, treecko.OriginalTrainerName, treecko.PID), (inPlatinum.Species, inPlatinum.CurrentLevel, inPlatinum.OriginalTrainerName, inPlatinum.PID));
        Assert.Equal(treecko.Moves.ToArray(), inPlatinum.Moves.ToArray());
        Assert.Equal(55, inPlatinum.MetLocation);

        var again = VaultService.Deposit(Library, platinum, toPlatinum.Box, toPlatinum.Slot, DateTimeOffset.Now);
        Assert.True(again.Ok, again.Message);
        Assert.Equal("pk4", again.Entry!.Format);
        var toWhite = VaultService.Withdraw(Library, again.Entry.Id, white, loadSave: b => new SAV5BW(b));

        Assert.True(toWhite.Ok, toWhite.Message);
        Assert.Contains("Poke Transfer", toWhite.Message);
        var inWhite = Assert.IsType<PK5>(new SAV5BW(File.ReadAllBytes(LibrarySavePaths.BatterySavePath(white))).GetBoxSlotAtIndex(toWhite.Box, toWhite.Slot));
        Assert.Equal((treecko.Species, treecko.CurrentLevel, treecko.PID), (inWhite.Species, inWhite.CurrentLevel, inWhite.PID));
        Assert.Equal(30001, inWhite.MetLocation);
        Assert.Empty(VaultService.List(Library));
    }
}
