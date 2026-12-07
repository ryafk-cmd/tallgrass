using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.VisualTree;
using Tallgrass.Core;
using Xunit;
using static Tallgrass.App.Tests.MainWindowSupport;
using static Tallgrass.App.Tests.MainWindowStructureSupport;
using static Tallgrass.App.Tests.PrintsViewSupport;

namespace Tallgrass.App.Tests;

/// <summary>Task V119-6: the Collection > Screenshots page. Runs on the shared headless session.</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed partial class ScreenshotsViewTests : HeadlessTestBase
{
    private static string WriteShot(string library, string title, DateTime when)
    {
        var folder = ScreenshotsFolder.Path(library);
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, ScreenshotsFolder.FileName(title, when));
        File.WriteAllBytes(path, PngWriter.Write(new byte[160 * 144 * 3], 160, 144));
        return path;
    }

    private static MenuItem ShotMenuItem(MainWindow window, int tile, string name) =>
        window.ScreenshotsPage!.GetVisualDescendants().OfType<Button>().Where(b => b.Name == "ScreenshotTile").ElementAt(tile)
            .ContextMenu!.Items.OfType<MenuItem>().Single(i => i.Name == name);

    [Fact]
    public async Task TheScreenshotsPageGroupsByGameSetsCoversAndDeletesOnlyAfterAsking()
    {
        await Session.Dispatch(() =>
        {
            var library = NewLibraryWithOneRedGame();
            var entry = new LibraryImporter(library).ReadManifest().Single();
            var opened = new List<string>();
            var binned = new List<string>();
            var window = new MainWindow(library, _ => { }) { OpenFolder = opened.Add, RecycleFile = p => { binned.Add(p); File.Delete(p); return true; } };
            window.Show();

            // Empty: the page shows its empty state. V200-14 step 2.5: Pictures live on the Game hub (plan row 12), not on Pokémon.
            window.GoTo(AppPage.Pokemon);
            Assert.Null(window.FindControl<Button>("ScreenshotsButton"));
            window.GoTo(AppPage.Screenshots);
            Assert.Equal("Back to Pokémon", window.FindControl<Button>("BackButton")!.Content);
            Assert.Equal(0, window.ScreenshotsPage!.Count);
            Assert.Equal(0, window.ScreenshotsPage.GroupCount);

            Click(PrintsButton(window, "ScreenshotsOpenFolderButton")!);
            Assert.Equal([ScreenshotsFolder.Path(library)], opened);

            // Populated: two games, three pictures.
            var older = WriteShot(library, entry.Title, new DateTime(2026, 10, 1, 9, 0, 0));
            var newer = WriteShot(library, entry.Title, new DateTime(2026, 10, 2, 9, 0, 0));
            WriteShot(library, "Some Other Game", new DateTime(2026, 10, 3, 9, 0, 0));
            window.GoTo(AppPage.Pokemon);
            window.GoTo(AppPage.Screenshots);
            Assert.Equal(3, window.ScreenshotsPage!.Count);
            Assert.Equal(2, window.ScreenshotsPage.GroupCount);

            // Set as cover works for a game in the library and is disabled for one that is not.
            var tiles = window.ScreenshotsPage.GetVisualDescendants().OfType<Button>().Count(b => b.Name == "ScreenshotTile");
            Assert.Equal(3, tiles);
            Assert.False(ShotMenuItem(window, 0, "ScreenshotSetCoverItem").IsEnabled);
            var cover = ShotMenuItem(window, 1, "ScreenshotSetCoverItem");
            Assert.True(cover.IsEnabled);
            cover.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(MenuItem.ClickEvent));
            Assert.True(CustomCover.Exists(library, entry));
            Assert.Contains("now the cover", window.ScreenshotsPage.Status);

            // Delete asks first: the first ask only names the picture, the file stays.
            window.ScreenshotsPage.AskDelete(newer);
            Assert.True(File.Exists(newer));
            Assert.Empty(binned);
            Assert.Contains("Recycle Bin", window.ScreenshotsPage.Status);

            // Asking for another picture moves the question; confirming deletes only the one asked about.
            window.ScreenshotsPage.AskDelete(older);
            window.ScreenshotsPage.ConfirmDelete();
            Assert.Equal([older], binned);
            Assert.False(File.Exists(older));
            Assert.True(File.Exists(newer));
            Assert.Equal(2, window.ScreenshotsPage.Count);

            // A refused bin keeps the file and says so.
            window.RecycleFile = _ => false;
            window.ScreenshotsPage.AskDelete(newer);
            window.ScreenshotsPage.ConfirmDelete();
            Assert.True(File.Exists(newer));
            Assert.Contains("kept", window.ScreenshotsPage.Status);
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }
}
