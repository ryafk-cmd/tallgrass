using Avalonia.Controls;
using PKHeX.Core;
using Tallgrass.Core;
using Xunit;
using static Tallgrass.App.Tests.VaultViewSupport;
using static Tallgrass.App.Tests.MainWindowSupport;
using static Tallgrass.App.Tests.MainWindowBreedingSupport;
using static Tallgrass.App.Tests.MainWindowQaPicturesSupport;

namespace Tallgrass.App.Tests;

/// <summary>Task V147-2: the Collection > EV planner page. Runs on the shared headless session. Uses the
/// Breeding test helpers (EmeraldSprites).</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed partial class MainWindowEvPlannerTests : HeadlessTestBase
{
    private static (TeamPoolMon Mon, PKM Pk) EvMon(PKM pk, int species, int level, string where, int slot, params int[] evs)
    {
        pk.Species = (ushort)species;
        pk.CurrentLevel = (byte)level;
        if (evs.Length == 6)
        {
            (pk.EV_HP, pk.EV_ATK, pk.EV_DEF, pk.EV_SPA, pk.EV_SPD, pk.EV_SPE) = (evs[0], evs[1], evs[2], evs[3], evs[4], evs[5]);
        }

        var holding = new DexHolding(species, false, true, where, level, Spot: $"Box 1, slot {slot}");
        return (new TeamPoolMon(TeamPoolMon.KeyOf(holding), holding), pk);
    }

    private static Func<(IReadOnlyList<TeamPoolMon> Pool, Func<TeamPoolMon, PKM?> Read, Func<TeamPoolMon, PKM, GameVersion?> Game)> EvSourceOf(
        params (TeamPoolMon Mon, PKM Pk)[] mons) =>
        () => ([.. mons.Select(m => m.Mon)], m => mons.Single(p => p.Mon == m).Pk,
            (m, _) => m.Holding.Where switch { "Emerald" => GameVersion.E, "HeartGold" => GameVersion.HG, _ => null });

    private static Func<(IReadOnlyList<TeamPoolMon> Pool, Func<TeamPoolMon, PKM?> Read, Func<TeamPoolMon, PKM, GameVersion?> Game)> EvSampleSource() => EvSourceOf(
        EvMon(new PK3(), 263, 20, "Emerald", 1, 0, 252, 0, 0, 0, 120),  // Zigzagoon: Attack full, Speed 120 (132 left), 138 left in all
        EvMon(new PK4(), 399, 12, "HeartGold", 2, 0, 0, 0, 0, 0, 0),     // Bidoof: none yet, a game with no route table
        EvMon(new PK3(), 258, 40, "Emerald", 3, 6, 252, 0, 0, 0, 252),  // Mudkip: all 510
        EvMon(new PK1(), 25, 20, "Red", 4));                            // Gen 1: stat experience, counted in the hint

    [Fact]
    public async Task TheCollectionOpensTheEvPlannerWithBarsPlacesAndTipsAndClassicPlayersSeeTheButtonToo()
    {
        await Session.Dispatch(async () =>
        {
            var library = NewLibraryWithOneRedGame();
            new AppPrefsStore(library).Choose(PlayStyle.Comfortable, ""); // a Comfort feature; a fresh library defaults to Classic
            var window = new MainWindow(library, _ => { }) { EvPlannerSource = EvSampleSource() };
            window.Show();
            window.GoTo(AppPage.TeamBuilder); // V200-14 step 2.5: the EV planner is an action of the Team tab
            var button = window.FindControl<Button>("EvPlannerButton")!;
            Assert.True(button.IsEffectivelyVisible);
            button.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            Assert.Equal(AppPage.EvPlanner, window.CurrentPage);

            var page = window.EvPlannerPage!;
            await page.Ready;
            Assert.Equal(3, page.Choices.Count); // by name: Bidoof, Mudkip, Zigzagoon; the Gen 1 Pikachu is not offered
            Assert.StartsWith("Bidoof · HeartGold, Box 1, slot 2", page.Choices[0]);
            Assert.Contains("1 Pokémon is not listed: Gen 1 and 2 games use stat experience, not EVs.", page.ResultTexts);

            // Bidoof, first: nothing earned, HP suggested, no route table so example species of Gen 4.
            var texts = page.ResultTexts.ToList();
            Assert.Contains("0 of 510", texts);
            Assert.Contains("HP 0 of 252", texts);
            Assert.Contains("Pokémon that give HP", texts);
            Assert.Contains(texts, t => t.StartsWith("No route table for this game yet. Gen 4", StringComparison.Ordinal));
            Assert.Contains(texts, t => t.Contains("HP Up adds 10 HP EVs", StringComparison.Ordinal));
            Assert.Contains(texts, t => t.Contains("Power Weight adds 4 HP EVs", StringComparison.Ordinal));

            // Zigzagoon: Speed suggested (most EVs with room), wild Emerald spots, Attack full and offered no chip.
            page.Pick(2);
            texts = [.. page.ResultTexts];
            Assert.Contains("372 of 510", texts);
            Assert.Contains("138", texts);
            Assert.Contains("Speed 120 of 252", texts);
            Assert.Contains("132 left", texts);
            Assert.Contains("Attack 252 of 252", texts);
            Assert.Contains("full", texts);
            Assert.Contains("Where to earn Speed", texts);
            Assert.Contains(texts, t => t.EndsWith(" Speed", StringComparison.Ordinal) && t.Contains(" gives ", StringComparison.Ordinal));
            Assert.Contains(texts, t => t.Contains("Macho Brace", StringComparison.Ordinal)); // Gen 3
            var chips = page.StatChips;
            Assert.DoesNotContain(chips, c => (string?)c.Content == "Attack");
            Assert.True(Assert.Single(chips, c => c.IsChecked == true).Content is "Speed");
            Assert.Single(chips, c => (string?)c.Content == "HP").IsChecked = true;
            Assert.Contains("Where to earn HP", page.ResultTexts);
            Assert.True(Assert.Single(page.StatChips, c => c.IsChecked == true).Content is "HP");

            // Mudkip: all 510, no chips or places.
            page.Pick(1);
            Assert.Contains("This Pokémon has all 510 EVs. Battles add no more.", page.ResultTexts);
            Assert.Empty(page.StatChips);

            window.GoTo(AppPage.Pokemon);
            Assert.Empty(window.FindControl<StackPanel>("EvPlannerPanel")!.Children); // left behind, not kept alive
            window.Close();

            // Only Gen 1 Pokemon: the plain empty state, and the hint says why.
            var none = new EvPlannerView(EvSourceOf(EvMon(new PK1(), 25, 20, "Red", 1)));
            await none.Ready;
            Assert.Contains("No Pokémon with EVs yet", none.ResultTexts);
            Assert.Empty(none.Choices);

            // V200-6: always on, so a Classic player sees the button too and the link opens the page.
            new AppPrefsStore(library).Choose(PlayStyle.Classic, "");
            var classic = new MainWindow(library, _ => { }) { EvPlannerSource = EvSampleSource() };
            classic.Show();
            classic.GoTo(AppPage.TeamBuilder);
            Assert.True(classic.FindControl<Button>("EvPlannerButton")!.IsVisible);
            classic.GoTo(AppPage.EvPlanner);
            Assert.Equal(AppPage.EvPlanner, classic.CurrentPage);
            classic.Close();
            return 0; // a value makes this the awaited overload (a plain async lambda is async void)
        }, CancellationToken.None);
    }

    private static readonly string[] EvPlannerPictureStates = ["1-wild", "2-examples", "3-full", "4-none", "5-collection"];

    /// <summary>V147-2 pictures (when TALLGRASS_PICS names a folder): Zigzagoon with Emerald spots, Bidoof with examples, a full Mudkip,
    /// only Gen 1 Pokemon and the Collection sub-nav, Dark and Light at 1100 and 1280.</summary>
    [Fact]
    public async Task EvPlannerPicturesAreSavedForTheReview()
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
            var sprites = EmeraldSprites(library);
            var none = EvSourceOf(EvMon(new PK1(), 25, 20, "Red", 1));
            foreach (var theme in new[] { ThemeChoice.Dark, ThemeChoice.Light })
            {
                new AppPrefsStore(library).Save(AppPrefs.For(PlayStyle.Comfortable, "1.47.0") with { Theme = theme });
                foreach (var (width, height) in new[] { (1100, 900), (1280, 900) })
                {
                    var tag = $"{theme.ToString().ToLowerInvariant()}-{width}";
                    foreach (var name in EvPlannerPictureStates)
                    {
                        var window = new MainWindow(library, _ => { })
                        {
                            Width = width, Height = height, EvPlannerSource = name == "4-none" ? none : EvSampleSource(), BreedingSprites = sprites,
                        };
                        window.FreezeClockForTest("9:41 AM");
                        window.Show();
                        window.GoTo(name == "5-collection" ? AppPage.Pokemon : AppPage.EvPlanner);
                        if (window.EvPlannerPage is { } page && name != "5-collection")
                        {
                            await page.Ready;
                            page.Pick(name switch { "1-wild" => 2, "3-full" => 1, _ => 0 });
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
