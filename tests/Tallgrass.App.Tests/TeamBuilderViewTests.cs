using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.LogicalTree;
using Avalonia.VisualTree;
using Tallgrass.Core;
using Xunit;
using static Tallgrass.App.Tests.VaultViewSupport;
using static Tallgrass.App.Tests.TeamBuilderViewSupport;

namespace Tallgrass.App.Tests;

/// <summary>Task V111-4: the Team builder page on the Vault tests' scratch library (Red: Charmander, Pidgey, Pikachu; Blue: Squirtle; real
/// SAV1 saves written by PKHeX). Runs on the shared headless session.</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed partial class TeamBuilderViewTests : HeadlessTestBase
{
    /// <summary>V122-8: TextBox.TextChanged is posted to the UI thread, so the pool only narrows once the queued job has run.</summary>
    private static void Filter(TeamBuilderView view, string text)
    {
        view.SetFilter(text);
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
    }

    [Fact]
    public async Task TheTeamBuilderPoolListsEveryPokemonAndTheFilterNarrowsIt()
    {
        await Session.Dispatch(async () =>
        {
            var (library, _, _) = Scratch();

            var view = await NewTeamBuilder(library);

            Assert.Equal(4, view.PoolLines.Count);
            Assert.Contains(view.PoolLines, l => l.StartsWith("Pikachu Lv7", StringComparison.Ordinal));
            Assert.Contains(view.PoolLines, l => l.StartsWith("Squirtle", StringComparison.Ordinal));
            Filter(view, "blue squirtle");
            Assert.Single(view.PoolLines);
            Filter(view, "zzz");
            Assert.Empty(view.PoolLines);
            return 0; // a value makes this the awaited overload (a plain async lambda is async void)
        }, CancellationToken.None);
    }

    /// <summary>V200-19 LF B2: a pool row never prints the raw word "flagged"; a Pokemon that fails the legality check carries one
    /// "Not legal" mark whose tooltip says what it means; with no sprites the row's picture is the type emblem (no broken-picture disc).</summary>
    [Fact]
    public async Task PoolRowsShowANotLegalMarkWithATooltipAndNeverTheWordFlagged()
    {
        await Session.Dispatch(async () =>
        {
            var (library, _, _) = Scratch();
            var view = await NewTeamBuilder(library);
            var window = new Window { Width = 1100, Height = 1400, Content = new ScrollViewer { Content = view } };
            window.Show();
            window.UpdateLayout();
            var list = view.GetVisualDescendants().OfType<ListBox>().First();
            var words = list.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text ?? "").ToList();
            var marks = list.GetVisualDescendants().OfType<Border>().Where(b => b.Name == "NotLegalMark").ToList();
            var emblems = list.GetVisualDescendants().OfType<Grid>().Count(g => g.Name == "PoolPicture" && g.Children.Count == 1); // the emblem, renamed by the row
            var rows = list.GetVisualDescendants().OfType<Panel>().Count(p => p.Name == "PartyFrontSlot"); // LF3 F1: the rows the 360 epx list lays out
            var notLegal = view.PoolLines.Count(l => l.EndsWith(" - not legal", StringComparison.Ordinal));
            window.Close();

            Assert.DoesNotContain(words, w => w.Contains("flagged", StringComparison.OrdinalIgnoreCase));
            Assert.Equal(notLegal, marks.Count);
            Assert.All(marks, m => Assert.Equal(TeamBuilderView.NotLegalTip, ToolTip.GetTip(m)));
            Assert.True(rows > 0);
            Assert.Equal(rows, emblems);
            return 0;
        }, CancellationToken.None);
    }

    /// <summary>V200-19 LF3 F1: each pool row's picture sits in the fixed party slot (160 epx square), so every row's text starts at one x
    /// and the rows are one height. LF3 F6 (look rule 8): no card inside a card anywhere on the page (the damage result was one).</summary>
    [Fact]
    public async Task PoolRowsShareOnePictureColumnAndThePageHasNoCardInsideACard()
    {
        await Session.Dispatch(async () =>
        {
            var (library, _, _) = Scratch();
            var view = await NewTeamBuilder(library);
            var window = new Window { Width = 1100, Height = 1400, Content = new ScrollViewer { Content = view } };
            window.Show();
            window.UpdateLayout();
            var list = view.GetVisualDescendants().OfType<ListBox>().First();
            var slots = list.GetVisualDescendants().OfType<Panel>().Where(p => p.Name == "PartyFrontSlot").ToList();
            var textX = slots.Select(s => ((Grid)s.Parent!).Children[1]).Select(t => Avalonia.VisualExtensions.TranslatePoint(t, new Avalonia.Point(0, 0), list)!.Value.X).ToList();
            var rowHeights = slots.Select(s => ((Grid)s.Parent!).Bounds.Height).ToList();
            // V200-19 LF5 H3a: the row's text is centred on the picture (which stands on the slot's foot), not on the taller slot
            double MidY(Control c) => Avalonia.VisualExtensions.TranslatePoint(c, new Avalonia.Point(0, c.Bounds.Height / 2), list)!.Value.Y;
            var offCentre = slots.Select(s => MidY(((Panel)((Grid)s.Parent!).Children[1]).Children[0]) - MidY(s.Children[0])).ToList();
            var pictureHeights = slots.Select(s => s.Children[0].Bounds.Height).ToList();
            var nested = view.GetVisualDescendants().OfType<Border>()
                .Count(b => b.Classes.Contains("card") && b.GetVisualAncestors().OfType<Border>().Any(a => a.Classes.Contains("card")));
            window.Close();

            Assert.True(slots.Count >= 2, $"{slots.Count} pool rows laid out"); // the list shows the rows its 360 epx height holds
            Assert.All(slots, s => Assert.Equal((SpriteImages.PartyFrontSlot, SpriteImages.PartyFrontSlot), (s.Bounds.Width, s.Bounds.Height)));
            Assert.All(textX, x => Assert.Equal(textX[0], x, 3));
            Assert.All(rowHeights, h => Assert.Equal(rowHeights[0], h, 3));
            Assert.All(pictureHeights, h => Assert.True(h < SpriteImages.PartyFrontSlot, $"picture {h} epx fills the slot: the check would not tell"));
            Assert.All(offCentre, d => Assert.InRange(d, -0.5, 0.5));
            Assert.Equal(0, nested);
            return 0;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task TheReportCardNamesTheSharedWeaknessAndIsOffInClassic()
    {
        await Session.Dispatch(async () =>
        {
            var (library, _, _) = Scratch();
            var classic = await NewTeamBuilder(library);
            classic.AddFromPool(0);
            Assert.Null(classic.Report); // V141-4: the report card is a Comfort feature, off by default

            var view = new TeamBuilderView(library, new LibraryImporter(library).ReadManifest(), Gen1, reportCard: true);
            await view.Ready;
            Assert.Equal(0, view.Report?.Members);
            // V200-19 LF D4 (look rule 8): both lists are the card's own rows, not a second plate in the card.
            Assert.All(view.GetLogicalDescendants().OfType<ListBox>(), l => Assert.Contains("flat", l.Classes));
            Filter(view, "charmander");
            view.AddFromPool(0);
            Filter(view, "pikachu");
            view.AddFromPool(0);

            var card = Assert.IsType<TeamReportCard>(view.Report);
            Assert.Equal(2, card.Members);
            Assert.Equal(TypeChartEra.Gen1, card.Era);
            Assert.Contains(card.SharedWeaknesses, w => w.Name == "Ground" && w.Weak.Count == 2);
            Assert.StartsWith("Watch out for Ground: 2 of 2 weak", card.Verdict, StringComparison.Ordinal);
            Assert.NotEmpty(card.Uncovered);
            // V141-5: all shared-weakness rows sit in one grid (pill column, text column) so the text lines up.
            var rows = view.GetLogicalDescendants().OfType<Grid>().Single(g => g.Name == "TeamReportWeaknesses");
            Assert.Equal(card.SharedWeaknesses.Count, rows.RowDefinitions.Count);
            Assert.Equal(card.SharedWeaknesses.Count, rows.Children.Count(c => Grid.GetColumn(c) == 1 && c is TextBlock));

            view.RemoveFromTeam(0);
            Assert.Equal(1, view.Report?.Members);
            Assert.Empty(view.Report!.SharedWeaknesses);
            return 0; // a value makes this the awaited overload (a plain async lambda is async void)
        }, CancellationToken.None);
    }

    [Fact]
    public async Task MoveCoverageSplitsEveryTypeIntoHitAndMissedAndIsOffInClassic()
    {
        await Session.Dispatch(async () =>
        {
            var (library, _, _) = Scratch();
            var entries = new LibraryImporter(library).ReadManifest();
            var withoutCoverage = new TeamBuilderView(library, entries, Gen1, reportCard: true);
            await withoutCoverage.Ready;
            Filter(withoutCoverage, "pikachu");
            withoutCoverage.AddFromPool(0);
            Assert.DoesNotContain(withoutCoverage.AllTexts, t => t.Contains("Move coverage", StringComparison.Ordinal)); // V151-1: its own Comfort toggle

            var view = new TeamBuilderView(library, entries, Gen1, reportCard: true, moveCoverage: true);
            await view.Ready;
            Filter(view, "pikachu");
            view.AddFromPool(0);
            Assert.Contains(view.AllTexts, t => t.Contains("Move coverage", StringComparison.Ordinal));
            var card = Assert.IsType<TeamReportCard>(view.Report);
            Assert.Equal(TypeChart.Types(card.Era).Count, card.MovesHit.Count + card.MovesMiss.Count);
            var covered = view.GetLogicalDescendants().OfType<WrapPanel>().SingleOrDefault(w => w.Name == "TeamMoveCovered");
            Assert.Equal(card.MovesHit.Count, covered?.Children.Count ?? 0);
            // V151-4: one coverage section; the own-types "Nobody hits these" list folds into it when moves are counted.
            Assert.DoesNotContain(view.AllTexts, t => t.Contains("Nobody hits these", StringComparison.Ordinal));            return 0;
        }, CancellationToken.None);
    }

    // V152-2
    [Fact]
    public async Task SpeedOrderListsTheTeamFastestFirstAndIsOffInClassic()
    {
        await Session.Dispatch(async () =>
        {
            var (library, _, _) = Scratch();
            var entries = new LibraryImporter(library).ReadManifest();
            var off = new TeamBuilderView(library, entries, Gen1, reportCard: true, moveCoverage: true);
            await off.Ready;
            for (var i = 0; i < 4; i++)
            {
                off.AddFromPool(i);
            }

            Assert.DoesNotContain(off.AllTexts, t => t.Contains("Speed order", StringComparison.Ordinal));
            Assert.DoesNotContain(off.GetLogicalDescendants().OfType<Grid>(), g => g.Name == "TeamSpeedOrder");

            var view = new TeamBuilderView(library, entries, Gen1, reportCard: true, speedOrder: true);
            await view.Ready;
            for (var i = 0; i < 4; i++)
            {
                view.AddFromPool(i);
            }

            var card = Assert.IsType<TeamReportCard>(view.Report);
            Assert.Equal(4, card.SpeedOrder.Count);
            Assert.Contains(view.AllTexts, t => t == "Speed order");
            Assert.Contains(view.AllTexts, t => t == card.SpeedLine);
            var rows = view.GetLogicalDescendants().OfType<Grid>().Single(g => g.Name == "TeamSpeedOrder");
            Assert.Equal(4, rows.RowDefinitions.Count);
            Assert.Equal(card.SpeedOrder.Select(e => e.Value), card.SpeedOrder.OrderByDescending(e => e.Value).Select(e => e.Value));
            return 0;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task WhoCanLearnListsThePoolPokemonThatTakeTheMoveAndIsOffInClassic()
    {
        await Session.Dispatch(async () =>
        {
            var (library, _, _) = Scratch();
            var classic = await NewTeamBuilder(library);
            classic.SetMove("Surf");
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            Assert.Null(classic.Learners); // V143-2c: a Comfort feature, off by default
            Assert.DoesNotContain(classic.AllTexts, t => t.Contains("Who can learn", StringComparison.Ordinal));

            var view = new TeamBuilderView(library, new LibraryImporter(library).ReadManifest(), Gen1, whoCanLearn: true);
            await view.Ready;
            Assert.Contains(view.LearnerTexts, t => t.StartsWith("Type a move's name", StringComparison.Ordinal));

            view.SetMove("thunderb");
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            Assert.Null(view.Learners);
            Assert.Contains(view.LearnerTexts, t => t == "No move is called \"thunderb\". Did you mean Thunderbolt?");

            // Red: Charmander, Pidgey, Pikachu; Blue: Squirtle. Only Pikachu takes TM24 Thunderbolt in Red/Blue.
            view.SetMove("Thunderbolt");
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            var answer = Assert.IsType<MoveLearners>(view.Learners);
            Assert.Equal([25], answer.Learners.Select(m => m.Species));
            Assert.Equal(["TM24 in Red/Blue"], answer.Machines);
            Assert.Contains(view.LearnerTexts, t => t == "1 of your Pokémon can learn Thunderbolt");

            Filter(view, "pikachu");
            view.AddFromPool(0);
            Assert.Contains(view.LearnerTexts, t => t.StartsWith("Pikachu Lv7", StringComparison.Ordinal) && t.EndsWith(" - in the team", StringComparison.Ordinal));

            view.SetMove("Spore");
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            Assert.Contains(view.LearnerTexts, t => t.StartsWith("None of your Pokémon can learn Spore", StringComparison.Ordinal));
            Assert.Equal(classic.Focusables.Count + 1, view.Focusables.Count);
            return 0; // a value makes this the awaited overload (a plain async lambda is async void)
        }, CancellationToken.None);
    }

    [Fact]
    public async Task ShowdownImportChecksEachSetMatchesOwnedPokemonAndIsOffInClassic()
    {
        await Session.Dispatch(async () =>
        {
            var (library, _, _) = Scratch();
            var classic = await NewTeamBuilder(library);
            await classic.ImportAsync("Pikachu\n- Thunder Shock", 1);
            Assert.Null(classic.Imported); // V146-3: a Comfort feature, off by default
            Assert.DoesNotContain(classic.AllTexts, t => t.Contains("Import Showdown text", StringComparison.Ordinal));

            var view = new TeamBuilderView(library, new LibraryImporter(library).ReadManifest(), Gen1, showdownImport: true);
            await view.Ready;
            Assert.Contains(view.AllTexts, t => t == "Import Showdown text");
            await view.ImportAsync("Pikachu\nLevel: 7\n- Thunder Shock\n\nSquirtle\n- Tackle\n\nMewtwo\n- Psychic\n\nNotamon\n- Tackle", 1);
            var rows = Assert.IsAssignableFrom<IReadOnlyList<TeamBuilderView.ImportRow>>(view.Imported);
            Assert.Equal(["Pikachu", "Squirtle", "Mewtwo"], rows.Select(r => r.Set.Name));
            Assert.True(rows[0].Legal, rows[0].Note);
            Assert.StartsWith("Pikachu Lv7", rows[0].Match!.Text, StringComparison.Ordinal);
            Assert.NotNull(rows[1].Match);
            Assert.Null(rows[2].Match);
            var left = Assert.Single(view.ImportRejected);
            Assert.Equal(4, left.Index);
            Assert.Contains(view.AllTexts, t => t.StartsWith("3 sets read: ", StringComparison.Ordinal) && t.EndsWith(", 2 you own", StringComparison.Ordinal));
            Assert.Contains(view.AllTexts, t => t == "You own no Mewtwo yet.");
            Assert.Contains(view.AllTexts, t => t.StartsWith("Set 4 (Notamon): ", StringComparison.Ordinal));

            view.UseImportMatches();
            Assert.Equal(2, view.TeamLines.Count);
            Assert.StartsWith("Pikachu Lv7", view.TeamLines[0], StringComparison.Ordinal);
            Assert.StartsWith("Squirtle", view.TeamLines[1], StringComparison.Ordinal);
            Assert.Equal(classic.Focusables.Count + 4, view.Focusables.Count);
            return 0;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task ShowdownImportThatThrowsUnexpectedlyShowsAnErrorAndLeavesImportUsable()
    {
        await Session.Dispatch(async () =>
        {
            var (library, _, _) = Scratch();
            var view = new TeamBuilderView(library, new LibraryImporter(library).ReadManifest(), Gen1, showdownImport: true)
            {
                CheckSet = (_, _) => throw new NotSupportedException("not a type ShowdownImport.Check filters"),
            };
            await view.Ready;
            await view.ImportAsync("Pikachu\n- Thunder Shock", 1);
            Assert.True(view.ImportEnabled); // V146-3 review: no stuck spinner with Import disabled
            Assert.Null(view.Imported);
            Assert.Contains(view.AllTexts, t => t.Contains("The sets could not be checked.", StringComparison.Ordinal));
            Assert.DoesNotContain(view.AllTexts, t => t == "Checking the sets...");
            return 0;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task ATeamTakesSixAtMostSavesLoadsAndDeletesByName()
    {
        await Session.Dispatch(async () =>
        {
            var (library, red, _) = Scratch();
            var savesBefore = File.ReadAllBytes(LibrarySavePaths.BatterySavePath(red));
            var view = await NewTeamBuilder(library);

            view.AddFromPool(0);
            view.AddFromPool(1);
            view.AddFromPool(1); // the same Pokemon twice is refused
            Assert.Equal(2, view.TeamLines.Count);
            Assert.Contains("already in the team", view.StatusText);
            Assert.Contains("2 Pokémon", view.SummaryText);

            view.SaveAs("  Road   trip ");
            Assert.Contains("Saved team \"Road trip\"", view.StatusText);
            Assert.Equal(["Road trip"], view.SavedTeamNames);

            view.RemoveFromTeam(0);
            view.RemoveFromTeam(0);
            Assert.Empty(view.TeamLines);
            Assert.Equal("The team is empty.", view.SummaryText);

            view.LoadByName("Road trip");
            Assert.Equal(2, view.TeamLines.Count);
            Assert.Contains("Loaded team \"Road trip\"", view.StatusText);
            Assert.NotNull(view.ShowdownText());

            view.DeleteByName("Road trip");
            Assert.Empty(view.SavedTeamNames);
            Assert.Equal(savesBefore, File.ReadAllBytes(LibrarySavePaths.BatterySavePath(red)));
            return 0; // a value makes this the awaited overload (a plain async lambda is async void)
        }, CancellationToken.None);
    }

    [Fact]
    public async Task ASavedTeamNamesAPokemonThatIsNotHeldAnyMore()
    {
        await Session.Dispatch(async () =>
        {
            var (library, _, blue) = Scratch();
            var first = await NewTeamBuilder(library);
            Filter(first, "squirtle");
            first.AddFromPool(0);
            Filter(first, "");
            first.AddFromPool(0);
            first.SaveAs("Mixed");
            File.Delete(LibrarySavePaths.BatterySavePath(blue));

            var again = await NewTeamBuilder(library);
            again.LoadByName("Mixed");

            Assert.Single(again.TeamLines);
            Assert.Contains("1 of its Pokémon are not held any more", again.StatusText);
            return 0; // a value makes this the awaited overload (a plain async lambda is async void)
        }, CancellationToken.None);
    }

    [Fact]
    public async Task AnEmptyLibraryShowsTheEmptyStateOnTheTeamBuilderPage()
    {
        await Session.Dispatch(async () =>
        {
            var dir = Directory.CreateTempSubdirectory("tallgrass-team-empty-").FullName;

            var view = await NewTeamBuilder(Path.Combine(dir, "library"));

            Assert.Contains("No Pokémon yet", string.Join(" ", view.AllTexts));
            Assert.Empty(view.PoolLines);
            return 0; // a value makes this the awaited overload (a plain async lambda is async void)
        }, CancellationToken.None);
    }

    [Fact]
    public async Task TheTeamBuilderButtonOpensThePageAndBackReturnsToCollection()
    {
        await Session.Dispatch(async () =>
        {
            var (library, _, _) = Scratch();
            var window = new MainWindow(library, _ => { });
            window.Show();
            Assert.Null(window.TeamBuilderScreen);
            Assert.NotNull(window.FindControl<Button>("PokemonTabTeam")); // V200-14 step 2.5: the Team builder is the Pokémon area's Team tab

            window.ToggleTeamBuilder();
            await window.TeamBuilderScreen!.Ready;

            Assert.Equal(AppPage.TeamBuilder, window.CurrentPage);
            window.ToggleTeamBuilder();
            Assert.Equal(AppPage.Pokemon, window.CurrentPage);
            Assert.Null(window.TeamBuilderScreen);
            window.Close();
            return 0; // a value makes this the awaited overload (a plain async lambda is async void)
        }, CancellationToken.None);
    }

    [Fact]
    public async Task TheMainWindowGivesTheBattleConditionsRowToEveryPlayer()
    {
        await Session.Dispatch(async () =>
        {
            // V200-6: always on, so Classic players get it too.
            foreach (var (style, expected) in new[] { (PlayStyle.Classic, true), (PlayStyle.Comfortable, true) })
            {
                var (library, _, _) = Scratch();
                new AppPrefsStore(library).Save(AppPrefs.For(style));
                var window = new MainWindow(library, _ => { });
                window.Show();
                window.ToggleTeamBuilder();
                await window.TeamBuilderScreen!.Ready;

                Assert.Equal(expected, window.TeamBuilderScreen.GetLogicalDescendants().OfType<StackPanel>().Any(p => p.Name == "DamageBattleConditions"));
                window.Close();
            }

            return 0; // a value makes this the awaited overload (a plain async lambda is async void)
        }, CancellationToken.None);
    }

    [Fact]
    public async Task TheMainWindowGivesTheVaryingPowerSwitchToEveryPlayer()
    {
        var feature = FeatureCatalogue.Find("damage-varying-power")!;
        Assert.Equal(FeatureKind.Comfort, feature.Kind);
        Assert.Equal(FeatureHome.Pokemon, feature.Home);

        await Session.Dispatch(async () =>
        {
            // V200-6: always on, so Classic players get it too.
            foreach (var (style, expected) in new[] { (PlayStyle.Classic, true), (PlayStyle.Comfortable, true) })
            {
                var (library, _, _) = Scratch();
                new AppPrefsStore(library).Save(AppPrefs.For(style));
                var window = new MainWindow(library, _ => { });
                window.Show();
                window.ToggleTeamBuilder();
                await window.TeamBuilderScreen!.Ready;

                Assert.Equal(expected, window.TeamBuilderScreen.VaryingShown);
                Assert.Equal(expected, window.TeamBuilderScreen.GetLogicalDescendants().OfType<ToggleSwitch>().Any(t => t.Name == "DamageCountVaryingPower"));
                window.Close();
            }

            return 0; // a value makes this the awaited overload (a plain async lambda is async void)
        }, CancellationToken.None);
    }

    [Fact]
    public async Task TheTeamBuilderControlsAreFocusableByKeyboardAndController()
    {
        await Session.Dispatch(async () =>
        {
            var (library, _, _) = Scratch();
            var view = await NewTeamBuilder(library);

            // V122-8: a ListBox is never Focusable itself (keyboard focus lands on its ListBoxItems and arrow keys move between them), so only the other controls must be.
            Assert.All(view.Focusables, c => Assert.True(c.Focusable && c.IsEnabled || c is Button or ListBox));
            Assert.All(view.Focusables.OfType<Button>(), b => Assert.True(b.Focusable));
            return 0; // a value makes this the awaited overload (a plain async lambda is async void)
        }, CancellationToken.None);
    }

    [Fact]
    public async Task TheDamageCalculatorSizesAPoolAttackerAgainstAPoolDefenderAndASpeciesDefender()
    {
        await Session.Dispatch(async () =>
        {
            var (library, red, _) = Scratch();
            var savesBefore = File.ReadAllBytes(LibrarySavePaths.BatterySavePath(red));
            var view = await NewTeamBuilder(library);
            Assert.Contains("none yet", view.DamageLines + view.AttackerText, StringComparison.Ordinal);
            // V165-3: the result card is never an empty box before anything is picked.
            Assert.Contains("each move's damage", view.DamageLines, StringComparison.Ordinal);

            Filter(view, "charmander");
            view.UseAsAttacker(0);
            Assert.Contains("Charmander Lv12", view.AttackerText, StringComparison.Ordinal);
            Assert.Contains("Scratch", view.AttackerText, StringComparison.Ordinal);
            Assert.Contains("defender", view.DamageLines, StringComparison.Ordinal);

            Filter(view, "squirtle");
            view.UseAsDefender(0);
            Assert.Contains("Squirtle Lv5", view.DefenderText, StringComparison.Ordinal);
            Assert.Contains("Scratch (Normal, x1):", view.DamageLines, StringComparison.Ordinal);
            Assert.Contains("Growl: no damage estimate", view.DamageLines, StringComparison.Ordinal);
            Assert.Contains("of Squirtle's", view.DamageLines, StringComparison.Ordinal);

            view.UseSpeciesAsDefender(1, "bulba", "30");
            Assert.Contains("Bulbasaur Lv30", view.DefenderText, StringComparison.Ordinal);
            Assert.Contains("estimated stats", view.DefenderText, StringComparison.Ordinal);
            Assert.Contains("Scratch (Normal, x1):", view.DamageLines, StringComparison.Ordinal);

            Assert.Equal(savesBefore, File.ReadAllBytes(LibrarySavePaths.BatterySavePath(red)));
            return 0; // a value makes this the awaited overload (a plain async lambda is async void)
        }, CancellationToken.None);
    }

    /// <summary>V166-2: a HeartGold library (game code IPKE) whose save holds a Lv50 Garchomp with Earthquake, Dragon Claw and Swords Dance.</summary>
    private static string NewLibraryWithGarchomp(int heldItem = 0, ushort[]? moves = null)
    {
        var dir = Directory.CreateTempSubdirectory("tallgrass-app-test-dmg4-").FullName;
        var header = new byte[0x8000];
        System.Text.Encoding.ASCII.GetBytes("POKEMON HG").CopyTo(header, 0x00);
        System.Text.Encoding.ASCII.GetBytes("IPKE").CopyTo(header, 0x0C);
        header[0x15C] = 0x56; header[0x15D] = 0xCF;
        var source = Path.Combine(dir, "heartgold.nds.src");
        File.WriteAllBytes(source, header);
        var libraryDir = Path.Combine(dir, "library");
        var importer = new LibraryImporter(libraryDir);
        importer.Import(source, _ => false);
        var entry = importer.ReadManifest().Single();

        var sav = new PKHeX.Core.SAV4HGSS(new byte[0x80000]) { OT = "ASH", TID16 = 1234, SID16 = 4321, Version = PKHeX.Core.GameVersion.HG, Language = (int)PKHeX.Core.LanguageID.English };
        var pk = sav.BlankPKM;
        pk.Species = 445;
        pk.CurrentLevel = 50;
        pk.EXP = PKHeX.Core.Experience.GetEXP(50, pk.PersonalInfo.EXPGrowth);
        pk.SetMoves(moves ?? new ushort[] { 89, 337, 14 });
        pk.HealPP();
        pk.OriginalTrainerName = sav.OT;
        pk.TID16 = sav.TID16;
        pk.SID16 = sav.SID16;
        pk.PID = 0xABCDEF01;
        pk.HeldItem = heldItem;
        pk.RefreshAbility(0); // Sand Veil, as a caught Garchomp has (a blank PKM holds ability 0)
        pk.ResetPartyStats();
        sav.SetBoxSlotAtIndex(pk, 0, 0);
        File.WriteAllBytes(LibrarySavePaths.BatterySavePath(libraryDir, entry), sav.Write().ToArray());
        return libraryDir;
    }

    [Fact]
    public async Task TheDamageCalculatorSizesAGenFourPoolAttackerByEachMovesOwnCategory()
    {
        await Session.Dispatch(async () =>
        {
            var library = NewLibraryWithGarchomp();
            var view = new TeamBuilderView(library, new LibraryImporter(library).ReadManifest(), b => new PKHeX.Core.SAV4HGSS(b), tryMove: true);
            await view.Ready;
            view.UseAsAttacker(0);
            Assert.Contains("Garchomp Lv50", view.AttackerText, StringComparison.Ordinal);
            Assert.Equal(4, view.DefenderGeneration); // the species defender's picker follows the attacker

            view.UseSpeciesAsDefender(4, "Blissey", "50");
            Assert.Contains("Blissey Lv50", view.DefenderText, StringComparison.Ordinal);
            Assert.Contains("Earthquake (Ground, x1):", view.DamageLines, StringComparison.Ordinal);
            Assert.Contains("Dragon Claw (Dragon, x1):", view.DamageLines, StringComparison.Ordinal);
            Assert.Contains("Swords Dance: no damage (a status move)", view.DamageLines, StringComparison.Ordinal);

            // A Gen 4 status move in the Try row: the note says why, the card does not repeat it word for word.
            view.SetTryMove("Thunder Wave");
            Assert.Equal("Thunder Wave is a status move in Gen 4: it does no damage.", view.TryNote);
            Assert.Equal("Thunder Wave: no damage (a status move).", view.TryLine);
            Assert.Equal(DamageCalc.Estimate, view.EstimateHint);

            // Gen 4 Ground on a Flying defender: no effect.
            view.UseSpeciesAsDefender(4, "Staraptor", "50");
            Assert.Contains("Earthquake: no effect on Staraptor", view.DamageLines, StringComparison.Ordinal);

            view.UseSpeciesAsDefender(7, "Blissey", "50");
            Assert.Contains("same generation", view.DamageLines, StringComparison.Ordinal);

            // Only a Gen 7 defender: the note names what Gen 7 leaves out.
            var gen7 = new TeamBuilderView(library, new LibraryImporter(library).ReadManifest(), b => new PKHeX.Core.SAV4HGSS(b));
            await gen7.Ready;
            gen7.UseSpeciesAsDefender(7, "Tapu Lele", "50");
            Assert.Equal(DamageCalc.Estimate + " " + DamageCalc.Gen7Note, gen7.EstimateHint);
            return 0; // a value makes this the awaited overload (a plain async lambda is async void)
        }, CancellationToken.None);
    }

    [Fact]
    public async Task CountAbilitiesAndItemsStartsOffAddsTheCritAndCountedLinesWhenOnAndIsOffInClassic()
    {
        await Session.Dispatch(async () =>
        {
            var library = NewLibraryWithGarchomp(DamageCalc.ChoiceBand);
            var classic = new TeamBuilderView(library, new LibraryImporter(library).ReadManifest(), b => new PKHeX.Core.SAV4HGSS(b));
            await classic.Ready;
            Assert.False(classic.CountShown);
            Assert.False(classic.DefenderItemShown); // V170-RL: the "Foe holds" pick is absent in Classic

            var view = new TeamBuilderView(library, new LibraryImporter(library).ReadManifest(), b => new PKHeX.Core.SAV4HGSS(b), tryMove: true, countModifiers: true);
            await view.Ready;
            Assert.True(view.CountShown);
            view.UseAsAttacker(0);
            view.UseSpeciesAsDefender(4, "Snorlax", "50");
            var plain = view.DamageLines;

            // Off by default: the card, the sides and the note read exactly as before the box existed.
            Assert.False(view.DefenderItemShown);
            Assert.DoesNotContain("Critical hit", plain, StringComparison.Ordinal);
            Assert.DoesNotContain("Choice Band", view.AttackerText, StringComparison.Ordinal);
            Assert.Equal(DamageCalc.Estimate, view.EstimateHint);

            view.SetCount(true);
            Assert.Contains("Critical hit", view.DamageLines, StringComparison.Ordinal);
            Assert.Contains("Counted: Choice Band.", view.DamageLines, StringComparison.Ordinal);
            Assert.Contains("Snorlax may have Thick Fat", view.DamageLines, StringComparison.Ordinal);
            Assert.EndsWith(". Ability Sand Veil, holds Choice Band.", view.AttackerText, StringComparison.Ordinal);
            Assert.Equal(DamageCalc.EstimateCounted, view.EstimateHint);
            Assert.DoesNotContain("holds", view.DefenderText, StringComparison.Ordinal); // V167-RL: a defender's item is never counted, so it is not named
            Assert.NotEqual(plain, view.DamageLines);

            // The Try row counts too: a physical move under Choice Band.
            view.SetTryMove("Earthquake");
            Assert.Contains("Counted: Choice Band.", view.TryLine, StringComparison.Ordinal);

            view.SetCount(false);
            Assert.Equal(plain, view.DamageLines);
            Assert.DoesNotContain("Counted", view.TryLine, StringComparison.Ordinal);
            return 0; // a value makes this the awaited overload (a plain async lambda is async void)
        }, CancellationToken.None);
    }

    [Fact]
    public async Task CountVaryingPowerStartsOffNamesLowKicksPowerWhenOnAndIsOffInClassic()
    {
        await Session.Dispatch(async () =>
        {
            // V173-2 part 2b: Garchomp with Low Kick (67) against Snorlax by name (Gen 4, 460.0 kg: 120 power).
            var library = NewLibraryWithGarchomp(moves: [67, 89]);
            var classic = new TeamBuilderView(library, new LibraryImporter(library).ReadManifest(), b => new PKHeX.Core.SAV4HGSS(b));
            await classic.Ready;
            Assert.False(classic.VaryingShown);

            var view = new TeamBuilderView(library, new LibraryImporter(library).ReadManifest(), b => new PKHeX.Core.SAV4HGSS(b), tryMove: true, countModifiers: true, varyingPower: true);
            await view.Ready;
            Assert.True(view.VaryingShown);
            Assert.False(view.VaryingChecked);
            view.UseAsAttacker(0);
            view.UseSpeciesAsDefender(4, "Snorlax", "50");
            var plain = view.DamageLines;
            Assert.Contains("Low Kick: no damage estimate (its power varies)", plain, StringComparison.Ordinal);
            view.SetTryMove("Low Kick");
            Assert.Contains("no damage estimate without a power", view.TryLine, StringComparison.Ordinal);

            view.SetVarying(true);
            Assert.Contains("Counted: Low Kick 120 power (foe 460.0 kg).", view.DamageLines, StringComparison.Ordinal);
            Assert.DoesNotContain("its power varies", view.DamageLines, StringComparison.Ordinal);
            // Part 2c: the Try row follows the box too, also for Eruption whose move table fills 150; a typed power stays as typed.
            Assert.Contains("Counted: Low Kick 120 power (foe 460.0 kg).", view.TryLine, StringComparison.Ordinal);
            Assert.Equal("Low Kick's power varies, so it is worked out for this pair (type a power to try your own).", view.TryNote);
            view.SetTryMove("Eruption");
            Assert.Equal("150", view.TryPowerText);
            Assert.Contains("Counted: Eruption ", view.TryLine, StringComparison.Ordinal);
            Assert.Contains(" HP).", view.TryLine, StringComparison.Ordinal);
            view.SetTryPower("60");
            Assert.DoesNotContain("Counted: Eruption", view.TryLine, StringComparison.Ordinal);

            view.SetVarying(false);
            Assert.Equal(plain, view.DamageLines);
            return 0; // a value makes this the awaited overload (a plain async lambda is async void)
        }, CancellationToken.None);
    }

    [Fact]
    public async Task CountVaryingPowerNamesFlailsPowerByHpWhenOnAndKeepsNoEstimateWhenOff()
    {
        await Session.Dispatch(async () =>
        {
            // V174-2 part 2b: Garchomp (full HP) with Flail (175) against Snorlax by name (Gen 4): 20 power at full HP.
            var library = NewLibraryWithGarchomp(moves: [175, 89]);
            var view = new TeamBuilderView(library, new LibraryImporter(library).ReadManifest(), b => new PKHeX.Core.SAV4HGSS(b), countModifiers: true, varyingPower: true);
            await view.Ready;
            view.UseAsAttacker(0);
            view.UseSpeciesAsDefender(4, "Snorlax", "50");
            var plain = view.DamageLines;
            Assert.Contains("Flail: no damage estimate (its power varies)", plain, StringComparison.Ordinal);

            view.SetVarying(true);
            Assert.Contains("Counted: Flail 20 power (at ", view.DamageLines, StringComparison.Ordinal);
            Assert.DoesNotContain("its power varies", view.DamageLines, StringComparison.Ordinal);

            view.SetVarying(false);
            Assert.Equal(plain, view.DamageLines);
            return 0; // a value makes this the awaited overload (a plain async lambda is async void)
        }, CancellationToken.None);
    }

    [Fact]
    public async Task CountVaryingPowerNamesPunishmentsPowerFromTheFoesDefStageWhenOn()
    {
        await Session.Dispatch(async () =>
        {
            // V174-RL minor 5: Garchomp with Punishment (386) against Snorlax by name (Gen 4): no foe boost, so the base 60 and the reworded line.
            var library = NewLibraryWithGarchomp(moves: [386, 89]);
            var view = new TeamBuilderView(library, new LibraryImporter(library).ReadManifest(), b => new PKHeX.Core.SAV4HGSS(b), countModifiers: true, varyingPower: true);
            await view.Ready;
            view.UseAsAttacker(0);
            view.UseSpeciesAsDefender(4, "Snorlax", "50");
            Assert.Contains("Punishment: no damage estimate (its power varies)", view.DamageLines, StringComparison.Ordinal);

            view.SetVarying(true);
            Assert.Contains("Counted: Punishment 60 power (foe has no Def boost)", view.DamageLines, StringComparison.Ordinal);
            Assert.DoesNotContain("its power varies", view.DamageLines, StringComparison.Ordinal);
            return 0; // a value makes this the awaited overload (a plain async lambda is async void)
        }, CancellationToken.None);
    }

    [Fact]
    public async Task CountVaryingPowerNamesBothSpeedsOnAnElectroBallLineWithoutTheOldNotCountedLine()
    {
        await Session.Dispatch(async () =>
        {
            // V175-2 part 2b: Charizard (Gen 6, by name foe Chansey) tries Electro Ball: both Speeds, no modifier named, and no "Speed stages and paralysis not counted" (the Tailwind text waits for the part 2c Speed row).
            var library = NewGen6LibraryWithCharizardAndDragonite();
            var view = new TeamBuilderView(library, new LibraryImporter(library).ReadManifest(), b => new PKHeX.Core.SAV6XY(b), tryMove: true, countModifiers: true,
                varyingPower: true, battleConditions: true);
            await view.Ready;
            Filter(view, "charizard");
            view.UseAsAttacker(0);
            view.UseSpeciesAsDefender(6, "Chansey", "50");
            view.SetVarying(true);
            view.SetTryMove("Electro Ball");
            Assert.Contains("Counted: Electro Ball ", view.TryLine, StringComparison.Ordinal);
            Assert.Matches(@"\(Speed \d+ vs \d+\)", view.TryLine);
            Assert.DoesNotContain("not counted", view.TryLine, StringComparison.Ordinal);
            return 0; // a value makes this the awaited overload (a plain async lambda is async void)
        }, CancellationToken.None);
    }

    [Fact]
    public async Task TheSpeedRowsShowForATriedElectroBallCountOnItsLineAndResetWhenHidden()
    {
        await Session.Dispatch(async () =>
        {
            // V175-2 part 2c: Charizard (Gen 6, by name foe Chansey). The Speed rows and the foe's Choice Scarf / Iron Ball wait for the box and a Gyro Ball or Electro Ball.
            var library = NewGen6LibraryWithCharizardAndDragonite();
            var view = new TeamBuilderView(library, new LibraryImporter(library).ReadManifest(), b => new PKHeX.Core.SAV6XY(b), tryMove: true, countModifiers: true,
                varyingPower: true, battleConditions: true);
            await view.Ready;
            Filter(view, "charizard");
            view.UseAsAttacker(0);
            view.UseSpeciesAsDefender(6, "Chansey", "50");
            view.SetCount(true);
            view.SetTryMove("Electro Ball");
            Assert.False(view.SpeedRowsShown);
            Assert.DoesNotContain("Choice Scarf", view.DefenderItemChoices);

            view.SetVarying(true);
            Assert.True(view.SpeedRowsShown);
            Assert.Contains("Choice Scarf", view.DefenderItemChoices);
            Assert.Contains("Iron Ball", view.DefenderItemChoices);
            var plain = view.TryLine;

            view.SetConditions(new BattleConditions(DefenderTailwind: true, SpeedStage: 2));
            Assert.Contains("your Speed +2, foe Tailwind)", view.TryLine, StringComparison.Ordinal);
            Assert.NotEqual(plain, view.TryLine);
            view.SetConditions(BattleConditions.Clear);
            view.SetDefenderItem(8);
            Assert.Contains("foe Iron Ball)", view.TryLine, StringComparison.Ordinal);
            view.SetDefenderItem(0);
            Assert.Equal(plain, view.TryLine);

            // One status per side: paralysed and burned clear each other.
            view.SetBurned(true);
            view.SetParalysed(true);
            Assert.False(view.BurnedChecked);
            Assert.Contains("you paralysed)", view.TryLine, StringComparison.Ordinal);
            view.SetBurned(true);
            Assert.False(view.ParalysedChecked);

            // Box off: the rows hide, every Speed pick resets, and a picked Choice Scarf goes back to "No item".
            view.SetBurned(false);
            view.SetConditions(new BattleConditions(DefenderSpeedStage: -1, DefenderParalysed: true, Tailwind: true));
            view.SetDefenderItem(7);
            view.SetVarying(false);
            Assert.False(view.SpeedRowsShown);
            Assert.Equal(BattleConditions.Clear, view.SpeedPicks);
            Assert.Equal("No item", view.DefenderItemPick);
            Assert.DoesNotContain("Choice Scarf", view.DefenderItemChoices);

            // A move that does not use Speed keeps the rows hidden with the box on.
            view.SetVarying(true);
            view.SetTryMove("Flamethrower");
            Assert.False(view.SpeedRowsShown);
            return 0; // a value makes this the awaited overload (a plain async lambda is async void)
        }, CancellationToken.None);
    }

    [Fact]
    public async Task TheSpeedRowsAreAbsentInClassicEvenWithAnElectroBallListed()
    {
        await Session.Dispatch(async () =>
        {
            // V175-RL minor 4: Classic builds the view with no extras, so a listed Electro Ball (486) in Gen 6 shows neither the box nor the Speed rows.
            var library = NewGen6LibraryWithCharizardAndDragonite([486, 53]);
            var classic = new TeamBuilderView(library, new LibraryImporter(library).ReadManifest(), b => new PKHeX.Core.SAV6XY(b));
            await classic.Ready;
            Filter(classic, "charizard");
            classic.UseAsAttacker(0);
            classic.UseSpeciesAsDefender(6, "Chansey", "50");
            Assert.False(classic.VaryingShown);
            Assert.False(classic.ConditionsShown);
            Assert.False(classic.SpeedRowsShown);
            Assert.False(classic.DefenderItemShown);

            var comfort = new TeamBuilderView(library, new LibraryImporter(library).ReadManifest(), b => new PKHeX.Core.SAV6XY(b), tryMove: true, countModifiers: true,
                varyingPower: true, battleConditions: true);
            await comfort.Ready;
            Filter(comfort, "charizard");
            comfort.UseAsAttacker(0);
            comfort.UseSpeciesAsDefender(6, "Chansey", "50");
            comfort.SetCount(true);
            comfort.SetVarying(true);
            Assert.True(comfort.SpeedRowsShown); // the same pair and moves show the rows once the extras are on
            return 0; // a value makes this the awaited overload (a plain async lambda is async void)
        }, CancellationToken.None);
    }

    [Fact]
    public async Task TheSpeedRowsStayHiddenForAGen4GyroBall()
    {
        await Session.Dispatch(async () =>
        {
            // V175-2: Gen 4 Gyro Ball is not counted (plans/V175-1.md), so its Speed picks would change nothing.
            var library = NewLibraryWithGarchomp();
            var view = new TeamBuilderView(library, new LibraryImporter(library).ReadManifest(), b => new PKHeX.Core.SAV4HGSS(b), tryMove: true, countModifiers: true,
                varyingPower: true, battleConditions: true);
            await view.Ready;
            view.UseAsAttacker(0);
            view.UseSpeciesAsDefender(4, "Snorlax", "50");
            view.SetVarying(true);
            view.SetTryMove("Gyro Ball");
            Assert.True(view.ConditionsShown);
            Assert.False(view.SpeedRowsShown);
            return 0; // a value makes this the awaited overload (a plain async lambda is async void)
        }, CancellationToken.None);
    }

    [Fact]
    public async Task BattleConditionsStartClearChangeTheCardWhenSetHideForGen1To3AndAreOffInClassic()
    {
        await Session.Dispatch(async () =>
        {
            var library = NewLibraryWithGarchomp();
            var classic = new TeamBuilderView(library, new LibraryImporter(library).ReadManifest(), b => new PKHeX.Core.SAV4HGSS(b));
            await classic.Ready;
            classic.UseAsAttacker(0);
            classic.UseSpeciesAsDefender(4, "Snorlax", "50");
            Assert.False(classic.ConditionsShown);

            var view = new TeamBuilderView(library, new LibraryImporter(library).ReadManifest(), b => new PKHeX.Core.SAV4HGSS(b), tryMove: true, battleConditions: true);
            await view.Ready;
            view.UseAsAttacker(0);
            view.UseSpeciesAsDefender(4, "Snorlax", "50");
            Assert.True(view.ConditionsShown);
            var plain = view.DamageLines;

            // All clear by default: the card and the note read exactly as before the row existed.
            Assert.DoesNotContain("Counted", plain, StringComparison.Ordinal);
            Assert.Equal(DamageCalc.Estimate, view.EstimateHint);

            // A burned Garchomp: Earthquake (physical) is halved and says so; the note names the conditions.
            view.SetConditions(new BattleConditions(Burned: true));
            Assert.Contains("Counted: Burn.", view.DamageLines, StringComparison.Ordinal);
            Assert.NotEqual(plain, view.DamageLines);
            Assert.Equal(DamageCalc.EstimateConditions, view.EstimateHint);

            // Rain and Light Screen on a special Water move in the Try row; the burn does not touch it.
            view.SetConditions(new BattleConditions(BattleWeather.Rain, Burned: true, LightScreen: true, Stage: 2));
            view.SetTryMove("Surf");
            Assert.Contains("Counted: Rain, Light Screen, Sp. Atk +2.", view.TryLine, StringComparison.Ordinal);
            Assert.Contains("Counted: Burn, Attack +2.", view.DamageLines, StringComparison.Ordinal);

            view.SetConditions(BattleConditions.Clear);
            Assert.Equal(plain, view.DamageLines);
            Assert.DoesNotContain("Counted", view.TryLine, StringComparison.Ordinal);

            // A Gen 1 attacker: the row hides (it changes nothing there) and a set burn counts nothing.
            var (gen1Library, _, _) = Scratch();
            var gen1 = new TeamBuilderView(gen1Library, new LibraryImporter(gen1Library).ReadManifest(), Gen1, battleConditions: true);
            await gen1.Ready;
            Filter(gen1, "charmander");
            gen1.UseAsAttacker(0);
            gen1.SetConditions(new BattleConditions(Burned: true));
            Assert.False(gen1.ConditionsShown);
            Assert.DoesNotContain("Counted", gen1.DamageLines, StringComparison.Ordinal);
            return 0; // a value makes this the awaited overload (a plain async lambda is async void)
        }, CancellationToken.None);
    }

    [Fact]
    public async Task TheFoesStageCountsAndTheStatusBoxShowsOnlyForAMarvelScaleDefender()
    {
        await Session.Dispatch(async () =>
        {
            var library = NewLibraryWithGarchomp();
            var view = new TeamBuilderView(library, new LibraryImporter(library).ReadManifest(), b => new PKHeX.Core.SAV4HGSS(b), tryMove: true, battleConditions: true);
            await view.Ready;
            view.UseAsAttacker(0);
            view.UseSpeciesAsDefender(4, "Snorlax", "50");
            var plain = view.DamageLines;
            Assert.False(view.DefenderStatusShown);

            // V169-2: a raised foe Defence lowers Earthquake and the card says so; the estimate no longer says foe stages are not counted.
            view.SetConditions(new BattleConditions(DefenderStage: 2));
            Assert.Contains("Foe Defence +2", view.DamageLines, StringComparison.Ordinal);
            Assert.NotEqual(plain, view.DamageLines);
            Assert.Equal(DamageCalc.EstimateConditions, view.EstimateHint);

            // A status set while the box is hidden counts nothing.
            view.SetConditions(new BattleConditions(DefenderStatus: true));
            Assert.Equal(plain, view.DamageLines);

            // Gen 4 Milotic always has Marvel Scale: the box shows, and a status raises its Defence against Earthquake.
            view.SetConditions(BattleConditions.Clear);
            view.UseSpeciesAsDefender(4, "Milotic", "50");
            Assert.True(view.DefenderStatusShown);
            var milotic = view.DamageLines;
            view.SetConditions(new BattleConditions(DefenderStatus: true));
            Assert.Contains("Milotic's Marvel Scale", view.DamageLines, StringComparison.Ordinal);
            Assert.NotEqual(milotic, view.DamageLines);

            view.SetConditions(BattleConditions.Clear);
            Assert.Equal(milotic, view.DamageLines);
            return 0; // a value makes this the awaited overload (a plain async lambda is async void)
        }, CancellationToken.None);
    }

    /// <summary>V170-2: a library whose save is Gen 6 (X/Y) and holds a Lv50 Charizard with Flamethrower and a Lv50 Multiscale Dragonite.</summary>
    private static string NewGen6LibraryWithCharizardAndDragonite(ushort[]? charizardMoves = null)
    {
        var dir = Directory.CreateTempSubdirectory("tallgrass-app-test-dmg6-").FullName;
        var header = new byte[0x8000];
        System.Text.Encoding.ASCII.GetBytes("POKEMON HG").CopyTo(header, 0x00);
        System.Text.Encoding.ASCII.GetBytes("IPKE").CopyTo(header, 0x0C);
        header[0x15C] = 0x56; header[0x15D] = 0xCF;
        var source = Path.Combine(dir, "heartgold.nds.src");
        File.WriteAllBytes(source, header);
        var libraryDir = Path.Combine(dir, "library");
        var importer = new LibraryImporter(libraryDir);
        importer.Import(source, _ => false);
        var entry = importer.ReadManifest().Single();

        var sav = new PKHeX.Core.SAV6XY { OT = "ASH", TID16 = 1234, SID16 = 4321, Language = (int)PKHeX.Core.LanguageID.English };
        foreach (var (slot, species, moves, ability) in new (int, ushort, ushort[], int)[] { (0, 6, charizardMoves ?? [53, 337], 66), (1, 149, [337], DamageCalc.Multiscale) })
        {
            var pk = sav.BlankPKM;
            pk.Species = species;
            pk.CurrentLevel = 50;
            pk.EXP = PKHeX.Core.Experience.GetEXP(50, pk.PersonalInfo.EXPGrowth);
            pk.SetMoves(moves);
            pk.HealPP();
            pk.OriginalTrainerName = sav.OT;
            pk.TID16 = sav.TID16;
            pk.SID16 = sav.SID16;
            pk.PID = 0xABCDEF01;
            pk.Ability = ability;
            pk.ResetPartyStats();
            sav.SetBoxSlotAtIndex(pk, 0, slot);
        }

        File.WriteAllBytes(LibrarySavePaths.BatterySavePath(libraryDir, entry), sav.Write().ToArray());
        return libraryDir;
    }

    [Fact]
    public async Task TheFoesItemPickCountsUnderTheBoxAndFullHpShowsOnlyForAMultiscaleFoe()
    {
        await Session.Dispatch(async () =>
        {
            var library = NewGen6LibraryWithCharizardAndDragonite();
            var view = new TeamBuilderView(library, new LibraryImporter(library).ReadManifest(), b => new PKHeX.Core.SAV6XY(b), tryMove: true, countModifiers: true);
            await view.Ready;
            Filter(view, "charizard");
            view.UseAsAttacker(0);
            view.UseSpeciesAsDefender(6, "Chansey", "50");
            Assert.False(view.DefenderItemShown);

            // The pick shows only with the box on; the "Battle conditions" row is off here and the item still counts.
            view.SetCount(true);
            Assert.True(view.DefenderItemShown);
            Assert.True(view.AssaultVestShown);
            Assert.False(view.DefenderFullHpShown);
            var plain = view.DamageLines;
            view.SetDefenderItem(1);
            Assert.Contains("Foe Eviolite", view.DamageLines, StringComparison.Ordinal);
            Assert.NotEqual(plain, view.DamageLines);
            view.SetDefenderItem(2);
            Assert.Contains("Foe Assault Vest", view.DamageLines, StringComparison.Ordinal);
            view.SetTryMove("Flamethrower");
            Assert.Contains("Foe Assault Vest", view.TryLine, StringComparison.Ordinal);

            // Snorlax cannot evolve: Eviolite does nothing and the card says why.
            view.UseSpeciesAsDefender(6, "Snorlax", "50");
            view.SetDefenderItem(1);
            Assert.Contains("Eviolite does nothing: Snorlax cannot evolve.", view.DamageLines, StringComparison.Ordinal);
            Assert.DoesNotContain("Foe Eviolite", view.DamageLines, StringComparison.Ordinal);

            // Box off: the pick hides and counts nothing.
            view.SetCount(false);
            Assert.False(view.DefenderItemShown);
            Assert.DoesNotContain("Eviolite", view.DamageLines, StringComparison.Ordinal);

            // A pool Dragonite with Multiscale: "Foe at full HP" shows, and unticked it drops Multiscale.
            view.SetCount(true);
            view.SetDefenderItem(0);
            Filter(view, "dragonite");
            view.UseAsDefender(0);
            Assert.True(view.DefenderFullHpShown);
            Assert.Contains("Dragonite's Multiscale", view.DamageLines, StringComparison.Ordinal);
            view.SetDefenderItem(0, fullHp: false);
            Assert.DoesNotContain("Multiscale", view.DamageLines, StringComparison.Ordinal);
            return 0; // a value makes this the awaited overload (a plain async lambda is async void)
        }, CancellationToken.None);
    }

    [Fact]
    public async Task TheFoesSpeciesItemsShowOnlyForTheirSpeciesAndTheResistBerryNamesTheBerry()
    {
        await Session.Dispatch(async () =>
        {
            var library = NewGen6LibraryWithCharizardAndDragonite();
            var view = new TeamBuilderView(library, new LibraryImporter(library).ReadManifest(), b => new PKHeX.Core.SAV6XY(b), tryMove: true, countModifiers: true);
            await view.Ready;
            view.SetCount(true);

            // V172-2 part 2c: no attacker, so a Gen 4 foe sets the generation; the pick now shows from Gen 4, without Eviolite or the Vest.
            view.UseSpeciesAsDefender(4, "Latias", "50");
            Assert.True(view.DefenderItemShown);
            Assert.Equal(["No item", "Soul Dew", "Resist berry"], view.DefenderItemChoices);
            view.UseSpeciesAsDefender(7, "Latias", "50");
            Assert.Equal(["No item", "Eviolite", "Assault Vest", "Resist berry"], view.DefenderItemChoices);

            Filter(view, "charizard");
            view.UseAsAttacker(0);
            view.UseSpeciesAsDefender(6, "Snorlax", "50");
            Assert.Equal(["No item", "Eviolite", "Assault Vest", "Resist berry"], view.DefenderItemChoices);

            view.UseSpeciesAsDefender(6, "Latios", "50");
            Assert.Contains("Soul Dew", view.DefenderItemChoices);
            view.SetDefenderItem(3);
            view.SetTryMove("Flamethrower");
            Assert.Contains("Foe Soul Dew", view.TryLine, StringComparison.Ordinal);

            // A foe that cannot hold the picked item: Soul Dew hides and the pick goes back to No item.
            view.UseSpeciesAsDefender(6, "Clamperl", "50");
            Assert.DoesNotContain("Soul Dew", view.DefenderItemChoices);
            Assert.Equal("No item", view.DefenderItemPick);
            Assert.DoesNotContain("Soul Dew", view.TryLine, StringComparison.Ordinal);
            view.SetDefenderItem(4);
            Assert.Contains("Foe Deep Sea Scale", view.TryLine, StringComparison.Ordinal);

            view.UseSpeciesAsDefender(6, "Ditto", "50");
            Assert.Equal(["No item", "Eviolite", "Assault Vest", "Metal Powder", "Resist berry"], view.DefenderItemChoices);
            view.SetDefenderItem(5);
            view.SetTryMove("Dragon Claw");
            Assert.Contains("Foe Metal Powder", view.TryLine, StringComparison.Ordinal);

            // "Resist berry" counts the berry of the move's type on a super effective hit and names it.
            view.UseSpeciesAsDefender(6, "Venusaur", "50");
            view.SetDefenderItem(6);
            view.SetTryMove("Flamethrower");
            Assert.Contains("Foe Occa Berry (first hit)", view.TryLine, StringComparison.Ordinal);
            return 0; // a value makes this the awaited overload (a plain async lambda is async void)
        }, CancellationToken.None);
    }

    [Fact]
    public async Task TheMovesWhosePowerOrStatDependsOnTheBattleSayWhatTheyCount()
    {
        await Session.Dispatch(async () =>
        {
            var library = NewGen6LibraryWithCharizardAndDragonite();
            var view = new TeamBuilderView(library, new LibraryImporter(library).ReadManifest(), b => new PKHeX.Core.SAV6XY(b), tryMove: true, countModifiers: true,
                battleConditions: true);
            await view.Ready;
            Filter(view, "charizard");
            view.UseAsAttacker(0);
            view.UseSpeciesAsDefender(6, "Snorlax", "50");

            // V171-2: Weather Ball takes the sun's type and power, box on or off.
            view.SetTryMove("Weather Ball");
            Assert.DoesNotContain("Counted:", view.TryLine, StringComparison.Ordinal);
            view.SetConditions(new BattleConditions(BattleWeather.Sun));
            Assert.Contains("Weather Ball (Fire 100)", view.TryLine, StringComparison.Ordinal);

            // Foul Play names the foe's Attack with nothing set; Knock Off with "Foe holds: None" says what it leaves out.
            view.SetConditions(BattleConditions.Clear);
            view.SetTryMove("Foul Play");
            Assert.Contains("Counted: uses Snorlax's Attack.", view.TryLine, StringComparison.Ordinal);
            view.SetCount(true);
            view.SetTryMove("Knock Off");
            Assert.Contains(DamageCalc.KnockOffNotCounted, view.TryLine, StringComparison.Ordinal);
            view.SetDefenderItem(2);
            Assert.Contains("Knock Off x1.5 (foe's item)", view.TryLine, StringComparison.Ordinal);
            return 0; // a value makes this the awaited overload (a plain async lambda is async void)
        }, CancellationToken.None);
    }

    [Fact]
    public async Task HailIsTheFifthWeatherPickAndTurnsWeatherBallIce()
    {
        await Session.Dispatch(async () =>
        {
            var library = NewGen6LibraryWithCharizardAndDragonite();
            var view = new TeamBuilderView(library, new LibraryImporter(library).ReadManifest(), b => new PKHeX.Core.SAV6XY(b), tryMove: true, countModifiers: true,
                battleConditions: true);
            await view.Ready;
            Filter(view, "charizard");
            view.UseAsAttacker(0);
            view.UseSpeciesAsDefender(6, "Snorlax", "50");

            // V176-2: "Hail" comes after "Sandstorm" (index 4 = BattleWeather.Hail) and SetConditions selects it.
            Assert.Equal(["No weather", "Sun", "Rain", "Sandstorm", "Hail"], view.WeatherChoices);
            view.SetConditions(new BattleConditions(BattleWeather.Hail));
            Assert.Equal("Hail", view.WeatherPick);

            // Weather Ball turns Ice 100 in hail and the Try line names hail.
            view.SetTryMove("Weather Ball");
            Assert.Contains("Weather Ball (Ice 100)", view.TryLine, StringComparison.Ordinal);
            Assert.Contains("Hail", view.TryLine, StringComparison.Ordinal);

            view.SetConditions(BattleConditions.Clear);
            Assert.Equal("No weather", view.WeatherPick);
            Assert.DoesNotContain("Ice 100", view.TryLine, StringComparison.Ordinal);
            return 0; // a value makes this the awaited overload (a plain async lambda is async void)
        }, CancellationToken.None);
    }

    [Fact]
    public async Task TheDamageCalculatorExplainsAGenerationMismatchAndAnUnknownSpecies()
    {
        await Session.Dispatch(async () =>
        {
            var (library, _, _) = Scratch();
            var view = await NewTeamBuilder(library);
            Filter(view, "charmander");
            view.UseAsAttacker(0);

            view.UseSpeciesAsDefender(3, "Treecko", "20");
            Assert.Contains("same generation", view.DamageLines, StringComparison.Ordinal);

            view.UseSpeciesAsDefender(1, "Treecko", "20");
            Assert.Contains("No Gen 1 Pokémon matches \"Treecko\"", view.StatusText, StringComparison.Ordinal);

            view.UseAsAttacker(99); // out of range: nothing changes
            Assert.Contains("Charmander Lv12", view.AttackerText, StringComparison.Ordinal);
            return 0; // a value makes this the awaited overload (a plain async lambda is async void)
        }, CancellationToken.None);
    }

    [Fact]
    public async Task TryAMoveFillsPowerFromTheGamesMoveTableLetsTypingOverrideAndIsOffInClassic()
    {
        await Session.Dispatch(async () =>
        {
            var (library, _, _) = Scratch();
            var classic = await NewTeamBuilder(library);
            Assert.False(classic.TryShown);

            var view = new TeamBuilderView(library, new LibraryImporter(library).ReadManifest(), Gen1, tryMove: true);
            await view.Ready;
            Assert.True(view.TryShown);
            Filter(view, "charmander");
            view.UseAsAttacker(0);
            view.UseSpeciesAsDefender(1, "Bulbasaur", "12");

            // Red's own table: Wing Attack is 35 in Gen 1 (60 from Gen 2).
            view.SetTryMove("wing att");
            Assert.Equal("35", view.TryPowerText);
            Assert.Contains("Power 35 from the Gen 1 move table.", view.TryNote, StringComparison.Ordinal);
            Assert.StartsWith("Wing Attack (Flying, x2):", view.TryLine, StringComparison.Ordinal);

            view.SetTryPower("120");
            Assert.Contains("Typed power 120 (the Gen 1 move table says 35).", view.TryNote, StringComparison.Ordinal);
            Assert.StartsWith("Wing Attack (Flying, x2):", view.TryLine, StringComparison.Ordinal);

            // V165-RL: clearing the power box makes the note agree with the card (no estimate without a power).
            view.SetTryPower("");
            Assert.Equal("Power cleared: type a power to see damage (the Gen 1 move table says 35).", view.TryNote);
            Assert.Equal("Wing Attack: no damage estimate without a power.", view.TryLine);

            // A status move stays blank and says so; a typed power still sizes it.
            view.SetTryMove("Thunder Wave");
            Assert.Equal("", view.TryPowerText);
            Assert.Contains("Thunder Wave has no set power in Gen 1", view.TryNote, StringComparison.Ordinal);
            Assert.Equal("Thunder Wave: no damage estimate without a power.", view.TryLine);
            view.SetTryPower("80");
            Assert.Contains("Typed power 80 (Thunder Wave has no set power in Gen 1).", view.TryNote, StringComparison.Ordinal);
            Assert.StartsWith("Thunder Wave (Electric, x1/2):", view.TryLine, StringComparison.Ordinal);

            // A move the generation does not have: named as a later move, never "Did you mean" itself (V165-1 picture 05).
            view.SetTryMove("shadow ball");
            Assert.Equal("Shadow Ball came after Gen 1, so Gen 1 games do not have it.", view.TryNote);
            Assert.Equal("", view.TryLine);
            view.SetTryMove("Zzz move");
            Assert.Equal("No Gen 1 move is called \"Zzz move\".", view.TryNote);
            Assert.Contains(view.Focusables, c => c.Name == "DamageTryMove");
            return 0; // a value makes this the awaited overload (a plain async lambda is async void)
        }, CancellationToken.None);
    }

    [Fact]
    public async Task TryAMoveFollowsTheGenerationOfTheSidesAndOnlyAFilledPowerIsRefilled()
    {
        await Session.Dispatch(async () =>
        {
            var (library, _, _) = Scratch();

            // Only a defender yet: the row answers for its generation (Gen 3). No multi-hit sentence on an ordinary move.
            var view = new TeamBuilderView(library, new LibraryImporter(library).ReadManifest(), Gen1, tryMove: true);
            await view.Ready;
            view.UseSpeciesAsDefender(3, "Treecko", "20");
            view.SetTryMove("Wing Attack");
            Assert.Equal("60", view.TryPowerText);
            Assert.Equal("Power 60 from the Gen 3 move table.", view.TryNote);
            Assert.DoesNotContain("multi-hit", view.TryNote, StringComparison.Ordinal);

            // A Gen 1 attacker arrives: a power still as filled follows the Gen 1 table, and the sides differ in generation.
            Filter(view, "charmander");
            view.UseAsAttacker(0);
            Assert.Equal("35", view.TryPowerText);
            Assert.Equal("Power 35 from the Gen 1 move table.", view.TryNote);
            Assert.Equal("The attacker and defender are from different generations.", view.TryLine);

            // A power the player typed survives the same change of generation.
            var typed = new TeamBuilderView(library, new LibraryImporter(library).ReadManifest(), Gen1, tryMove: true);
            await typed.Ready;
            typed.UseSpeciesAsDefender(3, "Treecko", "20");
            typed.SetTryMove("Wing Attack");
            Avalonia.Threading.Dispatcher.UIThread.RunJobs(); // the move box's posted TextChanged runs before the power is typed, as it does for a player
            typed.SetTryPower("90");
            Filter(typed, "charmander");
            typed.UseAsAttacker(0);
            Assert.Equal("90", typed.TryPowerText);
            Assert.Equal("Typed power 90 (the Gen 1 move table says 35).", typed.TryNote);
            return 0; // a value makes this the awaited overload (a plain async lambda is async void)
        }, CancellationToken.None);
    }
}

/// <summary>Helpers of TeamBuilderViewTests that other test classes also use (imported with using static).</summary>
internal static class TeamBuilderViewSupport
{
    internal static async Task<TeamBuilderView> NewTeamBuilder(string library, SpriteImages? sprites = null)
    {
        var view = new TeamBuilderView(library, new LibraryImporter(library).ReadManifest(), Gen1, sprites: sprites);
        await view.Ready;
        return view;
    }
}
