using Avalonia.Controls;
using Avalonia.LogicalTree;
using Tallgrass.Core;
using Xunit;
using static Tallgrass.App.Tests.MainWindowNotesSupport;
using static Tallgrass.App.Tests.MainWindowComfortSupport;
using static Tallgrass.App.Tests.MainWindowReferenceSupport;
using static Tallgrass.App.Tests.MainWindowStructureSupport;
using static Tallgrass.App.Tests.MainWindowBreedingSupport;

namespace Tallgrass.App.Tests;

/// <summary>V200-7: the reference card for a species (split out of MainWindowReferenceTests). Runs on the shared headless session.</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed class ReferenceCardTests : HeadlessTestBase
{
    private static string ReferenceText(StackPanel panel) =>
        string.Join("\n", Named<StackPanel>(panel, "ReferenceResult").GetLogicalDescendants().OfType<TextBlock>().Select(t => t.Text));

    [Fact]
    public async Task EveryPlayerGetsTheReferenceCardWithNoResult()
    {
        await Session.Dispatch(() =>
        {
            var (library, _) = NewLibraryWithEmerald(hack: false);
            new AppPrefsStore(library).Choose(PlayStyle.Classic, "");
            var classic = new MainWindow(library, _ => { });
            classic.Show();
            classic.SelectCard(0);
            Assert.NotNull(ReferencePanel(classic)); // V200-6: the Reference card is always on, for Classic too
            classic.Close();

            new AppPrefsStore(library).Choose(PlayStyle.Comfortable, "");
            var comfort = new MainWindow(library, _ => { });
            comfort.Show();
            comfort.SelectCard(0);
            var panel = ReferencePanel(comfort)!;
            Assert.Empty(Named<StackPanel>(panel, "ReferenceResult").Children);
            Assert.False(Named<ToggleSwitch>(panel, "ReferenceSpoilers").IsChecked);
            // V162-4: a switch with no On/Off text ends on the card edge, not 15 px short of it (shared "bare" style).
            Assert.Contains("bare", Named<ToggleSwitch>(panel, "ReferenceSpoilers").Classes);
            comfort.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task SearchingShowsMatchesAndTheCardAndTheSwitchRevealsAndRemembersSpoilers()
    {
        await Session.Dispatch(() =>
        {
            var (library, romPath) = NewLibraryWithEmerald(hack: false);
            new AppPrefsStore(library).Choose(PlayStyle.Comfortable, "");
            var window = new MainWindow(library, _ => { });
            window.Show();
            window.SelectCard(0);
            var panel = ReferencePanel(window)!;

            Named<TextBox>(panel, "ReferenceSearch").Text = "Mudk";
            var text = ReferenceText(panel);
            Assert.Contains("Mudkip", text);
            Assert.Contains("Gen 3", text);
            Assert.Contains("HP", text);
            Assert.Contains("Total 310", text);
            Assert.Contains("Water", text);
            Assert.DoesNotContain("Marshtomp", text);
            Assert.DoesNotContain("Lv ", text);
            Assert.Contains("No encounter places are shown", text);
            Assert.DoesNotContain("TMs and tutors", text);

            Named<ToggleSwitch>(panel, "ReferenceSpoilers").IsChecked = true;
            text = ReferenceText(panel);
            Assert.Contains("Marshtomp at level 16", text);
            Assert.Contains("Lv ", text);
            // V143-2b: the TM/HM and tutor section shows with the spoilers, naming the game its numbers come from.
            Assert.Contains("TMs and tutors", text);
            Assert.Contains("from Emerald", text);
            Assert.Contains("HM03", text);
            Assert.Contains("Surf", text);
            // V143-6: tutor moves in the TMs' three columns (no comma wall). V144-1: one "Move tutors" sub-head, not "Tutor" per row,
            // and the source game in a chip.
            var tutors = Named<Grid>(panel, "ReferenceTutors");
            Assert.Equal(3, tutors.ColumnDefinitions.Count);
            Assert.DoesNotContain(tutors.GetLogicalDescendants().OfType<TextBlock>(), t => t.Text == "Tutor");
            Assert.Equal("Move tutors", Named<TextBlock>(panel, "ReferenceTutorsHead").Text);
            Assert.Contains("chip", Named<Border>(panel, "ReferenceTeachableSource").Classes);
            Assert.Equal(3, Named<Grid>(panel, "ReferenceMachines").ColumnDefinitions.Count);
            Assert.True(new GameSettingsStore(library).Read(romPath).ReferenceSpoilers);
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task TheCardShowsTheCatchOddsTableWithoutNeedingTheSpoilerSwitch()
    {
        await Session.Dispatch(() =>
        {
            var (library, _) = NewLibraryWithEmerald(hack: false);
            new AppPrefsStore(library).Choose(PlayStyle.Comfortable, "");
            var window = new MainWindow(library, _ => { });
            window.Show();
            window.SelectCard(0);
            var panel = ReferencePanel(window)!;

            Named<TextBox>(panel, "ReferenceSearch").Text = "Mudkip";
            var text = ReferenceText(panel);
            Assert.Contains("Catch odds", text);
            Assert.Contains("Catch rate 45", text);
            Assert.Contains("Great Ball", text);
            Assert.Contains("Ultra Ball", text);
            Assert.Contains("100 HP Pokémon", text);
            Assert.Contains("chip", Named<Border>(panel, "ReferenceCatchOddsAssumption").Classes);
            var table = Named<Grid>(panel, "ReferenceCatchTable");
            Assert.Equal(4, table.ColumnDefinitions.Count);
            Assert.Equal("FactLabel", table.ColumnDefinitions[0].SharedSizeGroup); // V158-RL: chance columns start at the shared value edge
            Assert.Equal(16, table.Children.Count);
            Assert.Equal(9, table.GetLogicalDescendants().OfType<Border>().Count(b => b.Classes.Contains("bar"))); // V151-4: a bar per chance
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task TheCardShowsWeakToAndResistsAsTypePillsWithTheirMultipliers()
    {
        await Session.Dispatch(() =>
        {
            var (library, _) = NewLibraryWithEmerald(hack: false);
            new AppPrefsStore(library).Choose(PlayStyle.Comfortable, "");
            var window = new MainWindow(library, _ => { });
            window.Show();
            window.SelectCard(0);
            var panel = ReferencePanel(window)!;

            Named<TextBox>(panel, "ReferenceSearch").Text = "Mudkip";
            var section = Named<StackPanel>(panel, "ReferenceMatchups");
            var weak = Named<Grid>(section, "ReferenceWeak").GetLogicalDescendants().OfType<TextBlock>().Select(t => t.Text).ToList();
            Assert.Equal("Weak to", weak[0]);
            Assert.Equal("FactLabel", Named<Grid>(section, "ReferenceWeak").ColumnDefinitions[0].SharedSizeGroup);
            Assert.Equal("FactLabel", Named<Grid>(section, "ReferenceResists").ColumnDefinitions[0].SharedSizeGroup);
            // V173-3: the label sits on the first line of pills when they wrap, and the card spans both game page columns.
            Assert.Equal(Avalonia.Layout.VerticalAlignment.Top, Named<Grid>(section, "ReferenceWeak").Children.OfType<TextBlock>().First().VerticalAlignment);
            Assert.Contains("widesection", Assert.IsType<Border>(panel.Parent).Classes);
            Assert.Equal(2, weak.Count(t => t == "2x"));
            Assert.Contains(weak, t => t!.Contains("Grass"));
            Assert.Contains(weak, t => t!.Contains("Electric"));
            Assert.Contains("Resists", ReferenceText(panel));
            Assert.DoesNotContain(section.GetLogicalDescendants().OfType<Grid>(), g => g.Name == "ReferenceImmune");
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task TheCardShowsEachStatsLowestAndHighestAtLevel50And100()
    {
        await Session.Dispatch(() =>
        {
            var (library, _) = NewLibraryWithEmerald(hack: false);
            new AppPrefsStore(library).Choose(PlayStyle.Comfortable, "");
            var window = new MainWindow(library, _ => { });
            window.Show();
            window.SelectCard(0);
            var panel = ReferencePanel(window)!;

            Named<TextBox>(panel, "ReferenceSearch").Text = "Blissey";
            var section = Named<StackPanel>(panel, "ReferenceLevelStats");
            var texts = section.GetLogicalDescendants().OfType<TextBlock>().Select(t => t.Text).ToList();
            Assert.Contains("Stats at Level 50 and 100", texts);
            Assert.Contains("Level 100", texts);
            Assert.Contains("620 – 714", texts);
            Assert.Contains("315 – 362", texts);
            Assert.Equal(3 * (1 + 6), Named<Avalonia.Controls.Primitives.UniformGrid>(section, "ReferenceLevelStatsTable").Children.Count);
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task AGenOneCardSaysDvsAndShowsFiveRows()
    {
        await Session.Dispatch(() =>
        {
            var section = ReferenceSections.LevelStatsSection(LevelStats.Card(1, 113)!);
            var note = Named<TextBlock>(section, "ReferenceLevelStatsNote").Text;

            Assert.Contains("DV", note);
            Assert.DoesNotContain("nature", note);
            Assert.Equal(3 * (1 + 5), Named<Avalonia.Controls.Primitives.UniformGrid>(section, "ReferenceLevelStatsTable").Children.Count);
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task TheCardShowsGrowthRateExperienceAndEvsGiven()
    {
        await Session.Dispatch(() =>
        {
            var (library, _) = NewLibraryWithEmerald(hack: false);
            new AppPrefsStore(library).Choose(PlayStyle.Comfortable, "");
            var window = new MainWindow(library, _ => { });
            window.Show();
            window.SelectCard(0);
            var panel = ReferencePanel(window)!;

            Named<TextBox>(panel, "ReferenceSearch").Text = "Dratini";
            var section = Named<StackPanel>(panel, "ReferenceTraining");
            var texts = section.GetLogicalDescendants().OfType<TextBlock>().Select(t => t.Text).ToList();
            Assert.Contains("Training", texts);
            Assert.Contains("Slow", texts);
            Assert.Contains("156,250", texts);
            Assert.Contains("1,250,000", texts);
            Assert.Contains("EVs given", texts);
            Assert.Contains("1 Attack", texts);
            Assert.Contains("Base experience", texts);
            Assert.Contains("Starting friendship", texts);
            Assert.Equal(2 * 6, Named<Grid>(section, "ReferenceTrainingTable").Children.Count);
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task TheCardShowsTheAbilitiesBySlotRightAfterTheStats()
    {
        await Session.Dispatch(() =>
        {
            var (library, _) = NewLibraryWithEmerald(hack: false);
            new AppPrefsStore(library).Choose(PlayStyle.Comfortable, "");
            var window = new MainWindow(library, _ => { });
            window.Show();
            window.SelectCard(0);
            var panel = ReferencePanel(window)!;

            Named<TextBox>(panel, "ReferenceSearch").Text = "Geodude";
            var section = Named<StackPanel>(panel, "ReferenceAbilities");
            var texts = section.GetLogicalDescendants().OfType<TextBlock>().Select(t => t.Text).ToList();
            Assert.Contains("Abilities", texts);
            Assert.Contains("Ability 1", texts);
            Assert.Contains("Rock Head", texts);
            Assert.Contains("Ability 2", texts);
            Assert.Contains("Sturdy", texts);
            Assert.DoesNotContain("Hidden ability", texts);
            Assert.Equal(2 * 2, Named<Grid>(section, "ReferenceAbilitiesTable").Children.Count);
            var siblings = ((Panel)section.Parent!).Children;
            Assert.Same(Named<Avalonia.Controls.Primitives.UniformGrid>(panel, "ReferenceStats"), siblings[siblings.IndexOf(section) - 1]);
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task AHiddenAbilityGetsItsOwnRowAndASingleAbilityIsJustCalledAbility()
    {
        await Session.Dispatch(() =>
        {
            var section = ReferenceSections.AbilityFactsSection(AbilityFacts.Card(7, 258)!);
            var texts = section.GetLogicalDescendants().OfType<TextBlock>().Select(t => t.Text).ToList();

            Assert.Contains("Ability", texts);
            Assert.Contains("Torrent", texts);
            Assert.Contains("Hidden ability", texts);
            Assert.Contains("Damp", texts);
            Assert.DoesNotContain("Ability 1", texts);
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task TheCardShowsGenderEggGroupsAndEggCyclesWithSteps()
    {
        await Session.Dispatch(() =>
        {
            var (library, _) = NewLibraryWithEmerald(hack: false);
            new AppPrefsStore(library).Choose(PlayStyle.Comfortable, "");
            var window = new MainWindow(library, _ => { });
            window.Show();
            window.SelectCard(0);
            var panel = ReferencePanel(window)!;

            Named<TextBox>(panel, "ReferenceSearch").Text = "Pikachu";
            var section = Named<StackPanel>(panel, "ReferenceBreeding");
            var texts = section.GetLogicalDescendants().OfType<TextBlock>().Select(t => t.Text).ToList();
            Assert.Contains("Breeding", texts);
            Assert.Contains("50% male, 50% female", texts);
            Assert.Contains("Egg groups", texts);
            Assert.Contains("Field, Fairy", texts);
            Assert.Contains("Egg cycles", texts);
            Assert.Contains("10 (2,561 to 2,816 steps)", texts);
            Assert.Equal(2 * 3, Named<Grid>(section, "ReferenceBreedingTable").Children.Count);
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task WildItemsShowOnTheCardWithTheirChances()
    {
        await Session.Dispatch(() =>
        {
            var (library, _) = NewLibraryWithEmerald(hack: false);
            new AppPrefsStore(library).Choose(PlayStyle.Comfortable, "");
            var window = new MainWindow(library, _ => { });
            window.Show();
            window.SelectCard(0);
            var panel = ReferencePanel(window)!;

            Named<TextBox>(panel, "ReferenceSearch").Text = "Pikachu";
            var section = Named<StackPanel>(panel, "ReferenceWildItems");
            var texts = section.GetLogicalDescendants().OfType<TextBlock>().Select(t => t.Text).ToList();
            Assert.Contains("Held items", texts);
            Assert.Contains("Wild ones may hold", texts);
            Assert.Contains("Oran Berry (50%), Light Ball (5%)", texts);
            Assert.Contains("Usual chances; Compound Eyes raises them.", texts);
            Assert.Equal("FactLabel", Named<Grid>(section, "ReferenceWildItemsTable").ColumnDefinitions[0].SharedSizeGroup);
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task TheEvolutionSectionHasATitleAndOneLinePerEvolution()
    {
        await Session.Dispatch(() =>
        {
            var many = ReferenceSections.EvolutionSection(["Jolteon with Thunder Stone", "Vaporeon with Water Stone"]);
            Assert.Equal(["Evolution", "Jolteon with Thunder Stone", "Vaporeon with Water Stone"], many.Children.OfType<TextBlock>().Select(t => t.Text));
            var none = ReferenceSections.EvolutionSection([]);
            Assert.Equal(["Evolution", "Does not evolve."], none.Children.OfType<TextBlock>().Select(t => t.Text));
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task WildItemsOfGenerationTwoHaveNoPercentAndNoNote()
    {
        await Session.Dispatch(() =>
        {
            var section = ReferenceSections.WildHeldItemsSection(WildHeldItems.Card(2, 25)!);
            var texts = section.GetLogicalDescendants().OfType<TextBlock>().Select(t => t.Text ?? "").ToList();

            Assert.DoesNotContain(texts, t => t.Contains('%'));
            Assert.DoesNotContain(texts, t => t.StartsWith("Usual chances", StringComparison.Ordinal));
            Assert.Contains("Wild ones may hold", texts);
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task WildItemsOfASpeciesWithNoneSayNothing()
    {
        await Session.Dispatch(() =>
        {
            var section = ReferenceSections.WildHeldItemsSection(WildHeldItems.Card(3, 258)!);
            var texts = section.GetLogicalDescendants().OfType<TextBlock>().Select(t => t.Text).ToList();

            Assert.Contains("Nothing", texts);
            Assert.DoesNotContain("Usual chances; Compound Eyes raises them.", texts);
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task TheCardShowsSuggestedNaturesAndTheChartOnlyWhenSwitchedOn()
    {
        await Session.Dispatch(() =>
        {
            var (library, _) = NewLibraryWithEmerald(hack: false);
            new AppPrefsStore(library).Choose(PlayStyle.Comfortable, "");
            var window = new MainWindow(library, _ => { });
            window.Show();
            window.SelectCard(0);
            var panel = ReferencePanel(window)!;

            Named<TextBox>(panel, "ReferenceSearch").Text = "Alakazam";
            var section = Named<StackPanel>(panel, "ReferenceNatures");
            var texts = section.GetLogicalDescendants().OfType<TextBlock>().Select(t => t.Text).ToList();
            Assert.Contains("Suggested natures", texts);
            Assert.Contains("Modest (+Sp. Atk, -Attack), Timid (+Speed, -Attack)", texts);
            var chart = Named<Grid>(section, "ReferenceNatureChart");
            Assert.False(chart.IsVisible);
            Assert.Equal(5 * 26, chart.Children.Count);
            Assert.Equal("FactLabel", chart.ColumnDefinitions[0].SharedSizeGroup); // V154-RL: the chart starts on the card's label column

            Named<ToggleSwitch>(section, "ReferenceNatureChartSwitch").IsChecked = true;
            Assert.True(chart.IsVisible);
            Assert.Equal("FactLabel", Named<Grid>(section, "ReferenceNaturesTable").ColumnDefinitions[0].SharedSizeGroup);

            // The choice survives picking another Pokemon.
            Named<TextBox>(panel, "ReferenceSearch").Text = "Pikachu";
            Assert.True(Named<Grid>(panel, "ReferenceNatureChart").IsVisible);
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task TheLearnsListShowsTypePowerAndPpBesideEachMove()
    {
        await Session.Dispatch(() =>
        {
            Assert.Equal(FeatureKind.Comfort, FeatureCatalogue.Find("reference-move-facts")!.Kind);
            var (library, _) = NewLibraryWithEmerald(hack: false);
            new AppPrefsStore(library).Choose(PlayStyle.Comfortable, "");
            var window = new MainWindow(library, _ => { });
            window.Show();
            window.SelectCard(0);
            var panel = ReferencePanel(window)!;

            Named<TextBox>(panel, "ReferenceSearch").Text = "Mudkip";
            Assert.DoesNotContain("Learns", ReferenceText(panel)); // moves are a spoiler: no facts before the switch
            Named<ToggleSwitch>(panel, "ReferenceSpoilers").IsChecked = true;

            var moves = Named<StackPanel>(panel, "ReferenceMoves");
            var facts = moves.GetLogicalDescendants().OfType<TextBlock>().Where(t => t.Name == "ReferenceMoveFacts").Select(t => t.Text).ToList();
            Assert.NotEmpty(facts);
            // V164-2: reference-move-accuracy (Comfort, like the facts) puts accuracy between power and PP.
            Assert.Equal(FeatureKind.Comfort, FeatureCatalogue.Find("reference-move-accuracy")!.Kind);
            Assert.Contains("Pow 35 · Acc 95 · 35 PP", facts); // Tackle in Emerald
            Assert.Contains("Acc 100 · 40 PP", facts); // Growl: a status move shows no power
            Assert.All(facts, f => Assert.EndsWith(" PP", f));
            // V156-3: the type is the shared coloured chip, one per facts line.
            var chips = moves.GetLogicalDescendants().OfType<Border>().Where(b => b.Name == "ReferenceMoveType").ToList();
            Assert.Equal(facts.Count, chips.Count);
            Assert.Equal("Normal", Assert.IsType<TextBlock>(chips[0].Child).Text);
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task TheTmAndTutorListsShowTypePowerAndPpUnderEachMove()
    {
        await Session.Dispatch(() =>
        {
            var (library, _) = NewLibraryWithEmerald(hack: false);
            new AppPrefsStore(library).Choose(PlayStyle.Comfortable, "");
            var window = new MainWindow(library, _ => { });
            window.Show();
            window.SelectCard(0);
            var panel = ReferencePanel(window)!;

            Named<TextBox>(panel, "ReferenceSearch").Text = "Bulbasaur";
            Named<ToggleSwitch>(panel, "ReferenceSpoilers").IsChecked = true;

            foreach (var grid in (string[])["ReferenceMachines", "ReferenceTutors"])
            {
                var facts = Named<Grid>(panel, grid).GetLogicalDescendants().OfType<TextBlock>()
                    .Where(t => t.Name == "ReferenceMoveFacts").Select(t => t.Text!).ToList();
                var rows = Named<Grid>(panel, grid).Children.Count;
                Assert.Equal(rows, facts.Count);
                Assert.All(facts, f => Assert.EndsWith(" PP", f));
                Assert.Equal(rows, Named<Grid>(panel, grid).GetLogicalDescendants().OfType<Border>().Count(b => b.Name == "ReferenceMoveType"));
            }

            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    // V165-2 (was V164-2b): a row of moves with a facts line is taller than a row of bare names, and a bare-name row stays one line
    // tall (a UniformGrid gave every row the tallest cell's height); the three columns keep equal widths.
    [Fact]
    public async Task AMoveGridRowIsOnlyAsTallAsItsOwnCells()
    {
        await Session.Dispatch(() =>
        {
            var grid = ReferenceSections.MoveGrid("Moves", [("TM01", "Focus Punch"), ("TM02", "Dragon Claw"), ("TM03", "Water Pulse"), ("TM04", "Calm Mind"), ("TM05", "Roar"), ("TM06", "Toxic")],
                [new MoveFacts("Fighting", 150, 20, "100"), new MoveFacts("Dragon", 80, 15, "100"), new MoveFacts("Water", 60, 20, "100"), null, null, null], showAccuracy: true);
            grid.Measure(new Avalonia.Size(900, double.PositiveInfinity));
            grid.Arrange(new Avalonia.Rect(0, 0, 900, grid.DesiredSize.Height));

            var cells = grid.Children.ToList();
            Assert.Equal(2, grid.RowDefinitions.Count);
            Assert.All(cells.Take(3), c => Assert.Equal(0, Grid.GetRow(c)));
            Assert.All(cells.Skip(3), c => Assert.Equal(1, Grid.GetRow(c)));
            Assert.True(cells[0].Bounds.Height > cells[3].Bounds.Height + 16, $"facts row {cells[0].Bounds.Height}, name row {cells[3].Bounds.Height}");
            Assert.Equal(cells[3].DesiredSize.Height, cells[3].Bounds.Height, 0.5);
            Assert.Equal(cells[0].Bounds.Width, cells[2].Bounds.Width, 1.0); // (900 - 16) / 3 rounds to 295, 295, 294
            Assert.Equal(900, cells[2].Bounds.Right, 0.5);
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    // V164-RL (review minor 2): accuracy needs the move facts line; with "move type, power and PP" off, "accuracy on" shows nothing.
    [Fact]
    public async Task AccuracyOnWithMoveFactsOffShowsNoFactsLine()
    {
        await Session.Dispatch(() =>
        {
            var teach = TeachableMoves.For(3, 1)!;
            Assert.NotNull(teach.MachineFacts);
            var off = ReferenceSections.TeachableSection(teach, showMoveFacts: false, showAccuracy: true);
            Assert.DoesNotContain(off.GetLogicalDescendants().OfType<TextBlock>(), t => t.Name == "ReferenceMoveFacts");
            Assert.DoesNotContain(off.GetLogicalDescendants().OfType<Border>(), b => b.Name == "ReferenceMoveType");

            var on = ReferenceSections.TeachableSection(teach, showMoveFacts: true, showAccuracy: true);
            var facts = on.GetLogicalDescendants().OfType<TextBlock>().Where(t => t.Name == "ReferenceMoveFacts").Select(t => t.Text!).ToList();
            Assert.NotEmpty(facts);
            Assert.Contains(facts, f => f.Contains("Acc "));
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task GenerationsOneAndTwoHaveNoNaturesSection()
    {
        await Session.Dispatch(() =>
        {
            Assert.Null(NatureChart.Card(1, 25));
            Assert.Null(NatureChart.Card(2, 25));

            // V154-RL: the same on the real card (a Gen 1 game): no Natures section, and the finder offers Type only.
            // The manifest names the game and its generation directly (as NewLibraryWithEmerald does); only the entry decides what the page offers.
            var library = Path.Combine(Directory.CreateTempSubdirectory("tallgrass-app-test-gb-").FullName, "library");
            Directory.CreateDirectory(Path.Combine(library, "GameBoy"));
            var relative = Path.Combine("GameBoy", "red.gb");
            File.WriteAllBytes(Path.Combine(library, relative), new byte[0x8000]);
            VersionedJson.Write(Path.Combine(library, "library.json"), new List<LibraryEntry>
            {
                new(GameSystem.GameBoy, "Pokémon Red Version", "", "USA/Europe", 1, relative, OfficialEmeraldSha, DateTimeOffset.UtcNow, "red.gb"),
            });
            new AppPrefsStore(library).Choose(PlayStyle.Comfortable, "");
            var window = new MainWindow(library, _ => { });
            window.Show();
            window.SelectCard(0);
            var panel = ReferencePanel(window)!;
            Named<TextBox>(panel, "ReferenceSearch").Text = "Pikachu";
            Assert.DoesNotContain(panel.GetLogicalDescendants().OfType<StackPanel>(), s => s.Name == "ReferenceNatures");
            Assert.Equal(["Name", "Type", "Growth rate", "Type matchup"], Named<ComboBox>(panel, "ReferenceFinderKind").ItemsSource!.Cast<string>());
            Named<ToggleSwitch>(panel, "ReferenceSpoilers").IsChecked = true;
            Assert.Equal(["Name", "Type", "Growth rate", "Type matchup", "Move", "Evolution"], Named<ComboBox>(panel, "ReferenceFinderKind").ItemsSource!.Cast<string>());
            Named<ToggleSwitch>(panel, "ReferenceSpoilers").IsChecked = false;

            // V155-RL: Gen 1 sort labels on the real box: one Special, no Sp. Atk / Sp. Def.
            Named<ComboBox>(panel, "ReferenceFinderKind").SelectedIndex = 1; // Type
            Named<ComboBox>(panel, "ReferenceFinderValue").SelectedItem = "Psychic";
            Assert.Equal(["Number", "Base stat total", "HP", "Attack", "Defense", "Special", "Speed", "Catch rate", "Base exp"], Named<ComboBox>(panel, "ReferenceFinderSort").ItemsSource!.Cast<string>());
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task TheAbilitiesTrainingAndBreedingTablesShareOneLabelColumn()
    {
        await Session.Dispatch(() =>
        {
            var (library, _) = NewLibraryWithEmerald(hack: false);
            new AppPrefsStore(library).Choose(PlayStyle.Comfortable, "");
            var window = new MainWindow(library, _ => { });
            window.Show();
            window.SelectCard(0);
            var panel = ReferencePanel(window)!;

            Named<TextBox>(panel, "ReferenceSearch").Text = "Pikachu";
            Assert.True(Grid.GetIsSharedSizeScope(Named<StackPanel>(panel, "ReferenceResult")));
            Assert.Equal("FactLabel", Named<Grid>(panel, "ReferenceAbilitiesTable").ColumnDefinitions[0].SharedSizeGroup);
            Assert.Equal("FactLabel", Named<Grid>(panel, "ReferenceTrainingTable").ColumnDefinitions[0].SharedSizeGroup);
            Assert.Equal("FactLabel", Named<Grid>(panel, "ReferenceBreedingTable").ColumnDefinitions[0].SharedSizeGroup);

            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task AnUndiscoveredSpeciesSaysCannotBreedAndHasNoCyclesRow()
    {
        await Session.Dispatch(() =>
        {
            var section = ReferenceSections.BreedingFactsSection(BreedingFacts.Card(3, 150)!);
            var texts = section.GetLogicalDescendants().OfType<TextBlock>().Select(t => t.Text).ToList();

            Assert.Contains("Genderless", texts);
            Assert.Contains("Egg group", texts);
            Assert.Contains("Undiscovered (cannot breed)", texts);
            Assert.DoesNotContain("Egg cycles", texts);
            Assert.Equal(2 * 2, Named<Grid>(section, "ReferenceBreedingTable").Children.Count);
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task ABabySpeciesSaysCannotBreedButStillShowsItsEggCycles()
    {
        await Session.Dispatch(() =>
        {
            var section = ReferenceSections.BreedingFactsSection(BreedingFacts.Card(3, 175)!);
            var texts = section.GetLogicalDescendants().OfType<TextBlock>().Select(t => t.Text).ToList();

            Assert.Contains("Undiscovered (cannot breed)", texts);
            Assert.Contains("Egg cycles", texts);
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task AGenOneCardHasNoBreedingSection()
    {
        await Session.Dispatch(() =>
        {
            Assert.Null(BreedingFacts.Card(1, 25));
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task AGenOneTrainingSectionSaysStatExperience()
    {
        await Session.Dispatch(() =>
        {
            var section = ReferenceSections.TrainingFactsSection(TrainingFacts.Card(1, 113)!);
            var texts = section.GetLogicalDescendants().OfType<TextBlock>().Select(t => t.Text).ToList();

            Assert.Contains("Stat experience given", texts);
            Assert.DoesNotContain("EVs given", texts);
            Assert.Contains("Base experience", texts);
            Assert.DoesNotContain("Starting friendship", texts);
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task AnImmunityRowShowsPillsWithoutAMultiplier()
    {
        await Session.Dispatch(() =>
        {
            var section = ReferenceSections.MatchupsSection(TypeMatchups.Card(3, 130)!);
            var immune = Named<Grid>(section, "ReferenceImmune").GetLogicalDescendants().OfType<TextBlock>().Select(t => t.Text).ToList();

            Assert.Equal(2, immune.Count);
            Assert.Equal("Immune to", immune[0]);
            Assert.Contains("Ground", immune[1]);
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task AnUnverifiedGenerationShowsTheCatchRateAndNoTable()
    {
        await Session.Dispatch(() =>
        {
            var section = ReferenceSections.CatchOddsSection(new CatchOddsCard(5, 190, null));
            var texts = section.GetLogicalDescendants().OfType<TextBlock>().Select(t => t.Text).ToList();

            Assert.Contains("Catch rate 190", texts);
            Assert.Contains(texts, t => t!.Contains("not checked yet"));
            Assert.Null(section.GetLogicalDescendants().OfType<Avalonia.Controls.Primitives.UniformGrid>().FirstOrDefault());
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task AGenerationWithoutTheSpeciesSaysSoAndAPickedMatchReplacesTheCard()
    {
        await Session.Dispatch(() =>
        {
            var (library, _) = NewLibraryWithEmerald(hack: false);
            new AppPrefsStore(library).Choose(PlayStyle.Comfortable, "");
            var window = new MainWindow(library, _ => { });
            window.Show();
            window.SelectCard(0);
            var panel = ReferencePanel(window)!;
            var box = Named<TextBox>(panel, "ReferenceSearch");

            box.Text = "Zzzz";
            Assert.Equal("No Pokémon called 'Zzzz' in this game.", Named<TextBlock>(panel, "ReferenceNone").Text);
            Assert.Empty(Named<WrapPanel>(panel, "ReferenceMatches").Children);

            box.Text = "Ma";
            var matches = Named<WrapPanel>(panel, "ReferenceMatches").Children.OfType<Button>().ToList();
            Assert.Equal(8, matches.Count);
            var second = ButtonLabel(matches[1]);
            matches[1].RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            Assert.Contains(second, ReferenceText(panel));
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }
}
