using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.LogicalTree;
using Avalonia.VisualTree;
using Tallgrass.Core;
using Xunit;
using static Tallgrass.App.Tests.VaultViewSupport;

namespace Tallgrass.App.Tests;

/// <summary>Task V111-3: the Trainer card and Hall of Fame page on the Vault tests' scratch library (Red and Blue, both with real
/// SAV1 saves written by PKHeX, which TrainerCardReader detects on its own). Runs on the shared headless session.</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed partial class TrainerCardViewTests : HeadlessTestBase
{
    private static async Task<TrainerCardView> NewTrainerCard(string library)
    {
        var view = new TrainerCardView(library, new LibraryImporter(library).ReadManifest());
        await view.Ready;
        return view;
    }

    [Fact]
    public async Task TheTrainerCardPageListsEveryGameAndShowsTheChosenCard()
    {
        await Session.Dispatch(async () =>
        {
            var (library, _, blueRom) = Scratch();
            // V122-8: PKHeX only auto-detects the scratch Blue save once its box holds a Pokemon (Scratch gives Blue a party and an empty box).
            var blueSave = new PKHeX.Core.SAV1(PKHeX.Core.LanguageID.English, PKHeX.Core.GameVersion.RD) { OT = "BLUE", TID16 = 4242 };
            blueSave.SetPartySlotAtIndex(Mon(blueSave, 7, 5, 33), 0);
            blueSave.SetBoxSlotAtIndex(Mon(blueSave, 25, 7, 84, 45), 0, 0);
            File.WriteAllBytes(LibrarySavePaths.BatterySavePath(blueRom), blueSave.Write().ToArray());

            var view = await NewTrainerCard(library);

            Assert.Equal(2, view.GameNames.Count);
            Assert.All(view.GameNames, n => Assert.DoesNotContain("no save yet", n));
            var red = view.GameNames.ToList().FindIndex(n => n.Contains("RED", StringComparison.OrdinalIgnoreCase));
            var blue = view.GameNames.ToList().FindIndex(n => n.Contains("BLUE", StringComparison.OrdinalIgnoreCase));

            view.PickGame(red);
            Assert.Contains("Trainer: RED", view.CardLines);
            Assert.Contains("Trainer ID: 17088", view.CardLines);
            Assert.Contains("Hall of Fame: not entered yet", view.WallLines);

            view.PickGame(blue);
            Assert.Contains("Trainer: BLUE", view.CardLines);
            Assert.Contains("Trainer ID: 4242", view.CardLines);
            return 0; // a value makes this the awaited overload (a plain async lambda is async void)
        }, CancellationToken.None);
    }

    /// <summary>V163-3: the stat row keeps StatRow's own margin (16 px under the Game card like the cards, last tile flush with the
    /// cards' right edge), and a tile whose value is a state word ("not recorded") uses the one-line statword style, not the big number.</summary>
    [Fact]
    public async Task TheTrainerCardStatRowEndsFlushWithTheCardsAndAWordValueIsNotABigNumber()
    {
        await Session.Dispatch(async () =>
        {
            var (library, _, _) = Scratch();
            var view = await NewTrainerCard(library);
            view.PickGame(view.GameNames.ToList().FindIndex(n => n.Contains("RED", StringComparison.OrdinalIgnoreCase)));
            var row = view.GetLogicalDescendants().OfType<Avalonia.Controls.Primitives.UniformGrid>().Single();
            Assert.Equal(Ui.StatRow().Margin, row.Margin);
            Assert.Equal(new Avalonia.Thickness(0, 8, -12, 0), row.Margin);

            var word = (TextBlock)((StackPanel)Ui.StatTile("not recorded", "Sessions", word: true).Child!).Children[0];
            Assert.Contains("statword", word.Classes);
            Assert.DoesNotContain("h2", word.Classes);
            var number = (TextBlock)((StackPanel)Ui.StatTile("3", "Sessions").Child!).Children[0];
            Assert.Contains("h2", number.Classes);
            return 0; // a value makes this the awaited overload (a plain async lambda is async void)
        }, CancellationToken.None);
    }

    /// <summary>V200-19 LF3 F6 (look rule 8): the trainer card's tiles and sections stand side by side on the page; none sits in another card.</summary>
    [Fact]
    public async Task TheTrainerCardPageHasNoCardInsideACard()
    {
        await Session.Dispatch(async () =>
        {
            var (library, _, _) = Scratch();
            var view = await NewTrainerCard(library);
            view.PickGame(view.GameNames.ToList().FindIndex(n => n.Contains("RED", StringComparison.OrdinalIgnoreCase)));
            var cards = view.GetLogicalDescendants().OfType<Border>().Where(b => b.Classes.Contains("card")).ToList();
            Assert.True(cards.Count >= 3, $"{cards.Count} cards"); // Game, four tiles, the card's section, Hall of Fame
            Assert.All(cards, c => Assert.DoesNotContain(c.GetLogicalAncestors().OfType<Border>(), a => a.Classes.Contains("card")));
            return 0;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task AGameWithoutASaveShowsTheEmptyTextAndNoWall()
    {
        await Session.Dispatch(async () =>
        {
            var (library, _, blue) = Scratch();
            File.Delete(LibrarySavePaths.BatterySavePath(blue));

            var view = await NewTrainerCard(library);

            var noSave = view.GameNames.ToList().FindIndex(n => n.Contains("no save yet", StringComparison.Ordinal));
            Assert.True(noSave >= 0);
            view.PickGame(noSave);
            Assert.Contains("There is no readable save for this game yet", string.Join(" ", view.AllTexts));
            Assert.Empty(view.WallLines);
            return 0; // a value makes this the awaited overload (a plain async lambda is async void)
        }, CancellationToken.None);
    }

    [Fact]
    public async Task AnEmptyLibraryShowsTheEmptyStateOnTheTrainerCardPage()
    {
        await Session.Dispatch(async () =>
        {
            var dir = Directory.CreateTempSubdirectory("tallgrass-card-empty-").FullName;

            var view = await NewTrainerCard(Path.Combine(dir, "library"));

            Assert.Contains("No games yet", string.Join(" ", view.AllTexts));
            Assert.Empty(view.GameNames);
            return 0; // a value makes this the awaited overload (a plain async lambda is async void)
        }, CancellationToken.None);
    }

    [Fact]
    public async Task TheTrainerCardButtonOpensThePageAndBackReturnsToCollection()
    {
        await Session.Dispatch(async () =>
        {
            var (library, _, _) = Scratch();
            var window = new MainWindow(library, _ => { });
            window.Show();
            Assert.Null(window.TrainerCardScreen);
            var button = window.FindControl<Button>("PokemonTabTrainerCard")!; // V200-14 step 2.5: the Trainer card is a Pokémon tab
            Assert.True(button.Focusable);

            window.ToggleTrainerCard();
            await window.TrainerCardScreen!.Ready;

            Assert.Equal(AppPage.TrainerCard, window.CurrentPage);
            Assert.False(window.FindControl<StackPanel>("ShelvesPanel")!.IsVisible);
            Assert.Equal(2, window.TrainerCardScreen.GameNames.Count);

            window.ToggleVault(); // another page closes this one
            Assert.Null(window.TrainerCardScreen);
            window.ToggleTrainerCard();
            await window.TrainerCardScreen!.Ready;
            window.ToggleTrainerCard();
            Assert.Equal(AppPage.Pokemon, window.CurrentPage);
            Assert.Null(window.TrainerCardScreen);
            window.Close();
            return 0; // a value makes this the awaited overload (a plain async lambda is async void)
        }, CancellationToken.None);
    }

    [Fact]
    public async Task TheTrainerCardPickerIsFocusableByKeyboardAndController()
    {
        await Session.Dispatch(async () =>
        {
            var (library, _, _) = Scratch();
            var view = await NewTrainerCard(library);

            var picker = view.GetVisualDescendants().OfType<ComboBox>().Single();

            Assert.True(picker.Focusable);
            Assert.True(picker.IsEnabled);
            return 0; // a value makes this the awaited overload (a plain async lambda is async void)
        }, CancellationToken.None);
    }
}
