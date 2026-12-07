using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using Avalonia.VisualTree;
using Tallgrass.Core;
using Xunit;
using static Tallgrass.App.Tests.MainWindowSupport;
using static Tallgrass.App.Tests.CoverCardViewSupport;

namespace Tallgrass.App.Tests;

/// <summary>V200-7: launching a game from the library and the Continue state (split out of MainWindowTests). Runs on the shared headless session.</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed class LaunchAndPlayTests : HeadlessTestBase
{
    [Fact]
    public async Task SelectingAndPressingEnterLaunchesTheGame()
    {
        await Session.Dispatch(() =>
        {
            var launched = new List<LibraryEntry>();
            var libraryDir = NewLibraryWithOneRedGame();
            var window = new MainWindow(libraryDir, launched.Add);
            window.Show();
            try
            {
                var grid = window.CoverGrid!;
                window.SelectCard(0);
                window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);

                Assert.Single(launched);
                Assert.Equal("red.gb", launched[0].Title);
            }
            finally
            {
                window.Close();
            }
        }, CancellationToken.None);
    }

    [Fact]
    public async Task PlayedGameShowsContinueAndLastFrame()
    {
        await Session.Dispatch(() =>
        {
            var libraryDir = NewLibraryWithOneRedGame();
            var entry = new LibraryImporter(libraryDir).ReadManifest()[0];

            File.WriteAllBytes(LibrarySavePaths.BatterySavePath(libraryDir, entry), [1, 2, 3]);
            var statesFolder = LibrarySavePaths.SaveStateFolder(libraryDir, entry);
            Directory.CreateDirectory(statesFolder);
            var thumbnailPath = SaveStateManager.ThumbnailPath(statesFolder, SaveStateManager.QuickSlot);
            File.WriteAllBytes(thumbnailPath, PngWriter.Write(Stripes(160 * 144 * 3), 160, 144)); // V200-10: a black frame is rejected

            var window = new MainWindow(libraryDir, _ => { });
            window.Show();
            try
            {
                var grid = window.CoverGrid!;
                var container = grid.CardViews[0];
                var texts = container.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text).ToList();
                Assert.Contains(" · saved just now", texts); // V200-19 LF5 H3b: the saved time joins the tile's line with its " · "
                Assert.Contains("red.gb", texts);
                LoadCovers([container]);
                Assert.Equal(CoverPicture.Resume, container.Picture);
                Assert.Contains(container.GetVisualDescendants().OfType<Border>(), b => b.Background is Avalonia.Media.ImageBrush);
            }
            finally
            {
                window.Close();
            }
        }, CancellationToken.None);
    }

    [Fact]
    public async Task UnplayedGameShowsOnlyTitle()
    {
        await Session.Dispatch(() =>
        {
            var libraryDir = NewLibraryWithOneRedGame();
            var window = new MainWindow(libraryDir, _ => { });
            window.Show();
            try
            {
                var grid = window.CoverGrid!;
                var container = grid.CardViews[0];
                var texts = container.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text).ToList();
                Assert.Contains(" · not played yet", texts); // V200-19 LF5 H3b: the saved time joins the tile's line with its " · "
                Assert.Contains("red.gb", texts);
                LoadCovers([container]);
                Assert.Equal(CoverPicture.Designed, container.Picture);
                Assert.DoesNotContain(container.GetVisualDescendants().OfType<Border>(), b => b.Background is Avalonia.Media.ImageBrush);
            }
            finally
            {
                window.Close();
            }
        }, CancellationToken.None);
    }

    [Fact]
    public async Task EnterWithNothingSelectedLaunchesNothing()
    {
        await Session.Dispatch(() =>
        {
            var launched = new List<LibraryEntry>();
            var libraryDir = NewLibraryWithOneRedGame();
            var window = new MainWindow(libraryDir, launched.Add);
            window.Show();
            try
            {
                window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);

                Assert.Empty(launched);
            }
            finally
            {
                window.Close();
            }
        }, CancellationToken.None);
    }

    [Fact]
    public async Task LaunchIsGuardedAgainstKeyRepeatAndReportsAStartFailure()
    {
        await Session.Dispatch(() =>
        {
            var libraryDir = NewLibraryWithOneRedGame();
            var entry = new LibraryImporter(libraryDir).ReadManifest()[0];

            var starts = 0;
            var window = new MainWindow(libraryDir, new GameLauncher(_ => { starts++; return () => true; }), logFolder: Path.Combine(libraryDir, "logs"));
            window.Show();
            try
            {
                Assert.True(window.Activate(entry));
                Assert.True(window.Activate(entry)); // key-repeat / double-click: the controller reports it, the guard drops it
                Assert.Equal(1, starts);
            }
            finally
            {
                window.Close();
            }

            var failing = new MainWindow(libraryDir, new GameLauncher(_ => throw new FileNotFoundException("player missing"), debounce: TimeSpan.Zero), logFolder: Path.Combine(libraryDir, "logs"));
            failing.Show();
            try
            {
                failing.Activate(entry);
                Assert.Contains("Could not start the game", failing.StatusMessage);
                Assert.Contains("player missing", failing.StatusMessage);
            }
            finally
            {
                failing.Close();
            }
        }, CancellationToken.None);
    }

    [Fact]
    public async Task BlankSaveDoesNotShowContinue()
    {
        await Session.Dispatch(() =>
        {
            var libraryDir = NewLibraryWithOneRedGame();
            var entry = new LibraryImporter(libraryDir).ReadManifest()[0];
            File.WriteAllBytes(LibrarySavePaths.BatterySavePath(libraryDir, entry), Enumerable.Repeat((byte)0xFF, 32 * 1024).ToArray());

            var window = new MainWindow(libraryDir, _ => { });
            window.Show();
            try
            {
                var container = window.CoverGrid!.CardViews[0];
                var texts = container.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text).ToList();
                Assert.Equal("not played yet", container.SavedText);
                Assert.DoesNotContain("CONTINUE", texts);
            }
            finally
            {
                window.Close();
            }
        }, CancellationToken.None);
    }
}
