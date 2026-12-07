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

/// <summary>V200-7: the library shelves: filter chips, search, imports and the empty library (split out of MainWindowTests). Runs on the shared headless session.</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed class LibraryShelvesWindowTests : HeadlessTestBase
{
    [Fact]
    public async Task FilterChipsNarrowTheShelvesSearchComposesAndClearRestores()
    {
        await Session.Dispatch(() =>
        {
            // One Game Boy game and one DS game in the same library.
            var gbLibrary = NewLibraryWithOneRedGame();
            var dsLibrary = NewLibraryWithOneDiamondGame();
            var dsRom = Directory.GetFiles(Path.Combine(dsLibrary, ".."), "diamond.nds.src").Single();
            new LibraryImporter(gbLibrary).Import(dsRom, _ => false);

            var window = new MainWindow(gbLibrary, _ => { });
            window.Show();
            try
            {
                Assert.Equal(2, window.Shelves.Count);
                Assert.Contains("Game Boy", window.ChipLabels);
                Assert.Contains("Nintendo DS", window.ChipLabels);
                Assert.Contains("Has a save", window.ChipLabels);
                Assert.False(window.FindControl<Button>("ClearFiltersButton")!.IsVisible);

                window.ClickChip("Nintendo DS");
                var shelf = Assert.Single(window.Shelves);
                Assert.Equal(GameSystem.NintendoDS, shelf.System);
                Assert.Single(window.CoverGrid!.CardViews);
                Assert.True(window.FindControl<Button>("ClearFiltersButton")!.IsVisible);

                // Search composes with the chip: a DS game whose title lacks the word shows nothing, with an explanation.
                window.FindControl<TextBox>("SearchBox")!.Text = "red";
                Assert.Empty(window.Shelves);
                Assert.Contains(window.FindControl<StackPanel>("ShelvesPanel")!.Children.OfType<TextBlock>(),
                    b => b.Text!.StartsWith("No games match", StringComparison.Ordinal));

                window.ClickChip("Nintendo DS"); // toggles the chip off; search "red" now finds the Game Boy game
                Assert.Equal(GameSystem.GameBoy, Assert.Single(window.Shelves).System);

                window.FindControl<Button>("ClearFiltersButton")!.RaiseEvent(
                    new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
                Assert.True(window.Filter.IsEmpty);
                Assert.Equal("", window.FindControl<TextBox>("SearchBox")!.Text);
                Assert.Equal(2, window.Shelves.Count);
            }
            finally
            {
                window.Close();
            }
        }, CancellationToken.None);
    }

    [Fact]
    public async Task FilterChipsSitBehindOneFilterButtonThatCountsWhatIsOn()
    {
        await Session.Dispatch(() =>
        {
            var gbLibrary = NewLibraryWithOneRedGame();
            var dsLibrary = NewLibraryWithOneDiamondGame();
            var dsRom = Directory.GetFiles(Path.Combine(dsLibrary, ".."), "diamond.nds.src").Single();
            new LibraryImporter(gbLibrary).Import(dsRom, _ => false);

            var window = new MainWindow(gbLibrary, _ => { });
            window.Show();
            try
            {
                // V200-13 (Manager, item A): Filter lives in the All games row's More menu.
                var more = window.FindControl<Button>("AllGamesMoreButton")!;
                var item = Assert.IsType<MenuFlyout>(more.Flyout).Items.OfType<MenuItem>().Single(i => i.Name == "FilterMenuItem");
                var panel = window.FindControl<Border>("FilterPanel")!;
                void Toggle() => item.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(MenuItem.ClickEvent));
                Assert.True(more.IsVisible);
                Assert.False(panel.IsVisible); // the chips stay hidden until asked for
                Assert.Equal("Show filters", item.Header);

                Toggle();
                Assert.True(panel.IsVisible);
                Assert.Equal("Hide filters", item.Header);

                window.ClickChip("Nintendo DS");
                Assert.Equal("Hide filters · 1 on", item.Header);
                Assert.True(panel.IsVisible); // choosing a chip does not close the panel

                Toggle();
                Assert.False(panel.IsVisible);
                window.Filter = LibraryFilter.None;
                Assert.Equal("Show filters", item.Header);
            }
            finally
            {
                window.Close();
            }
        }, CancellationToken.None);
    }

    [Fact]
    public async Task SearchWithNoMatchHidesTheGamePage()
    {
        await Session.Dispatch(() =>
        {
            var window = new MainWindow(NewLibraryWithOneRedGame(), _ => { });
            window.Show();
            window.SelectCard(0);
            Assert.NotEmpty(window.GameDetailLines);

            window.FindControl<TextBox>("SearchBox")!.Text = "zzzz";
            Assert.Empty(window.Shelves);
            Assert.Empty(window.GameDetailLines);
            window.Close();
        }, CancellationToken.None);
    }

    [Fact]
    public async Task ImportedDsGameAppearsOnItsOwnShelf()
    {
        // No shelf had ever rendered a DS entry before this (task 2.10) — only GB-like synthetic entries.
        await Session.Dispatch(() =>
        {
            var libraryDir = NewLibraryWithOneDiamondGame();
            var window = new MainWindow(libraryDir, _ => { });
            window.Show();
            try
            {
                var shelf = Assert.Single(window.Shelves);
                Assert.Equal(GameSystem.NintendoDS, shelf.System);
                Assert.Equal("Pokémon Diamond Version", Assert.Single(shelf.Games).Title);

                var grid = window.CoverGrid!;
                Assert.Single(grid.CardViews);
            }
            finally
            {
                window.Close();
            }
        }, CancellationToken.None);
    }

    [Fact]
    public async Task EmptyLibraryShowsAPlaceholderInsteadOfShelves()
    {
        await Session.Dispatch(() =>
        {
            var dir = Directory.CreateTempSubdirectory("tallgrass-app-test-empty-").FullName;
            var window = new MainWindow(dir, _ => { });
            window.Show();
            try
            {
                Assert.Empty(window.Shelves);
            }
            finally
            {
                window.Close();
                Directory.Delete(dir, recursive: true);
            }
        }, CancellationToken.None);
    }

    [Fact]
    public async Task ImportedGameAppearsOnItsShelf()
    {
        await Session.Dispatch(() =>
        {
            var libraryDir = NewLibraryWithOneRedGame();
            var window = new MainWindow(libraryDir, _ => { });
            window.Show();
            try
            {
                var shelf = Assert.Single(window.Shelves);
                Assert.Equal(GameSystem.GameBoy, shelf.System);
                // A synthetic header, not a real dump's exact bytes, titles from the file name (task V1-15) - see
                // KnownDumpsTests for the "known dump" naming path with the real hashes.
                Assert.Equal("red.gb", Assert.Single(shelf.Games).Title);

                // Finding 4: the heading reads as a real product name ("Game Boy"), not the bare enum name ("GameBoy").
                var headings = window.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text).ToList();
                Assert.Contains("Game Boy", headings);
                Assert.DoesNotContain("GameBoy", headings);

                var grid = window.CoverGrid!;
                Assert.Single(grid.CardViews);
            }
            finally
            {
                window.Close();
            }
        }, CancellationToken.None);
    }

    [Fact]
    public async Task AddGamesImportsShowsTheSummaryAndRebuildsTheShelves()
    {
        await Session.Dispatch(async () =>
        {
            var dir = Directory.CreateTempSubdirectory("tallgrass-app-test-add-").FullName;
            var libraryDir = Path.Combine(dir, "library");
            var window = new MainWindow(libraryDir, _ => { }, migration: null, logFolder: Path.Combine(dir, "logs"));
            window.Show();
            try
            {
                window.EndFirstRun(skipped: true); // V200-16: a new empty install opens on the first run; this test is about Home's toast
                Assert.Empty(window.Shelves);

                var red = WriteRedRom(dir, "red.gb");
                var notes = Path.Combine(dir, "notes.txt");
                File.WriteAllText(notes, "nope");
                await window.ImportPathsAsync([red, notes]);

                var shelf = Assert.Single(window.Shelves);
                Assert.Equal(GameSystem.GameBoy, shelf.System);
                Assert.Contains("Added red.", window.StatusMessage); // V122-8: the fake header is not a known dump, so it takes its file-name title (V1-15)
                Assert.Contains("not a supported game", window.StatusMessage);
                Assert.Single(window.CoverGrid!.CardViews);

                await window.ImportPathsAsync([red]);
                Assert.Contains("already in your library", window.StatusMessage);
                Assert.Single(window.CoverGrid!.CardViews);
                Assert.NotNull(window.FindControl<Button>("AddGamesButton"));
            }
            finally
            {
                window.Close();
            }
            return 0; // a value makes this the awaited overload (a plain async lambda is async void)
        }, CancellationToken.None);
    }

    [Fact]
    public async Task AddGamesAcceptsAndDsRomAndShowsTheDsControllerSetupButton()
    {
        await Session.Dispatch(async () =>
        {
            var dir = Directory.CreateTempSubdirectory("tallgrass-app-test-add-ds-").FullName;
            var libraryDir = Path.Combine(dir, "library");
            var window = new MainWindow(libraryDir, _ => { }, migration: null, logFolder: Path.Combine(dir, "logs"));
            window.Show();
            try
            {
                window.EndFirstRun(skipped: true); // V200-16: as above
                Assert.False(window.FindControl<Button>("ControllerSetupDsButton")!.IsVisible);

                var rom = Path.Combine(dir, "diamond.nds");
                var header = new byte[0x8000];
                System.Text.Encoding.ASCII.GetBytes("POKEMON D").CopyTo(header, 0x00);
                System.Text.Encoding.ASCII.GetBytes("ADAE").CopyTo(header, 0x0C);
                header[0x15C] = 0x56; header[0x15D] = 0xCF; // logo CRC (RomInfo.Identify's NDS check)
                File.WriteAllBytes(rom, header);

                // D1-6: this used to land in NotSupported (DS was outside v1's Add-games allow-list).
                await window.ImportPathsAsync([rom]);

                var shelf = Assert.Single(window.Shelves);
                Assert.Equal(GameSystem.NintendoDS, shelf.System);
                Assert.Contains("Added", window.StatusMessage);
                Assert.DoesNotContain("not a supported game", window.StatusMessage);
                Assert.True(window.FindControl<Button>("ControllerSetupDsButton")!.IsVisible);
            }
            finally
            {
                window.Close();
            }
            return 0; // a value makes this the awaited overload (a plain async lambda is async void)
        }, CancellationToken.None);
    }
}
