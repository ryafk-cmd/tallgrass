using Tallgrass.Core;
using Xunit;
using static Tallgrass.App.Tests.VaultViewSupport;

namespace Tallgrass.App.Tests;

/// <summary>Task V15-8: the Save sync window's view on two scratch libraries (two PCs) sharing one folder: choose a folder, sync,
/// a file changed on both PCs shows a row, "Use the other PC's" settles it, and nothing syncs while a game is open.</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed partial class SaveSyncViewTests : HeadlessTestBase
{
    private static SaveSyncView NewSyncView(string library, string folder, bool gameOpen = false) =>
        new(library, () => Task.FromResult<string?>(folder), () => gameOpen);

    [Fact]
    public async Task TheSaveSyncViewLeadsWithThreeFactsAndKeepsTheRestInAClosedFold()
    {
        await Session.Dispatch(() =>
        {
            var (a, _, _) = Scratch();
            var view = NewSyncView(a, Path.Combine(a, "unused"));
            Assert.Equal(3, view.FactLines.Count);
            Assert.Equal(SaveSyncPage.Facts, view.FactLines);
            Assert.Equal("How sync works", view.HowItWorks.Title);
            Assert.False(view.HowItWorks.IsOpen);
            view.HowItWorks.Toggle();
            Assert.True(view.HowItWorks.IsOpen);
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task TheSaveSyncViewSyncsTwoPcsAndSettlesAConflict()
    {
        await Session.Dispatch(async () =>
        {
            var (a, redA, blueA) = Scratch();
            var (b, redB, blueB) = Scratch();
            var folder = Path.Combine(Directory.CreateTempSubdirectory("tallgrass-sync-view-").FullName, "OneDrive", "Tallgrass");
            var saveA = LibrarySavePaths.BatterySavePath(redA);
            var saveB = LibrarySavePaths.BatterySavePath(redB);

            var viewA = NewSyncView(a, folder);
            Assert.Equal("Save sync is off. Choose a folder to turn it on.", Assert.Single(viewA.StateLines));
            await viewA.ChooseFolderAsync();
            Assert.Equal("Sync folder: " + Path.GetFullPath(folder), viewA.StateLines[0]);
            Assert.StartsWith("Last sync: ", viewA.StateLines[1], StringComparison.Ordinal);
            Assert.True(File.Exists(Path.Combine(folder, Path.GetRelativePath(a, saveA))));

            File.Copy(saveA, saveB, overwrite: true);   // both PCs start from the same save
            File.Copy(LibrarySavePaths.BatterySavePath(blueA), LibrarySavePaths.BatterySavePath(blueB), overwrite: true);
            var viewB = NewSyncView(b, folder);
            await viewB.ChooseFolderAsync();
            Assert.Equal(0, viewB.ConflictCount);
            File.WriteAllBytes(saveA, [.. File.ReadAllBytes(saveA).Select(x => (byte)(x ^ 1))]);
            File.WriteAllBytes(saveB, [.. File.ReadAllBytes(saveB).Select(x => (byte)(x ^ 2))]);
            var aBytes = File.ReadAllBytes(saveA);
            await viewA.SyncNowAsync();
            await viewB.SyncNowAsync();

            Assert.Equal(1, viewB.ConflictCount);
            Assert.Contains("changed on both PCs", viewB.ResultText, StringComparison.Ordinal);
            await viewB.ResolveAsync(Path.GetRelativePath(b, saveB).Replace("\\", "/"), keepMine: false);
            Assert.Equal(0, viewB.ConflictCount);
            Assert.Equal(aBytes, File.ReadAllBytes(saveB));

            var busy = NewSyncView(b, folder, gameOpen: true);
            await busy.SyncNowAsync();
            Assert.StartsWith("A game is open", busy.ResultText, StringComparison.Ordinal);

            busy.TurnOff();
            Assert.Equal("Save sync is off. Choose a folder to turn it on.", Assert.Single(busy.StateLines));
            return 0; // a value makes this the awaited overload (a plain async lambda is async void)
        }, CancellationToken.None);
    }

    [Fact]
    public async Task ASyncFolderInsideTheLibraryIsRefusedInTheView()
    {
        await Session.Dispatch(async () =>
        {
            var (a, _, _) = Scratch();
            var view = NewSyncView(a, Path.Combine(a, "sync"));
            await view.ChooseFolderAsync();
            Assert.StartsWith("The sync folder must be outside", view.ResultText, StringComparison.Ordinal);
            Assert.Null(new SaveSyncStore(a).Read().Folder);
            return 0; // a value makes this the awaited overload (a plain async lambda is async void)
        }, CancellationToken.None);
    }

    [Fact]
    public async Task TheLibraryWindowHasASaveSyncButtonAndDoesNotSyncWhenOff()
    {
        await Session.Dispatch(() =>
        {
            var dir = Directory.CreateTempSubdirectory("tallgrass-sync-window-").FullName;
            var window = new MainWindow(Path.Combine(dir, "library"), _ => { });
            window.Show();
            Assert.False(window.Syncing);
            Assert.Equal("Set up save sync", window.SaveSyncButton.Content);
            window.Close();
        }, CancellationToken.None);
    }
}
