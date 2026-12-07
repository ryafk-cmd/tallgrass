using Avalonia.Controls;
using Avalonia.Input;
using Tallgrass.Core;
using Xunit;
using static Tallgrass.App.Tests.MainWindowGamepadSupport;
using static Tallgrass.App.Tests.MainWindowQaPicturesSupport;

namespace Tallgrass.App.Tests;

/// <summary>Task V200-17 step 3: the Add games tile at the end of Big Picture's All row opens the pad folder browser; the pad (and the
/// keys) walk a scratch folder tree, "Use this folder" hands it to the V200-15 folder import, and Big Picture shows the new games.</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed class PadFolderBrowserTests : HeadlessTestBase
{
    private static void WriteGb(string path, string title)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var h = new byte[0x8000];
        System.Text.Encoding.ASCII.GetBytes(title).CopyTo(h, 0x134);
        h[0x104] = 0xCE; h[0x105] = 0xED; h[0x106] = 0x66; h[0x107] = 0x66;
        File.WriteAllBytes(path, h);
    }

    private static void Key(MainWindow window, Key key) =>
        window.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = key, Source = window });

    /// <summary>V200-19 C2 (look rules 8 and 12): the rows fill the left column and the right column says what Tallgrass picks up, as
    /// headings and lines on the ground (no card), from the import's own list of file types.</summary>
    [Fact]
    public async Task TheBrowserUsesTheWidthTheRowsOnTheLeftAndWhatTallgrassFindsOnTheRight()
    {
        await Session.Dispatch(() =>
        {
            var browser = new PadFolderBrowser(FolderBrowser.Open([new FolderRow("Desktop", @"C:\Users\Player\Desktop")]), _ => { }, () => { });
            Assert.Equal(
                ["Games it finds", "Game Boy", "Game Boy Color", "Game Boy Advance", "Nintendo DS", "Nintendo 3DS",
                    "Files: " + string.Join(" ", LibraryImportBatch.PickerExtensions), "How it works",
                    "Open a place, then a folder, and choose Use this folder. Tallgrass adds every game in it, sub-folders too."],
                browser.AsideTexts);
            Assert.Equal(["Desktop"], browser.RowNames);
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task ThePadOpensTheBrowserFromTheAddGamesTileWalksTheTreeAndImportsTheChosenFolder()
    {
        await Session.Dispatch(async () =>
        {
            var scratch = Directory.CreateTempSubdirectory("tallgrass-v200-17-pad-").FullName;
            WriteGb(Path.Combine(scratch, "my games", "red.gb"), "POKEMON RED");
            WriteGb(Path.Combine(scratch, "my games", "old", "blue.gb"), "POKEMON BLUE");
            File.WriteAllText(Path.Combine(scratch, "my games", "notes.txt"), "not a game");
            var library = QaSampleLibrary(ThemeChoice.Dark);
            var window = new MainWindow(library, _ => { });
            window.Show();
            window.PadBrowserPlaces = [new FolderRow("Scratch", scratch)];
            var pad = new FakePad();
            window.StartGamepad(pad);
            var ms = 0;

            window.OpenTv();
            var tv = window.Tv!;
            Assert.True(tv.HasAddTile);
            Assert.Equal(5, tv.CardCount);
            for (var i = 0; i < 6; i++)
            {
                Tap(window, pad, GamepadButton.DpadRight, ref ms);
            }

            Assert.True(tv.Shelf.OnAddTile);
            Assert.Equal("Add games", tv.SelectedTitle);
            Assert.Contains("Choose", tv.LegendTexts);

            Tap(window, pad, GamepadButton.South, ref ms);
            var browser = window.PadBrowser!;
            Assert.Same(browser, window.FindControl<ContentControl>("TvHost")!.Content);
            Assert.Equal(["Scratch"], browser.RowNames);

            Tap(window, pad, GamepadButton.South, ref ms); // into Scratch
            Assert.Equal([FolderBrowser.UseThisFolder, "my games"], browser.RowNames);
            Tap(window, pad, GamepadButton.DpadDown, ref ms);
            Tap(window, pad, GamepadButton.South, ref ms); // into "my games"
            Assert.Equal([FolderBrowser.UseThisFolder, "old"], browser.RowNames);
            Tap(window, pad, GamepadButton.East, ref ms); // B: up a level, on the folder it came from
            Assert.Equal("my games", browser.PickedRow);
            Assert.True(window.IsTvOpen);

            Tap(window, pad, GamepadButton.South, ref ms);
            Assert.Equal(FolderBrowser.UseThisFolder, browser.PickedRow);
            Tap(window, pad, GamepadButton.South, ref ms); // Use this folder: the import starts, Big Picture is back
            Assert.Null(window.PadBrowser);
            Assert.True(window.IsTvOpen);
            for (var i = 0; i < 200 && (window.LastImport is null || window.Tv?.CardCount != 7); i++)
            {
                await Task.Delay(25);
            }

            var summary = window.LastImport!;
            Assert.Equal(2, summary.Imported.Count); // sub-folders too
            // V200-19 LF5 H2: since G3 a file that is not a game type is left out by name (never opened), not skipped with a reason
            Assert.Empty(summary.Skipped);
            Assert.Equal(1, summary.LeftOut);
            Assert.Equal([Path.Combine(scratch, "my games", "notes.txt")], summary.LeftOutFiles); // the notes file, named in the report
            Assert.True(window.IsTvOpen);
            Assert.Equal(7, window.Tv!.CardCount); // Big Picture shows the new games
            Assert.True(window.Tv.HasAddTile);
            window.Close();
            return 0; // V200-19 LF5 H2: a value makes this Dispatch<Task<int>>: awaited (a plain async lambda is not awaited past its first await)
        }, CancellationToken.None);
    }

    /// <summary>V200-17 step 4: X chooses the folder shown from any row (the prompts say so inside a folder, not on the places list),
    /// and after an import that skipped files X in Big Picture opens the skipped-files report while the toast offers it.</summary>
    [Fact]
    public async Task XUsesTheShownFolderAndThenOpensTheSkippedFilesReportInBigPicture()
    {
        await Session.Dispatch(async () =>
        {
            var scratch = Directory.CreateTempSubdirectory("tallgrass-v200-17-x-").FullName;
            WriteGb(Path.Combine(scratch, "my games", "red.gb"), "POKEMON RED");
            WriteGb(Path.Combine(scratch, "my games", "blue.gb"), "POKEMON BLUE");
            File.WriteAllText(Path.Combine(scratch, "my games", "notes.txt"), "not a game");
            Directory.CreateDirectory(Path.Combine(scratch, "my games", "empty"));
            var window = new MainWindow(QaSampleLibrary(ThemeChoice.Dark), _ => { });
            window.Show();
            window.PadBrowserPlaces = [new FolderRow("Scratch", scratch)];
            var reports = new List<ImportSummary>();
            window.ImportReportShower = reports.Add;
            var pad = new FakePad();
            window.StartGamepad(pad);
            var ms = 0;

            window.OpenTv();
            Tap(window, pad, GamepadButton.West, ref ms); // nothing to report yet: X does nothing
            Assert.Empty(reports);
            window.Tv!.Step(99);
            Tap(window, pad, GamepadButton.South, ref ms);
            var browser = window.PadBrowser!;
            Assert.DoesNotContain("Use this folder", browser.LegendTexts); // the places list has no folder to use
            Tap(window, pad, GamepadButton.West, ref ms);
            Assert.Same(browser, window.PadBrowser);

            Tap(window, pad, GamepadButton.South, ref ms); // into Scratch
            Tap(window, pad, GamepadButton.DpadDown, ref ms);
            Tap(window, pad, GamepadButton.South, ref ms); // into "my games"
            Assert.Equal(["Open or choose", "Use this folder", "Up a level"], browser.LegendTexts);
            Assert.Equal(FolderBrowser.UseThisFolder, browser.PickedRow);
            Tap(window, pad, GamepadButton.DpadDown, ref ms);
            Assert.Equal("empty", browser.PickedRow); // not on the "Use this folder" row
            Tap(window, pad, GamepadButton.West, ref ms); // X: the folder shown is chosen anyway
            Assert.Null(window.PadBrowser);
            for (var i = 0; i < 200 && (window.LastImport is null || window.Tv?.CardCount != 7); i++)
            {
                await Task.Delay(25);
            }

            Assert.Equal(2, window.LastImport!.Imported.Count);
            Assert.Contains("Skipped files", window.Tv!.LegendTexts);
            Tap(window, pad, GamepadButton.West, ref ms);
            Assert.Same(window.LastImport, Assert.Single(reports));
            window.Close();
            return 0; // V200-19 LF5 H2: a value makes this Dispatch<Task<int>>: awaited (a plain async lambda is not awaited past its first await)
        }, CancellationToken.None);
    }

    /// <summary>V200-17 step 4: the real app reads the library after the window opens, so Big Picture (TV mode on) is built again once the
    /// games are in; never while the folder browser shows.</summary>
    [Fact]
    public async Task BigPictureIsBuiltAgainWhenTheLibraryLoadsButNotUnderTheFolderBrowser()
    {
        await Session.Dispatch(() =>
        {
            var window = new MainWindow(QaSampleLibrary(ThemeChoice.Dark), _ => { });
            window.Show();
            window.OpenTv();
            var first = window.Tv!;
            window.TvLibraryLoaded();
            Assert.NotSame(first, window.Tv);
            Assert.Same(window.Tv, window.FindControl<ContentControl>("TvHost")!.Content);
            Assert.Equal(5, window.Tv!.CardCount);

            window.Tv.Step(99);
            window.OpenPadBrowser();
            var browser = window.PadBrowser!;
            window.TvLibraryLoaded();
            Assert.Same(browser, window.FindControl<ContentControl>("TvHost")!.Content);
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task TheKeysDriveTheBrowserAndEscFromThePlacesGoesBackToBigPicture()
    {
        await Session.Dispatch(() =>
        {
            var scratch = Directory.CreateTempSubdirectory("tallgrass-v200-17-keys-").FullName;
            Directory.CreateDirectory(Path.Combine(scratch, "roms"));
            var library = QaSampleLibrary(ThemeChoice.Dark);
            var window = new MainWindow(library, _ => { });
            window.Show();
            window.PadBrowserPlaces = [new FolderRow("Scratch", scratch)];
            window.OpenTv();
            var tv = window.Tv!;
            tv.Step(99); // the Add games tile is the last place of the All row
            Key(window, Avalonia.Input.Key.Enter);
            var browser = window.PadBrowser!;
            Key(window, Avalonia.Input.Key.Enter);
            Key(window, Avalonia.Input.Key.Down);
            Assert.Equal("roms", browser.PickedRow);
            Key(window, Avalonia.Input.Key.Escape); // up to the places
            Assert.Null(browser.Model.Folder);
            Key(window, Avalonia.Input.Key.Escape); // and out, back to Big Picture on the tile
            Assert.Null(window.PadBrowser);
            Assert.Same(tv, window.Tv);
            Assert.Same(tv, window.FindControl<ContentControl>("TvHost")!.Content);
            Assert.True(tv.Shelf.OnAddTile);
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }
}
