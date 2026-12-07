using Avalonia.Controls;
using Avalonia.Headless;
using PKHeX.Core;
using Tallgrass.Core;
using Xunit;
using static Tallgrass.App.Tests.VaultViewSupport;

namespace Tallgrass.App.Tests;

/// <summary>Task V112-4: the Transfer page (Pal Park, Poke Transfer) on the Vault tests' scratch library. Its two games are Game Boy dumps shown
/// to the page as Gen 3 / Gen 4 (or Gen 4 / Gen 5) games; refusal and dry-run cases use 1-byte stand-in saves with an in-memory loader, the
/// move itself uses real Emerald and Platinum save bytes. Runs on the shared headless session.</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed partial class TransferViewTests : HeadlessTestBase
{
    private static PK3 TransferGen3(ushort species, params ushort[] moves)
    {
        var pk = new PK3 { Species = species, CurrentLevel = 15, PID = 0x1234ABCD, Version = GameVersion.E, OriginalTrainerName = "TEST", TID16 = 12345, Language = (int)LanguageID.English };
        pk.SetMoves(moves);
        pk.ClearNickname();
        pk.ResetPartyStats();
        return pk;
    }

    /// <summary>Scratch's Red becomes the source game and Blue the target. Both saves start as 1-byte stand-in files (a blank PKHeX Gen 4
    /// save cannot be read back from bytes); the loader hands back the in-memory save by the stand-in's first byte, or by length once a
    /// move has written the real bytes over a stand-in.</summary>
    private static TransferView NewTransfer(string library, string red, string blue, SaveFile from, SaveFile to,
        int fromGeneration = 3, int toGeneration = 4, Func<bool>? running = null)
    {
        File.WriteAllBytes(LibrarySavePaths.BatterySavePath(red), [1]);
        File.WriteAllBytes(LibrarySavePaths.BatterySavePath(blue), [2]);
        Func<byte[], SaveFile?> load = bytes => bytes.Length == from.Data.Length ? from : bytes.Length == to.Data.Length ? to : bytes[0] == 1 ? from : to;
        var games = new LibraryImporter(library).ReadManifest()
            .Select(e => e with { Generation = e.Title.Contains("RED", StringComparison.OrdinalIgnoreCase) ? fromGeneration : toGeneration })
            .ToList();
        return new TransferView(library, games, running, load);
    }

    private static TransferView NewPalPark(string library, string red, string blue, PKM? mon, SaveFile? target = null, Func<bool>? running = null)
    {
        var emerald = new SAV3E();
        if (mon is not null)
        {
            emerald.SetBoxSlotAtIndex(mon, 0, 0);
        }

        return NewTransfer(library, red, blue, emerald, target ?? new SAV4Pt(), running: running);
    }
    [Fact]
    public async Task TheTransferPageNamesBothKindsAsTheGamesDo()
    {
        await Session.Dispatch(() =>
        {
            var (library, red, blue) = Scratch();

            var view = NewPalPark(library, red, blue, TransferGen3(252, 33));

            Assert.Contains(view.KindNames, n => n.StartsWith("Pal Park", StringComparison.Ordinal) && n.Contains("Gen 3") && n.Contains("Gen 4"));
            Assert.Contains(view.KindNames, n => n.StartsWith("Poke Transfer", StringComparison.Ordinal) && n.Contains("Gen 4") && n.Contains("Gen 5"));
            Assert.Contains("Pal Park", string.Join(" ", view.AllTexts));
            Assert.True(view.Focusables.Count >= 4);
        }, CancellationToken.None);
    }

    [Fact]
    public async Task WithoutAGen3OrGen4SaveThePageSaysWhatIsMissingAndOffersNoMove()
    {
        await Session.Dispatch(() =>
        {
            var (library, red, blue) = Scratch();

            var noGen4 = NewTransfer(library, red, blue, new SAV3E(), new SAV4Pt(), fromGeneration: 3, toGeneration: 3);
            Assert.Contains("No Gen 4 game with a save", noGen4.EmptyText);
            Assert.False(noGen4.CanMove);

            var noGen3 = NewTransfer(library, red, blue, new SAV3E(), new SAV4Pt(), fromGeneration: 4, toGeneration: 4);
            Assert.Contains("No Gen 3 game with a save", noGen3.EmptyText);
            Assert.Empty(noGen3.FromTitles);
            Assert.False(noGen3.CanMove);
        }, CancellationToken.None);
    }

    [Fact]
    public async Task ThePageListsThePokemonAndShowsTheDryRunBeforeAnythingMoves()
    {
        await Session.Dispatch(() =>
        {
            var (library, red, blue) = Scratch();

            var view = NewPalPark(library, red, blue, TransferGen3(252, 33));

            Assert.Single(view.FromTitles);
            Assert.Single(view.ToTitles);
            Assert.Single(view.PokemonLines);
            Assert.Contains("Box 1, slot 1", view.PokemonLines[0]);
            Assert.Contains("Treecko", view.PokemonLines[0]);
            Assert.Contains("Pick the Pokémon to move", view.ReportText);
            Assert.False(view.CanMove);

            view.SelectPokemon(0);

            Assert.Contains("Pal Park", view.ReportText);
            Assert.Contains("Rules:", view.ReportText);
            Assert.Contains("backed up", view.ReportText);
            Assert.True(view.CanMove);
            Assert.False(view.Confirming);
        }, CancellationToken.None);
    }

    [Fact]
    public async Task AnEggIsRefusedWithItsReasonAndMoveStaysOff()
    {
        await Session.Dispatch(() =>
        {
            var (library, red, blue) = Scratch();
            var egg = TransferGen3(252, 33);
            egg.IsEgg = true;
            var view = NewPalPark(library, red, blue, egg);
            var before = File.ReadAllBytes(LibrarySavePaths.BatterySavePath(red));

            Assert.EndsWith("(cannot move)", view.PokemonLines[0]); // marked in the list before it is picked (v1.12 L4)
            view.SelectPokemon(0);

            Assert.Contains("Not possible", view.ReportText);
            Assert.Contains("Eggs", view.ReportText);
            Assert.False(view.CanMove);
            view.AskMove();
            Assert.False(view.Confirming);
            Assert.Equal(before, File.ReadAllBytes(LibrarySavePaths.BatterySavePath(red)));
        }, CancellationToken.None);
    }

    [Fact]
    public async Task AHmMoveIsRefusedByName()
    {
        await Session.Dispatch(() =>
        {
            var (library, red, blue) = Scratch();
            var view = NewPalPark(library, red, blue, TransferGen3(252, 33, 57)); // Surf

            view.SelectPokemon(0);

            Assert.Contains("Surf", view.ReportText);
            Assert.False(view.CanMove);
        }, CancellationToken.None);
    }

    [Fact]
    public async Task AnOpenGameRefusesTheMove()
    {
        await Session.Dispatch(() =>
        {
            var (library, red, blue) = Scratch();
            var view = NewPalPark(library, red, blue, TransferGen3(252, 33), running: () => true);

            view.SelectPokemon(0);

            Assert.Contains("Not possible", view.ReportText);
            Assert.False(view.CanMove);
        }, CancellationToken.None);
    }

    [Fact]
    public async Task MoveAsksOnceMoreAndCancelChangesNothing()
    {
        await Session.Dispatch(() =>
        {
            var (library, red, blue) = Scratch();
            var view = NewPalPark(library, red, blue, TransferGen3(252, 33));
            var fromBefore = File.ReadAllBytes(LibrarySavePaths.BatterySavePath(red));
            var toBefore = File.ReadAllBytes(LibrarySavePaths.BatterySavePath(blue));
            view.SelectPokemon(0);

            view.AskMove();

            Assert.True(view.Confirming);
            Assert.Contains("Treecko", view.ConfirmText);
            Assert.Contains("will no longer have it", view.ConfirmText);
            Assert.False(view.CanMove);

            view.CancelMove();

            Assert.False(view.Confirming);
            Assert.True(view.CanMove);
            Assert.Equal(fromBefore, File.ReadAllBytes(LibrarySavePaths.BatterySavePath(red)));
            Assert.Equal(toBefore, File.ReadAllBytes(LibrarySavePaths.BatterySavePath(blue)));
            Assert.Empty(VaultService.List(library));
        }, CancellationToken.None);
    }

    private static string? RepoSave(string relative)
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

    [Fact]
    public async Task ConfirmMovesARealEmeraldPokemonIntoPlatinumShowsTheBackupAndReadsBothSavesBack()
    {
        if (RepoSave("test-results/v14-1a/emerald.sav") is not { } emerald
            || RepoSave("test-results/d1-4/scratch/Pokemon - Platinum Version (USA).sav") is not { } platinum)
        {
            return; // the owner's real saves are not on this machine; the move's rules are covered by Core's GameTransferTests
        }

        await Session.Dispatch(() =>
        {
            var (library, red, blue) = Scratch();
            File.Copy(emerald, LibrarySavePaths.BatterySavePath(red), overwrite: true);
            File.Copy(platinum, LibrarySavePaths.BatterySavePath(blue), overwrite: true);
            var games = new LibraryImporter(library).ReadManifest()
                .Select(e => e with { Generation = e.Title.Contains("RED", StringComparison.OrdinalIgnoreCase) ? 3 : 4 })
                .ToList();
            var view = new TransferView(library, games, () => false, bytes => SaveUtil.TryGetSaveFile(bytes, out var s) ? s : null);
            var before = view.PokemonLines.Count;
            Assert.True(before > 0);
            view.SelectPokemon(0);
            Assert.True(view.CanMove, view.ReportText);

            view.AskMove();
            view.Confirm();

            Assert.False(view.Confirming);
            Assert.Contains("backed up first", view.StatusText);
            Assert.Contains("read back", view.StatusText);
            Assert.Equal(before - 1, view.PokemonLines.Count);
        }, CancellationToken.None);
    }
    [Fact]
    public async Task AnUnexpectedFailureDuringAMoveShowsTheStoppedMessageInsteadOfCrashing()
    {
        await Session.Dispatch(() =>
        {
            var (library, red, blue) = Scratch();
            var armed = false;
            var view = NewPalPark(library, red, blue, TransferGen3(252, 33), running: () => { if (!armed) { return false; } armed = false; throw new FormatException("test"); });
            view.SelectPokemon(0);
            Assert.True(view.CanMove, view.ReportText);
            view.AskMove();
            armed = true;

            view.Confirm();

            Assert.False(view.Confirming);
            Assert.Contains("The move stopped", view.StatusText);
        }, CancellationToken.None);
    }

    [Fact]
    public async Task AnUnreadableSaveIsNotCalledEmpty()
    {
        await Session.Dispatch(() =>
        {
            var (library, red, blue) = Scratch();
            File.WriteAllBytes(LibrarySavePaths.BatterySavePath(red), [1]);
            File.WriteAllBytes(LibrarySavePaths.BatterySavePath(blue), [2]);
            var games = new LibraryImporter(library).ReadManifest()
                .Select(e => e with { Generation = e.Title.Contains("RED", StringComparison.OrdinalIgnoreCase) ? 3 : 4 })
                .ToList();

            var view = new TransferView(library, games, () => false, _ => null);

            Assert.Contains("cannot read", view.ReportText);
        }, CancellationToken.None);
    }

    [Fact]
    public async Task TheTransferButtonOpensThePageAndBackReturnsToCollection()
    {
        await Session.Dispatch(() =>
        {
            var (library, _, _) = Scratch();
            var window = new MainWindow(library, _ => { });
            window.Show();
            Assert.Null(window.TransferScreen);
            var button = window.FindControl<Button>("TransferButton")!;
            Assert.Equal("Transfer", Avalonia.Automation.AutomationProperties.GetName(button));
            Assert.True(button.Focusable);

            window.ToggleTransfer();

            Assert.Equal(AppPage.Transfer, window.CurrentPage);
            Assert.NotNull(window.TransferScreen);
            Assert.False(window.FindControl<StackPanel>("ShelvesPanel")!.IsVisible);

            window.ToggleVault(); // another page closes this one
            Assert.Null(window.TransferScreen);
            window.ToggleTransfer();
            window.ToggleTransfer();
            Assert.Equal(AppPage.Pokemon, window.CurrentPage);
            Assert.Null(window.TransferScreen);
            window.Close();
        }, CancellationToken.None);
    }
}
