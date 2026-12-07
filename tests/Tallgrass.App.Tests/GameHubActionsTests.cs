using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Tallgrass.Core;
using Xunit;
using static Tallgrass.App.Tests.MainWindowComfortSupport;
using static Tallgrass.App.Tests.MainWindowSupport;
using static Tallgrass.App.Tests.SoulLinkViewSupport;

namespace Tallgrass.App.Tests;

/// <summary>V200-14 step 2.3: the Game hub's contextual actions. Each opens its sub-page with this game already chosen, Back returns to
/// the same game on the same tab, and an Extra that is off hides its action. Runs on the shared headless session.</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed class GameHubActionsTests : HeadlessTestBase
{
    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    private static Button ActionButton(MainWindow window, string id) =>
        window.GetLogicalDescendants().OfType<Button>().Single(b => b.Name == "GameAction" + id);

    /// <summary>An official Emerald with a battery save and a Nuzlocke run of its own beside another game's run.</summary>
    internal static (string Library, LibraryEntry Entry) EmeraldWithSaveAndRun()
    {
        var (library, rom) = NewLibraryWithEmerald(hack: false);
        File.WriteAllBytes(LibrarySavePaths.BatterySavePath(rom), new byte[0x20000]);
        var store = new NuzlockeStore(library);
        store.Save(new NuzlockeState { GameId = "7-Alpha_Game", Mons = [SoulMon(1, "0:5", "RATTATA")] });
        store.Save(new NuzlockeState { GameId = "3-emerald", Mons = [SoulMon(1, "0:5", "ZIGZAGOON")] });
        new AppPrefsStore(library).TurnAllExtrasOn();
        return (library, new LibraryImporter(library).ReadManifest().Single());
    }

    /// <summary>Opens an action from the game page, checks the page it lands on, then Back: the same game's page, on the same tab.</summary>
    private static void OpenAndComeBack(MainWindow window, LibraryEntry entry, GameTab tab, string id, AppPage page, Action check)
    {
        window.SelectGameTab(tab);
        Click(ActionButton(window, id));
        Assert.Equal(page, window.CurrentPage);
        check();
        Assert.Equal("Back to " + entry.Title, window.BackButton.Content);

        Click(window.BackButton);
        Assert.Equal(AppPage.Home, window.CurrentPage);
        Assert.Equal(entry.LibraryFileName, window.GamePageEntry?.LibraryFileName);
        Assert.Equal(tab, window.GameHub.CurrentTab);
    }

    [Fact]
    public async Task EachActionOpensItsPageWithThisGameAndBackReturnsToIt()
    {
        await Session.Dispatch(() =>
        {
            var (library, entry) = EmeraldWithSaveAndRun();
            var window = new MainWindow(library, _ => { });
            window.Show();
            window.SelectCard(0);
            Assert.Equal(entry.LibraryFileName, window.GamePageEntry?.LibraryFileName);

            OpenAndComeBack(window, entry, GameTab.Overview, "journal", AppPage.Journal,
                () => Assert.Equal(entry.LibraryFileName, window.JournalGame?.LibraryFileName));
            OpenAndComeBack(window, entry, GameTab.Overview, "screenshots", AppPage.Screenshots,
                () => Assert.Equal(entry.LibraryFileName, window.ScreenshotsPage?.OnlyGame?.LibraryFileName));
            OpenAndComeBack(window, entry, GameTab.Saves, "save-compare", AppPage.SaveCompare,
                () => Assert.Equal(entry.Title, window.SaveComparePage?.ChosenTitle));
            OpenAndComeBack(window, entry, GameTab.Connect, "link-room", AppPage.LinkRoom, () =>
            {
                var room = window.LinkRoomPage!;
                Assert.Equal(entry.Title, room.GameNames[room.FirstIndex]);
            });
            OpenAndComeBack(window, entry, GameTab.Connect, "transfer", AppPage.Transfer,
                () => Assert.Equal(entry.Title, window.TransferScreen?.FromTitle));
            OpenAndComeBack(window, entry, GameTab.Connect, "soul-link", AppPage.SoulLink, () =>
            {
                var soul = window.SoulLinkPage!;
                if (!soul.IsOn)
                {
                    soul.SetOn(true);
                }

                Assert.Equal(SoulLink.RunLabel("3-emerald"), soul.FirstRunLabel);
            });
            OpenAndComeBack(window, entry, GameTab.Connect, "run-recipes", AppPage.RunRecipes,
                () => Assert.Equal(entry.Title, window.RunRecipesPage?.ChosenGameTitle));

            // Randomize works in place: with no randomizer set up it says what to supply and stays on the game page.
            window.RandomizerFolder = Directory.CreateTempSubdirectory("tallgrass-no-randomizer-").FullName;
            window.SelectGameTab(GameTab.Connect);
            Click(ActionButton(window, "randomize"));
            Assert.Equal(AppPage.Home, window.CurrentPage);
            Assert.NotEqual("", window.StatusMessage);
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task GameSpecificActionsOpenOnThatGame()
    {
        await Session.Dispatch(() =>
        {
            // The Pokewalker is HeartGold and SoulSilver only; the Game Boy Printer is Game Boy only.
            var heartGold = PokewalkerViewTests.NewLibraryWithHeartGold();
            new AppPrefsStore(heartGold).TurnAllExtrasOn();
            var hg = new LibraryImporter(heartGold).ReadManifest().Single();
            var window = new MainWindow(heartGold, _ => { });
            window.Show();
            window.SelectCard(0);
            Assert.DoesNotContain("prints", window.GameHub.ActionIds);
            OpenAndComeBack(window, hg, GameTab.Connect, "pokewalker", AppPage.Pokewalker,
                () => Assert.Equal(hg.Title, window.PokewalkerPage?.ChosenTitle));
            window.Close();

            var red = NewLibraryWithOneRedGame();
            new AppPrefsStore(red).TurnAllExtrasOn();
            var redEntry = new LibraryImporter(red).ReadManifest().Single();
            var redWindow = new MainWindow(red, _ => { });
            redWindow.Show();
            redWindow.SelectCard(0);
            Assert.DoesNotContain("pokewalker", redWindow.GameHub.ActionIds);
            OpenAndComeBack(redWindow, redEntry, GameTab.Overview, "prints", AppPage.Prints, () => Assert.NotNull(redWindow.PrintsPage));
            redWindow.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task AnExtraThatIsOffHidesItsActionAndItsPageFallsBackToTheGame()
    {
        await Session.Dispatch(() =>
        {
            var (library, entry) = EmeraldWithSaveAndRun();
            string[] extras = ["soul-link", "run-recipes", "randomize"];
            var on = new MainWindow(library, _ => { });
            on.Show();
            on.SelectCard(0);
            Assert.All(extras, id => Assert.Contains(id, on.GameHub.ActionIds));
            on.Close();

            new AppPrefsStore(library).HideAllExtras();
            var off = new MainWindow(library, _ => { });
            off.Show();
            off.SelectCard(0);
            Assert.All(extras, id => Assert.DoesNotContain(id, off.GameHub.ActionIds));
            Assert.Contains("screenshots", off.GameHub.ActionIds);

            // A stale link to a page whose Extra is off lands back on the game it came from.
            off.OpenFromGame(entry, AppPage.RunRecipes);
            Assert.Equal(AppPage.Home, off.CurrentPage);
            Assert.Equal(entry.LibraryFileName, off.GamePageEntry?.LibraryFileName);
            off.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }
}
