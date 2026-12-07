using Avalonia.Controls;
using Avalonia.LogicalTree;
using Tallgrass.Core;
using Xunit;

namespace Tallgrass.App.Tests;

/// <summary>Task V200-15 step 5: Settings > Library "Library folder" (shows the folder, moves it, refuses a bad target, never writes
/// the real pointer from a test window) and the Game hub's Storage section. Scratch temp folders only; the restart is replaced.</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed class LibraryFolderTests : HeadlessTestBase
{
    private static (MainWindow Window, string Dir, string Library) Open()
    {
        var dir = Directory.CreateTempSubdirectory("tallgrass-v200-15-move-").FullName;
        var library = Path.Combine(dir, "library");
        var window = new MainWindow(library, _ => { }, migration: null, logFolder: Path.Combine(dir, "logs"));
        window.Show();
        return (window, dir, library);
    }

    private static async Task AddRed(MainWindow window, string dir)
    {
        var rom = Path.Combine(dir, "red.gb");
        var h = new byte[0x8000];
        System.Text.Encoding.ASCII.GetBytes("POKEMON RED").CopyTo(h, 0x134);
        h[0x104] = 0xCE; h[0x105] = 0xED; h[0x106] = 0x66; h[0x107] = 0x66;
        File.WriteAllBytes(rom, h);
        await window.ImportPathsAsync([rom]);
    }

    [Fact]
    public async Task MoveLibraryCopiesChecksPointsAndRestartsAndShowsTheFolder()
    {
        await Session.Dispatch(async () =>
        {
            var (window, dir, library) = Open();
            await AddRed(window, dir);
            var appHome = Path.Combine(dir, "AppData", "Tallgrass");
            var target = Path.Combine(dir, "D", "Tallgrass Library");
            var restarts = 0;
            window.LibraryPointerHomeOverride = appHome;
            window.LibraryMoveFolderPicker = () => Task.FromResult<string?>(target);
            window.LibraryFreeBytes = _ => long.MaxValue / 2;
            window.RestartOverride = () => restarts++;
            window.GoTo(AppPage.Settings);
            window.OpenSettingsSectionForTest("library");
            Assert.Equal(library, window.FindControl<TextBlock>("LibraryFolderPath")!.Text);
            Assert.True(window.FindControl<Border>("LibraryFolderRow")!.IsEffectivelyVisible);

            await window.MoveLibraryAsync();

            Assert.Equal(1, restarts);
            Assert.False(Directory.Exists(library));
            Assert.True(File.Exists(Path.Combine(target, "library.json")));
            Assert.Equal(target, LibraryLocation.ReadPointer(appHome));
            Assert.Equal(target, window.FindControl<TextBlock>("LibraryFolderPath")!.Text);
            Assert.StartsWith("Moved the library to ", window.FindControl<TextBlock>("LibraryMoveStatus")!.Text, StringComparison.Ordinal);
            Assert.False(window.FindControl<ProgressBar>("LibraryMoveProgress")!.IsVisible);
            window.Close();
            return 0;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task GamesAddedWhileTheLibraryMovesAreRefusedNotLostWithTheOldFolder()
    {
        await Session.Dispatch(async () =>
        {
            var (window, dir, _) = Open();
            await AddRed(window, dir);
            var target = Path.Combine(dir, "D", "Tallgrass Library");
            window.LibraryPointerHomeOverride = Path.Combine(dir, "AppData", "Tallgrass");
            window.LibraryMoveFolderPicker = () => Task.FromResult<string?>(target);
            window.LibraryFreeBytes = _ => long.MaxValue / 2;
            window.RestartOverride = () => { };
            var blue = Path.Combine(dir, "blue.gb");
            var bytes = File.ReadAllBytes(Path.Combine(dir, "red.gb"));
            System.Text.Encoding.ASCII.GetBytes("POKEMON BLUE").CopyTo(bytes, 0x134);
            File.WriteAllBytes(blue, bytes);

            var moving = window.MoveLibraryAsync(); // runs up to the copy, which is on a worker thread
            await window.ImportPathsAsync([blue]);
            Assert.Equal("The library is moving. Add games and pictures after it finishes.", window.StatusMessage);
            await moving;

            Assert.StartsWith("Moved the library to ", window.FindControl<TextBlock>("LibraryMoveStatus")!.Text, StringComparison.Ordinal);
            Assert.Single(Directory.EnumerateFiles(target, "*.gb", SearchOption.AllDirectories)); // Red only: Blue was not added
            Assert.True(File.Exists(blue)); // the player's own file is untouched
            window.Close();
            return 0;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task AMissingLibraryDriveSaysSoAndRetryOrChooseFolderStartAgainWithoutCreatingAnything()
    {
        await Session.Dispatch(async () =>
        {
            var dir = Directory.CreateTempSubdirectory("tallgrass-v200-19-missing-").FullName;
            var appHome = Path.Combine(dir, "AppData", "Tallgrass");
            var missing = Path.Combine(dir, "D", "Tallgrass Library");
            LibraryLocation.WritePointer(appHome, missing);

            var notice = new MissingLibraryWindow(missing, appHome);
            notice.Show();
            Assert.Equal(MissingLibraryWindow.FolderHeadingText, notice.Heading); // the scratch drive is there; only the folder is gone
            var message = notice.GetLogicalDescendants().OfType<TextBlock>().Single(t => t.Name == "MissingLibraryMessage").Text!;
            Assert.Contains("no longer on drive " + Path.GetPathRoot(dir)![0] + ". ", message, StringComparison.Ordinal); // V200-19 LF D9: not "C::"
            Assert.DoesNotContain("::", message, StringComparison.Ordinal);
            Assert.Equal("Library folder: " + missing, notice.FolderText);
            // V200-19 LF4 G5: the path breaks only after a separator (it broke after "C:"), and the window is called Tallgrass.
            var pieces = notice.GetLogicalDescendants().OfType<WrapPanel>().Single(p => p.Name == "MissingLibraryFolder").Children.OfType<TextBlock>().Select(t => t.Text!).ToList();
            Assert.Equal(missing, string.Concat(pieces.Skip(1)));
            Assert.All(pieces.Skip(1).SkipLast(1), p => Assert.True(p.EndsWith('\\') || p.EndsWith('/'), p));
            Assert.Equal(MissingLibraryWindow.AppTitle, notice.Title);
            Assert.Equal(["Retry", "Choose folder", "Close"], notice.GetLogicalDescendants().OfType<Button>().Where(b => b.IsVisible).Select(b => b.Content as string).OfType<string>());
            notice.Retry();
            Assert.StartsWith("Still not found.", notice.StatusText, StringComparison.Ordinal);
            Assert.False(notice.StartAgain);
            Assert.False(Directory.Exists(missing)); // nothing created
            Assert.Equal(missing, LibraryLocation.ReadPointer(appHome)); // pointer kept

            var other = Directory.CreateDirectory(Path.Combine(dir, "other")).FullName;
            File.WriteAllText(Path.Combine(other, "notes.txt"), "x");
            notice.FolderPicker = () => Task.FromResult<string?>(other);
            await notice.ChooseAsync();
            Assert.StartsWith("That folder is not a Tallgrass library", notice.StatusText, StringComparison.Ordinal);
            Assert.Equal(missing, LibraryLocation.ReadPointer(appHome));

            var found = Directory.CreateDirectory(Path.Combine(dir, "E", "Library")).FullName;
            File.WriteAllText(Path.Combine(found, "library.json"), "[]");
            notice.FolderPicker = () => Task.FromResult<string?>(found);
            await notice.ChooseAsync();
            Assert.True(notice.StartAgain);
            Assert.Equal(found, LibraryLocation.ReadPointer(appHome));

            var back = new MissingLibraryWindow(missing, appHome);
            back.Show();
            Directory.CreateDirectory(missing); // V200-19 G1: an empty folder at the old path is not the library
            back.Retry();
            Assert.False(back.StartAgain);
            File.WriteAllText(Path.Combine(missing, "library.json"), "[]"); // the drive is plugged in again
            back.Retry();
            Assert.True(back.StartAgain);
            return 0;
        }, CancellationToken.None);
    }

    /// <summary>V200-19 G1: an empty folder starts a new library only after a second, explicit press; the old place is kept.</summary>
    [Fact]
    public async Task ChoosingAnEmptyFolderAsksFirstAndKeepsTheOldPlace()
    {
        await Session.Dispatch(async () =>
        {
            var dir = Directory.CreateTempSubdirectory("tallgrass-v200-19-g-").FullName;
            var appHome = Path.Combine(dir, "AppData", "Tallgrass");
            var missing = Path.Combine(dir, "D", "Tallgrass Library");
            LibraryLocation.WritePointer(appHome, missing);
            var empty = Directory.CreateDirectory(Path.Combine(dir, "fresh")).FullName;
            var notice = new MissingLibraryWindow(missing, appHome) { FolderPicker = () => Task.FromResult<string?>(empty) };
            notice.Show();
            var startNew = notice.GetLogicalDescendants().OfType<Button>().Single(b => b.Name == "MissingLibraryStartNewButton");
            Assert.False(startNew.IsVisible);

            await notice.ChooseAsync();

            Assert.False(notice.StartAgain);
            Assert.Equal(missing, LibraryLocation.ReadPointer(appHome)); // nothing changed yet
            Assert.StartsWith("That folder is empty.", notice.StatusText, StringComparison.Ordinal);
            Assert.True(startNew.IsVisible);

            startNew.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));

            Assert.True(notice.StartAgain);
            Assert.Equal(empty, LibraryLocation.ReadPointer(appHome));
            Assert.True(LibraryLocation.IsLibrary(empty)); // the next start opens it instead of asking again
            Assert.Equal(missing, File.ReadAllText(Path.Combine(appHome, LibraryLocation.PreviousPointerFileName)).Trim());
            return 0;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task AnUnreadablePointerAndAFolderWithNoLibrarySayWhatIsWrong()
    {
        await Session.Dispatch(() =>
        {
            var dir = Directory.CreateTempSubdirectory("tallgrass-v200-19-g-").FullName;
            var appHome = Path.Combine(dir, "AppData", "Tallgrass");
            var pointer = Path.Combine(appHome, LibraryLocation.PointerFileName);
            var unreadable = new MissingLibraryWindow(new MissingLibraryInfo(pointer, MissingLibraryKind.PointerUnreadable), appHome);
            Assert.Equal(MissingLibraryWindow.PointerHeadingText, unreadable.Heading);
            Directory.CreateDirectory(appHome);
            File.WriteAllText(pointer, "not a path");
            unreadable.Retry();
            Assert.False(unreadable.StartAgain);
            var library = Directory.CreateDirectory(Path.Combine(dir, "E", "Lib")).FullName;
            File.WriteAllText(Path.Combine(library, "library.json"), "[]");
            LibraryLocation.WritePointer(appHome, library);
            unreadable.Retry();
            Assert.True(unreadable.StartAgain);

            var foreign = Directory.CreateDirectory(Path.Combine(dir, "F", "Lib")).FullName;
            var notALibrary = new MissingLibraryWindow(new MissingLibraryInfo(foreign, MissingLibraryKind.NotALibrary), appHome);
            Assert.Equal(MissingLibraryWindow.NotALibraryHeadingText, notALibrary.Heading);
            notALibrary.Retry();
            Assert.False(notALibrary.StartAgain);
            return Task.FromResult(0);
        }, CancellationToken.None);
    }

    /// <summary>Renders the missing-library window, Dark and Light. Saves PNGs to docs/screens/V200-19/headless when TALLGRASS_SHOTS=1
    /// (headless render: the real start-up path reads the real app data folder, which a picture run must never write).</summary>
    [Fact]
    public async Task TheMissingLibraryWindowDrawsInBothThemes()
    {
        var save = Environment.GetEnvironmentVariable("TALLGRASS_SHOTS") == "1";
        var outDir = Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(MainWindowQaPicturesSupport.QaOutDir())!)!, "docs", "screens", "V200-19", "headless");
        if (save)
        {
            Directory.CreateDirectory(outDir);
        }

        await Session.Dispatch(() =>
        {
            foreach (var theme in new[] { ThemeChoice.Dark, ThemeChoice.Light })
            {
                Ui.ApplyTheme(Avalonia.Application.Current!, theme);
                var dir = Directory.CreateTempSubdirectory("tallgrass-v200-19-shot-").FullName;
                var notice = new MissingLibraryWindow(@"Q:\Games\Tallgrass Library", Path.Combine(dir, "AppData"));
                notice.Show();
                Assert.StartsWith("Your library is on drive Q, which", notice.GetLogicalDescendants().OfType<TextBlock>().Single(t => t.Name == "MissingLibraryMessage").Text, StringComparison.Ordinal);
                var file = Path.Combine(outDir, $"missing-library-{theme.ToString().ToLowerInvariant()}.png");
                var size = MainWindowQaPicturesSupport.SaveQaFrame(notice, save && !File.Exists(file) ? file : Path.GetTempFileName());
                Assert.True(size.Width >= 500 && size.Height >= 200);
                notice.Close();
            }

            Ui.ApplyTheme(Avalonia.Application.Current!, ThemeChoice.Dark);
            return Task.FromResult(0);
        }, CancellationToken.None);
    }

    [Fact]
    public async Task TheLibraryDoesNotMoveWhileABackupRestoreOrProfileChangeIsRunning()
    {
        // V200-19 I1: a restore writes into the library; a move started under it would leave its late files in the old folder.
        await Session.Dispatch(async () =>
        {
            var (window, dir, library) = Open();
            await AddRed(window, dir);
            var appHome = Path.Combine(dir, "AppData", "Tallgrass");
            var picked = 0;
            window.LibraryPointerHomeOverride = appHome;
            window.LibraryMoveFolderPicker = () => { picked++; return Task.FromResult<string?>(Path.Combine(dir, "D", "Tallgrass Library")); };
            window.LibraryFreeBytes = _ => long.MaxValue / 2;
            window.RestartOverride = () => { };
            window.LibraryBusy = true;

            await window.MoveLibraryAsync();

            Assert.Equal(0, picked);
            Assert.Equal("A backup, restore or profile change is running. Wait for it to finish, then move the library.",
                window.FindControl<TextBlock>("LibraryMoveStatus")!.Text);
            Assert.True(window.LibraryBusy); // the move never touched the other job's busy state
            Assert.True(File.Exists(Path.Combine(library, "library.json")));
            Assert.Null(LibraryLocation.ReadPointer(appHome));
            window.LibraryBusy = false;
            window.Close();
            return 0;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task WhileTheLibraryMovesNoOtherPageAndNoSaveSyncCanStart()
    {
        // V200-19 I1/I2: Library care (backup, restore), Profiles, the Vault and save sync all write into the library.
        await Session.Dispatch(async () =>
        {
            var (window, dir, _) = Open();
            await AddRed(window, dir);
            window.LibraryPointerHomeOverride = Path.Combine(dir, "AppData", "Tallgrass");
            window.LibraryMoveFolderPicker = () => Task.FromResult<string?>(Path.Combine(dir, "D", "Tallgrass Library"));
            window.LibraryFreeBytes = _ => long.MaxValue / 2;
            window.RestartOverride = () => { };
            window.GoTo(AppPage.Settings);
            window.OpenSettingsSectionForTest("library");

            var moving = window.MoveLibraryAsync(); // runs up to the copy, which is on a worker thread
            window.GoTo(AppPage.LibraryCare);
            Assert.Equal(AppPage.Settings, window.CurrentPage);
            Assert.Equal("The library is moving; stay on this page until it finishes (or press Stop).", window.StatusMessage);
            window.FindControl<Button>("SaveSyncButton")!.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            Assert.Empty(window.OwnedWindows);
            Assert.Equal("The library is moving. Set up save sync after it finishes.", window.StatusMessage);
            await moving;

            Assert.StartsWith("Moved the library to ", window.FindControl<TextBlock>("LibraryMoveStatus")!.Text, StringComparison.Ordinal);
            window.Close();
            return 0;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task AFolderWithFilesIsRefusedAndTheLibraryStaysAsItWas()
    {
        await Session.Dispatch(async () =>
        {
            var (window, dir, library) = Open();
            await AddRed(window, dir);
            var busy = Path.Combine(dir, "busy");
            Directory.CreateDirectory(busy);
            File.WriteAllText(Path.Combine(busy, "keep.txt"), "someone else's");
            var restarts = 0;
            window.LibraryPointerHomeOverride = Path.Combine(dir, "AppData", "Tallgrass");
            window.LibraryMoveFolderPicker = () => Task.FromResult<string?>(busy);
            window.RestartOverride = () => restarts++;

            await window.MoveLibraryAsync();

            Assert.Equal(0, restarts);
            Assert.Equal("That folder already has files in it. Pick an empty folder or make a new one.", window.FindControl<TextBlock>("LibraryMoveStatus")!.Text);
            Assert.True(File.Exists(Path.Combine(library, "library.json")));
            Assert.Equal(["keep.txt"], Directory.EnumerateFileSystemEntries(busy).Select(Path.GetFileName));
            Assert.Null(LibraryLocation.ReadPointer(Path.Combine(dir, "AppData", "Tallgrass")));
            window.Close();
            return 0;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task AWindowWhoseLibraryIsNotTheMainOneNeverMovesItOrWritesTheRealPointer()
    {
        await Session.Dispatch(async () =>
        {
            var (window, dir, library) = Open();
            var picked = false;
            var restarts = 0;
            window.LibraryMoveFolderPicker = () => { picked = true; return Task.FromResult<string?>(Path.Combine(dir, "new")); };
            window.RestartOverride = () => restarts++;

            await window.MoveLibraryAsync();

            Assert.False(picked);
            Assert.Equal(0, restarts);
            Assert.False(string.IsNullOrEmpty(window.FindControl<TextBlock>("LibraryMoveStatus")!.Text));
            Assert.False(Directory.Exists(Path.Combine(dir, "new")));
            window.Close();
            return 0;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task TheGameHubSettingsTabSaysTheGamesDiskUse()
    {
        await Session.Dispatch(async () =>
        {
            var (window, dir, library) = Open();
            await AddRed(window, dir);
            var entry = Assert.Single(new LibraryImporter(library).ReadManifest());
            File.WriteAllBytes(Path.Combine(library, Path.ChangeExtension(entry.LibraryFileName, ".sav")), new byte[0x2000]);
            window.SelectCard(0);
            window.SelectGameTab(GameTab.Settings);

            var line = window.GetLogicalDescendants().OfType<TextBlock>().Single(t => t.Name == "GameStorageLine");
            Assert.Equal(GameStorage.Measure(library, entry).Describe(), line.Text);
            Assert.Contains("its saves and save states 8 KB", line.Text, StringComparison.Ordinal);
            Assert.True(line.IsEffectivelyVisible);
            window.Close();
            return 0;
        }, CancellationToken.None);
    }
}
