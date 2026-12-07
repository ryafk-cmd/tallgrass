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

/// <summary>Task V143-4b: the Collection > Breeding tracker page. Runs on the shared headless session.
/// Gen 3 natures come from PID % 25 (3 = Adamant, 5 = Bold).</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed partial class MainWindowBreedingTests : HeadlessTestBase
{
    /// <summary>Task V143-6: Breeding ranks and Who can learn results carry the species' box icon (shared SpriteImages.WithIcon, as
    /// the Vault cards); with no Gen 3 game the rows stay text-only. Skipped when the Emerald dump is absent.</summary>
    [Fact]
    public async Task BreedingAndWhoCanLearnRowsShowBoxIcons()
    {
        await Session.Dispatch(async () =>
        {
            var (library, _, _) = Scratch();
            var sprites = EmeraldSprites(library);
            if (sprites is null)
            {
                return 0;
            }

            var source = BreedingSourceOf(
                BreedingMon(4, 5, 12, "Emerald", 1, 31, 20, 10, 10, 10, 31),
                BreedingMon(5, 3, 20, "Emerald", 2, 31, 31, 10, 10, 10, 31));
            var breeding = new BreedingView(library, source, sprites);
            await breeding.Ready;
            breeding.SetGoal("Charmander", "Adamant", 31, 31, null, null, null, 31);
            Avalonia.Threading.Dispatcher.UIThread.RunJobs(); // the posted TextChanged re-renders first
            await sprites.Idle(); // V144-1: icons load off the UI thread
            Assert.Equal(2, breeding.GetLogicalDescendants().OfType<PixelImage>().Count());
            var plain = new BreedingView(library, source);
            await plain.Ready;
            Assert.Empty(plain.GetLogicalDescendants().OfType<PixelImage>());

            var team = new TeamBuilderView(library, new LibraryImporter(library).ReadManifest(), Gen1, whoCanLearn: true, sprites: sprites);
            await team.Ready;
            team.SetMove("Thunderbolt");
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            await sprites.Idle();
            Assert.Single(team.GetLogicalDescendants().OfType<PixelImage>()); // Pikachu, the only learner in Red/Blue
            Assert.Contains(team.LearnerTexts, t => t.StartsWith("Pikachu Lv7", StringComparison.Ordinal));
            return 0;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task TheBreedingPageRanksYourPokemonClosestFirstKeepsTheGoalAndClassicPlayersSeeTheButtonToo()
    {
        await Session.Dispatch(async () =>
        {
            var library = NewLibraryWithOneRedGame();
            new AppPrefsStore(library).Choose(PlayStyle.Comfortable, ""); // a Comfort feature; a fresh library defaults to Classic
            var source = BreedingSourceOf(
                BreedingMon(4, 5, 12, "Emerald", 1, 31, 20, 10, 10, 10, 31),   // Charmander, Bold: wrong nature, Atk short
                BreedingMon(5, 3, 20, "Emerald", 2, 31, 31, 10, 10, 10, 31),   // Charmeleon, Adamant: meets the goal
                BreedingMon(25, 3, 9, "Emerald", 3, 31, 31, 31, 31, 31, 31));  // Pikachu: another family, not compared
            var window = new MainWindow(library, _ => { }) { BreedingSource = source };
            window.Show();
            window.GoTo(AppPage.TeamBuilder); // V200-14 step 2.5: Breeding is an action of the Team tab
            Assert.True(window.FindControl<Button>("BreedingButton")!.IsEffectivelyVisible);

            // No goal yet: the invitation with the pool count.
            window.GoTo(AppPage.Breeding);
            var page = window.BreedingPage!;
            await page.Ready;
            Assert.Contains("Set a goal", page.ResultTexts);

            // A goal: the family only, closest first, with what the other one lacks.
            page.SetGoal("charmander", "Adamant", 31, 31, null, null, null, 31);
            Assert.Equal(2, page.RankedTexts.Count);
            Assert.StartsWith("Charmeleon", page.RankedTexts[0], StringComparison.Ordinal);
            Assert.StartsWith("Charmander", page.RankedTexts[1], StringComparison.Ordinal);
            Assert.Contains("Meets the goal", page.ResultTexts);
            Assert.Contains(page.ResultTexts, t => t.StartsWith("Missing: Adamant nature (is Bold); Atk 20, wants 31", StringComparison.Ordinal));
            Assert.False(File.Exists(BreedingGoal.PathFor(library))); // V144-1: written once typing pauses, not per keystroke
            page.SaveGoal();
            Assert.True(File.Exists(BreedingGoal.PathFor(library)));

            // A part nobody has is named; a bad IV and an unknown species are said in words.
            page.SetGoal("charmander", "Adamant", 31, 31, 31, null, null, 31);
            Assert.Contains(page.ResultTexts, t => t.Contains("None of these has: Def 31+", StringComparison.Ordinal));
            page.SetGoal("notamon", null, 40);
            Assert.Equal(0, page.Goal.Species);
            Assert.Null(page.Goal.Ivs[0]);

            // The goal is kept between visits: leaving the page writes the last change straight away.
            page.SetGoal("Charmander", "Adamant", 31);
            window.GoTo(AppPage.Pokemon);
            window.GoTo(AppPage.Breeding);
            page = window.BreedingPage!;
            await page.Ready;
            Assert.Equal(4, page.Goal.Species);
            Assert.Equal(31, page.Goal.Ivs[0]);
            Assert.Null(page.Goal.Ivs[1]); // the last change (the saved file before it wanted Atk 31)
            Assert.Equal(2, page.RankedTexts.Count);

            // V144-7: an edit made inside the save pause is written when the window closes on this page.
            page.SetGoal("Charmander", "Adamant", 31, 31);
            window.Close();
            Assert.Equal(31, BreedingGoal.Load(library).Ivs[1]);

            // V200-6: always on, so a Classic player sees the button too and the link opens the page.
            new AppPrefsStore(library).Choose(PlayStyle.Classic, "");
            var classic = new MainWindow(library, _ => { });
            classic.Show();
            classic.GoTo(AppPage.TeamBuilder);
            Assert.True(classic.FindControl<Button>("BreedingButton")!.IsVisible);
            classic.GoTo(AppPage.Breeding);
            Assert.Equal(AppPage.Breeding, classic.CurrentPage);
            classic.Close();
            return 0; // a value makes this the awaited overload (a plain async lambda is async void)
        }, CancellationToken.None);
    }

    /// <summary>V145-4: a Gold daycare with a nicknamed Pikachu and a Ditto and an egg waiting, an Emerald one with a lone Marill
    /// (the incense "or" egg is only named for a pair), a Platinum pair that cannot breed, and an empty Crystal daycare.</summary>
    private static IReadOnlyList<(string Game, DaycareReport Report)> DaycareSample()
    {
        static DaycareParent P(int species, string nick, int gender, int left, int now) => new(species, SpeciesFinder.NameOf(species), nick, gender, left, now);
        return
        [
            ("Pokemon Gold", new DaycareReport(2, true, [P(25, "SPARKY", 1, 12, 17), P(132, "DITTO", 2, 20, 21)], true, 172, 0, "", "")),
            ("Pokemon Emerald", new DaycareReport(3, true, [P(183, "MARILL", 1, 9, 9)], false, 0, 0, "", "")),
            ("Pokemon Platinum", new DaycareReport(4, true, [P(1, "", 0, 30, 34), P(4, "", 0, 18, 22)], false, 0, 0, "", "")),
            ("Pokemon Crystal", new DaycareReport(2, true, [], false, 0, 0, "", "")),
        ];
    }

    /// <summary>V145-4b: the Daycare section at the foot of the Breeding page: parents, levels gained, a waiting egg and the likely egg;
    /// empty daycares in one line; no section at all without a Gen 2 to 4 save.</summary>
    [Fact]
    public async Task TheBreedingPageShowsWhoIsInEachDaycare()
    {
        await Session.Dispatch(async () =>
        {
            var library = NewLibraryWithOneRedGame();
            var source = BreedingSourceOf(BreedingMon(4, 5, 12, "Emerald", 1, 31, 20, 10, 10, 10, 31));
            var page = new BreedingView(library, source, null, DaycareSample);
            await page.Ready;
            var texts = page.DaycareTexts;
            Assert.Contains("Daycare", texts);
            Assert.Contains("SPARKY (Pikachu)", texts);
            Assert.Contains("Left at Lv 12, now Lv 17", texts);
            Assert.Contains("+5 levels", texts);
            Assert.Contains("+1 level", texts);
            Assert.Contains("Egg waiting", texts);
            Assert.Contains("Likely egg: Pichu.", texts);
            Assert.Contains("No levels yet", texts);
            Assert.Contains("Leave a second Pokémon to get an egg.", texts);
            Assert.Contains("Bulbasaur", texts);
            Assert.Contains("These two cannot make an egg together.", texts);
            Assert.Contains("Nobody is at the daycare in your other saves: Pokemon Crystal.", texts);

            // V145-6: one plate per game with someone in it; the levels gained are a chip beside the name.
            Assert.Equal(3, page.GetLogicalDescendants().OfType<Border>().Count(b => b.Classes.Contains("daycaregame")));
            var chips = page.GetLogicalDescendants().OfType<Border>().Where(b => b.Classes.Contains("chip")).Select(b => (b.Child as TextBlock)?.Text).ToList();
            Assert.Contains("+5 levels", chips);
            Assert.Contains("No levels yet", chips);

            var none = new BreedingView(library, source, null, () => []);
            await none.Ready;
            Assert.Empty(none.DaycareTexts);
            return 0;
        }, CancellationToken.None);
    }

    /// <summary>Waits for the pair ranking, and for any re-rank the posted TextChanged events start meanwhile (a stale answer is dropped).</summary>
    private static async Task SettledPairs(BreedingView page)
    {
        Task seen;
        do
        {
            seen = page.PairsReady;
            await seen;
            await Task.Yield();
        }
        while (!ReferenceEquals(seen, page.PairsReady));
    }

    private static readonly (string Title, GameVersion? Version)[] PairGames = [("Pokemon Emerald", GameVersion.E), ("Pokemon Platinum", GameVersion.Pt), ("Pokemon X", GameVersion.X), ("Pokemon Y", null)];

    /// <summary>V146-4b: the pair finder card: hidden until a goal is set, ranked pairs with the item to hold and the chance per egg for a
    /// Gen 3 game, X / Y's rules with a Destiny Knot for a named 3DS game (V147-5), "Not covered" for a 3DS game it cannot name, and no card
    /// when the library has no game it can name.
    /// PK3 gender comes from the PID's low byte (Charmander is female below 31), the nature from PID % 25 (3 = Adamant, 5 = Bold).</summary>
    [Fact]
    public async Task TheBreedingPageRanksPairsForAGameAndNamesGamesItDoesNotCover()
    {
        await Session.Dispatch(async () =>
        {
            var library = NewLibraryWithOneRedGame();
            var source = BreedingSourceOf(
                BreedingMon(4, 5, 12, "Emerald", 1, 31, 20, 10, 10, 10, 31),
                BreedingMon(5, 53, 20, "Emerald", 2, 31, 31, 10, 10, 10, 31),
                BreedingMon(132, 3, 30, "Vault", 3, 31, 31, 31, 31, 31, 31));
            var page = new BreedingView(library, source, null, null, PairGames);
            await page.Ready;
            Assert.Empty(page.PairTexts); // no goal yet

            page.SetGoal("Charmander", "Adamant", 31, 31, null, null, null, 31);
            Assert.Contains("Ranking pairs...", page.PairTexts); // the ranking runs off the UI thread (V147-1)
            await SettledPairs(page);
            var texts = page.PairTexts;
            Assert.DoesNotContain("Ranking pairs...", texts);
            Assert.Contains(texts, t => t.Contains("with Emerald's rules", StringComparison.Ordinal) && t.EndsWith("The egg hatches in a Poké Ball. Emerald passes 1 to 3 IVs (a game bug).", StringComparison.Ordinal));
            Assert.Contains(texts, t => t.StartsWith("with Ditto", StringComparison.Ordinal));
            Assert.Contains("Hold Everstone", texts);
            Assert.Contains("per egg", texts);
            Assert.Contains(texts, t => t.StartsWith("Egg: Charmander, meets ", StringComparison.Ordinal) && !t.Contains("Poké Ball", StringComparison.Ordinal));
            Assert.Contains(texts, t => t.EndsWith('%'));

            page.PickPairGame("Pokemon X");
            await SettledPairs(page);
            Assert.Contains(page.PairTexts, t => t.Contains("with X / Y's rules", StringComparison.Ordinal));
            Assert.Contains("Hold Destiny Knot", page.PairTexts);

            page.PickPairGame("Pokemon Y");
            Assert.Contains(page.PairTexts, t => t.StartsWith(BreedingRules.NotCovered, StringComparison.Ordinal) && t.Contains("Pokemon Y", StringComparison.Ordinal));

            var none = new BreedingView(library, source, null, null, []);
            await none.Ready;
            none.SetGoal("Charmander", "Adamant", 31, 31, null, null, null, 31);
            Assert.Empty(none.PairTexts);
            return 0;
        }, CancellationToken.None);
    }

    private static (TeamPoolMon Mon, PKM Pk) Knowing((TeamPoolMon Mon, PKM Pk) mon, ushort move)
    {
        mon.Pk.Move1 = move;
        return mon;
    }

    private static async Task SettledEggMoves(BreedingView page)
    {
        Task seen;
        do
        {
            seen = page.EggMovesReady;
            await seen;
            await Task.Yield();
        }
        while (!ReferenceEquals(seen, page.EggMovesReady));
    }

    /// <summary>V147-4: the Egg moves card follows the pair finder's game: hidden with no goal species, the goal's egg moves with the male that
    /// knows one marked Ready (Bite, 44, is a Gen 3 Charmander egg move), and hidden for a game the pair finder does not cover.</summary>
    [Fact]
    public async Task TheBreedingPageListsEggMovesAndWhichMaleCanPassThem()
    {
        await Session.Dispatch(async () =>
        {
            var library = NewLibraryWithOneRedGame();
            var source = BreedingSourceOf(
                BreedingMon(4, 5, 12, "Emerald", 1, 31, 20, 10, 10, 10, 31),
                Knowing(BreedingMon(5, 53, 20, "Emerald", 2, 31, 31, 10, 10, 10, 31), 44));
            var page = new BreedingView(library, source, null, null, PairGames);
            await page.Ready;
            page.SetGoal("", "Adamant", 31, null, null, null, null, null);
            await SettledPairs(page);
            Assert.NotEmpty(page.PairTexts);
            Assert.Empty(page.EggMoveTexts); // no species in the goal

            page.SetGoal("Charmander", "Adamant", 31, null, null, null, null, null);
            Assert.Contains("Finding egg moves...", page.EggMoveTexts);
            await SettledEggMoves(page);
            var texts = page.EggMoveTexts;
            Assert.Contains("Egg moves for Charmander", texts);
            Assert.DoesNotContain("Finding egg moves...", texts);
            Assert.Contains(texts, t => t.StartsWith("Moves a Charmander egg can hatch knowing in Emerald, 1 of ", StringComparison.Ordinal));
            var bite = texts.ToList().IndexOf("Bite");
            Assert.True(bite > 0);
            Assert.StartsWith("Father: Charmeleon Lv20 (Emerald, Box 1, slot 2)", texts[bite + 1], StringComparison.Ordinal);
            Assert.Equal("Ready", texts[bite + 2]);
            Assert.Equal(1, texts.Count(t => t == "Ready"));
            Assert.Contains(texts, t => t is "Find" or "Chain");

            page.PickPairGame("Pokemon Y");
            Assert.Empty(page.EggMoveTexts);
            return 0;
        }, CancellationToken.None);
    }

    [Theory]
    [InlineData(0.5, "50%")]
    [InlineData(0.0123, "1.23%")]
    [InlineData(0.05, "5.0%")]
    [InlineData(0.0004, "under 0.1%")]
    [InlineData(0.0, "0%")]
    public void PairChancesReadAsPercents(double p, string text) => Assert.Equal(text, BreedingView.Percent(p));

    private static readonly string[] BreedingPictureStates = ["1-nogoal", "2-ranked", "3-nobody", "4-daycare", "5-pairs", "6-eggmoves", "7-pairs-x"];

    /// <summary>V143-4c pictures (when TALLGRASS_PICS names a folder): no goal, a ranked family and a part nobody has, Dark and Light at 1100 and 1280.</summary>
    [Fact]
    public async Task BreedingPicturesAreSavedForTheReview()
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
            var source = BreedingSourceOf(
                BreedingMon(4, 5, 12, "Emerald", 1, 31, 20, 10, 10, 10, 31),
                BreedingMon(5, 3, 20, "Emerald", 2, 31, 31, 10, 10, 10, 31),
                BreedingMon(6, 8, 41, "FireRed", 7, 31, 28, 31, 12, 25, 30),
                BreedingMon(4, 28, 5, "Vault", 14, 4, 31, 31, 31, 31, 8),
                BreedingMon(25, 3, 9, "Emerald", 3, 31, 31, 31, 31, 31, 31),
                Knowing(BreedingMon(5, 53, 24, "Emerald", 4, 31, 31, 10, 10, 10, 31), 44), // V146-4: a male, so the pair finder has pairs; V147-4: knows Bite
                BreedingMon(132, 3, 30, "Vault", 15, 31, 31, 31, 31, 31, 31));
            var sprites = EmeraldSprites(library); // V143-6: the rows' box icons, text-only without the dump
            foreach (var theme in new[] { ThemeChoice.Dark, ThemeChoice.Light })
            {
                new AppPrefsStore(library).Save(AppPrefs.For(PlayStyle.Comfortable, "1.43.0") with { Theme = theme });
                foreach (var (width, height) in new[] { (1100, 1040), (1280, 1040) }) // tall enough for the ranked list and "Still missing"
                {
                    var tag = $"{theme.ToString().ToLowerInvariant()}-{width}";
                    foreach (var name in BreedingPictureStates)
                    {
                        if (File.Exists(BreedingGoal.PathFor(library)))
                        {
                            File.Delete(BreedingGoal.PathFor(library));
                        }
                        var window = new MainWindow(library, _ => { }) { Width = width, Height = name switch { "4-daycare" => 1440, "5-pairs" or "7-pairs-x" => 1840, "6-eggmoves" => 2640, _ => height }, BreedingSource = source, BreedingSprites = sprites,
                            DaycareSource = name == "4-daycare" ? DaycareSample : () => [], BreedingGames = name is "5-pairs" or "6-eggmoves" or "7-pairs-x" ? PairGames : [] };
                        window.FreezeClockForTest("9:41 AM");
                        window.Show();
                        window.GoTo(AppPage.Breeding);
                        var page = window.BreedingPage!;
                        await page.Ready;
                        if (name is "2-ranked" or "5-pairs" or "6-eggmoves" or "7-pairs-x")
                        {
                            page.SetGoal("Charmander", "Adamant", 31, 31, null, null, null, 31);
                            if (name == "7-pairs-x")
                            {
                                page.PickPairGame("Pokemon X"); // V147-5: Gen 6 rules, Destiny Knot, ball and hidden ability notes
                            }

                            await SettledPairs(page);
                            await SettledEggMoves(page);
                        }
                        else if (name == "3-nobody")
                        {
                            page.SetGoal("Charmander", "Jolly", 31, 31, 31, 31, 31, 31); // nobody here is Jolly
                        }

                        if (sprites is not null)
                        {
                            await sprites.Idle(); // V144-1: icons load off the UI thread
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

/// <summary>Helpers of MainWindowBreedingTests that other test classes also use (imported with using static).</summary>
internal static class MainWindowBreedingSupport
{
    internal static (TeamPoolMon Mon, PKM Pk) BreedingMon(int species, uint pid, int level, string where, int slot, params int[] ivs)
    {
        var pk = new PK3 { Species = (ushort)species, PID = pid, CurrentLevel = (byte)level };
        pk.IV_HP = ivs[0];
        pk.IV_ATK = ivs[1];
        pk.IV_DEF = ivs[2];
        pk.IV_SPA = ivs[3];
        pk.IV_SPD = ivs[4];
        pk.IV_SPE = ivs[5];
        var holding = new DexHolding(species, false, true, where, level, Spot: $"Box 1, slot {slot}");
        return (new TeamPoolMon(TeamPoolMon.KeyOf(holding), holding), pk);
    }

    internal static Func<(IReadOnlyList<TeamPoolMon> Pool, Func<TeamPoolMon, PKM?> Read)> BreedingSourceOf(params (TeamPoolMon Mon, PKM Pk)[] mons)
    {
        var map = mons.ToDictionary(m => m.Mon.Key, m => m.Pk);
        return () => ([.. mons.Select(m => m.Mon)], m => map.GetValueOrDefault(m.Key));
    }

    /// <summary>Box icons read from the Emerald dump in Ryan's test-games folder (copied next to the library), or null when it is absent.</summary>
    internal static SpriteImages? EmeraldSprites(string library)
    {
        var zip = Directory.GetFiles(Path.Combine(RepoRootDir(), "test-games"), "Pokemon - Emerald*.zip").FirstOrDefault();
        if (zip is null)
        {
            return null;
        }

        var rom = Path.Combine(Path.GetDirectoryName(library)!, "emerald-icons.gba");
        if (!File.Exists(rom))
        {
            using var archive = System.IO.Compression.ZipFile.OpenRead(zip);
            System.IO.Compression.ZipFileExtensions.ExtractToFile(archive.Entries.First(e => e.Name.EndsWith(".gba", StringComparison.OrdinalIgnoreCase)), rom);
        }

        return new SpriteImages(new SpriteLibrary(Path.Combine(Path.GetDirectoryName(library)!, "sprite-cache"), [(rom, "0123456789ABCDEF")]));
    }
}
