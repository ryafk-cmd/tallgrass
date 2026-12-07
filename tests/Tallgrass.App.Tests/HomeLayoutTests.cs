using Avalonia.Controls;
using Avalonia.LogicalTree;
using Avalonia.VisualTree;
using Tallgrass.Core;
using Xunit;
using static Tallgrass.App.Tests.MainWindowQaPicturesSupport;
using static Tallgrass.App.Tests.MainWindowWeekdayEventsSupport;

namespace Tallgrass.App.Tests;

/// <summary>V200-13 step 1.8 (plans/V200-12.md section 2, look rules 3 and 4): Home is the Continue hero (300 px at 1100 x 800), an
/// update strip of one line at most, the Today line inside the hero, then shelves Recent, Pinned, Hacks, the player's own and All games.
/// Measured in DIP at 880 x 640, which is a 1100 x 800 px window on the owner's 125 % screen (px = DIP x 1.25).</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed partial class HomeLayoutTests : HeadlessTestBase
{
    private const double OwnerScale = 1.25;

    private static readonly bool[] Strips = [false, true];

    /// <summary>The QA library with Red and Crystal played (a journal session each), so Recent has two games.</summary>
    private static string PlayedLibrary(PlayStyle style)
    {
        var library = QaSampleLibrary(ThemeChoice.Dark);
        new AppPrefsStore(library).Choose(style, "1.7.0");
        var journal = new JournalStore(library);
        var at = new DateTimeOffset(2026, 10, 20, 18, 0, 0, TimeSpan.Zero);
        foreach (var (file, hoursAgo) in new[] { ("GameBoy/red.gb", 2), ("GameBoyColor/crystal.gbc", 1) })
        {
            var start = at.AddHours(-hoursAgo);
            journal.Save(new JournalGameState
            {
                GameId = journal.KeyFor(Path.Combine(library, file)),
                Title = file,
                System = "x",
                Sessions = [new JournalSession { Start = JournalSession.Format(start), End = JournalSession.Format(start.AddMinutes(30)) }],
            });
        }

        return library;
    }

    private static double Top(Control c, Avalonia.Visual root) => Avalonia.VisualExtensions.TranslatePoint(c, default, root)!.Value.Y;

    private static double Bottom(Control c, Avalonia.Visual root) => Avalonia.VisualExtensions.TranslatePoint(c, new Avalonia.Point(0, c.Bounds.Height), root)!.Value.Y;

    private static Border Hero(MainWindow window) => window.HomeCardsPanel.Children.OfType<Border>().Single(b => b.Classes.Contains("hero"));

    [Fact]
    public async Task At1100By800TheChromeAboveTheHeroIsUnder250PxAndTheFirstCoverRowIsWhole()
    {
        await Session.Dispatch(() =>
        {
            foreach (var strip in Strips)
            {
                var library = PlayedLibrary(PlayStyle.Classic);
                new AppPrefsStore(library).FinishTour("1.7.0");
                var window = new MainWindow(library, _ => { }) { Width = 880, Height = 640 };
                window.UseVersionForTest(strip ? "1.24.0" : "1.7.0"); // 1.24.0 has notes the player has not seen: the news strip
                window.Show();
                if (strip)
                {
                    // About's "Show what's new" puts the strip on Home whatever was seen before
                    window.GoTo(AppPage.Settings);
                    window.OpenSettingsSectionForTest("about");
                    window.FindControl<Button>("ShowWhatsNewButton")!.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
                    Assert.Equal(AppPage.Home, window.CurrentPage);
                }

                HeroArtTests.Settle(window);
                window.UpdateLayout();

                var hero = Hero(window);
                var chrome = Top(hero, window) * OwnerScale;
                Assert.True(chrome < 250, $"strip {strip}: chrome above the hero {chrome} px");
                Assert.Equal(240, hero.Bounds.Height); // 300 px
                var strips = window.HomeCardsPanel.Children.OfType<Border>().Where(b => b.Classes.Contains("newsstrip")).ToList();
                Assert.Equal(strip ? 1 : 0, strips.Count);
                Assert.All(strips, s => Assert.True(s.Bounds.Height <= 40, $"strip {s.Bounds.Height}"));

                var grid = window.CoverGrid!;
                Assert.Equal("Recent", grid.ShownShelfHeadings[0]);
                var first = grid.RecentViews[0];
                var rowBottom = Bottom(first, window);
                Assert.True(rowBottom <= window.ClientSize.Height, $"strip {strip}: first cover row ends at {rowBottom * OwnerScale} px of {window.ClientSize.Height * OwnerScale}");
                window.Close();
            }

            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    /// <summary>The QA library less its hack: four consoles, nothing played, nothing pinned, so no shelf sits above All games.</summary>
    private static string NewLibrary()
    {
        var library = QaSampleLibrary(ThemeChoice.Dark);
        var path = Path.Combine(library, "library.json");
        VersionedJson.Write(path, new LibraryImporter(library).ReadManifest().Where(e => !e.IsHack).ToList());
        return library;
    }

    /// <summary>V200-13 (Manager, item A; look rule 1): on a new library (no Recent shelf) the All games controls are ONE row (heading,
    /// Living Dex count, console pills; sort, Add games, More), so the first cover row's art is whole at 1100 x 800 with the update strip
    /// hidden. Measured before: the controls took three rows and the art ended about 874 px of 800 with the strip.</summary>
    [Fact]
    public async Task OnANewLibraryTheAllGamesControlsAreOneRowAndTheFirstCoverRowIsWholeAt1100By800()
    {
        await Session.Dispatch(() =>
        {
            foreach (var strip in Strips)
            {
                var library = NewLibrary();
                new AppPrefsStore(library).FinishTour("1.7.0");
                var window = new MainWindow(library, _ => { }) { Width = 880, Height = 640 };
                window.UseVersionForTest(strip ? "1.24.0" : "1.7.0");
                window.Show();
                if (strip)
                {
                    window.GoTo(AppPage.Settings);
                    window.OpenSettingsSectionForTest("about");
                    window.FindControl<Button>("ShowWhatsNewButton")!.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
                }

                HeroArtTests.Settle(window);
                window.UpdateLayout();
                var grid = window.CoverGrid!;
                Assert.Empty(grid.ShownShelfHeadings); // nothing played: no Recent shelf, no Hacks
                Assert.Equal(240, Hero(window).Bounds.Height); // the hero stays 300 px

                // One row: every control of All games shares the heading's row, none wraps under it.
                var row = window.FindControl<DockPanel>("AllGamesRow")!;
                Assert.True(row.Bounds.Height <= 44, $"strip {strip}: the All games row is {row.Bounds.Height} DIP tall");
                foreach (var control in new Control[] { window.AllGamesHeading, grid.SortBox, window.AddGamesButton, window.AllGamesMoreButton })
                {
                    Assert.True(control.IsEffectivelyVisible, control.Name);
                    Assert.True(Top(control, window) >= Top(row, window) && Bottom(control, window) <= Bottom(row, window) + 0.5, $"{control.Name} leaves the row");
                }

                Assert.True(grid.PillStrip.Folded || Bottom(grid.PillStrip, window) <= Bottom(row, window) + 0.5, "the pills leave the row");
                var first = grid.FirstView!;
                var art = first.GetVisualDescendants().OfType<Border>().First(b => b.Name == "CoverBox");
                // Measured 11 Nov (headless): the art ends at 710 px without the strip and 770 px with it, of 800.
                var artBottom = Bottom(art, window) * OwnerScale;
                Assert.True(Bottom(art, window) <= window.ClientSize.Height, $"strip {strip}: first cover row's art ends at {artBottom} px of {window.ClientSize.Height * OwnerScale}");
                window.Close();
            }

            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task AHeroPartyPokemonWithNoSpriteGetsNoChip()
    {
        // V200-19 LF A2 (look rule 11): a chip shows the Pokémon's own sprite; with no sprite source (no Gen 3 or DS game, or an
        // unknown species) there is no chip at all, never a level-only or letter disc.
        await Session.Dispatch(() =>
        {
            var library = MainWindowSupport.NewLibraryWithOneRedGame();
            var entry = new LibraryImporter(library).ReadManifest().Single();
            var window = new MainWindow(library, _ => { });
            var party = new List<JourneyCardMon> { new("Turtwig", 15, false, 387), new("Starly", 7, false, 396), new("Mystery", 5, false) };
            var hero = new HomeHero(entry with { Title = "Pokémon Platinum Version" }, "#3DDC97", "Played today", false, "EEOOB", 2, 3, party, 0b11);
            var strip = window.BuildHeroStrip(hero, sprites: null);
            var borders = strip.GetLogicalDescendants().OfType<Border>().ToList();
            Assert.DoesNotContain(borders, b => b.Classes.Contains("partychip") || b.Classes.Contains("dot"));
            Assert.DoesNotContain(strip.GetLogicalDescendants().OfType<TextBlock>(), t => t.Text is { } s && s.StartsWith("Lv ", StringComparison.Ordinal));
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    /// <summary>V200-13 (item B's real-window check): once the hero led with a game that has a save (Platinum on the shot fixture), its
    /// facts row ran 180 px over the capture at 1100 ("3 caught", "trainer"). The facts now step aside, last first, inside the text column.</summary>
    [Fact]
    public async Task TheHeroFactsStepAsideRatherThanRunPastTheTextColumn()
    {
        await Session.Dispatch(() =>
        {
            var library = MainWindowSupport.NewLibraryWithOneRedGame();
            var entry = new LibraryImporter(library).ReadManifest().Single();
            var window = new MainWindow(library, _ => { });
            var hero = new HomeHero(entry with { Title = "Pokémon Red Version" }, "#3DDC97", "Played today", false, "EEOOB", 2, 3, [], 0b11, Played: TimeSpan.FromHours(5));
            foreach (var (width, allShown) in new[] { (440.0, false), (1000.0, true) })
            {
                var strip = window.BuildHeroStrip(hero);
                var column = new StackPanel { MaxWidth = width, HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left, Children = { strip } };
                var host = new Window { Width = 1100, Height = 300, Content = column };
                host.Show();
                host.UpdateLayout();
                host.UpdateLayout();
                var facts = strip.GetVisualDescendants().OfType<FitRowPanel>().Single();
                var shown = facts.Children.Where(c => c.IsVisible).ToList();
                Assert.NotEmpty(shown);
                Assert.Equal(allShown, shown.Count == facts.Children.Count);
                foreach (var fact in shown)
                {
                    var right = Avalonia.VisualExtensions.TranslatePoint(fact, new Avalonia.Point(fact.Bounds.Width, 0), column)!.Value.X;
                    Assert.True(right <= width + 0.5, $"column {width}: a fact ends at {right}");
                }

                host.Close();
            }

            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    /// <summary>V200-19 LF4 G2: the Home hero's Play row is held to <see cref="MainWindow.HeroScrimTextShare"/> of the hero, where both scrims
    /// are still dark ("caught" sat on the bare pink art at 1600, 2.6:1); a scrim change that clears the art there fails here.</summary>
    [Fact]
    public async Task TheHeroPlayRowEndsWhereBothScrimsAreStillDark()
    {
        await Session.Dispatch(() =>
        {
            static double AlphaAt(Avalonia.Media.IGradientBrush brush, double offset)
            {
                var stops = brush.GradientStops.OrderBy(s => s.Offset).ToList();
                var after = stops.FindIndex(s => s.Offset >= offset);
                if (after <= 0) return stops[Math.Max(after, 0)].Color.A / 255.0;
                var (a, b) = (stops[after - 1], stops[after]);
                return (a.Color.A + ((b.Color.A - a.Color.A) * (offset - a.Offset) / (b.Offset - a.Offset))) / 255.0;
            }

            var app = Avalonia.Application.Current!;
            Assert.True(app.TryGetResource("TgHeroScrimMaskBrush", Avalonia.Styling.ThemeVariant.Dark, out var mask) && mask is Avalonia.Media.IGradientBrush);
            Assert.True(app.TryGetResource("TgHeroScrimLeftBrush", Avalonia.Styling.ThemeVariant.Dark, out var left) && left is Avalonia.Media.IGradientBrush);
            Assert.Equal(1, AlphaAt((Avalonia.Media.IGradientBrush)mask!, MainWindow.HeroScrimTextShare), 3);
            Assert.InRange(AlphaAt((Avalonia.Media.IGradientBrush)left!, MainWindow.HeroScrimTextShare), 0.45, 1);
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    /// <summary>V200-13 (Manager, item A): the console pills never take a second row: on a narrow window they fold away whole (the Filter
    /// panel has the same consoles) and come back when there is room; a chosen console other than All is never hidden.</summary>
    [Fact]
    public async Task ThePillsFoldAwayWholeWhenTheRowHasNoRoomAndNeverHideAChosenConsole()
    {
        await Session.Dispatch(() =>
        {
            var window = new MainWindow(NewLibrary(), _ => { }) { Width = 640, Height = 640 };
            window.Show();
            window.UpdateLayout();
            var grid = window.CoverGrid!;
            var row = window.FindControl<DockPanel>("AllGamesRow")!;
            Assert.True(grid.PillStrip.Folded, "640 DIP: no room for five pills");
            Assert.True(row.Bounds.Height <= 44, $"row {row.Bounds.Height}");
            Assert.Contains(window.ChipLabels, l => l == "Game Boy"); // the consoles are still in the Filter panel

            grid.ChoosePill(TvConsole.DS);
            window.UpdateLayout();
            Assert.False(grid.PillStrip.Folded, "a chosen console stays shown");
            grid.ChoosePill(TvConsole.All);
            window.UpdateLayout();
            Assert.True(grid.PillStrip.Folded);

            window.Close();

            // A headless window keeps its first size, so the wide case is a window of its own.
            var wide = new MainWindow(NewLibrary(), _ => { }) { Width = 1280, Height = 720 };
            wide.Show();
            wide.UpdateLayout();
            Assert.False(wide.CoverGrid!.PillStrip.Folded, "1280 DIP: the pills fit");
            Assert.True(wide.FindControl<DockPanel>("AllGamesRow")!.Bounds.Height <= 44);
            wide.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    /// <summary>V200-13 step 1.9 (look rule 4): covers are 160 px at 1100 x 800, six to a row: 128 DIP at an 880 DIP window. Measured first:
    /// the row is 832 DIP (the plan assumed 820), so the shelf gap token 12 alone gives 6 x 128.7 DIP; a 16 Home gutter would overshoot (131.3).</summary>
    [Fact]
    public async Task At1100TheCoversAre160PxSixToARow()
    {
        await Session.Dispatch(() =>
        {
            var window = new MainWindow(QaSampleLibrary(ThemeChoice.Dark), _ => { }) { Width = 880, Height = 640 };
            window.Show();
            window.UpdateLayout();
            var all = window.CoverGrid!.GetVisualDescendants().OfType<CoverTilePanel>().First(p => !p.OneRow);
            var row = all.Bounds.Width;
            Assert.True(CoverTilePanel.ColumnsFor(row) == 6 && Math.Abs(CoverTilePanel.TileWidthFor(row) * OwnerScale - 160) <= 1,
                $"row {row} DIP: {CoverTilePanel.ColumnsFor(row)} columns of {CoverTilePanel.TileWidthFor(row):0.##}");
            var tile = all.GetVisualDescendants().OfType<CoverCardView>().First();
            Assert.InRange(tile.Bounds.Width, 128, 129);
            Assert.Equal(12, (double)window.FindResource("TgShelfGap")!);
            Assert.Equal(CoverTilePanel.Gap, (double)window.FindResource("TgShelfGap")!);
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task ShelvesComeInOrderAboveAllGamesAndEmptyOnesHide()
    {
        await Session.Dispatch(() =>
        {
            var library = PlayedLibrary(PlayStyle.Comfortable);
            var window = new MainWindow(library, _ => { }) { Width = 1100, Height = 800 };
            window.Show();
            var grid = window.CoverGrid!;
            Assert.Equal(["Recent", "Hacks"], grid.ShownShelfHeadings); // nothing pinned yet: no Pinned shelf
            window.TogglePin(grid.CardViews.First(c => c.Card.Entry.Title.Contains("Emerald", StringComparison.Ordinal)).Card.Entry);
            Assert.Equal(["Recent", "Pinned", "Hacks"], grid.ShownShelfHeadings);
            Assert.Equal(["Pokémon Crystal Version", "Pokémon Red Version"], grid.RecentViews.Select(v => v.Card.Entry.Title)); // newest first
            Assert.All(grid.HackViews, v => Assert.True(v.Card.Entry.IsHack));
            window.UpdateLayout();
            Assert.True(Bottom(grid.ShelfRows, window) <= Top(window.AllGamesHeading, window), "All games comes after the shelves");
            Assert.True(window.AllGamesHeading.IsVisible);
            window.Close();

            // Nothing played and nothing pinned: no Recent and no Pinned shelf, only Hacks (the QA library has one) and All games.
            var fresh = new MainWindow(QaSampleLibrary(ThemeChoice.Dark), _ => { });
            fresh.Show();
            Assert.Equal(["Hacks"], fresh.CoverGrid!.ShownShelfHeadings);
            fresh.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task ARowShelfShowsOneRowAndItsSeeAllSetsAllGames()
    {
        await Session.Dispatch(() =>
        {
            var library = PlayedLibrary(PlayStyle.Classic);
            var window = new MainWindow(library, _ => { }) { Width = 1100, Height = 800 };
            window.Show();
            window.UpdateLayout();
            var grid = window.CoverGrid!;
            var recent = grid.ShelfRows.GetVisualDescendants().OfType<CoverTilePanel>().Single(p => p.Name == "RecentCards");
            Assert.True(recent.OneRow);
            Assert.True(recent.ShownCount <= CoverTilePanel.ColumnsFor(recent.Bounds.Width));

            grid.ShelfRows.GetLogicalDescendants().OfType<Button>().Single(b => b.Name == "HacksSeeAll")
                .RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            Assert.Equal(HackFacet.HacksOnly, window.LibraryFilterForTest.Hack);
            Assert.All(grid.CardViews, v => Assert.True(v.Card.Entry.IsHack));
            Assert.Empty(grid.ShownShelfHeadings); // Recent and Hacks step aside while a filter is on

            window.FindControl<Button>("ClearFiltersButton")!.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            grid.ChooseSort(LibrarySort.Title);
            grid.ShelfRows.GetLogicalDescendants().OfType<Button>().Single(b => b.Name == "RecentSeeAll")
                .RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            Assert.Equal(LibrarySort.RecentlyPlayed, grid.Sort);
            Assert.True(window.LibraryFilterForTest.IsEmpty);
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task TodayIsOneLineInsideTheHeroNeverAboveAShelf()
    {
        MainWindow.TodayNow = () => new DateTime(2026, 10, 27, 12, 0, 0); // a Tuesday: Crystal's Bug-Catching Contest
        try
        {
            await Session.Dispatch(async () =>
            {
                var library = NewCrystalLibrary();
                new AppPrefsStore(library).Choose(PlayStyle.Comfortable, "");
                // A wide capture (240 x 160) so the centred-right art reaches in as far as the Today line runs.
                var entry = new LibraryImporter(library).ReadManifest()[0];
                Directory.CreateDirectory(Path.GetDirectoryName(TitlePictureCache.PathFor(library, entry))!);
                File.WriteAllBytes(TitlePictureCache.PathFor(library, entry), PngWriter.Write(MainWindowSupport.Stripes(240 * 160 * 3), 240, 160));
                var window = new MainWindow(library, _ => { }) { Width = 880, Height = 640 };
                window.Show();
                await window.TodayCardReady;
                HeroArtTests.Settle(window);
                window.UpdateLayout();
                var hero = Hero(window);
                var today = hero.GetLogicalDescendants().OfType<Button>().Single(b => b.Name == "TodayPanel");
                Assert.True(today.Bounds.Height <= 40, $"Today line {today.Bounds.Height}");
                Assert.True(Bottom(today, window) <= Bottom(hero, window), "inside the hero");
                Assert.True(Bottom(hero, window) <= Top(window.HomeShelvesHost, window), "never above a shelf");
                var title = hero.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Text == "Pokemon Crystal Version");
                Assert.True(Bottom(today, window) <= Top(title, window), "on the top row, above the title (V200-19 LF A1)");

                // V200-13 step 1.10 (real window, 1100 x 800): "+2" ran 32 px over the capture. No hero text reaches the art.
                var art = Assert.Single(hero.GetVisualDescendants().OfType<Image>(), i => i.Classes.Contains("heroart"));
                var artLeft = Avalonia.VisualExtensions.TranslatePoint(art, default, window)!.Value.X;
                Assert.True(art.Bounds.Width > 0, "the capture shows");
                foreach (var text in new Control[] { today, title })
                {
                    var right = Avalonia.VisualExtensions.TranslatePoint(text, new Avalonia.Point(text.Bounds.Width, 0), window)!.Value.X;
                    Assert.True(right + MainWindow.HeroArtGap <= artLeft + 1, $"{text.GetType().Name} ends at {right}, art starts at {artLeft}");
                }

                window.Close();
                return 0;
            }, CancellationToken.None);
        }
        finally
        {
            MainWindow.TodayNow = () => DateTime.Now;
        }
    }
}
