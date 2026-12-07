using Avalonia.Controls;
using Avalonia.LogicalTree;
using PKHeX.Core;
using Tallgrass.Core;
using Xunit;
using static Tallgrass.App.Tests.VaultViewSupport;
using static Tallgrass.App.Tests.MainWindowBreedingSupport;
using static Tallgrass.App.Tests.MainWindowSupport;
using static Tallgrass.App.Tests.MainWindowQaPicturesSupport;

namespace Tallgrass.App.Tests;

/// <summary>Task V144-4: the Collection > Ball collection page. Runs on the shared headless session. Uses the
/// Breeding test helpers with the ball set on each Gen 3 Pokemon.</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed partial class MainWindowBallsTests : HeadlessTestBase
{
    private static (TeamPoolMon Mon, PKM Pk) BallMon(int species, Ball ball, string where, int slot)
    {
        var mon = BreedingMon(species, 3, 20, where, slot, 31, 31, 31, 31, 31, 31);
        mon.Pk.Ball = (byte)ball;
        return mon;
    }

    private static (TeamPoolMon Mon, PKM Pk) GameBoyMon(int species, int slot)
    {
        var holding = new DexHolding(species, false, true, "Red", 20, Spot: $"Box 1, slot {slot}");
        return (new TeamPoolMon(TeamPoolMon.KeyOf(holding), holding), new PK1 { Species = (ushort)species });
    }

    private static Func<(IReadOnlyList<TeamPoolMon> Pool, Func<TeamPoolMon, PKM?> Read)> BallsSampleSource() => BreedingSourceOf(
        BallMon(25, Ball.Poke, "Emerald", 1),      // Pikachu in a Poke Ball
        BallMon(25, Ball.Poke, "Vault", 2),        // and a second one: one chip, ×2
        BallMon(4, Ball.Poke, "FireRed", 3),       // Charmander in a Poke Ball
        BallMon(150, Ball.Master, "Emerald", 4),   // Mewtwo in a Master Ball
        BallMon(252, Ball.Premier, "Ruby", 5),     // Treecko in a Premier Ball
        GameBoyMon(1, 6));                         // Bulbasaur from Red: no ball, counted apart

    [Fact]
    public async Task TheCollectionOpensBallCollectionWithBallsUsedAndUnusedAndClassicPlayersSeeTheButtonToo()
    {
        await Session.Dispatch(async () =>
        {
            var library = NewLibraryWithOneRedGame();
            new AppPrefsStore(library).Choose(PlayStyle.Comfortable, ""); // a Comfort feature; a fresh library defaults to Classic
            var window = new MainWindow(library, _ => { }) { BallsSource = BallsSampleSource() };
            window.Show();
            window.GoTo(AppPage.Pokemon);
            var button = window.FindControl<Button>("BallsButton")!;
            Assert.True(button.IsEffectivelyVisible);
            button.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            Assert.Equal(AppPage.Balls, window.CurrentPage);

            var page = window.BallsPage!;
            await page.Ready;
            var texts = page.ResultTexts.ToList();
            Assert.Contains("3 of 12", texts);              // Gen 3 only: 12 balls, three used
            Assert.Contains("balls used", texts);
            Assert.Contains("4", texts);                    // four species-and-ball pairs
            Assert.Contains("6", texts);                    // all six checked
            Assert.Contains("Poké Ball · 2 species", texts);
            Assert.Contains("Master Ball · 1 species", texts);
            Assert.Contains("Premier Ball · 1 species", texts);
            Assert.Contains("Pikachu ×2", texts);
            Assert.Contains("Charmander", texts);
            Assert.Contains("Mewtwo", texts);
            Assert.Contains("Not used yet", texts);
            Assert.Contains("Great Ball", texts);   // unused balls are one pill each, not a comma run (V144-7)
            Assert.Contains("Ultra Ball", texts);
            Assert.DoesNotContain(texts, t => t.Contains("Dream", StringComparison.Ordinal) || t.Contains("Ball, ", StringComparison.Ordinal));
            Assert.Contains("1 Game Boy Pokémon is not counted: those games store no ball.", texts);
            Assert.True(texts.IndexOf("Poké Ball · 2 species") < texts.IndexOf("Master Ball · 1 species")); // everyday balls first
            window.GoTo(AppPage.Pokemon);
            Assert.Empty(window.FindControl<StackPanel>("BallsPanel")!.Children); // left behind, not kept alive
            window.Close();

            // Game Boy Pokemon only: the plain empty state that says why.
            var gb = new BallsView(BreedingSourceOf(GameBoyMon(1, 1)));
            await gb.Ready;
            Assert.Contains("No balls to show", gb.ResultTexts);

            // V200-6: always on, so a Classic player sees the button too and the link opens the page.
            new AppPrefsStore(library).Choose(PlayStyle.Classic, "");
            var classic = new MainWindow(library, _ => { }) { BallsSource = BallsSampleSource() };
            classic.Show();
            classic.GoTo(AppPage.Pokemon);
            Assert.True(classic.FindControl<Button>("BallsButton")!.IsVisible);
            classic.GoTo(AppPage.Balls);
            Assert.Equal(AppPage.Balls, classic.CurrentPage);
            classic.Close();
            return 0; // a value makes this the awaited overload (a plain async lambda is async void)
        }, CancellationToken.None);
    }

    private static readonly string[] BallsWithIcons = ["Poké Ball · 2 species", "Premier Ball · 1 species", "Great Ball", "Dive Ball"];

    /// <summary>Task V145-1: with a Gen 3 ROM in the library, each used-ball heading and unused-ball pill carries the ball's item icon
    /// read from that ROM; with no ROM they stay text. Skipped when the Emerald dump is absent.</summary>
    [Fact]
    public async Task BallHeadingsAndPillsShowTheBallIconFromThePlayersRom()
    {
        await Session.Dispatch(async () =>
        {
            var library = NewLibraryWithOneRedGame();
            var sprites = EmeraldSprites(library);
            if (sprites is null)
            {
                return 0;
            }

            var page = new BallsView(BallsSampleSource(), sprites);
            await page.Ready;
            await sprites.Idle();
            foreach (var text in BallsWithIcons)
            {
                var block = page.GetLogicalDescendants().OfType<TextBlock>().First(t => t.Text == text);
                var row = block.GetLogicalAncestors().OfType<Grid>().First();
                Assert.Single(row.GetLogicalDescendants().OfType<PixelImage>());
            }

            var plain = new BallsView(BallsSampleSource());
            await plain.Ready;
            Assert.Empty(plain.GetLogicalDescendants().OfType<PixelImage>());
            Assert.Contains("Great Ball", plain.ResultTexts);
            return 0;
        }, CancellationToken.None);
    }

    private static (TeamPoolMon Mon, PKM Pk) Gen4BallMon(int species, Ball ball, int slot)
    {
        var holding = new DexHolding(species, false, true, "HeartGold", 30, Spot: $"Box 2, slot {slot}");
        var pk = new PK4 { Species = (ushort)species, Version = GameVersion.HG, CurrentLevel = 30 };
        pk.Ball = (byte)ball; // after Version: PKHeX stores an Apricorn ball in the HGSS field only for an HGSS Pokemon
        return (new TeamPoolMon(TeamPoolMon.KeyOf(holding), holding), pk);
    }

    private static Func<(IReadOnlyList<TeamPoolMon> Pool, Func<TeamPoolMon, PKM?> Read)> Gen4BallsSource() => BreedingSourceOf(
        BallMon(25, Ball.Poke, "Emerald", 1),
        Gen4BallMon(197, Ball.Dusk, 2),       // Umbreon in a Dusk Ball
        Gen4BallMon(175, Ball.Friend, 3),     // Togepi in a Friend Ball (Apricorn, HGSS only)
        Gen4BallMon(152, Ball.Cherish, 4));   // Chikorita in a Cherish Ball

    /// <summary>The HeartGold dump in Ryan's test-games folder (copied next to the library) as the ball source with Emerald, or null
    /// when either is absent.</summary>
    private static SpriteImages? HeartGoldSprites(string library)
    {
        var folder = Path.Combine(RepoRootDir(), "test-games");
        var zip = Directory.GetFiles(folder, "Pokemon - HeartGold*.zip").FirstOrDefault();
        var emerald = Directory.GetFiles(folder, "Pokemon - Emerald*.zip").FirstOrDefault();
        if (zip is null || emerald is null || EmeraldSprites(library) is null)
        {
            return null;
        }

        var dir = Path.GetDirectoryName(library)!;
        var rom = Path.Combine(dir, "heartgold-icons.nds");
        if (!File.Exists(rom))
        {
            using var archive = System.IO.Compression.ZipFile.OpenRead(zip);
            System.IO.Compression.ZipFileExtensions.ExtractToFile(archive.Entries.First(e => e.Name.EndsWith(".nds", StringComparison.OrdinalIgnoreCase)), rom);
        }

        return new SpriteImages(new SpriteLibrary(Path.Combine(dir, "sprite-cache"), [(Path.Combine(dir, "emerald-icons.gba"), "0123456789ABCDEF")],
            [(rom, "HEARTGOLD0123456")]));
    }

    private static readonly string[] Gen4BallsWithIcons = ["Dusk Ball · 1 species", "Friend Ball · 1 species", "Cherish Ball · 1 species",
        "Poké Ball · 1 species", "Quick Ball", "Sport Ball"];

    /// <summary>Task V145-1b: with a Gen 4 DS game in the library, Dusk to Cherish and the Apricorn balls carry their bag icon read from
    /// that ROM, like the Gen 3 balls. Skipped when the HeartGold or Emerald dump is absent.</summary>
    [Fact]
    public async Task Gen4BallHeadingsAndPillsShowTheIconFromTheDsRom()
    {
        await Session.Dispatch(async () =>
        {
            var library = NewLibraryWithOneRedGame();
            var sprites = HeartGoldSprites(library);
            if (sprites is null)
            {
                return 0;
            }

            var page = new BallsView(Gen4BallsSource(), sprites);
            await page.Ready;
            await sprites.Idle();
            Assert.Contains("4 of 24", page.ResultTexts);
            Assert.DoesNotContain(page.ResultTexts, t => t.Contains("Dream", StringComparison.Ordinal));
            foreach (var text in Gen4BallsWithIcons)
            {
                var block = page.GetLogicalDescendants().OfType<TextBlock>().First(t => t.Text == text);
                var row = block.GetLogicalAncestors().OfType<Grid>().First();
                Assert.Single(row.GetLogicalDescendants().OfType<PixelImage>());
            }

            return 0;
        }, CancellationToken.None);
    }

    private static (TeamPoolMon Mon, PKM Pk) Gen5BallMon(int species, Ball ball, int slot)
    {
        var holding = new DexHolding(species, false, true, "Black", 30, Spot: $"Box 3, slot {slot}");
        var pk = new PK5 { Species = (ushort)species, Version = GameVersion.B, CurrentLevel = 30 };
        pk.Ball = (byte)ball;
        return (new TeamPoolMon(TeamPoolMon.KeyOf(holding), holding), pk);
    }

    private static Func<(IReadOnlyList<TeamPoolMon> Pool, Func<TeamPoolMon, PKM?> Read)> Gen5BallsSource() => BreedingSourceOf(
        BallMon(25, Ball.Poke, "Emerald", 1),
        Gen4BallMon(197, Ball.Dusk, 2),       // Umbreon in a Dusk Ball
        Gen5BallMon(517, Ball.Dream, 3),      // Munna in a Dream Ball (Dream World)
        Gen5BallMon(495, Ball.Poke, 4));      // Snivy in a Poke Ball

    /// <summary>V146-1c: HeartGold then Black (both read in place from Ryan's zips), so balls 1-24 keep the Gen 4 art and the Dream Ball
    /// comes from Black, as <see cref="SpriteLibrary.ForLibrary"/> orders them. Null when a dump is absent.</summary>
    private static SpriteImages? BlackSprites(string library)
    {
        var folder = Path.Combine(RepoRootDir(), "test-games");
        var heartGold = Directory.GetFiles(folder, "Pokemon - HeartGold*.zip").FirstOrDefault();
        var black = Directory.GetFiles(folder, "Pokemon - Black Version (*.zip").FirstOrDefault();
        if (heartGold is null || black is null || EmeraldSprites(library) is null)
        {
            return null;
        }

        var dir = Path.GetDirectoryName(library)!;
        return new SpriteImages(new SpriteLibrary(Path.Combine(dir, "sprite-cache"), [(Path.Combine(dir, "emerald-icons.gba"), "0123456789ABCDEF")],
            [(heartGold, "HEARTGOLD0123456"), (black, "BLACK01234567890")]));
    }

    private static readonly string[] Gen5BallsWithIcons = ["Dream Ball · 1 species", "Dusk Ball · 1 species", "Poké Ball · 2 species"];

    /// <summary>Task V146-1c: with a Gen 5 DS game in the library, the Dream Ball heading carries its bag icon read from that ROM, like
    /// the older balls. Skipped when the HeartGold, Black or Emerald dump is absent.</summary>
    [Fact]
    public async Task DreamBallHeadingShowsTheIconFromTheGen5Rom()
    {
        await Session.Dispatch(async () =>
        {
            var library = NewLibraryWithOneRedGame();
            var sprites = BlackSprites(library);
            if (sprites is null)
            {
                return 0;
            }

            var page = new BallsView(Gen5BallsSource(), sprites);
            await page.Ready;
            await sprites.Idle();
            foreach (var text in Gen5BallsWithIcons)
            {
                var block = page.GetLogicalDescendants().OfType<TextBlock>().First(t => t.Text == text);
                var row = block.GetLogicalAncestors().OfType<Grid>().First();
                Assert.Single(row.GetLogicalDescendants().OfType<PixelImage>());
            }

            return 0;
        }, CancellationToken.None);
    }

    private static readonly string[] BallsPictureStates = ["1-grid", "2-gameboy", "3-collection", "4-gen4", "5-gen5"];

    /// <summary>V144-4 pictures (when TALLGRASS_PICS names a folder): the ball grid, Game Boy only and the Collection sub-nav, Dark and
    /// Light at 1100 and 1280.</summary>
    [Fact]
    public async Task BallsPicturesAreSavedForTheReview()
    {
        var folder = Environment.GetEnvironmentVariable("TALLGRASS_PICS");
        if (string.IsNullOrEmpty(folder))
        {
            return;
        }

        Directory.CreateDirectory(folder);
        await Session.Dispatch(async () =>
        {
            var library = NewLibraryWithOneRedGame();
            var gen3Sprites = EmeraldSprites(library);
            var gen4Sprites = HeartGoldSprites(library); // V145-1b: the DS ball source
            var gen5Sprites = BlackSprites(library); // V146-1c: the Dream Ball source
            var gb = BreedingSourceOf(GameBoyMon(1, 1));
            foreach (var theme in new[] { ThemeChoice.Dark, ThemeChoice.Light })
            {
                new AppPrefsStore(library).Save(AppPrefs.For(PlayStyle.Comfortable, "1.45.0") with { Theme = theme });
                foreach (var (width, height) in new[] { (1100, 900), (1280, 900) })
                {
                    var tag = $"{theme.ToString().ToLowerInvariant()}-{width}";
                    foreach (var name in BallsPictureStates)
                    {
                        var sprites = name switch { "4-gen4" => gen4Sprites, "5-gen5" => gen5Sprites, _ => gen3Sprites };
                        var window = new MainWindow(library, _ => { })
                        {
                            Width = width, Height = height, BreedingSprites = sprites,
                            BallsSource = name switch
                            {
                                "2-gameboy" => gb, "4-gen4" => Gen4BallsSource(), "5-gen5" => Gen5BallsSource(), _ => BallsSampleSource(),
                            },
                        };
                        window.FreezeClockForTest("9:41 AM");
                        window.Show();
                        window.GoTo(name == "3-collection" ? AppPage.Pokemon : AppPage.Balls);
                        if (window.BallsPage is { } page && name != "3-collection")
                        {
                            await page.Ready;
                        }

                        if (sprites is not null)
                        {
                            await sprites.Idle();
                        }

                        SaveQaFrame(window, Path.Combine(folder, $"{name}-{tag}.png"));
                        window.Close();
                    }
                }
            }

            Ui.ApplyTheme(Avalonia.Application.Current!, ThemeChoice.Dark);
            return 0;
        }, CancellationToken.None);
    }
}
