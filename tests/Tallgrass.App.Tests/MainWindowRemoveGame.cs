using Avalonia.Controls;
using Avalonia.LogicalTree;
using Tallgrass.Core;
using Xunit;
using static Tallgrass.App.Tests.MainWindowSupport;

namespace Tallgrass.App.Tests;

/// <summary>Task V179-2: "Remove from library..." on the Game page and the cover card, the confirm step and the toast's Undo.
/// Runs on the shared headless session.</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed partial class MainWindowRemoveGameTests : HeadlessTestBase
{
    private static MenuItem CardRemoveItem(MainWindow window) =>
        window.CoverGrid!.CardViews[0].ContextMenu!.ItemsSource!.OfType<MenuItem>().Single(i => i.Name == "CardRemoveItem");

    [Theory]
    [InlineData(PlayStyle.Classic)]
    [InlineData(PlayStyle.Comfortable)]
    public async Task TheGamePageAndTheCardMenuBothOfferRemoveFromLibraryInEveryPlayStyle(PlayStyle style)
    {
        await Session.Dispatch(() =>
        {
            var library = NewLibraryWithOneRedGame();
            new AppPrefsStore(library).Choose(style, "");
            var window = new MainWindow(library, _ => { });
            window.Show();
            Assert.True(CardRemoveItem(window).IsEnabled);
            window.SelectCard(0);
            Assert.Equal("Remove from library...", window.GameOptionLabels[^1]);
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task CancellingTheRemoveLeavesTheTileAndTheList()
    {
        await Session.Dispatch(async () =>
        {
            var library = NewLibraryWithOneRedGame();
            var manifest = File.ReadAllBytes(Path.Combine(library, "library.json"));
            var window = new MainWindow(library, _ => { });
            window.Show();
            var asked = new List<(string Title, int Older)>();
            window.ConfirmRemove = (entry, older) => { asked.Add((entry.Title, older)); return Task.FromResult(false); };
            window.SelectCard(0);

            Assert.Equal("", await window.RemoveGameAsync(window.CoverGrid!.CardViews[0].Card.Entry));
            Assert.Single(asked);
            Assert.Equal(0, asked[0].Older);
            Assert.Single(window.CoverGrid!.CardViews);
            Assert.Equal(manifest, File.ReadAllBytes(Path.Combine(library, "library.json")));
            Assert.False(window.UndoRemoveOffered);
            window.Close();
            return 0;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task ConfirmingRemovesTheTileKeepsTheRomAndSaveAndUndoBringsTheTileBack()
    {
        await Session.Dispatch(async () =>
        {
            var library = NewLibraryWithOneRedGame();
            var entry = new LibraryImporter(library).ReadManifest().Single();
            var rom = Path.Combine(library, entry.LibraryFileName);
            var save = LibrarySavePaths.BatterySavePath(library, entry);
            Directory.CreateDirectory(Path.GetDirectoryName(save)!);
            File.WriteAllBytes(save, [1, 2, 3, 4]);
            var window = new MainWindow(library, _ => { });
            window.Show();
            window.ConfirmRemove = (_, _) => Task.FromResult(true);
            window.SelectCard(0);

            var line = await window.RemoveGameAsync(entry);
            Assert.Equal($"{entry.Title} removed from the library. Its files are still on this PC.", line);
            Assert.Empty(window.CoverGrid?.CardViews ?? []); // an empty library shows the empty state, not a grid
            Assert.Empty(window.GameOptionLabels); // back on the library page
            Assert.True(File.Exists(rom));
            Assert.Equal([1, 2, 3, 4], File.ReadAllBytes(save));
            Assert.Empty(new LibraryImporter(library).ReadManifest());
            Assert.True(window.UndoRemoveOffered);

            Assert.Equal($"{entry.Title} is back in the library.", await window.UndoRemoveAsync());
            Assert.False(window.UndoRemoveOffered);
            Assert.Equal(entry.Title, window.CoverGrid!.CardViews.Single().Card.Entry.Title);
            Assert.Single(new LibraryImporter(library).ReadManifest());
            Assert.Equal("", await window.UndoRemoveAsync()); // one undo per removal
            window.Close();
            return 0;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task RemoveIsOffWithAReasonWhileTheGameRuns()
    {
        await Session.Dispatch(async () =>
        {
            var library = NewLibraryWithOneRedGame();
            var window = new MainWindow(library, new GameLauncher(_ => () => false, runningElsewhere: _ => true, debounce: TimeSpan.Zero));
            window.Show();
            var asked = 0;
            window.ConfirmRemove = (_, _) => { asked++; return Task.FromResult(true); };
            var card = CardRemoveItem(window);
            Assert.False(card.IsEnabled);
            Assert.Equal("Close the game first, then remove it.", ToolTip.GetTip(card));

            var entry = window.CoverGrid!.CardViews[0].Card.Entry;
            Assert.Equal($"{entry.Title} is running. Close the game first, then remove it.", await window.RemoveGameAsync(entry));
            Assert.Equal(0, asked);
            Assert.Single(new LibraryImporter(library).ReadManifest());
            window.Close();
            return 0;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task TheLibraryHasNoRemovedGamesLinkWhileNothingIsRemoved()
    {
        await Session.Dispatch(() =>
        {
            var window = new MainWindow(NewLibraryWithOneRedGame(), _ => { });
            window.Show();
            Assert.Null(window.RemovedGamesLink);
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    /// <summary>V182-3: remove Red, the link counts it, Restore in the dialog brings the tile back and leaves the empty state.</summary>
    [Theory]
    [InlineData(PlayStyle.Classic)]
    [InlineData(PlayStyle.Comfortable)]
    public async Task RestoreInRemovedGamesBringsTheTileBackAndLeavesTheEmptyState(PlayStyle style)
    {
        await Session.Dispatch(async () =>
        {
            var library = NewLibraryWithOneRedGame();
            new AppPrefsStore(library).Choose(style, "");
            var window = new MainWindow(library, _ => { });
            window.Show();
            window.ConfirmRemove = (_, _) => Task.FromResult(true);
            var entry = window.CoverGrid!.CardViews[0].Card.Entry;
            await window.RemoveGameAsync(entry);
            Assert.Equal("Removed games (1)", window.RemovedGamesLink?.Content);

            var dialog = window.NewRemovedGamesWindow();
            dialog.Show();
            Assert.Equal(entry.Title, dialog.Rows.Single().Main.Title);
            Assert.False(dialog.ShowsEmptyState);
            Assert.True(dialog.RestoreButton(0).IsEnabled);
            await dialog.RestoreAsync(0);

            Assert.True(dialog.ShowsEmptyState);
            Assert.Empty(dialog.Rows);
            Assert.Equal(entry.Title, window.CoverGrid!.CardViews.Single().Card.Entry.Title);
            Assert.Single(new LibraryImporter(library).ReadManifest());
            Assert.Null(window.RemovedGamesLink);
            Assert.False(window.UndoRemoveOffered); // the toast's Undo for the same removal is gone
            dialog.Close();
            window.Close();
            return 0;
        }, CancellationToken.None);
    }

    /// <summary>V182-6 review minor 1: a second Restore while the first runs does nothing, so two Undo calls never rewrite library.json at once.</summary>
    [Fact]
    public async Task ASecondRestoreWaitsUntilTheFirstIsDone()
    {
        await Session.Dispatch(async () =>
        {
            var library = NewLibraryWithOneRedGame();
            var entry = new LibraryImporter(library).ReadManifest().Single();
            Assert.True(LibraryRemoval.Remove(library, entry, _ => false).Ok);
            var row = RemovedGames.Rows(library, DateTimeOffset.Now).Single();
            var calls = 0;
            var first = new TaskCompletionSource<bool>();
            var dialog = new RemovedGamesWindow([row, row], _ =>
            {
                calls++;
                return first.Task;
            });
            dialog.Show();

            var running = dialog.RestoreAsync(0);
            Assert.False(dialog.RestoreButton(1).IsEnabled);
            await dialog.RestoreAsync(1);
            Assert.Equal(1, calls);

            first.SetResult(false);
            await running;
            Assert.True(dialog.RestoreButton(0).IsEnabled);
            Assert.True(dialog.RestoreButton(1).IsEnabled);
            dialog.Close();
            return 0;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task ARemovedGameWhoseFileIsGoneCannotBeRestoredAndSaysWhy()
    {
        await Session.Dispatch(async () =>
        {
            var library = NewLibraryWithOneRedGame();
            var entry = new LibraryImporter(library).ReadManifest().Single();
            Assert.True(LibraryRemoval.Remove(library, entry, _ => false).Ok);
            File.Delete(Path.Combine(library, entry.LibraryFileName));
            var window = new MainWindow(library, _ => { });
            window.Show();
            Assert.Equal("Removed games (1)", window.RemovedGamesLink?.Content);

            var dialog = window.NewRemovedGamesWindow();
            dialog.Show();
            var restore = dialog.RestoreButton(0);
            Assert.False(restore.IsEnabled);
            var why = Assert.IsType<string>(ToolTip.GetTip(restore));
            Assert.EndsWith(" is missing from the library folder. Add the game again to bring it back.", why, StringComparison.Ordinal);
            Assert.Contains(dialog.GetLogicalDescendants().OfType<TextBlock>(), t => t.Name == "RemovedGameWhy0" && t.Text == why);
            await dialog.RestoreAsync(0);
            Assert.Single(dialog.Rows);
            Assert.Empty(new LibraryImporter(library).ReadManifest());
            dialog.Close();
            window.Close();
            return 0;
        }, CancellationToken.None);
    }

    /// <summary>S1024: DialogShell.Style blanks Title, so a heading built from Title showed nothing beside the warning icon.</summary>
    [Fact]
    public async Task TheRemoveDialogShowsItsHeadingAndTheFolderOnItsOwnLine()
    {
        await Session.Dispatch(() =>
        {
            var dialog = new RemoveGameWindow("Pokémon Red Version", @"C:\Games\GameBoy", 1);
            dialog.Show();
            var texts = dialog.GetLogicalDescendants().OfType<TextBlock>().ToList();
            Assert.Contains(texts, t => t.Text == "Remove Pokémon Red Version?");
            Assert.Equal(@"C:\Games\GameBoy", texts.Single(t => t.Name == "RemoveGameFolder").Text);
            Assert.Contains(texts, t => t.Text?.EndsWith("Its older version goes too.", StringComparison.Ordinal) == true);
            var cancel = dialog.GetLogicalDescendants().OfType<Button>().Single(b => b.Name == "RemoveGameCancelButton");
            Assert.True(cancel.IsDefault);
            Assert.True(cancel.IsCancel);
            Assert.False(dialog.GetLogicalDescendants().OfType<Button>().Single(b => b.Name == "RemoveGameConfirmButton").IsDefault);
            dialog.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    /// <summary>V182-RL: on a "2 versions" tile the dialog says which version goes and that the other stays.</summary>
    [Fact]
    public async Task TheRemoveDialogNamesTheVersionWhenTheGameHasTwins()
    {
        await Session.Dispatch(() =>
        {
            LibraryEntry Crystal(string title, string sha) =>
                new(GameSystem.GameBoyColor, title, "", "USA", 2, $"GameBoyColor/{title}.zip", sha, DateTimeOffset.UnixEpoch, $"{title}.zip", false);
            var original = Crystal("Pokémon Crystal Version", "A1");
            var rev1 = Crystal("Pokémon Crystal Version (Rev 1)", "B2");
            var red = Crystal("Pokémon Red Version", "C3");
            var library = new[] { original, rev1, red };

            string Say(LibraryEntry entry)
            {
                var dialog = MainWindow.NewRemoveGameWindow(entry, @"C:\Games", 0, library);
                dialog.Show();
                var texts = dialog.GetLogicalDescendants().OfType<TextBlock>().Select(t => t.Text).ToList();
                dialog.Close();
                return string.Join(" ", texts);
            }

            Assert.Contains("This removes one version only: Rev 1. Its other version stays in the library.", Say(rev1));
            Assert.Contains("This removes one version only: Original. Its other version stays in the library.", Say(original));
            Assert.DoesNotContain("one version only", Say(red));
            return Task.CompletedTask;
        }, CancellationToken.None);
    }
}
