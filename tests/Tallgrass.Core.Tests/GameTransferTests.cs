using PKHeX.Core;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Tasks V112-2/3: Pal Park and Poke Transfer as named services. Rule and refusal cases run on in-memory PKHeX saves (the
/// loader callback hands back a save by the first byte of a stand-in file); the real-save run uses the V14-1/D1-4 saves when present.</summary>
public class GameTransferTests : IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory("tallgrass-game-transfer-").FullName;

    private string Library => Path.Combine(root, "library");

    public void Dispose()
    {
        Directory.Delete(root, recursive: true);
        GC.SuppressFinalize(this);
    }

    private static readonly Func<bool> NotRunning = () => false;

    private static PK3 Gen3(ushort species, params ushort[] moves)
    {
        var pk = new PK3 { Species = species, CurrentLevel = 15, PID = 0x1234ABCD, Version = GameVersion.E, OriginalTrainerName = "TEST", TID16 = 12345, Language = (int)LanguageID.English };
        pk.SetMoves(moves);
        pk.ClearNickname();
        pk.ResetPartyStats();
        return pk;
    }

    private static PK4 Gen4(ushort species, params ushort[] moves)
    {
        var pk = new PK4 { Species = species, CurrentLevel = 20, PID = 0x1234ABCD, Version = GameVersion.Pt, OriginalTrainerName = "TEST", TID16 = 12345, Language = (int)LanguageID.English };
        pk.SetMoves(moves);
        pk.ClearNickname();
        pk.ResetPartyStats();
        return pk;
    }

    /// <summary>Two stand-in games whose saves are the given in-memory saves (a file's first byte picks which).</summary>
    private (string From, string To, Func<byte[], SaveFile?> Load) Pair(SaveFile from, SaveFile to)
    {
        var a = VaultTests.Import(root, "POKEMON A");
        var b = VaultTests.Import(root, "POKEMON B");
        File.WriteAllBytes(LibrarySavePaths.BatterySavePath(a), [1]);
        File.WriteAllBytes(LibrarySavePaths.BatterySavePath(b), [2]);
        return (a, b, bytes => bytes[0] == 1 ? from : to);
    }

    private static SAV3E Emerald(PKM? first)
    {
        var sav = new SAV3E();
        if (first is not null)
        {
            sav.SetBoxSlotAtIndex(first, 0, 0);
        }

        return sav;
    }

    private static SAV4Pt Platinum(PKM? first)
    {
        var sav = new SAV4Pt();
        if (first is not null)
        {
            sav.SetBoxSlotAtIndex(first, 0, 0);
        }

        return sav;
    }

    [Fact]
    public void APalParkPlanReportsTheRulesAndMarksTheHmRuleUnverified()
    {
        var (from, to, load) = Pair(Emerald(Gen3(252, 33)), Platinum(null));

        var plan = GameTransfer.Plan(GameTransferKind.PalPark, from, 0, 0, to, loadSave: load, gameRunning: NotRunning);

        Assert.True(plan.Ok, plan.Refusal);
        Assert.Equal("Pal Park", plan.Name);
        Assert.Equal("Treecko", plan.Species);
        Assert.Contains(plan.Lines, l => l.Contains("Pal Park") && l.Contains("Gen 3") && l.Contains("Gen 4"));
        Assert.Contains(plan.Lines, l => l.StartsWith("Rules:", StringComparison.Ordinal) && l.Contains("No Eggs"));
        Assert.Contains(plan.Lines, l => l.Contains("backed up"));
        Assert.Contains(plan.Lines, l => l.StartsWith("Not confirmed", StringComparison.Ordinal));
    }

    [Fact]
    public void APokeTransferPlanNotesTheHeldItemStayingBehindAndHasNoUnverifiedLine()
    {
        var pk = Gen4(387, 33);
        pk.HeldItem = 4; // Poke Ball
        var (from, to, load) = Pair(Platinum(pk), new SAV5BW());

        var plan = GameTransfer.Plan(GameTransferKind.PokeTransfer, from, 0, 0, to, loadSave: load, gameRunning: NotRunning);

        Assert.True(plan.Ok, plan.Refusal);
        Assert.Contains(plan.Lines, l => l.Contains("held item stayed behind"));
        Assert.DoesNotContain(plan.Lines, l => l.StartsWith("Not confirmed", StringComparison.Ordinal));
    }

    [Fact]
    public void PalParkRefusesAnEgg()
    {
        var egg = Gen3(252, 33);
        egg.IsEgg = true;
        var (from, to, load) = Pair(Emerald(egg), Platinum(null));

        var plan = GameTransfer.Plan(GameTransferKind.PalPark, from, 0, 0, to, loadSave: load, gameRunning: NotRunning);

        Assert.False(plan.Ok);
        Assert.Contains("Eggs", plan.Refusal);
    }

    [Fact]
    public void PalParkRefusesAPokemonThatKnowsAnHmMove()
    {
        var (from, to, load) = Pair(Emerald(Gen3(252, 33, 57)), Platinum(null)); // Surf

        var plan = GameTransfer.Plan(GameTransferKind.PalPark, from, 0, 0, to, loadSave: load, gameRunning: NotRunning);

        Assert.False(plan.Ok);
        Assert.Contains("Surf", plan.Refusal);
        Assert.Contains("HM", plan.Refusal);
    }

    [Fact]
    public void UnmovableMarksTheSlotsThePlanWouldRefuse()
    {
        var egg = Gen4(387, 33);
        egg.IsEgg = true;
        var platinum = Platinum(egg);
        platinum.SetBoxSlotAtIndex(Gen4(387, 33), 0, 1);
        platinum.SetBoxSlotAtIndex(Gen4(387, 33, 432), 0, 2); // Defog, an HM move Poke Transfer refuses
        var (from, to, load) = Pair(platinum, new SAV5BW());

        var marked = GameTransfer.Unmovable(GameTransferKind.PokeTransfer, from, to, load);

        Assert.Equal([(0, 0), (0, 2)], marked.OrderBy(m => m.Slot));
        Assert.Empty(GameTransfer.Unmovable(GameTransferKind.PokeTransfer, from, Path.Combine(Path.GetTempPath(), "missing.gba"), load));
    }

    [Fact]
    public void PokeTransferRefusesAnEggAnHmMoveAndTheSpikyEaredPichu()
    {
        var egg = Gen4(387, 33);
        egg.IsEgg = true;
        var pichu = Gen4(172, 33);
        pichu.Form = 1;
        var cases = new (PK4 Pk, string Expect)[] { (egg, "Eggs"), (Gen4(387, 33, 432), "Defog"), (pichu, "Spiky-eared") };

        foreach (var (pk, expect) in cases)
        {
            var (from, to, load) = Pair(Platinum(pk), new SAV5BW());

            var plan = GameTransfer.Plan(GameTransferKind.PokeTransfer, from, 0, 0, to, loadSave: load, gameRunning: NotRunning);

            Assert.False(plan.Ok);
            Assert.Contains(expect, plan.Refusal);
        }
    }

    [Fact]
    public void EachKindRefusesAnyPairThatIsNotItsOwnGenerations()
    {
        var (g3, g5, load35) = Pair(Emerald(Gen3(252, 33)), new SAV5BW());
        var (g4, g3b, load43) = Pair(Platinum(Gen4(387, 33)), Emerald(null));

        var palParkTo5 = GameTransfer.Plan(GameTransferKind.PalPark, g3, 0, 0, g5, loadSave: load35, gameRunning: NotRunning);
        var pokeTransferFrom3 = GameTransfer.Plan(GameTransferKind.PokeTransfer, g3, 0, 0, g5, loadSave: load35, gameRunning: NotRunning);
        var palParkBack = GameTransfer.Plan(GameTransferKind.PalPark, g4, 0, 0, g3b, loadSave: load43, gameRunning: NotRunning);

        Assert.False(palParkTo5.Ok);
        Assert.Contains("Gen 3", palParkTo5.Refusal);
        Assert.Contains("Gen 4", palParkTo5.Refusal);
        Assert.False(pokeTransferFrom3.Ok);
        Assert.False(palParkBack.Ok);
    }

    [Fact]
    public void ARefusedRunChangesNothingAndNeverMakesABackup()
    {
        var (from, to, load) = Pair(Emerald(Gen3(252, 33, 15)), Platinum(null)); // Cut
        var fromBefore = File.ReadAllBytes(LibrarySavePaths.BatterySavePath(from));
        var toBefore = File.ReadAllBytes(LibrarySavePaths.BatterySavePath(to));

        var result = GameTransfer.Run(GameTransferKind.PalPark, Library, from, 0, 0, to, null, null, DateTimeOffset.Now, load, gameRunning: NotRunning);

        Assert.False(result.Ok);
        Assert.False(result.Verified);
        Assert.Contains("Cut", result.Message);
        Assert.Equal(fromBefore, File.ReadAllBytes(LibrarySavePaths.BatterySavePath(from)));
        Assert.Equal(toBefore, File.ReadAllBytes(LibrarySavePaths.BatterySavePath(to)));
        Assert.Empty(VaultService.List(Library));
    }

    [Fact]
    public void ARunWhoseTargetWriteFailsLeavesThePokemonSafeInTheVaultAndIsNotVerified()
    {
        if (VaultRealSaveTests.RepoFile("test-results/v14-1a/emerald.sav") is not { } emeraldReal
            || VaultRealSaveTests.RepoFile("test-results/d1-4/scratch/Pokemon - Platinum Version (USA).sav") is not { } platinumReal)
        {
            return;
        }

        var emerald = VaultTests.Import(root, "POKEMON EMER");
        var platinum = VaultTests.Import(root, "POKEMON PL");
        var toSave = LibrarySavePaths.BatterySavePath(platinum);
        File.Copy(emeraldReal, LibrarySavePaths.BatterySavePath(emerald));
        File.Copy(platinumReal, toSave);
        var toBefore = File.ReadAllBytes(toSave);

        GameTransferResult result;
        using (new FileStream(toSave, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            result = GameTransfer.Run(GameTransferKind.PalPark, Library, emerald, VaultService.Party, 0, platinum, null, null, DateTimeOffset.Now,
                gameRunning: NotRunning);
        }

        Assert.False(result.Ok);
        Assert.False(result.Verified);
        Assert.Contains("safe in the Vault", result.Message);
        Assert.Equal(toBefore, File.ReadAllBytes(toSave));
        Assert.Equal(252, Assert.Single(VaultService.List(Library)).Species);
    }

    [Fact]
    public void AnEmeraldPokemonGoesToPlatinumByPalParkThenToBlackByPokeTransferAndBothAreReadBack()
    {
        if (VaultRealSaveTests.RepoFile("test-results/v14-1a/emerald.sav") is not { } emeraldReal
            || VaultRealSaveTests.RepoFile("test-results/d1-4/scratch/Pokemon - Platinum Version (USA).sav") is not { } platinumReal)
        {
            return;
        }

        var emerald = VaultTests.Import(root, "POKEMON EMER");
        var platinum = VaultTests.Import(root, "POKEMON PL");
        var white = VaultTests.Import(root, "POKEMON W");
        File.Copy(emeraldReal, LibrarySavePaths.BatterySavePath(emerald));
        File.Copy(platinumReal, LibrarySavePaths.BatterySavePath(platinum));
        File.WriteAllBytes(LibrarySavePaths.BatterySavePath(white), new SAV5BW { OT = "WHITE" }.Write().ToArray());
        Func<byte[], SaveFile?> load = b => SaveUtil.TryGetSaveFile(b, out var s) ? s : new SAV5BW(b);
        var partyBefore = VaultService.ReadSave(emerald)!.Party.Count;

        var palPark = GameTransfer.Run(GameTransferKind.PalPark, Library, emerald, VaultService.Party, 0, platinum, null, null, DateTimeOffset.Now,
            gameRunning: NotRunning);

        Assert.True(palPark.Ok, palPark.Message);
        Assert.True(palPark.Verified);
        Assert.Equal("Treecko", palPark.Plan.Species);
        Assert.NotNull(palPark.Backup);
        Assert.Equal(partyBefore - 1, VaultService.ReadSave(emerald)!.Party.Count);

        var pokeTransfer = GameTransfer.Run(GameTransferKind.PokeTransfer, Library, platinum, palPark.Box, palPark.Slot, white, null, null,
            DateTimeOffset.Now, load, gameRunning: NotRunning);

        Assert.True(pokeTransfer.Ok, pokeTransfer.Message);
        Assert.True(pokeTransfer.Verified);
        Assert.Empty(VaultService.List(Library));
    }
}
