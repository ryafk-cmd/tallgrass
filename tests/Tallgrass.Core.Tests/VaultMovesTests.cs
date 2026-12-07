using PKHeX.Core;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V15-6: reading a save for the Vault window, the dry-run checks, the game-open guard and the save-to-save drag.
/// Libraries are built through LibraryImporter's real layout (VaultTests.Import); Gen 1 saves are built with PKHeX.</summary>
public class VaultMovesTests : IDisposable
{
    private static readonly DateTimeOffset T0 = new(2026, 10, 1, 14, 0, 0, TimeSpan.FromHours(10));

    private readonly string root = Directory.CreateTempSubdirectory("tallgrass-vault-moves-").FullName;

    private string Library => Path.Combine(root, "library");

    public void Dispose()
    {
        LibraryGuard.RomOpenHook = null;
        foreach (var file in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
        {
            File.SetAttributes(file, FileAttributes.Normal);
        }

        Directory.Delete(root, recursive: true);
        GC.SuppressFinalize(this);
    }

    private static SaveFile? Gen1(byte[] bytes) => new SAV1(bytes, LanguageID.English, GameVersion.RD);

    private static readonly Func<bool> Closed = () => false;

    private static readonly Func<bool> Open = () => true;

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

    /// <summary>Blue save: party of one Squirtle, boxes empty.</summary>
    private static string WriteBlue(string romPath)
    {
        var sav = new SAV1(LanguageID.English, GameVersion.RD) { OT = "BLUE", TID16 = 4242 };
        sav.SetPartySlotAtIndex(Mon(sav, 7, 5, 33), 0);
        var path = LibrarySavePaths.BatterySavePath(romPath);
        File.WriteAllBytes(path, sav.Write().ToArray());
        return path;
    }

    [Fact]
    public void ReadSaveListsThePartyAndEveryBoxSlot()
    {
        var red = VaultTests.Import(root, "POKEMON RED");
        WriteRed(red);

        var view = VaultService.ReadSave(red, Gen1)!;

        Assert.Equal(1, view.Generation);
        Assert.Equal(["Charmander Lv12", "Pidgey Lv8"], view.Party.Select(p => p.Label));
        Assert.True(view.BoxCount >= 1);
        Assert.Equal("Bulbasaur Lv6", view.Boxes[0][0].Label);
        Assert.Equal("Pikachu Lv7", view.Boxes[0][2].Label);
        Assert.True(view.Boxes[0][3].Empty);
        Assert.Equal("", view.Boxes[0][3].Label);
        Assert.Equal(view.Boxes[0].Count, view.SlotsPerBox);
    }

    [Fact]
    public void ReadSaveIsNullWhenTheGameHasNoSave()
    {
        var red = VaultTests.Import(root, "POKEMON RED");

        Assert.Null(VaultService.ReadSave(red, Gen1));
    }

    [Fact]
    public void NothingIsWrittenWhileAGameIsOpen()
    {
        var red = VaultTests.Import(root, "POKEMON RED");
        var blue = VaultTests.Import(root, "POKEMON BLUE");
        var redSave = WriteRed(red);
        var blueSave = WriteBlue(blue);
        var redBytes = File.ReadAllBytes(redSave);
        var blueBytes = File.ReadAllBytes(blueSave);
        var id = VaultService.Deposit(Library, red, 0, 0, T0, Gen1, gameRunning: Closed).Entry!.Id;
        redBytes = File.ReadAllBytes(redSave);

        var deposit = VaultService.Deposit(Library, red, 0, 1, T0, Gen1, gameRunning: Open);
        var withdraw = VaultService.Withdraw(Library, id, blue, loadSave: Gen1, gameRunning: Open);
        var transfer = VaultService.Transfer(Library, red, 0, 1, blue, null, null, T0, Gen1, gameRunning: Open);
        var check = VaultService.CheckWithdraw(Library, id, blue, loadSave: Gen1, gameRunning: Open);

        Assert.All(new[] { deposit, withdraw, transfer }, r =>
        {
            Assert.False(r.Ok);
            Assert.Equal(VaultService.GameRunningMessage, r.Message);
        });
        Assert.Equal(VaultService.GameRunningMessage, check);
        Assert.Equal(redBytes, File.ReadAllBytes(redSave));
        Assert.Equal(blueBytes, File.ReadAllBytes(blueSave));
        Assert.Equal(id, Assert.Single(VaultService.List(Library)).Id);
    }

    [Fact]
    public void APlayerOutsideThisInstallBlocksTheGamesItHolds()
    {
        var red = VaultTests.Import(root, "POKEMON RED");
        var blue = VaultTests.Import(root, "POKEMON BLUE");
        var redSave = WriteRed(red);
        var blueSave = WriteBlue(blue);
        var id = VaultService.Deposit(Library, red, 0, 0, T0, Gen1, gameRunning: Closed).Entry!.Id;
        var redBytes = File.ReadAllBytes(redSave);
        var blueBytes = File.ReadAllBytes(blueSave);
        LibraryGuard.RomOpenHook = rom => string.Equals(rom, blue, StringComparison.OrdinalIgnoreCase); // a studio-folder Player holds Blue

        try
        {
            var withdraw = VaultService.Withdraw(Library, id, blue, loadSave: Gen1, gameRunning: Closed);
            var transfer = VaultService.Transfer(Library, red, 0, 1, blue, null, null, T0, Gen1, gameRunning: Closed);
            var check = VaultService.CheckTransfer(red, 0, 1, blue, loadSave: Gen1, gameRunning: Closed);
            var okOther = VaultService.Deposit(Library, red, 0, 1, T0, Gen1, gameRunning: Closed); // Red itself is not held

            Assert.Equal(VaultService.GameRunningMessage, withdraw.Message);
            Assert.Equal(VaultService.GameRunningMessage, transfer.Message);
            Assert.Equal(VaultService.GameRunningMessage, check);
            Assert.True(okOther.Ok);
            Assert.Equal(blueBytes, File.ReadAllBytes(blueSave));
            Assert.NotEqual(redBytes, File.ReadAllBytes(redSave));
        }
        finally
        {
            LibraryGuard.RomOpenHook = null;
        }
    }

    [Fact]
    public async Task AVaultMoveWaitsOutASyncOrAnotherMove()
    {
        var red = VaultTests.Import(root, "POKEMON RED");
        var redSave = WriteRed(red);
        var before = File.ReadAllBytes(redSave);
        using var held = new ManualResetEventSlim();
        using var taken = new ManualResetEventSlim();
        var holder = Task.Run(() =>
        {
            using var gate = LibraryGuard.TryEnter();
            Assert.NotNull(gate);
            taken.Set();
            held.Wait();
        });
        taken.Wait();

        LibraryGuard.WaitHook = TimeSpan.FromMilliseconds(100);
        var busy = VaultService.Deposit(Library, red, 0, 0, T0, Gen1, gameRunning: Closed);
        LibraryGuard.WaitHook = null;
        held.Set();
        await holder;
        var after = VaultService.Deposit(Library, red, 0, 0, T0, Gen1, gameRunning: Closed);

        Assert.False(busy.Ok);
        Assert.Equal(LibraryGuard.BusyMessage, busy.Message);
        Assert.Equal(after.Entry!.Id, Assert.Single(VaultService.List(Library)).Id);
        Assert.True(after.Ok);
        Assert.NotEqual(before, File.ReadAllBytes(redSave));
    }

    [Fact]
    public void CheckWithdrawSaysWhyAMoveWouldBeRefusedAndChangesNothing()
    {
        var red = VaultTests.Import(root, "POKEMON RED");
        var blue = VaultTests.Import(root, "POKEMON BLUE");
        WriteRed(red);
        var blueSave = WriteBlue(blue);
        var id = VaultService.Deposit(Library, red, 0, 2, T0, Gen1, gameRunning: Closed).Entry!.Id;
        var before = File.ReadAllBytes(blueSave);

        Assert.Null(VaultService.CheckWithdraw(Library, id, blue, loadSave: Gen1, gameRunning: Closed));
        Assert.Null(VaultService.CheckWithdraw(Library, id, blue, 0, 5, Gen1, Closed));
        Assert.Contains("already holds", VaultService.CheckWithdraw(Library, id, red, 0, 0, Gen1, Closed));
        Assert.Contains("no Pokémon", VaultService.CheckWithdraw(Library, "nope", blue, loadSave: Gen1, gameRunning: Closed) ?? "");

        Assert.Equal(before, File.ReadAllBytes(blueSave));
        Assert.Single(VaultService.List(Library));
    }

    [Fact]
    public void ADragFromOneSavesBoxToAnotherBacksBothUpAndMovesThePokemon()
    {
        var red = VaultTests.Import(root, "POKEMON RED");
        var blue = VaultTests.Import(root, "POKEMON BLUE");
        var redSave = WriteRed(red);
        var blueSave = WriteBlue(blue);

        var result = VaultService.Transfer(Library, red, 0, 2, blue, 0, 4, T0, Gen1, gameRunning: Closed);

        Assert.True(result.Ok, result.Message);
        Assert.Contains("Pikachu", result.Message);
        Assert.Contains("POKEMON_RED", result.Message);
        Assert.Contains("Backups:", result.Message);
        Assert.Equal((0, 0), (result.Box, result.Slot)); // a Gen 1 box is a packed list: slot 4 was only a request
        Assert.Equal(25, Gen1(File.ReadAllBytes(blueSave))!.GetBoxSlotAtIndex(0, 0).Species);
        Assert.Equal(0, Gen1(File.ReadAllBytes(redSave))!.GetBoxSlotAtIndex(0, 2).Species);
        Assert.Empty(VaultService.List(Library));
        Assert.Single(new SaveHistory(LibrarySavePaths.HistoryFolder(red)).ListVersions());
        Assert.Single(new SaveHistory(LibrarySavePaths.HistoryFolder(blue)).ListVersions());
    }

    [Fact]
    public void CheckTransferRefusesTheObviousMistakesBeforeAnythingChanges()
    {
        var red = VaultTests.Import(root, "POKEMON RED");
        var blue = VaultTests.Import(root, "POKEMON BLUE");
        var yellow = VaultTests.Import(root, "POKEMON YELLOW");
        var redSave = WriteRed(red);
        var blueSave = WriteBlue(blue);
        var redBefore = File.ReadAllBytes(redSave);
        var blueBefore = File.ReadAllBytes(blueSave);

        Assert.Contains("same game", VaultService.CheckTransfer(red, 0, 0, red, loadSave: Gen1, gameRunning: Closed));
        Assert.Contains("no Pokémon", VaultService.CheckTransfer(red, 0, 9, blue, loadSave: Gen1, gameRunning: Closed));
        Assert.Contains("no save", VaultService.CheckTransfer(red, 0, 0, yellow, loadSave: Gen1, gameRunning: Closed));
        Assert.Contains("last Pokémon in the party", VaultService.CheckTransfer(blue, VaultService.Party, 0, red, loadSave: Gen1, gameRunning: Closed));
        Assert.Null(VaultService.CheckTransfer(red, VaultService.Party, 0, blue, 0, 0, Gen1, Closed));

        Assert.Equal(redBefore, File.ReadAllBytes(redSave));
        Assert.Equal(blueBefore, File.ReadAllBytes(blueSave));
        Assert.Empty(VaultService.List(Library));
    }

    [Fact]
    public void AnOccupiedTargetSlotIsRefusedBeforeTheSourceIsTouched()
    {
        var red = VaultTests.Import(root, "POKEMON RED");
        var blue = VaultTests.Import(root, "POKEMON BLUE");
        var redSave = WriteRed(red);
        WriteBlue(blue);
        Assert.True(VaultService.Transfer(Library, red, 0, 0, blue, null, null, T0, Gen1, gameRunning: Closed).Ok);
        var redBefore = File.ReadAllBytes(redSave);

        var result = VaultService.Transfer(Library, red, 0, 0, blue, 0, 0, T0, Gen1, gameRunning: Closed);

        Assert.False(result.Ok);
        Assert.Contains("already holds", result.Message);
        Assert.Equal(redBefore, File.ReadAllBytes(redSave));
        Assert.Empty(VaultService.List(Library));
    }

    [Fact]
    public void ADragWhoseWriteFailsHalfwayLeavesThePokemonSafeInTheVault()
    {
        var red = VaultTests.Import(root, "POKEMON RED");
        var blue = VaultTests.Import(root, "POKEMON BLUE");
        WriteRed(red);
        var blueSave = WriteBlue(blue);
        var blueBefore = File.ReadAllBytes(blueSave);

        VaultMoveResult result;
        using (new FileStream(blueSave, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            result = VaultService.Transfer(Library, red, 0, 2, blue, null, null, T0, Gen1, gameRunning: Closed);
        }

        Assert.False(result.Ok);
        Assert.Contains("safe in the Vault", result.Message);
        Assert.Equal(blueBefore, File.ReadAllBytes(blueSave));
        Assert.Equal(25, Assert.Single(VaultService.List(Library)).Species);
    }
}

public class VaultPageTests
{
    [Fact]
    public void ARowNamesThePokemonItsLevelItsOriginAndItsLegalityFlag()
    {
        var legal = new VaultEntry { SpeciesName = "Pikachu", Level = 7, Generation = 1, FromGame = "POKEMON RED", Legal = true };
        var flagged = new VaultEntry { SpeciesName = "Treecko", Nickname = "Gecko", Level = 5, IsShiny = true, Generation = 3, FromGame = "Emerald", Legal = false, LegalityNote = "Can't have ball for encounter type" };
        var unknown = new VaultEntry { SpeciesName = "Eevee", Nickname = "Eevee", Level = 9, Generation = 2, Legal = true };

        // V200-11: the ROM header name becomes the catalogue title.
        Assert.Equal("Pikachu Lv7 - from Pokémon Red Version (Gen 1) - legal", VaultPage.Row(legal));
        Assert.Equal("Treecko \"Gecko\" Lv5 shiny - from Emerald (Gen 3) - flag: Can't have ball for encounter type", VaultPage.Row(flagged));
        Assert.Equal("Eevee Lv9 - Gen 2 - legal", VaultPage.Row(unknown));
    }

    [Fact]
    public void TypeChipsFollowTheGenerationsOwnTableAndAreEmptyForNoSpecies()
    {
        Assert.Equal(["Electric"], VaultPage.Types(1, 25));
        Assert.Equal(["Ghost", "Poison"], VaultPage.Types(1, 94));
        Assert.Empty(VaultPage.Types(1, 0));
        Assert.Empty(VaultPage.Types(1, 300));
    }
}
