using Avalonia.Headless;
using Avalonia.Input;
using Tallgrass.Core;
using Xunit;
using static Tallgrass.App.Tests.MainWindowSupport;
using static Tallgrass.App.Tests.MainWindowGamepadSupport;

namespace Tallgrass.App.Tests;

/// <summary>Task V119-5: Quick jump (Ctrl+K, or Y on a controller). Runs on the shared headless session.</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed partial class MainWindowQuickJumpTests : HeadlessTestBase
{
    [Fact]
    public async Task CtrlKOpensQuickJumpTypingListsEnterOpensThePageAndEscapeCloses()
    {
        await Session.Dispatch(() =>
        {
            var library = NewLibraryWithOneRedGame();
            new AppPrefsStore(library).Choose(PlayStyle.Comfortable, "");
            var window = new MainWindow(library, _ => { });
            window.Show();
            Assert.False(window.IsQuickJumpOpen);

            window.KeyPressQwerty(PhysicalKey.K, RawInputModifiers.Control);
            Assert.True(window.IsQuickJumpOpen);
            var view = window.QuickJump!;
            Assert.Equal(QuickJumpKind.Page, view.Hits[0].Item.Kind); // nothing typed: the pages

            view.Query = "vault";
            Assert.Equal("vault", view.Hits[0].Item.Key);
            window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
            Assert.False(window.IsQuickJumpOpen);
            Assert.Equal(AppPage.Vault, window.CurrentPage);

            window.KeyPressQwerty(PhysicalKey.K, RawInputModifiers.Control);
            window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
            Assert.False(window.IsQuickJumpOpen);
            Assert.Equal(AppPage.Vault, window.CurrentPage); // Esc closed the plate and nothing else
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    /// <summary>V200-14 step 2.7 (migration table): a page that lived under Tools opens with the last opened game, so Back returns to that
    /// game's page; with no game open it lands on Home's game picker with a hint.</summary>
    [Fact]
    public async Task AGamePageActionOpensWithTheOpenGameElseHomesGamePicker()
    {
        await Session.Dispatch(() =>
        {
            var library = NewLibraryWithOneRedGame();
            new AppPrefsStore(library).Choose(PlayStyle.Comfortable, "");
            var window = new MainWindow(library, _ => { });
            window.Show();
            window.GoTo(AppPage.Settings);

            void Jump(string query)
            {
                Assert.True(window.OpenQuickJump());
                window.QuickJump!.Query = query;
                Assert.Equal("link-room", window.QuickJump!.Hits[0].Item.Key);
                window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
            }

            Jump("Link Room");
            Assert.Equal(AppPage.Home, window.CurrentPage);
            Assert.Null(window.GamePageEntry);
            Assert.Contains("Pick a game", window.StatusMessage, StringComparison.Ordinal);

            window.SelectCard(0);
            var game = window.GamePageEntry!;
            window.GoTo(AppPage.Settings); // the game page stays open on Home
            Jump("Link Room");
            Assert.Equal(AppPage.LinkRoom, window.CurrentPage);
            Assert.Equal("Back to " + game.Title, window.BackButton.Content);
            window.BackButton.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Avalonia.Controls.Button.ClickEvent));
            Assert.Equal(AppPage.Home, window.CurrentPage);
            Assert.Equal(game.LibraryFileName, window.GamePageEntry?.LibraryFileName);
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task QuickJumpFindsAGameArrowsStepAndTabFiltersByGroup()
    {
        await Session.Dispatch(() =>
        {
            var library = NewLibraryWithOneRedGame();
            new AppPrefsStore(library).Choose(PlayStyle.Comfortable, "");
            var window = new MainWindow(library, _ => { });
            window.Show();
            window.GoTo(AppPage.Settings);
            Assert.True(window.OpenQuickJump());
            var view = window.QuickJump!;

            view.Query = "red";
            Assert.Contains(view.Hits, h => h.Item.Kind == QuickJumpKind.Game);
            window.KeyPressQwerty(PhysicalKey.ArrowDown, RawInputModifiers.None);
            Assert.Equal(Math.Min(1, view.Hits.Count - 1), view.SelectedIndex);
            window.KeyPressQwerty(PhysicalKey.ArrowUp, RawInputModifiers.None);
            Assert.Equal(0, view.SelectedIndex);

            window.KeyPressQwerty(PhysicalKey.Tab, RawInputModifiers.None);
            Assert.Equal(QuickJumpKind.Game, view.Filter);
            Assert.All(view.Hits, h => Assert.Equal(QuickJumpKind.Game, h.Item.Kind));
            window.KeyPressQwerty(PhysicalKey.Tab, RawInputModifiers.Shift);
            Assert.Null(view.Filter);

            window.CloseQuickJump();
            window.GoTo(AppPage.Home);
            LibraryEntry? picked = null;
            window.CoverGrid!.Selected += e => picked = e;
            window.OpenQuickJump();
            window.QuickJump!.Query = "red";
            window.QuickJump.CycleFilter(1);
            window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
            Assert.Equal(AppPage.Home, window.CurrentPage);
            Assert.NotNull(picked);
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task ClassicPlayersNowGetQuickJumpFromCtrlK()
    {
        await Session.Dispatch(() =>
        {
            // V200-6: Quick jump is always on, so an upgraded Classic player (ComfortFeatures false) gets it too.
            var library = NewLibraryWithOneRedGame();
            new AppPrefsStore(library).Choose(PlayStyle.Classic, "");
            var window = new MainWindow(library, _ => { });
            window.Show();
            Assert.False(new AppPrefsStore(library).Read().ComfortFeatures);

            window.KeyPressQwerty(PhysicalKey.K, RawInputModifiers.Control);
            Assert.True(window.IsQuickJumpOpen);
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public void QuickJumpOffersComfortPagesOnlyToComfortPlayers()
    {
        // V144-1 (review 1.43 minor 5): Quick jump rows match what Navigate would open.
        var none = Array.Empty<LibraryEntry>();
        foreach (var id in new[] { "breeding-tracker", "item-finder", "vault-duplicates", "pokemon-compare", "evolve-ready", "friendship-tracker", "ev-planner", "ball-tracker", "box-tidy" })
        {
            Assert.True(MainWindow.PageOffered(id, comfort: true, none));
            Assert.False(MainWindow.PageOffered(id, comfort: false, none));
        }

        Assert.True(MainWindow.PageOffered("hub:home", comfort: false, none));
        Assert.False(MainWindow.PageOffered("pokewalker", comfort: true, none)); // no HeartGold/SoulSilver in the library
    }

    [Fact]
    public async Task ControllerYOpensQuickJumpDpadChoosesAOpensAndBCloses()
    {
        await Session.Dispatch(() =>
        {
            var library = NewLibraryWithOneRedGame();
            new AppPrefsStore(library).Choose(PlayStyle.Comfortable, "");
            var window = new MainWindow(library, _ => { });
            window.Show();
            var pad = new FakePad();
            window.StartGamepad(pad);
            var ms = 0;

            Tap(window, pad, GamepadButton.North, ref ms);
            Assert.True(window.IsQuickJumpOpen);
            var view = window.QuickJump!;
            Tap(window, pad, GamepadButton.DpadDown, ref ms);
            Assert.Equal(1, view.SelectedIndex);
            Tap(window, pad, GamepadButton.RightShoulder, ref ms);
            Assert.Equal(QuickJumpKind.Game, view.Filter);
            Tap(window, pad, GamepadButton.LeftShoulder, ref ms);
            Assert.Null(view.Filter);

            Tap(window, pad, GamepadButton.East, ref ms);
            Assert.False(window.IsQuickJumpOpen);

            window.GoTo(AppPage.Settings);
            Tap(window, pad, GamepadButton.North, ref ms);
            var first = window.QuickJump!.Hits[0].Item;
            Tap(window, pad, GamepadButton.South, ref ms);
            Assert.False(window.IsQuickJumpOpen);
            Assert.Equal("hub:home", first.Key);
            Assert.Equal(AppPage.Home, window.CurrentPage);
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }
}
