using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Tallgrass.Core;
using Xunit;
using static Tallgrass.App.Tests.MainWindowComfortSupport;
using static Tallgrass.App.Tests.MainWindowSupport;

namespace Tallgrass.App.Tests;

/// <summary>V200-32: the Nuzlocke run page, opened from a game's page, fixes the run by hand: add a catch, mark a death, mark a
/// route used or failed, undo the last fix. Each fix is saved at once to the run file the Player reads. Runs on the shared headless session.</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed class NuzlockeRunViewTests : HeadlessTestBase
{
    private const string GameId = "pokeemerald-emerald";

    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    private static Button Find(Control root, string name) => root.GetLogicalDescendants().OfType<Button>().Single(b => b.Name == name);

    /// <summary>Emerald with a run read live: Treecko on Route 101 (0:16), Zigzagoon on Route 102 (0:17).</summary>
    internal static (string Library, LibraryEntry Entry) EmeraldWithRun()
    {
        var (library, _) = NewLibraryWithEmerald(hack: false);
        var state = new NuzlockeState
        {
            GameId = GameId,
            Mons =
            [
                new NuzlockeMon { Id = 1, Species = 252, SpeciesName = "Treecko", Level = 9, InParty = true, Route = "0:16" },
                new NuzlockeMon { Id = 2, Species = 263, SpeciesName = "Zigzagoon", Level = 7, InParty = true, Slot = 1, Route = "0:17" },
            ],
            Routes =
            [
                new NuzlockeRoute { MapKey = "0:16", Species = 252, SpeciesName = "Treecko" },
                new NuzlockeRoute { MapKey = "0:17", Species = 263, SpeciesName = "Zigzagoon" },
            ],
            NextId = 3,
        };
        new NuzlockeStore(library).Save(state);
        new AppPrefsStore(library).TurnAllExtrasOn();
        return (library, new LibraryImporter(library).ReadManifest().Single());
    }

    private static NuzlockeState Saved(string library) => new NuzlockeStore(library).Read(GameId)!;

    [Fact]
    public async Task TheGamePageOpensTheRunPageAndBackReturns()
    {
        await Session.Dispatch(() =>
        {
            var (library, entry) = EmeraldWithRun();
            var window = new MainWindow(library, _ => { });
            window.Show();
            window.SelectCard(0);
            window.SelectGameTab(GameTab.Connect);
            Assert.Contains("nuzlocke-run", window.GameHub.ActionIds);

            Click(window.GetLogicalDescendants().OfType<Button>().Single(b => b.Name == "GameActionnuzlocke-run"));

            Assert.Equal(AppPage.NuzlockeRun, window.CurrentPage);
            var page = window.NuzlockeRunPage!;
            Assert.Equal(GameId, page.Run?.GameId);
            Assert.Equal("Back to " + entry.Title, window.BackButton.Content);
            Click(window.BackButton);
            Assert.Equal(AppPage.Home, window.CurrentPage);
            window.Close();

            // A game with no run has no row.
            var red = new MainWindow(NewLibraryWithOneRedGame(), _ => { });
            red.Show();
            red.SelectCard(0);
            Assert.DoesNotContain("nuzlocke-run", red.GameHub.ActionIds);
            red.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task EachFixWorksFromTheRunPageAndIsSavedAtOnce()
    {
        await Session.Dispatch(() =>
        {
            var (library, entry) = EmeraldWithRun();
            var page = new NuzlockeRunView(library, entry);
            Assert.Equal("Undo: nothing to undo yet", page.UndoText);
            Assert.False(Find(page, "NuzlockeRunUndo").IsEnabled);

            // Add a catch: Ralts on Route 103 (0:18), level 6, sent to a box so live tracking never saw it.
            page.ChooseCatch(280, "0:18", 6);
            Click(Find(page, "NuzlockeRunAddCatch"));
            var ralts = Assert.Single(Saved(library).Mons, m => m.Species == 280);
            Assert.Equal(("0:18", 6, true), (ralts.Route, ralts.Level, ralts.Alive));
            Assert.Contains(Saved(library).Routes, r => r.MapKey == "0:18" && r.SpeciesName == "Ralts");
            Assert.Equal("Last fix: Added Ralts on Route 103", page.UndoText);
            Assert.Contains("Added Ralts on Route 103", page.Status);

            // Mark a death: Zigzagoon.
            page.ChooseLiving(2);
            Click(Find(page, "NuzlockeRunMarkDead"));
            Assert.False(Saved(library).Mons.Single(m => m.Id == 2).Alive);

            // Mark a route used, then failed.
            page.ChoosePlace("0:19");
            Click(Find(page, "NuzlockeRunMarkUsed"));
            Assert.Contains(Saved(library).Routes, r => r.MapKey == "0:19" && !r.Failed);
            Click(Find(page, "NuzlockeRunMarkFailed"));
            Assert.Contains(Saved(library).Routes, r => r.MapKey == "0:19" && r.Failed);
            Assert.Equal(4, Saved(library).Fixes.Count);

            // Undo the last fix, three times: back to the run with only the Ralts catch added.
            Click(Find(page, "NuzlockeRunUndo"));
            Assert.Contains(Saved(library).Routes, r => r.MapKey == "0:19" && !r.Failed);
            Click(Find(page, "NuzlockeRunUndo"));
            Click(Find(page, "NuzlockeRunUndo"));
            var after = Saved(library);
            Assert.DoesNotContain(after.Routes, r => r.MapKey == "0:19");
            Assert.True(after.Mons.Single(m => m.Id == 2).Alive);
            Assert.Single(after.Fixes);
            Assert.Equal("Last fix: Added Ralts on Route 103", page.UndoText);

            // A route that has its catch cannot be marked; the page says so and nothing is journalled.
            page.ChoosePlace("0:16");
            Click(Find(page, "NuzlockeRunMarkFailed"));
            Assert.True(page.StatusIsProblem);
            Assert.Single(Saved(library).Fixes);
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    /// <summary>Review fix: a game that is open keeps its own copy of the run and saves over the file, so the page's fixes are off
    /// (and refuse) while it runs, and come back when it closes.</summary>
    [Fact]
    public async Task AnOpenGameLocksTheFixesUntilItCloses()
    {
        await Session.Dispatch(() =>
        {
            var (library, entry) = EmeraldWithRun();
            var running = true;
            var page = new NuzlockeRunView(library, entry, gameRunning: () => running);
            string[] actions = ["NuzlockeRunAddCatch", "NuzlockeRunMarkDead", "NuzlockeRunMarkUsed", "NuzlockeRunMarkFailed", "NuzlockeRunUndo"];
            Assert.All(actions, a => Assert.False(Find(page, a).IsEnabled, a + " is on while the game is open"));
            Assert.Contains(page.GetLogicalDescendants().OfType<TextBlock>(), t => (t.Text ?? "").Contains("Close the game to fix its run here", StringComparison.Ordinal));

            // Even a press that slips through changes nothing on disk.
            page.ChooseCatch(280, "0:18", 6);
            Click(Find(page, "NuzlockeRunAddCatch"));
            Assert.Empty(Saved(library).Fixes);
            Assert.True(page.StatusIsProblem);

            // The game closes: the page notices and the fixes come back.
            running = false;
            page.CheckGame();
            Assert.All(actions.SkipLast(1), a => Assert.True(Find(page, a).IsEnabled, a + " is still off after the game closed"));
            page.ChooseCatch(280, "0:18", 6);
            Click(Find(page, "NuzlockeRunAddCatch"));
            Assert.Single(Saved(library).Fixes);
            Assert.True(Find(page, "NuzlockeRunUndo").IsEnabled);
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    /// <summary>Review fix: at 1100 x 720 Undo and the status line are in the first screenful (no scroll), and every living Pokémon
    /// has its own card in the run column.</summary>
    [Fact]
    public async Task UndoAndTheStatusLineShowWithoutAScroll()
    {
        await Session.Dispatch(() =>
        {
            var (library, _) = EmeraldWithRun();
            var window = new MainWindow(library, _ => { }) { Width = 1100, Height = 720 };
            window.Show();
            window.SelectCard(0);
            window.SelectGameTab(GameTab.Connect);
            Click(window.GetLogicalDescendants().OfType<Button>().Single(b => b.Name == "GameActionnuzlocke-run"));
            var page = window.NuzlockeRunPage!;
            window.UpdateLayout();

            // The player scrolled down to "Mark a death" and pressed it: the page comes back up to the status line and Undo.
            var scroll = Avalonia.VisualTree.VisualExtensions.GetVisualAncestors(page).OfType<ScrollViewer>().First(s => s.Extent.Height > s.Viewport.Height);
            scroll.Offset = new Vector(0, scroll.Extent.Height - scroll.Viewport.Height);
            window.UpdateLayout();
            Assert.True(scroll.Offset.Y > 0, "the page did not scroll in the test");
            page.ChooseLiving(2);
            Click(Find(page, "NuzlockeRunMarkDead"));
            window.UpdateLayout();
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();

            Avalonia.Rect InWindow(Control c) => new(c.TranslatePoint(default, window)!.Value, c.Bounds.Size);
            var undo = InWindow(Find(page, "NuzlockeRunUndo"));
            var status = page.GetLogicalDescendants().OfType<TextBlock>().Single(t => t.Name == "NuzlockeRunStatus");
            Assert.Contains("Zigzagoon", status.Text, StringComparison.Ordinal);
            Assert.True(undo.Bottom <= 720 && undo.Top >= 0, $"Undo at {undo} is outside the 720 px window");
            Assert.True(InWindow(status).Bottom <= 720, $"the status line at {InWindow(status)} is outside the 720 px window");
            Assert.True(Find(page, "NuzlockeRunUndo").IsEnabled);

            // One card per living Pokémon (Treecko), the fallen one (Zigzagoon) in the graveyard row.
            Assert.Single(page.GetLogicalDescendants().OfType<Control>(), c => c.Name == "NuzlockeRunMon1");
            Assert.Single(page.GetLogicalDescendants().OfType<Control>(), c => c.Name == "NuzlockeRunFallen2");

            // The last living Pokémon faints: the empty picker still lays out (a null item once broke its template).
            page.ChooseLiving(1);
            Click(Find(page, "NuzlockeRunMarkDead"));
            window.UpdateLayout();
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            Assert.False(Find(page, "NuzlockeRunMarkDead").IsEnabled);
            Assert.True(InWindow(Find(page, "NuzlockeRunUndo")).Bottom <= 720);
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task ThePageShowsTheRunAndOffersNamedPlaces()
    {
        await Session.Dispatch(() =>
        {
            var (library, entry) = EmeraldWithRun();
            var page = new NuzlockeRunView(library, entry);
            Assert.Contains(" Route 101: Treecko", page.RunLines);
            Assert.Equal(["0:16", "0:17"], page.PlaceKeys.Take(2)); // the run's own places first
            Assert.Contains("0:18", page.PlaceKeys);
            Assert.Equal(386, page.SpeciesCount);

            // A game with no saved run says how to start one.
            var empty = NewLibraryWithOneRedGame();
            var redEntry = new LibraryImporter(empty).ReadManifest().Single();
            var none = new NuzlockeRunView(empty, redEntry);
            Assert.Null(none.Run);
            Assert.Contains(none.GetLogicalDescendants().OfType<TextBlock>(), t => (t.Text ?? "").Contains("No Nuzlocke run", StringComparison.Ordinal));
            return Task.CompletedTask;
        }, CancellationToken.None);
    }
}
