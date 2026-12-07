using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.LogicalTree;
using Avalonia.VisualTree;
using Tallgrass.Core;
using Xunit;
using static Tallgrass.App.Tests.MainWindowSupport;
using static Tallgrass.App.Tests.MainWindowStructureSupport;
using static Tallgrass.App.Tests.VaultViewSupport;
using static Tallgrass.App.Tests.LinkRoomViewSupport;
using static Tallgrass.App.Tests.MainWindowQaPicturesSupport;

namespace Tallgrass.App.Tests;

/// <summary>V200-7: the game page, its party and saves panels and the state timeline (split out of MainWindowStructureTests). Runs on the shared headless session.</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed class GamePageTests : HeadlessTestBase
{
    [Fact]
    public async Task GamePageOpensWithTheHeroContinueButtonAndOptionsMenu()
    {
        await Session.Dispatch(() =>
        {
            var library = NewLibraryWithOneRedGame();
            var entry = new LibraryImporter(library).ReadManifest().Single();
            var launched = new List<LibraryEntry>();
            var window = new MainWindow(library, launched.Add);
            window.Show();
            Assert.Null(window.GameContinueButton); // no game page until a game is picked
            window.SelectCard(0);
            Assert.NotNull(window.GameContinueButton);
            Assert.Equal("GameHero", Assert.IsType<Border>(window.FindControl<StackPanel>("GameDetails")!.Children[0]).Name);
            Assert.Contains("Copy team", window.GameOptionLabels);
            Assert.Contains("Journey card", window.GameOptionLabels);
            Assert.Null(Tallgrass.App.Theme.HubLook.CurrentAccent(Avalonia.Application.Current!)); // V200-13 (look rule 6): one accent, never the game's
            window.GameContinueButton!.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            Assert.Equal(entry.Title, Assert.Single(launched).Title);
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task GamePageLinkWithAnotherGameOpensTheLinkRoomWithThatGameOnTheLeft()
    {
        await Session.Dispatch(() =>
        {
            var (library, _, _) = Scratch();
            var entry = new LibraryImporter(library).ReadManifest()[1];
            // The scratch ROMs are not identified (generation 0), so the window's own Link Room lists no games; the preset is checked on a
            // view built with generation 1, and the window action is checked to open the page.
            var view = NewLinkView(library, (_, _, _) => throw new InvalidOperationException("must not start"));
            view.PresetLeft(entry);
            Assert.Equal(entry.Title, view.LeftTitle);
            var window = new MainWindow(library, _ => { });
            window.Show();
            window.OpenLinkRoomWith(entry);
            Assert.Equal(AppPage.LinkRoom, window.CurrentPage);
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task GamePageOpenInVaultShowsThatGamesSaveAndIsHiddenWithoutASave()
    {
        await Session.Dispatch(() =>
        {
            var (library, _, bluePath) = Scratch();
            var entries = new LibraryImporter(library).ReadManifest();
            var blue = entries.Single(e => e.Title.Contains("BLUE", StringComparison.OrdinalIgnoreCase));
            var window = new MainWindow(library, _ => { });
            window.Show();
            window.SelectCard(entries.ToList().FindIndex(e => e.LibraryFileName == blue.LibraryFileName));
            Assert.Contains("Open in Vault", window.GameOptionLabels);
            window.OpenVaultFor(blue);
            Assert.Equal(AppPage.Vault, window.CurrentPage);
            Assert.Equal(blue.Title, window.VaultPage!.SelectedGameTitle);
            window.Close();

            File.Delete(LibrarySavePaths.BatterySavePath(bluePath));
            var bare = new MainWindow(library, _ => { });
            bare.Show();
            bare.SelectCard(entries.ToList().FindIndex(e => e.LibraryFileName == blue.LibraryFileName));
            Assert.DoesNotContain("Open in Vault", bare.GameOptionLabels);
            bare.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task GamePageSplitsPartyAndSavesOnlyOnAWideWindowWithBoth()
    {
        await Session.Dispatch(() =>
        {
            Assert.True(MainWindow.GameColumnsSplit(1200, 2));
            Assert.False(MainWindow.GameColumnsSplit(1199, 2));
            Assert.False(MainWindow.GameColumnsSplit(1920, 1)); // a lone panel spans the row

            var library = NewLibraryWithOneRedGame();
            var entry = new LibraryImporter(library).ReadManifest().Single();
            var states = LibrarySavePaths.StatesFolderFor(Path.Combine(library, entry.LibraryFileName), entry.System, false);
            Directory.CreateDirectory(states);
            File.WriteAllBytes(Path.Combine(states, "slot0.state"), [1, 2, 3]);
            var window = new MainWindow(library, _ => { }) { Width = 1500, Height = 900 };
            window.Show();
            window.SelectCard(0);
            Assert.Equal((-1, 0), window.GameColumnsOf); // Red has no save, so no party: the saves panel takes the whole row
            Assert.False(window.PartyDetailInHero);
            Assert.False(window.FindControl<StackPanel>("GameDetails")!.GetLogicalDescendants().OfType<Border>().Single(b => b.Name == "GameHeroSide").IsVisible);
            Assert.Contains("Slot 1", window.SavesLines);
            Assert.DoesNotContain(window.GameDetails.Children, c => c.Name == "StartZone"); // a save state is something to show
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task GamePageWithNoSaveSaysStartYourAdventureAndPutsTheSectionsInOneZone()
    {
        await Session.Dispatch(() =>
        {
            var library = NewLibraryWithOneRedGame();
            var window = new MainWindow(library, _ => { }) { Width = 1500, Height = 900 };
            window.Show();
            window.SelectCard(0);
            var details = window.GameDetails;
            Assert.Contains(details.Children, c => c.Name == "StartZone");
            Assert.Contains("Start your adventure", details.GetLogicalDescendants().OfType<TextBlock>().Select(t => t.Text));
            Assert.Equal(1, details.GetLogicalDescendants().OfType<Button>().Count(b => b == window.GameContinueButton)); // Play stays the one action
            var lower = details.GetLogicalDescendants().OfType<FlowColumnsPanel>().Single(p => p.Name == "GameLower");
            Assert.Equal("GameLowerZone", Assert.IsType<Grid>(lower.Parent).Name);
            Assert.All(lower.Children, c => Assert.Contains("gamesection", c.Classes));
            Assert.Contains(window.GameDetailBlocks, c => c is Border { Child: StackPanel { Name: "MilestonesPanel" } });
            // Step d1: the panel's own width picks the columns (wide window: two), not the 1200-window gate.
            window.UpdateLayout();
            Assert.Equal(2, FlowColumnsPanel.ColumnsFor(lower.Bounds.Width));
            window.Close();

            var narrow = new MainWindow(library, _ => { }) { Width = 1100, Height = 800 };
            narrow.Show();
            narrow.SelectCard(0);
            narrow.UpdateLayout();
            var narrowLower = narrow.GameDetails.GetLogicalDescendants().OfType<FlowColumnsPanel>().Single(p => p.Name == "GameLower");
            // No window gate: at 100% a 1100-wide window still gives the panel 1004 px, so it splits; at Ryan's 125% (880 DIP) it would not.
            Assert.Equal(2, narrowLower.MaxColumns);
            Assert.Equal(2, FlowColumnsPanel.ColumnsFor(narrowLower.Bounds.Width));
            Assert.Equal(1, FlowColumnsPanel.ColumnsFor(narrowLower.Bounds.Width - (1100 - 880))); // same page at 880 DIP: one column
            narrow.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task GamePageIsItsOwnViewAndEscapeAndTheBackButtonBringTheLibraryBack()
    {
        await Session.Dispatch(() =>
        {
            var window = new MainWindow(NewLibraryWithOneRedGame(), _ => { });
            window.Show();
            Assert.True(window.FindControl<StackPanel>("ShelvesPanel")!.IsVisible);
            Assert.False(window.FindControl<StackPanel>("BackBar")!.IsVisible);

            window.SelectCard(0);
            Assert.False(window.FindControl<StackPanel>("ShelvesPanel")!.IsVisible);
            Assert.False(window.FindControl<Control>("HomeCardsPanel")!.IsVisible);
            Assert.False(window.FindControl<Control>("PlayControls")!.IsVisible);
            Assert.True(window.FindControl<StackPanel>("GameDetails")!.IsVisible);
            Assert.True(window.FindControl<StackPanel>("BackBar")!.IsVisible);
            Assert.Equal("Back to Home", window.FindControl<Button>("BackButton")!.Content);
            Assert.NotNull(window.GameContinueButton);

            Click(window.FindControl<Button>("BackButton")!);
            Assert.Equal(AppPage.Home, window.CurrentPage);
            Assert.True(window.FindControl<StackPanel>("ShelvesPanel")!.IsVisible);
            Assert.True(window.FindControl<Control>("PlayControls")!.IsVisible);
            Assert.False(window.FindControl<StackPanel>("GameDetails")!.IsVisible);
            Assert.False(window.FindControl<StackPanel>("BackBar")!.IsVisible);
            Assert.Null(window.GameContinueButton);

            window.SelectCard(0);
            window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
            Assert.True(window.FindControl<StackPanel>("ShelvesPanel")!.IsVisible);
            Assert.False(window.FindControl<StackPanel>("GameDetails")!.IsVisible);
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task GamePageShowsTheStatsCardAndPlayingNowWhileTheGameRuns()
    {
        await Session.Dispatch(() =>
        {
            var library = NewLibraryWithOneRedGame();
            var running = false;
            var launcher = new GameLauncher(_ => () => running, debounce: TimeSpan.Zero);
            var window = new MainWindow(library, launcher, logFolder: Path.Combine(library, "logs"));
            window.Show();
            window.SelectCard(0);
            // LF2-5: a game never played has no facts yet, so the hero carries no facts strip.
            Assert.DoesNotContain(window.GameDetails.GetLogicalDescendants().OfType<Control>(), c => c.Name == "GameStats");
            var hero = window.GameDetails.Children.OfType<Border>().Single(b => b.Name == "GameHero");
            Assert.Equal(MainWindow.GameHeroHeight(window.Bounds.Height), hero.Height);
            Assert.NotEqual("Playing now", window.GameContinueButton!.Content);
            Assert.True(window.GameContinueButton.IsEnabled);
            window.Close();

            // A player is already open for this game when the page is built.
            running = true;
            var again = new MainWindow(library, launcher, logFolder: Path.Combine(library, "logs"));
            again.Show();
            Assert.True(launcher.Launch(new LibraryImporter(library).ReadManifest().Single()).Outcome is LaunchOutcome.Started or LaunchOutcome.AlreadyRunning);
            again.SelectCard(0);
            Assert.Equal("Playing now", again.GameContinueButton!.Content);
            Assert.False(again.GameContinueButton.IsEnabled);
            again.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task GamePageHasNoJourneyTimelineWithoutASaveAndTheStripNamesEarnedAndNextBadges()
    {
        await Session.Dispatch(() =>
        {
            var library = NewLibraryWithOneRedGame();
            var entry = new LibraryImporter(library).ReadManifest().Single();
            var window = new MainWindow(library, _ => { });
            window.Show();
            window.SelectCard(0);
            Assert.Empty(window.JourneyTimelineLines); // no save, so no badge facts and no strip (nothing is faked)
            window.Close();

            // the fixture imports as "red.gb" (an unknown dump is titled by its file name), so give the hero a real library title
            var hero = new HomeHero(entry with { Title = "Pokémon Red Version" }, "#3DDC97", "Played today", false, "RED", 2, 20, [], 0b101);
            var strip = MainWindow.BuildJourneyTimeline(hero);
            Assert.NotNull(strip);
            Assert.Equal("JourneyTimeline", strip.Name);
            var lines = strip.GetLogicalDescendants().OfType<TextBlock>().Select(t => t.Text ?? "").ToList();
            Assert.Contains("2 of 8 badges", lines);
            Assert.Equal(["Boulder", "Cascade · next", "Thunder", "Rainbow", "Soul", "Marsh", "Volcano", "Earth"], lines.Skip(2));
            Assert.Equal(["earned", "next", "earned"], strip.GetLogicalDescendants().OfType<Border>().Where(b => b.Classes.Contains("badge"))
                .Take(3).Select(b => b.Classes.Contains("earned") ? "earned" : b.Classes.Contains("next") ? "next" : "locked"));
            Assert.Null(MainWindow.BuildJourneyTimeline(hero with { Badges = null }));
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task PartyPanelShowsSixMonsAndPickingOneFillsTheDetail()
    {
        await Session.Dispatch(() =>
        {
            Assert.Null(MainWindow.BuildPartyPanel([]));
            PartyMember Mon(string nick, string species, int hp, params string[] types) => new(
                nick, species, 20, types, hp, 40, "Adamant", "Torrent", [new PartyMove("Surf", "Water", 10, 15), new PartyMove("Tackle", "Normal", 35, 35)], false);
            var party = new[] { Mon("Brook", "Swampert", 40, "Water", "Ground"), Mon("Sage", "Gardevoir", 10, "Psychic"), Mon("Moss", "Breloom", 4, "Grass", "Fighting") };
            var host = MainWindow.BuildPartyPanel(party);
            Assert.NotNull(host);
            var buttons = host.GetLogicalDescendants().OfType<Button>().Where(b => b.Name?.StartsWith("Party", StringComparison.Ordinal) == true).ToList();
            Assert.Equal(3, buttons.Count);
            var texts = () => host.GetLogicalDescendants().OfType<TextBlock>().Select(t => t.Text ?? "").ToList();
            Assert.Contains("Swampert · Lv 20", texts());
            Assert.Contains("10 / 40", texts());
            var detail = () => host.GetLogicalDescendants().OfType<Border>().Single(b => b.Name == "PartyDetail").GetLogicalDescendants().OfType<TextBlock>().Select(t => t.Text ?? "").ToList();
            Assert.Contains("Brook", detail()); // the first one is open by default
            Assert.Contains("Nature Adamant", detail());
            Assert.Contains("10/15", detail());
            buttons[1].RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            Assert.Contains("Sage", detail());
            Assert.DoesNotContain("Brook", detail());
            Assert.Equal(["green", "amber", "red"], party.Select(p => p.HpBand));
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    /// <summary>V200-14 look fix (look rule 11): a party card leads with the species' front picture at a whole-number scale, at least 96
    /// epx; a stand-in stays only for a species the library has no picture for (Turtwig, Gen 4, with only a Gen 3 source): since V200-19
    /// H2 the type emblem (a ball outline, no letter), not the letter disc. Writes
    /// test-results/visual/game-party-sprites-1100-dark.png. Needs Ryan's Emerald in test-games (skips without it).</summary>
    [Fact]
    public async Task PartyCardsShowTheSpeciesPictureAndTheDiscOnlyWithoutOne()
    {
        var gamesDir = Path.Combine(RepoRootDir(), "test-games");
        var zip = Directory.Exists(gamesDir) ? Directory.GetFiles(gamesDir, "Pokemon - Emerald*.zip").FirstOrDefault() : null;
        if (zip is null)
        {
            return;
        }

        await Session.Dispatch(async () =>
        {
            var dir = Path.Combine(Path.GetTempPath(), "tallgrass-party-sprites-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            var rom = Path.Combine(dir, "emerald-test.gba");
            using (var archive = System.IO.Compression.ZipFile.OpenRead(zip))
            {
                System.IO.Compression.ZipFileExtensions.ExtractToFile(archive.Entries.First(e => e.Name.EndsWith(".gba", StringComparison.OrdinalIgnoreCase)), rom);
            }

            var sprites = new SpriteImages(new SpriteLibrary(Path.Combine(dir, "cache"), [(rom, "0123456789ABCDEF")]));
            PartyMember Mon(string nick, string species, int id, bool shiny, params string[] types) => new(
                nick, species, 36, types, 80, 100, "Adamant", "Torrent", [new PartyMove("Surf", "Water", 10, 15)], shiny, id);
            var party = new[] { Mon("Brook", "Swampert", 260, false, "Water", "Ground"), Mon("Ember", "Blaziken", 257, true, "Fire", "Fighting"),
                Mon("Leaf", "Turtwig", 387, false, "Grass") };
            var host = MainWindow.BuildPartyPanel(party, sprites: sprites)!;
            var window = new Window { Width = 1100, Height = 800, Content = new ScrollViewer { Content = host, Padding = new Avalonia.Thickness(24) } };
            window.RequestedThemeVariant = Avalonia.Styling.ThemeVariant.Dark;
            window.Show();
            await sprites.Idle();
            window.UpdateLayout();
            Control Picture(int i) => host.GetLogicalDescendants().OfType<Control>().Single(c => c.Name == "PartyPicture" + i);
            for (var i = 0; i < 2; i++)
            {
                var image = Picture(i).GetSelfAndVisualDescendants().OfType<PixelImage>().Single();
                Assert.True(image.Bounds.Width >= 96, $"party picture {i} is {image.Bounds.Width} epx");
                // V200-19 LF5 H2: since LF D5 the card draws the front trimmed to the Pokémon (no empty frame), so the scale is per shown pixel
                var source = (Avalonia.Media.Imaging.Bitmap)image.Source!;
                Assert.InRange(source.PixelSize.Width, 1, 64);
                Assert.Same(source, SpriteImages.Trim(source)); // no empty border left
                var scale = image.Bounds.Width / source.PixelSize.Width; // whole epx per game pixel at 100 %
                Assert.Equal(Math.Round(scale), scale, 3);
                Assert.InRange(scale, 2, 4);
            }

            Assert.Empty(Picture(2).GetSelfAndVisualDescendants().OfType<PixelImage>());
            Assert.Empty(Picture(2).GetSelfAndVisualDescendants().OfType<Avalonia.Controls.Shapes.Ellipse>()); // no Poké Ball geometry
            Assert.Equal(2, Picture(2).GetSelfAndVisualDescendants().OfType<Avalonia.Controls.Shapes.Path>().Count()); // crest frame + type mark
            Assert.Empty(Picture(2).GetSelfAndVisualDescendants().OfType<TextBlock>()); // V200-19 H2: the emblem has no letter
            var cardHeights = host.GetLogicalDescendants().OfType<Border>().Where(b => b.Classes.Contains("partycard")).Select(b => b.Bounds.Height).ToList();
            Assert.Equal(3, cardHeights.Count);
            Assert.All(cardHeights, h => Assert.Equal(cardHeights[0], h)); // the disc card keeps the row's height
            SaveQaFrame(window, Path.Combine(QaOutDir(), "game-party-sprites-1100-dark.png"));
            window.Close();
            try
            {
                Directory.Delete(dir, true);
            }
            catch (IOException)
            {
                // scratch only
            }

            return 0; // V200-19 LF5 H2: a value makes this Dispatch<Task<int>>: awaited (a plain async lambda is not awaited past its first await)
        }, CancellationToken.None);
    }

    /// <summary>V200-19 H1/H2 (look rule 11, review P1-3): with a Gen 4 DS game in the library, Turtwig and Starly (387, 396) show their
    /// front pictures from it at a whole-number scale, at least 96 epx; Snivy (495, Gen 5, not read) shows the type emblem, no letter.
    /// Writes test-results/visual/game-party-gen4-1100-dark.png. Needs Ryan's Platinum in test-games (skips without it).</summary>
    [Fact]
    public async Task Gen4PartyCardsShowDsPicturesAndGen5ShowsTheEmblem()
    {
        var gamesDir = Path.Combine(RepoRootDir(), "test-games");
        var zip = Directory.Exists(gamesDir) ? Directory.GetFiles(gamesDir, "Pokemon - Platinum*.zip").FirstOrDefault() : null;
        if (zip is null)
        {
            return;
        }

        await Session.Dispatch(async () =>
        {
            var dir = Path.Combine(Path.GetTempPath(), "tallgrass-party-gen4-" + Guid.NewGuid().ToString("N"));
            var sprites = new SpriteImages(new SpriteLibrary(Path.Combine(dir, "cache"), [], [(zip, "FEDCBA9876543210")]));
            PartyMember Mon(string nick, string species, int id, params string[] types) => new(
                nick, species, 20, types, 50, 60, "Bold", "Overgrow", [new PartyMove("Tackle", "Normal", 30, 35)], false, id);
            var party = new[] { Mon("Leaf", "Turtwig", 387, "Grass"), Mon("Wing", "Starly", 396, "Normal", "Flying"), Mon("Vine", "Snivy", 495, "Grass") };
            var host = MainWindow.BuildPartyPanel(party, sprites: sprites)!;
            var window = new Window { Width = 1100, Height = 800, Content = new ScrollViewer { Content = host, Padding = new Avalonia.Thickness(24) } };
            window.RequestedThemeVariant = Avalonia.Styling.ThemeVariant.Dark;
            window.Show();
            await sprites.Idle();
            window.UpdateLayout();
            Control Picture(int i) => host.GetLogicalDescendants().OfType<Control>().Single(c => c.Name == "PartyPicture" + i);
            for (var i = 0; i < 2; i++)
            {
                var image = Picture(i).GetSelfAndVisualDescendants().OfType<PixelImage>().Single();
                // V200-19 LF5 H2: since LF D5 the card draws the DS front trimmed to the Pokémon (Turtwig ~32 px of its 80 px frame)
                var source = (Avalonia.Media.Imaging.Bitmap)image.Source!;
                var pixels = source.PixelSize.Width;
                Assert.True(pixels is > 0 and <= NdsPokemonSprites.FrameSize, $"party picture {i} is {pixels} px");
                Assert.Same(source, SpriteImages.Trim(source)); // no empty border left
                Assert.True(image.Bounds.Width >= SpriteImages.PartyFrontMin, $"party picture {i} is {image.Bounds.Width} epx");
                var scale = image.Bounds.Width / pixels; // whole epx per game pixel at 100 %
                Assert.Equal(Math.Round(scale), scale, 3);
            }

            Assert.Empty(Picture(2).GetSelfAndVisualDescendants().OfType<PixelImage>());
            Assert.Empty(Picture(2).GetSelfAndVisualDescendants().OfType<TextBlock>());
            Assert.Empty(Picture(2).GetSelfAndVisualDescendants().OfType<Avalonia.Controls.Shapes.Ellipse>());
            Assert.Equal(2, Picture(2).GetSelfAndVisualDescendants().OfType<Avalonia.Controls.Shapes.Path>().Count());
            SaveQaFrame(window, Path.Combine(QaOutDir(), "game-party-gen4-1100-dark.png"));
            window.Close();
            try
            {
                Directory.Delete(dir, true);
            }
            catch (IOException)
            {
                // scratch only
            }

            return 0; // V200-19 LF5 H2: a value makes this Dispatch<Task<int>>: awaited (a plain async lambda is not awaited past its first await)
        }, CancellationToken.None);
    }

    [Fact]
    public async Task SavesPanelShowsTenSlotsAndAutoSaveAndPressingOneLoadsIt()
    {
        await Session.Dispatch(() =>
        {
            Assert.Null(MainWindow.BuildSavesPanel([], null, _ => { }));
            var now = DateTimeOffset.Now;
            GameSlot Slot(int n, TimeSpan ago) => new(n, "Slot " + (n + 1), now - ago, null, GameSlots.When(ago));
            var pressed = new List<int>();
            var host = MainWindow.BuildSavesPanel([Slot(0, TimeSpan.FromMinutes(10)), Slot(2, TimeSpan.FromHours(5))], Slot(SaveStateManager.AutoSlot, TimeSpan.FromSeconds(5)) with { Label = "Auto-save" }, pressed.Add);
            Assert.NotNull(host);
            var buttons = host.GetLogicalDescendants().OfType<Button>().ToDictionary(b => b.Name!);
            Assert.Equal(["Slot0", "Slot1", "Slot2", "Slot3", "Slot4", "Slot5", "Slot6", "Slot7", "Slot8", "Slot9", "AutoSave"], buttons.Keys);
            Assert.True(buttons["Slot0"].IsEnabled);
            Assert.False(buttons["Slot1"].IsEnabled); // empty
            var texts = host.GetLogicalDescendants().OfType<TextBlock>().Select(t => t.Text ?? "").ToList();
            Assert.Contains("10 minutes ago", texts);
            Assert.Contains("5 hours ago", texts);
            Assert.Contains("Empty", texts);
            Assert.Contains("Auto-save", texts);
            buttons["Slot2"].RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            buttons["AutoSave"].RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            Assert.Equal([2, SaveStateManager.AutoSlot], pressed);
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    private sealed class OneByteCore : ICoreState
    {
        public byte[] Serialize() => [1];

        public bool Unserialize(byte[] state) => true;

        public byte[] CaptureThumbnailPng() => [];
    }

    private static readonly StateStamp CurrentStamp = new(StateStamp.CurrentFormat, "mgba_libretro.dll", "7a12d6d4b9ac", "2.0.0");

    /// <summary>V200-24 (24b): the badges the grid and the timeline show for the states in <paramref name="folder"/>, by button name.</summary>
    private static Dictionary<string, string> BadgesIn(string folder, bool timeline)
    {
        var host = MainWindow.BuildSavesPanel(GameSlots.Numbered(folder, DateTimeOffset.Now), GameSlots.Auto(folder, DateTimeOffset.Now), _ => { }, timeline,
            slot => StateStamp.BadgeFor(StateStamp.Read(folder, slot), CurrentStamp));
        Assert.NotNull(host);
        return host.GetLogicalDescendants().OfType<Border>().Where(b => b.Name?.EndsWith("Badge", StringComparison.Ordinal) == true)
            .ToDictionary(b => b.Name!, b => ((TextBlock)b.Child!).Text ?? "");
    }

    [Fact]
    public async Task ASlotWithoutAStampShowsTheOlderVersionBadgeInTheGridAndTheTimeline()
    {
        var folder = Directory.CreateTempSubdirectory("tallgrass-badge-").FullName;
        try
        {
            new SaveStateManager(folder).Save(new OneByteCore(), 0); // every state before V200-24 has no stamp
            new SaveStateManager(folder, CurrentStamp).Save(new OneByteCore(), 1);
            await Session.Dispatch(() =>
            {
                for (var pass = 0; pass < 2; pass++)
                {
                    var timeline = pass == 1;
                    var badges = BadgesIn(folder, timeline);
                    Assert.Equal(StateStamp.OlderBadge, badges["Slot0Badge"]);
                    Assert.False(badges.ContainsKey("Slot1Badge"), $"timeline {timeline}: a current state has no badge");
                    Assert.Single(badges);
                }

                return Task.CompletedTask;
            }, CancellationToken.None);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public async Task ACurrentSlotHasNoBadge()
    {
        var folder = Directory.CreateTempSubdirectory("tallgrass-badge-").FullName;
        try
        {
            new SaveStateManager(folder, CurrentStamp).Save(new OneByteCore(), 0);
            new SaveStateManager(folder, CurrentStamp).Save(new OneByteCore(), SaveStateManager.QuickSlot);
            new SaveStateManager(folder, CurrentStamp with { CoreId = "0123456789ab", AppVersion = "2.1.0" }).Save(new OneByteCore(), 3);
            await Session.Dispatch(() =>
            {
                var badges = BadgesIn(folder, timeline: false);
                Assert.Equal(new Dictionary<string, string> { ["Slot3Badge"] = StateStamp.DifferentBadge }, badges);
                return Task.CompletedTask;
            }, CancellationToken.None);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public async Task StateTimelineListsNewestFirstWithNamesAndSkipsEmptySlots()
    {
        await Session.Dispatch(() =>
        {
            var now = DateTimeOffset.Now;
            GameSlot Slot(int n, TimeSpan ago, string? name = null) =>
                new(n, "Slot " + (n + 1), now - ago, null, GameSlots.When(ago), name);
            var pressed = new List<int>();
            var auto = new GameSlot(SaveStateManager.AutoSlot, "Auto-save", now - TimeSpan.FromSeconds(5), null, GameSlots.When(TimeSpan.FromSeconds(5)));
            var host = MainWindow.BuildSavesPanel(
                [Slot(0, TimeSpan.FromHours(5), "Petalburg Woods · Treecko Lv 12"), Slot(2, TimeSpan.FromMinutes(10))], auto, pressed.Add, timeline: true);
            Assert.NotNull(host);
            var buttons = host.GetLogicalDescendants().OfType<Button>().ToList();
            Assert.Equal(["AutoSave", "Slot2", "Slot0"], buttons.Select(b => b.Name));
            Assert.DoesNotContain(buttons, b => b.Name == "Slot1");
            var texts = host.GetLogicalDescendants().OfType<TextBlock>().Select(t => t.Text ?? "").ToList();
            Assert.Contains("Petalburg Woods · Treecko Lv 12", texts);
            Assert.Contains("Slot 1 · 5 hours ago", texts);
            Assert.Contains("Slot 3", texts); // no name: the slot label is the title
            Assert.Contains("just now", texts);
            buttons[2].RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            Assert.Equal([0], pressed);
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task StateTimelineIsAComfortFeatureAndClassicKeepsTheGrid()
    {
        await Session.Dispatch(() =>
        {
            var item = FeatureCatalogue.All.Single(f => f.Id == "state-timeline");
            Assert.Equal(FeatureKind.Comfort, item.Kind);
            Assert.Equal(FeatureHome.GamePage, item.Home);
            var slot = new GameSlot(1, "Slot 2", DateTimeOffset.Now, null, "just now", "Route 1");
            var classic = MainWindow.BuildSavesPanel([slot], null, _ => { });
            Assert.NotNull(classic);
            Assert.DoesNotContain("Route 1", classic.GetLogicalDescendants().OfType<TextBlock>().Select(t => t.Text));
            Assert.Contains(classic.GetLogicalDescendants().OfType<Button>(), b => b.Name == "Slot0");
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(2, 2)]
    [InlineData(3, 3)]
    [InlineData(6, 3)]
    public async Task BuildPartyPanelClampsColumnsToPartyCountUpToThree(int partyCount, int expectedColumns)
    {
        await Session.Dispatch(() =>
        {
            var party = Enumerable.Range(1, partyCount)
                .Select(i => new PartyMember("Mon" + i, "Pikachu", 10, ["Electric"], 30, 30, "Hardy", "Static", [new PartyMove("Thundershock", "Electric", 30, 30)], false, 25))
                .ToList();
            var host = MainWindow.BuildPartyPanel(party)!;
            var grid = Assert.Single(host.GetLogicalDescendants().OfType<Avalonia.Controls.Primitives.UniformGrid>());
            Assert.Equal(expectedColumns, grid.Columns);
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Theory]
    [InlineData(800, 1)]
    [InlineData(959, 1)]
    [InlineData(960, 2)]
    [InlineData(1200, 2)]
    public async Task StateTimelineUsesTwoColumnsAt960DipAndUp(double width, int expectedColumns)
    {
        await Session.Dispatch(() =>
        {
            var now = DateTimeOffset.UtcNow;
            var slots = new[]
            {
                new GameSlot(0, "Slot 1", now - TimeSpan.FromMinutes(10), null, "10 minutes ago"),
                new GameSlot(1, "Slot 2", now - TimeSpan.FromMinutes(5), null, "5 minutes ago"),
            };
            var host = MainWindow.BuildSavesPanel(slots, null, _ => { }, timeline: true)!;
            var grid = Assert.Single(host.GetLogicalDescendants().OfType<Avalonia.Controls.Primitives.UniformGrid>());
            host.Measure(new Avalonia.Size(width, double.PositiveInfinity));
            host.Arrange(new Avalonia.Rect(0, 0, width, host.DesiredSize.Height));
            Assert.Equal(expectedColumns, grid.Columns);
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task SpriteImagesAllowsGen5SpeciesUpTo649()
    {
        await Session.Dispatch(() =>
        {
            Assert.Equal(649, SpriteImages.LastDsSpriteSpecies);
            var dir = Path.Combine(Path.GetTempPath(), "tallgrass-gen5-cap-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                var dummyDs = Path.Combine(dir, "dummy.nds");
                File.WriteAllBytes(dummyDs, new byte[16]);
                var sprites = new SpriteImages(new SpriteLibrary(Path.Combine(dir, "cache"), [], [(dummyDs, "0123456789ABCDEF")]));
                Assert.True(sprites.DsAvailable);
                var fallback = new Border { Name = "Fallback" };

                // Gen 5 species (495 Snivy, 649 Genesect) enter async DS load slot instead of immediate fallback
                var snivy = SpriteImages.FrontOr(sprites, 495, false, SpriteImages.PartyFrontSize, fallback);
                Assert.IsType<Decorator>(snivy);
                var genesect = SpriteImages.FrontOr(sprites, 649, false, SpriteImages.PartyFrontSize, fallback);
                Assert.IsType<Decorator>(genesect);

                // Gen 6+ species (650 Chespin) immediately returns fallback
                var chespin = SpriteImages.FrontOr(sprites, 650, false, SpriteImages.PartyFrontSize, fallback);
                Assert.Same(fallback, chespin);
            }
            finally
            {
                Directory.Delete(dir, true);
            }

            return Task.CompletedTask;
        }, CancellationToken.None);
    }
}
