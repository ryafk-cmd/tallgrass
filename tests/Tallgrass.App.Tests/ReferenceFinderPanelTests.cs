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

/// <summary>V200-7: the reference finders (rows, sorts, ranges, recent searches, copy and CSV) (split out of MainWindowReferenceTests). Runs on the shared headless session.</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed class ReferenceFinderPanelTests : HeadlessTestBase
{
    [Fact]
    public async Task TheFinderRowListsEverySpeciesWithAValueAndClearsWhenANameIsTyped()
    {
        await Session.Dispatch(() =>
        {
            var (library, _) = NewLibraryWithEmerald(hack: false);
            new AppPrefsStore(library).Choose(PlayStyle.Comfortable, "");
            var window = new MainWindow(library, _ => { });
            window.Show();
            window.SelectCard(0);
            var panel = ReferencePanel(window)!;

            var kind = Named<ComboBox>(panel, "ReferenceFinderKind");
            var value = Named<ComboBox>(panel, "ReferenceFinderValue");
            Assert.False(value.IsVisible);
            Assert.Equal(["Name", "Type", "Ability", "Egg group", "Growth rate", "Gender", "Egg cycles", "Held item", "EVs given", "Type matchup"], kind.ItemsSource!.Cast<string>()); // V156-1: Move needs Spoilers on

            kind.SelectedIndex = 2; // Ability
            Assert.True(value.IsVisible);
            value.SelectedItem = "Levitate";
            var matches = Named<WrapPanel>(panel, "ReferenceMatches").Children.OfType<Button>().ToList();
            Assert.Contains(matches, b => ButtonLabel(b) == "Gengar");
            Assert.DoesNotContain(matches, b => ButtonLabel(b) == "Pikachu");
            Assert.StartsWith(matches.Count + " Pokémon with Levitate", Named<TextBlock>(panel, "ReferenceFinderSummary").Text);

            // Picking a species from the list shows its card.
            matches.First(b => ButtonLabel(b) == "Gengar").RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            Assert.Contains("Gengar", Named<StackPanel>(panel, "ReferenceResult").GetLogicalDescendants().OfType<TextBlock>().Select(t => t.Text));

            // V154-RL: the search box shows the Pokémon on screen, and the finder list stays put.
            Assert.Equal("Gengar", Named<TextBox>(panel, "ReferenceSearch").Text);
            Assert.Equal(2, kind.SelectedIndex);
            Assert.True(Named<TextBlock>(panel, "ReferenceFinderSummary").IsVisible);
            Assert.Contains(Named<WrapPanel>(panel, "ReferenceMatches").Children.OfType<Button>(), b => ButtonLabel(b) == "Gengar");

            // A long list shows 48 species and one "Show all" button; the button lists the rest.
            kind.SelectedIndex = 3; // Egg group
            value.SelectedItem = "Field";
            var panelMatches = Named<WrapPanel>(panel, "ReferenceMatches");
            Assert.Equal(49, panelMatches.Children.Count);
            var showAll = Assert.IsType<Button>(panelMatches.Children.Last());
            Assert.Equal("ReferenceFinderShowAll", showAll.Name);
            showAll.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            Assert.True(panelMatches.Children.Count > 49);
            Assert.DoesNotContain(panelMatches.Children, c => c is Button { Name: "ReferenceFinderShowAll" });

            // Typing a name leaves the finder.
            Named<TextBox>(panel, "ReferenceSearch").Text = "Pikachu";
            Assert.Equal(0, kind.SelectedIndex);
            Assert.False(value.IsVisible);
            Assert.False(Named<TextBlock>(panel, "ReferenceFinderSummary").IsVisible);
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task TheAtLeastRowKeepsOnlyHitsAboveAStatMinimumAndTheChosenSort()
    {
        await Session.Dispatch(() =>
        {
            Assert.Equal(FeatureKind.Comfort, FeatureCatalogue.Find("reference-finder-threshold")!.Kind);
            var (library, _) = NewLibraryWithEmerald(hack: false);
            new AppPrefsStore(library).Choose(PlayStyle.Comfortable, "");
            var window = new MainWindow(library, _ => { });
            window.Show();
            window.SelectCard(0);
            var panel = ReferencePanel(window)!;
            var kind = Named<ComboBox>(panel, "ReferenceFinderKind");
            var value = Named<ComboBox>(panel, "ReferenceFinderValue");
            var sort = Named<ComboBox>(panel, "ReferenceFinderSort");
            var row = Named<StackPanel>(panel, "ReferenceFinderAtLeast");
            var stat = Named<ComboBox>(panel, "ReferenceFinderAtLeastStat");
            var min = Named<NumericUpDown>(panel, "ReferenceFinderAtLeastValue");
            List<string> Labels() => [.. Named<WrapPanel>(panel, "ReferenceMatches").Children.OfType<Button>().Select(ButtonLabel)];

            Assert.False(row.IsVisible);
            kind.SelectedIndex = 1; // Type
            value.SelectedItem = "Electric";
            Assert.True(row.IsVisible);
            Assert.True(stat.Focusable);
            Assert.False(min.IsVisible);
            Assert.Equal(["Any stat", "Base stat total", "HP", "Attack", "Defense", "Sp. Atk", "Sp. Def", "Speed", "Catch rate", "Base exp"], stat.ItemsSource!.Cast<string>());
            var before = Labels().Count;

            stat.SelectedIndex = 7; // Speed
            Assert.True(min.IsVisible);
            Assert.Equal(100m, min.Value);
            Assert.Contains("Electrode · 140", Labels());
            Assert.DoesNotContain(Labels(), l => l.StartsWith("Electrike", StringComparison.Ordinal));
            Assert.True(Labels().Count < before);
            Assert.Contains("Speed at least 100", Named<TextBlock>(panel, "ReferenceFinderSummary").Text!);

            // The list keeps the chosen sort: by Attack, highest first, all still at least 100 Speed.
            sort.SelectedIndex = 3; // Attack
            var attacks = Labels().Select(l => int.Parse(l[(l.LastIndexOf('·') + 2)..], System.Globalization.CultureInfo.InvariantCulture)).ToList();
            Assert.Equal(attacks.OrderByDescending(a => a), attacks);
            Assert.DoesNotContain(Labels(), l => l.StartsWith("Electrike", StringComparison.Ordinal));

            // A minimum nobody reaches says so plainly.
            min.Value = 250;
            Assert.Empty(Labels());
            Assert.Contains("No Pokémon", Named<TextBlock>(panel, "ReferenceFinderSummary").Text!);
            Assert.True(row.IsVisible);

            // Back to Any stat: the whole list returns.
            stat.SelectedIndex = 0;
            Assert.False(min.IsVisible);
            Assert.Equal(before, Labels().Count);

            // Typing a name leaves the finder and hides the row.
            Named<TextBox>(panel, "ReferenceSearch").Text = "Pikachu";
            Assert.False(row.IsVisible);
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task TheSortBoxOrdersTheFinderListByABaseStatAndShowsTheValue()
    {
        await Session.Dispatch(() =>
        {
            var (library, _) = NewLibraryWithEmerald(hack: false);
            new AppPrefsStore(library).Choose(PlayStyle.Comfortable, "");
            var window = new MainWindow(library, _ => { });
            window.Show();
            window.SelectCard(0);
            var panel = ReferencePanel(window)!;
            var kind = Named<ComboBox>(panel, "ReferenceFinderKind");
            var value = Named<ComboBox>(panel, "ReferenceFinderValue");
            var sort = Named<ComboBox>(panel, "ReferenceFinderSort");
            List<string> Labels() => [.. Named<WrapPanel>(panel, "ReferenceMatches").Children.OfType<Button>().Select(ButtonLabel)];

            Assert.False(sort.IsVisible);
            kind.SelectedIndex = 1; // Type
            value.SelectedItem = "Dragon";
            Assert.True(sort.IsVisible);
            Assert.True(sort.Focusable);
            Assert.Equal(["Number", "Base stat total", "HP", "Attack", "Defense", "Sp. Atk", "Sp. Def", "Speed", "Catch rate", "Base exp"], sort.ItemsSource!.Cast<string>());
            Assert.DoesNotContain(Labels(), l => l.Contains('·'));

            sort.SelectedIndex = 1; // Base stat total
            Assert.Equal("Rayquaza · 680", Labels()[0]);

            // The pick survives a new value, and the first species is the strongest in it.
            value.SelectedItem = "Water";
            Assert.Equal("Kyogre · 670", Labels()[0]);

            // V157-3: Catch rate and Base exp order the list the same way (highest first) and show their number.
            for (var index = 8; index <= 9; index++)
            {
                sort.SelectedIndex = index;
                var numbers = Labels().Where(l => l.Contains('·')).Select(l => int.Parse(l[(l.LastIndexOf('·') + 2)..], System.Globalization.CultureInfo.InvariantCulture)).ToList();
                Assert.True(numbers.Count > 3);
                Assert.Equal(numbers.OrderDescending(), numbers);
                Assert.All(numbers, n => Assert.True(n > 0));
            }

            // Back to Number: dex order, no values.
            sort.SelectedIndex = 0;
            Assert.DoesNotContain(Labels(), l => l.Contains('·'));

            // Typing a name leaves the finder and hides the box.
            Named<TextBox>(panel, "ReferenceSearch").Text = "Pikachu";
            Assert.False(sort.IsVisible);
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task TheMoveFinderListsWhoLearnsAMoveWithTagsAndSortsLikeTheOthers()
    {
        await Session.Dispatch(() =>
        {
            var (library, _) = NewLibraryWithEmerald(hack: false);
            new AppPrefsStore(library).Choose(PlayStyle.Comfortable, "");
            var window = new MainWindow(library, _ => { });
            window.Show();
            window.SelectCard(0);
            var panel = ReferencePanel(window)!;
            var kind = Named<ComboBox>(panel, "ReferenceFinderKind");
            var value = Named<ComboBox>(panel, "ReferenceFinderValue");
            List<string> Labels() => [.. Named<WrapPanel>(panel, "ReferenceMatches").Children.OfType<Button>().Select(ButtonLabel)];

            Named<ToggleSwitch>(panel, "ReferenceSpoilers").IsChecked = true; // V156-1: the Move kind is a spoiler
            kind.SelectedIndex = 10; // Move
            Assert.True(value.IsVisible);
            value.SelectedItem = "Surf";
            Assert.Contains(Labels(), l => l.StartsWith("Lapras (", StringComparison.Ordinal));
            Assert.DoesNotContain(Labels(), l => l.StartsWith("Rattata", StringComparison.Ordinal));
            Assert.Contains(" Pokémon learn Surf", Named<TextBlock>(panel, "ReferenceFinderSummary").Text);

            // The sort box works on a move list too and keeps the tags.
            Named<ComboBox>(panel, "ReferenceFinderSort").SelectedIndex = 1; // Base stat total
            Assert.All(Labels().Take(5), l => Assert.Contains(" · ", l));
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task TheGrowthGenderAndEggCycleFindersListSpeciesWithoutSpoilers()
    {
        await Session.Dispatch(() =>
        {
            var (library, _) = NewLibraryWithEmerald(hack: false);
            new AppPrefsStore(library).Choose(PlayStyle.Comfortable, "");
            var window = new MainWindow(library, _ => { });
            window.Show();
            window.SelectCard(0);
            var panel = ReferencePanel(window)!;
            var kind = Named<ComboBox>(panel, "ReferenceFinderKind");
            var value = Named<ComboBox>(panel, "ReferenceFinderValue");
            var summary = Named<TextBlock>(panel, "ReferenceFinderSummary");
            List<string> Labels() => [.. Named<WrapPanel>(panel, "ReferenceMatches").Children.OfType<Button>().Select(ButtonLabel)];

            kind.SelectedIndex = 4; // Growth rate (no Spoilers needed)
            Assert.Contains("Slow", value.ItemsSource!.Cast<string>());
            value.SelectedItem = "Slow";
            Assert.Contains("with the Slow growth rate", summary.Text);
            Assert.NotEmpty(Labels()); // the list is capped, so a late species such as Rayquaza is checked in the Core test

            kind.SelectedIndex = 5; // Gender
            value.SelectedItem = "Always female";
            Assert.Contains("are always female", summary.Text);
            Assert.Contains(Labels(), l => l.StartsWith("Chansey", StringComparison.Ordinal));

            kind.SelectedIndex = 6; // Egg cycles
            value.SelectedItem = "6 to 10";
            Assert.Contains("with 6 to 10 egg cycles", summary.Text);
            Assert.Contains(Labels(), l => l.StartsWith("Pichu", StringComparison.Ordinal));
            Assert.True(kind.Focusable && value.Focusable);
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task TheMoveFinderIsHiddenWhileSpoilersAreHiddenAndAPickedMoveFallsBackToType()
    {
        await Session.Dispatch(() =>
        {
            var (library, _) = NewLibraryWithEmerald(hack: false);
            new AppPrefsStore(library).Choose(PlayStyle.Comfortable, "");
            var window = new MainWindow(library, _ => { });
            window.Show();
            window.SelectCard(0);
            var panel = ReferencePanel(window)!;
            var kind = Named<ComboBox>(panel, "ReferenceFinderKind");
            var spoilers = Named<ToggleSwitch>(panel, "ReferenceSpoilers");

            Assert.False(spoilers.IsChecked);
            Assert.DoesNotContain("Move", kind.ItemsSource!.Cast<string>());

            spoilers.IsChecked = true;
            Assert.Equal(["Name", "Type", "Ability", "Egg group", "Growth rate", "Gender", "Egg cycles", "Held item", "EVs given", "Type matchup", "Move", "Evolution"], kind.ItemsSource!.Cast<string>());
            kind.SelectedIndex = 10; // Move
            Named<ComboBox>(panel, "ReferenceFinderValue").SelectedItem = "Surf";
            Assert.Contains(" Pokémon learn Surf", Named<TextBlock>(panel, "ReferenceFinderSummary").Text);

            spoilers.IsChecked = false;
            Assert.Equal(["Name", "Type", "Ability", "Egg group", "Growth rate", "Gender", "Egg cycles", "Held item", "EVs given", "Type matchup"], kind.ItemsSource!.Cast<string>());
            Assert.Equal(1, kind.SelectedIndex); // Type
            Assert.DoesNotContain("learn", Named<TextBlock>(panel, "ReferenceFinderSummary").Text);

            // A kind that stays (Ability) keeps its pick across the switch.
            kind.SelectedIndex = 2;
            spoilers.IsChecked = true;
            Assert.Equal(2, kind.SelectedIndex);
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    // V156-RL (review minors 3 and 8): a picked Evolution falls back to Type when Spoilers go off, and the box's kinds are Core's kinds.
    [Fact]
    public async Task APickedEvolutionFallsBackToTypeWhenSpoilersGoOffAndTheKindBoxMatchesCore()
    {
        await Session.Dispatch(() =>
        {
            var (library, _) = NewLibraryWithEmerald(hack: false);
            new AppPrefsStore(library).Choose(PlayStyle.Comfortable, "");
            var window = new MainWindow(library, _ => { });
            window.Show();
            window.SelectCard(0);
            var panel = ReferencePanel(window)!;
            var kind = Named<ComboBox>(panel, "ReferenceFinderKind");
            var spoilers = Named<ToggleSwitch>(panel, "ReferenceSpoilers");
            string[] ExpectedKinds(bool shown) => ["Name", .. Tallgrass.Core.ReferenceFinder.Kinds(3, shown).Select(k => k switch { Tallgrass.Core.FinderKind.EggGroup => "Egg group", Tallgrass.Core.FinderKind.Growth => "Growth rate", Tallgrass.Core.FinderKind.EggCycles => "Egg cycles", Tallgrass.Core.FinderKind.HeldItem => "Held item", Tallgrass.Core.FinderKind.EvYield => "EVs given", Tallgrass.Core.FinderKind.Weakness => "Type matchup", _ => k.ToString() })];

            Assert.Equal(ExpectedKinds(false), kind.ItemsSource!.Cast<string>());
            spoilers.IsChecked = true;
            Assert.Equal(ExpectedKinds(true), kind.ItemsSource!.Cast<string>());
            kind.SelectedIndex = 11; // Evolution
            Named<ComboBox>(panel, "ReferenceFinderValue").SelectedItem = "Trade";
            Assert.Contains("evolve by trade", Named<TextBlock>(panel, "ReferenceFinderSummary").Text);

            spoilers.IsChecked = false;
            Assert.Equal(1, kind.SelectedIndex); // Type
            Assert.DoesNotContain("evolve", Named<TextBlock>(panel, "ReferenceFinderSummary").Text);
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    // V156-RL (review minor 9): the theme hides the default square spinner on every number box (At least, clock offset hours and minutes).
    [Fact]
    public async Task EveryNumberBoxHidesTheDefaultSpinnerThroughTheTheme()
    {
        await Session.Dispatch(() =>
        {
            var box = new NumericUpDown { Minimum = 0, Maximum = 10 };
            var window = new Window { Content = box };
            window.Show();
            Assert.False(box.ShowButtonSpinner);
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    // V156-RL (review minor 6): an emptied "At least" box counts as 0 (every hit stays), and a typed decimal is cut to the whole number below it.
    [Fact]
    public async Task AnEmptiedAtLeastBoxMeansZeroAndADecimalIsCutToAWholeNumber()
    {
        await Session.Dispatch(() =>
        {
            var (library, _) = NewLibraryWithEmerald(hack: false);
            new AppPrefsStore(library).Choose(PlayStyle.Comfortable, "");
            var window = new MainWindow(library, _ => { });
            window.Show();
            window.SelectCard(0);
            var panel = ReferencePanel(window)!;
            Named<ComboBox>(panel, "ReferenceFinderKind").SelectedIndex = 1; // Type
            Named<ComboBox>(panel, "ReferenceFinderValue").SelectedItem = "Electric";
            var min = Named<NumericUpDown>(panel, "ReferenceFinderAtLeastValue");
            var summary = Named<TextBlock>(panel, "ReferenceFinderSummary");
            List<string> Labels() => [.. Named<WrapPanel>(panel, "ReferenceMatches").Children.OfType<Button>().Select(ButtonLabel)];
            var all = Labels().Count;

            Named<ComboBox>(panel, "ReferenceFinderAtLeastStat").SelectedIndex = 7; // Speed
            Assert.True(Labels().Count < all);

            min.Value = null;
            Assert.Equal(all, Labels().Count);
            Assert.Contains("Speed at least 0", summary.Text);

            min.Value = 12.5m;
            Assert.Contains("Speed at least 12", summary.Text);
            Assert.DoesNotContain("12.5", summary.Text);
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    // V157-4: the number after each name is the sorted stat; when it is not the limited stat the summary says which one it is.
    [Fact]
    public async Task TheSummaryNamesTheSortedStatWhenItIsNotTheLimitedOne()
    {
        await Session.Dispatch(() =>
        {
            var (library, _) = NewLibraryWithEmerald(hack: false);
            new AppPrefsStore(library).Choose(PlayStyle.Comfortable, "");
            var window = new MainWindow(library, _ => { });
            window.Show();
            window.SelectCard(0);
            var panel = ReferencePanel(window)!;
            Named<ComboBox>(panel, "ReferenceFinderKind").SelectedIndex = 1; // Type
            Named<ComboBox>(panel, "ReferenceFinderValue").SelectedItem = "Water";
            var summary = Named<TextBlock>(panel, "ReferenceFinderSummary");
            var sort = Named<ComboBox>(panel, "ReferenceFinderSort");
            var stat = Named<ComboBox>(panel, "ReferenceFinderAtLeastStat");
            stat.SelectedIndex = 8; // Catch rate
            Assert.DoesNotContain("numbers show", summary.Text);
            sort.SelectedIndex = 9; // Base exp
            Assert.Contains("Catch rate at least 100 (numbers show Base exp)", summary.Text);
            sort.SelectedIndex = 8; // the same stat: the number is the limited one
            Assert.DoesNotContain("numbers show", summary.Text);
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    // V157-2: "At most" beside "At least": empty means no limit, a limit alone drops the untouched start to 0, both together keep a range.
    [Fact]
    public async Task TheAtMostBoxKeepsHitsBelowALimitAloneOrAsARangeWithAtLeast()
    {
        await Session.Dispatch(() =>
        {
            var (library, _) = NewLibraryWithEmerald(hack: false);
            new AppPrefsStore(library).Choose(PlayStyle.Comfortable, "");
            var window = new MainWindow(library, _ => { });
            window.Show();
            window.SelectCard(0);
            var panel = ReferencePanel(window)!;
            Named<ComboBox>(panel, "ReferenceFinderKind").SelectedIndex = 1; // Type
            Named<ComboBox>(panel, "ReferenceFinderValue").SelectedItem = "Electric";
            var stat = Named<ComboBox>(panel, "ReferenceFinderAtLeastStat");
            var min = Named<NumericUpDown>(panel, "ReferenceFinderAtLeastValue");
            var max = Named<NumericUpDown>(panel, "ReferenceFinderAtMostValue");
            var summary = Named<TextBlock>(panel, "ReferenceFinderSummary");
            List<string> Labels() => [.. Named<WrapPanel>(panel, "ReferenceMatches").Children.OfType<Button>().Select(ButtonLabel)];
            var all = Labels().Count;

            Assert.False(max.IsVisible); // like the minimum: only once a stat is picked
            stat.SelectedIndex = 7; // Speed
            Assert.True(max.IsVisible && max.Focusable);
            Assert.Null(max.Value); // no limit yet: the list is the "At least" list
            Assert.Contains("Electrode · 140", Labels());
            Assert.Contains("Speed at least 100", summary.Text);
            Assert.DoesNotContain("at most", summary.Text);

            max.Value = 65; // Electrike's Speed; the untouched minimum of 100 drops to 0
            Assert.Equal(0m, min.Value);
            Assert.Contains("Electrike · 65", Labels());
            Assert.DoesNotContain(Labels(), l => l.StartsWith("Electrode", StringComparison.Ordinal));
            Assert.Contains("Speed at most 65", summary.Text);
            Assert.DoesNotContain("at least", summary.Text);

            min.Value = 60; // a range
            Assert.Contains("Speed at least 60 and at most 65", summary.Text);
            Assert.All(Labels(), l => Assert.InRange(int.Parse(l[(l.LastIndexOf('·') + 2)..], System.Globalization.CultureInfo.InvariantCulture), 60, 65));
            Assert.NotEmpty(Labels());

            min.Value = 90; // above the limit: nothing, said plainly
            Assert.Empty(Labels());
            Assert.Contains("No Pokémon", summary.Text);

            stat.SelectedIndex = 1; // another stat starts again with no limit
            Assert.Null(max.Value);
            Assert.True(Labels().Count > 0);
            stat.SelectedIndex = 0; // Any stat: both boxes go and the whole list returns
            Assert.False(max.IsVisible);
            Assert.Equal(all, Labels().Count);
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task TheEvolutionFinderListsWhoEvolvesByTradeStoneOrFriendshipAndIsAKeyboardReachableComfort()
    {
        await Session.Dispatch(() =>
        {
            Assert.Equal(FeatureKind.Comfort, FeatureCatalogue.Find("reference-finder-evolution")!.Kind);
            var (library, _) = NewLibraryWithEmerald(hack: false);
            new AppPrefsStore(library).Choose(PlayStyle.Comfortable, "");
            var window = new MainWindow(library, _ => { });
            window.Show();
            window.SelectCard(0);
            var panel = ReferencePanel(window)!;
            var kind = Named<ComboBox>(panel, "ReferenceFinderKind");
            var value = Named<ComboBox>(panel, "ReferenceFinderValue");
            var summary = Named<TextBlock>(panel, "ReferenceFinderSummary");
            List<string> Labels() => [.. Named<WrapPanel>(panel, "ReferenceMatches").Children.OfType<Button>().Select(ButtonLabel)];

            Assert.DoesNotContain("Evolution", kind.ItemsSource!.Cast<string>()); // a spoiler: hidden while Spoilers are hidden
            Named<ToggleSwitch>(panel, "ReferenceSpoilers").IsChecked = true;
            kind.SelectedIndex = 11; // Evolution
            Assert.True(value.IsVisible);
            Assert.Equal(["Level", "Stone or item", "Trade", "Friendship", "Other"], value.ItemsSource!.Cast<string>());
            Assert.True(kind.Focusable && value.Focusable);

            value.SelectedItem = "Trade";
            Assert.Contains("Kadabra (Alakazam by trade)", Labels());
            Assert.Contains(" Pokémon evolve by trade", summary.Text);
            var sortLabel = Named<StackPanel>(panel, "ReferenceFinder").Children.OfType<TextBlock>().Single(t => t.Text == "Sort by"); // V156-6
            Assert.True(sortLabel.IsVisible);

            value.SelectedItem = "Level";
            Assert.Contains("Charmander (Charmeleon at level 16)", Labels());
            Named<ComboBox>(panel, "ReferenceFinderSort").SelectedIndex = 1;
            Assert.All(Labels().Take(3), l => Assert.Contains(" · ", l));
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task TheHeldItemFinderListsWhoMayHoldAWildItemWithTheChanceAndIsAKeyboardReachableComfort()
    {
        await Session.Dispatch(() =>
        {
            Assert.Equal(FeatureKind.Comfort, FeatureCatalogue.Find("reference-finder-items")!.Kind);
            var (library, _) = NewLibraryWithEmerald(hack: false);
            new AppPrefsStore(library).Choose(PlayStyle.Comfortable, "");
            var window = new MainWindow(library, _ => { });
            window.Show();
            window.SelectCard(0);
            var panel = ReferencePanel(window)!;
            var kind = Named<ComboBox>(panel, "ReferenceFinderKind");
            var value = Named<ComboBox>(panel, "ReferenceFinderValue");
            var summary = Named<TextBlock>(panel, "ReferenceFinderSummary");
            List<string> Labels() => [.. Named<WrapPanel>(panel, "ReferenceMatches").Children.OfType<Button>().Select(ButtonLabel)];

            var kinds = kind.ItemsSource!.Cast<string>().ToList();
            Assert.Contains("Held item", kinds); // not a spoiler: shown with Spoilers hidden
            kind.SelectedIndex = kinds.IndexOf("Held item");
            Assert.True(value.IsVisible);
            Assert.True(kind.Focusable && value.Focusable);
            Assert.Contains("Light Ball", value.ItemsSource!.Cast<string>());

            value.SelectedItem = "Light Ball";
            Assert.Contains("Pikachu (5%)", Labels());
            Assert.Contains(" Pokémon may hold Light Ball in the wild", summary.Text);
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task TheEvYieldFinderListsWhoGivesEvsInAStatAndIsAKeyboardReachableComfort()
    {
        await Session.Dispatch(() =>
        {
            Assert.Equal(FeatureKind.Comfort, FeatureCatalogue.Find("reference-finder-evyield")!.Kind);
            var (library, _) = NewLibraryWithEmerald(hack: false);
            new AppPrefsStore(library).Choose(PlayStyle.Comfortable, "");
            var window = new MainWindow(library, _ => { });
            window.Show();
            window.SelectCard(0);
            var panel = ReferencePanel(window)!;
            var kind = Named<ComboBox>(panel, "ReferenceFinderKind");
            var value = Named<ComboBox>(panel, "ReferenceFinderValue");
            var summary = Named<TextBlock>(panel, "ReferenceFinderSummary");
            List<string> Labels() => [.. Named<WrapPanel>(panel, "ReferenceMatches").Children.OfType<Button>().Select(ButtonLabel)];

            var kinds = kind.ItemsSource!.Cast<string>().ToList();
            Assert.Contains("EVs given", kinds); // not a spoiler: shown with Spoilers hidden
            kind.SelectedIndex = kinds.IndexOf("EVs given");
            Assert.True(value.IsVisible);
            Assert.True(kind.Focusable && value.Focusable);
            Assert.Equal("1 HP", value.ItemsSource!.Cast<string>().First());

            value.SelectedItem = "3 HP";
            Assert.Contains("Nidoqueen", Labels());
            Assert.Contains(" Pokémon give 3 HP", summary.Text);
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task TheTypeMatchupFinderListsWhoIsWeakToATypeWithTheMultiplierAndIsAKeyboardReachableComfort()
    {
        await Session.Dispatch(() =>
        {
            Assert.Equal(FeatureKind.Comfort, FeatureCatalogue.Find("reference-finder-matchups")!.Kind);
            var (library, _) = NewLibraryWithEmerald(hack: false);
            new AppPrefsStore(library).Choose(PlayStyle.Comfortable, "");
            var window = new MainWindow(library, _ => { });
            window.Show();
            window.SelectCard(0);
            var panel = ReferencePanel(window)!;
            var kind = Named<ComboBox>(panel, "ReferenceFinderKind");
            var value = Named<ComboBox>(panel, "ReferenceFinderValue");
            var summary = Named<TextBlock>(panel, "ReferenceFinderSummary");
            List<string> Labels() => [.. Named<WrapPanel>(panel, "ReferenceMatches").Children.OfType<Button>().Select(ButtonLabel)];

            var kinds = kind.ItemsSource!.Cast<string>().ToList();
            Assert.Contains("Type matchup", kinds); // not a spoiler: shown with Spoilers hidden
            kind.SelectedIndex = kinds.IndexOf("Type matchup");
            Assert.True(value.IsVisible);
            Assert.True(kind.Focusable && value.Focusable);
            Assert.Contains("Weak to Ice", value.ItemsSource!.Cast<string>());

            value.SelectedItem = "Weak to Ice";
            Assert.Contains("Dragonite (4x)", Labels());
            Assert.Contains(" Pokémon are weak to Ice (abilities are not counted)", summary.Text);
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task TheSecondTypeBoxKeepsOnlySpeciesWithBothTypesAndOnlyShowsForTheTypeKind()
    {
        await Session.Dispatch(() =>
        {
            Assert.Equal(FeatureKind.Comfort, FeatureCatalogue.Find("reference-finder-bothtypes")!.Kind);
            var (library, _) = NewLibraryWithEmerald(hack: false);
            new AppPrefsStore(library).Choose(PlayStyle.Comfortable, "");
            var window = new MainWindow(library, _ => { });
            window.Show();
            window.SelectCard(0);
            var panel = ReferencePanel(window)!;
            var kind = Named<ComboBox>(panel, "ReferenceFinderKind");
            var value = Named<ComboBox>(panel, "ReferenceFinderValue");
            var second = Named<ComboBox>(panel, "ReferenceFinderSecondType");
            var summary = Named<TextBlock>(panel, "ReferenceFinderSummary");
            List<string> Labels() => [.. Named<WrapPanel>(panel, "ReferenceMatches").Children.OfType<Button>().Select(ButtonLabel)];

            Assert.False(second.IsVisible); // Name is the start
            var kinds = kind.ItemsSource!.Cast<string>().ToList();
            kind.SelectedIndex = kinds.IndexOf("Type");
            Assert.True(second.IsVisible);
            Assert.True(second.Focusable);
            Assert.Equal("Any second type", second.ItemsSource!.Cast<string>().First());

            value.SelectedItem = "Fire";
            Assert.Contains(" Pokémon with the Fire type", summary.Text);
            Assert.Contains(Labels(), l => l.Contains("Torchic", StringComparison.Ordinal));

            second.SelectedItem = "Flying";
            Assert.Contains(" Pokémon are both Fire and Flying", summary.Text);
            Assert.Contains(Labels(), l => l.Contains("Charizard", StringComparison.Ordinal));
            Assert.DoesNotContain(Labels(), l => l.Contains("Torchic", StringComparison.Ordinal));

            second.SelectedItem = "Fire"; // the same type twice is the plain list
            Assert.Contains(" Pokémon with the Fire type", summary.Text);

            second.SelectedItem = "Grass";
            Assert.StartsWith("No Pokémon in this game are both Fire and Grass", summary.Text); // the summary line drops the closing full stop, as for every kind

            kind.SelectedIndex = kinds.IndexOf("Ability");
            Assert.False(second.IsVisible);
            kind.SelectedIndex = kinds.IndexOf("Type");
            Assert.Equal(0, second.SelectedIndex); // a new pick of the kind starts without the second type
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task RecentFinderSearchesShowAsChipsAreKeptPerGameAndARunAgainRestoresTheBoxes()
    {
        await Session.Dispatch(() =>
        {
            Assert.Equal(FeatureKind.Comfort, FeatureCatalogue.Find("reference-finder-recent")!.Kind);
            var (library, romPath) = NewLibraryWithEmerald(hack: false);
            new AppPrefsStore(library).Choose(PlayStyle.Comfortable, "");
            var window = new MainWindow(library, _ => { });
            window.Show();
            window.SelectCard(0);
            var panel = ReferencePanel(window)!;
            var kind = Named<ComboBox>(panel, "ReferenceFinderKind");
            var value = Named<ComboBox>(panel, "ReferenceFinderValue");
            var sort = Named<ComboBox>(panel, "ReferenceFinderSort");
            var summary = Named<TextBlock>(panel, "ReferenceFinderSummary");
            var row = Named<Grid>(panel, "ReferenceFinderRecent");
            var chips = Named<WrapPanel>(panel, "ReferenceFinderRecentChips");
            var kinds = kind.ItemsSource!.Cast<string>().ToList();
            IReadOnlyList<string> Labels() => [.. RecentChips(chips).Select(c => (string)c.Content!)];

            Assert.False(row.IsVisible); // nothing searched yet

            kind.SelectedIndex = kinds.IndexOf("Type");
            Assert.False(row.IsVisible); // a bare Find-by change is not remembered
            value.SelectedItem = "Electric";
            value.SelectedItem = "Fire";
            sort.SelectedItem = "Speed";
            Assert.True(row.IsVisible);
            Assert.Equal(["Type: Fire · Speed", "Type: Fire", "Type: Electric"], Labels());
            Assert.True(RecentChips(chips).First().IsChecked); // the list on screen
            Assert.True(RecentChips(chips).First().Focusable);
            Assert.Contains("chip", RecentChips(chips)[0].Classes);

            // The Electric chip: boxes go back, the list is Electric in dex order, and the chips keep their places.
            RecentChips(chips).Last().RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Avalonia.Controls.Primitives.ToggleButton.ClickEvent));
            Assert.Equal("Electric", value.SelectedItem);
            Assert.Equal("Number", sort.SelectedItem);
            Assert.Contains("Electric", Summary(summary));
            Assert.Equal(["Type: Fire · Speed", "Type: Fire", "Type: Electric"], Labels());
            var marked = RecentChips(chips).Select(c => c.IsChecked == true).ToList();
            Assert.Equal([false, false, true], marked);

            // Kept on disk for this game, newest first, and a new window reads them back.
            Assert.Equal(3, new GameSettingsStore(library).Read(romPath).FinderRecent!.Count);
            window.Close();
            var again = new MainWindow(library, _ => { });
            again.Show();
            again.SelectCard(0);
            var chipsAgain = Named<WrapPanel>(ReferencePanel(again)!, "ReferenceFinderRecentChips");
            Assert.Equal(3, RecentChips(chipsAgain).Count);
            again.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    // V161-RL minor 1: a chip remembers kind, choice and sort only, so running it clears any At least / At most filter.
    [Fact]
    public async Task ARecentSearchChipRunsWithoutTheAtLeastFilter()
    {
        await Session.Dispatch(() =>
        {
            var (library, _) = NewLibraryWithEmerald(hack: false);
            new AppPrefsStore(library).Choose(PlayStyle.Comfortable, "");
            var window = new MainWindow(library, _ => { });
            window.Show();
            window.SelectCard(0);
            var panel = ReferencePanel(window)!;
            var kind = Named<ComboBox>(panel, "ReferenceFinderKind");
            var value = Named<ComboBox>(panel, "ReferenceFinderValue");
            var summary = Named<TextBlock>(panel, "ReferenceFinderSummary");
            var chips = Named<WrapPanel>(panel, "ReferenceFinderRecentChips");
            var stat = Named<ComboBox>(panel, "ReferenceFinderAtLeastStat");
            var atLeast = Named<NumericUpDown>(panel, "ReferenceFinderAtLeastValue");
            var kinds = kind.ItemsSource!.Cast<string>().ToList();

            kind.SelectedIndex = kinds.IndexOf("Type");
            value.SelectedItem = "Electric";
            var all = Summary(summary);
            stat.SelectedIndex = 7; // Speed, at least 100: a shorter list
            Assert.NotEqual(all, Summary(summary));

            RecentChips(chips).Last().RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Avalonia.Controls.Primitives.ToggleButton.ClickEvent));
            Assert.Equal(0, stat.SelectedIndex);
            Assert.False(atLeast.IsVisible);
            Assert.Equal(all, Summary(summary));
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    private static readonly string[] s_sixTypes = ["Water", "Grass", "Electric", "Ice", "Rock", "Ghost"];

    // V162-2: each Recent chip sits in a pair with its pin star.
    private static List<Avalonia.Controls.Primitives.ToggleButton> RecentChips(WrapPanel chips) =>
        [.. chips.Children.OfType<Grid>().Select(p => p.Children.OfType<Avalonia.Controls.Primitives.ToggleButton>().Single())];

    private static List<Button> RecentPins(WrapPanel chips) =>
        [.. chips.Children.OfType<Grid>().Select(p => p.Children.OfType<Button>().Single(b => b is not Avalonia.Controls.Primitives.ToggleButton))];

    [Fact]
    public async Task APinKeepsARecentSearchFirstThroughSixMoreSearchesIsKeptOnDiskAndStopsAtThree()
    {
        await Session.Dispatch(() =>
        {
            var (library, romPath) = NewLibraryWithEmerald(hack: false);
            new AppPrefsStore(library).Choose(PlayStyle.Comfortable, "");
            var window = new MainWindow(library, _ => { });
            window.Show();
            window.SelectCard(0);
            window.SelectGameTab(GameTab.Pokemon); // V200-14 step 2.3: the finder lives on the Pokémon tab, so focus can reach its stars
            var panel = ReferencePanel(window)!;
            var kind = Named<ComboBox>(panel, "ReferenceFinderKind");
            var value = Named<ComboBox>(panel, "ReferenceFinderValue");
            var chips = Named<WrapPanel>(panel, "ReferenceFinderRecentChips");
            var kinds = kind.ItemsSource!.Cast<string>().ToList();
            IReadOnlyList<string> Labels() => [.. RecentChips(chips).Select(c => (string)c.Content!)];
            void Click(Button b) => b.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));

            kind.SelectedIndex = kinds.IndexOf("Type");
            value.SelectedItem = "Fire";
            Assert.All(RecentPins(chips), p => Assert.Equal("☆", p.Content));
            Assert.Equal("Pin Type: Fire", Avalonia.Automation.AutomationProperties.GetName(RecentPins(chips)[0]));
            Assert.True(RecentPins(chips)[0].Focusable);

            Click(RecentPins(chips)[0]);
            Assert.Equal("★", RecentPins(chips)[0].Content);
            Assert.Equal("Unpin Type: Fire", Avalonia.Automation.AutomationProperties.GetName(RecentPins(chips)[0]));
            Assert.Contains("pinned", RecentPins(chips)[0].Classes);
            Assert.Same(RecentPins(chips)[0], TopLevel.GetTopLevel(window)!.FocusManager!.GetFocusedElement()); // V162-RL: focus follows the star after the chips are rebuilt

            foreach (var name in s_sixTypes)
            {
                value.SelectedItem = name;
            }

            Assert.Equal(6, Labels().Count); // the pin plus the five newest
            Assert.Equal("Type: Fire", Labels()[0]);
            Assert.Equal("Type: Ghost", Labels()[1]);
            Assert.DoesNotContain("Type: Water", Labels());

            // Kept on disk with its flag.
            var saved = new GameSettingsStore(library).Read(romPath).FinderRecent!;
            Assert.True(saved[0].Pinned);
            Assert.Equal(6, saved.Count);

            // Pin two more: the fourth star is off with a tip that says why.
            Click(RecentPins(chips)[1]);
            Click(RecentPins(chips)[2]);
            Assert.Equal(3, RecentPins(chips).Count(p => p.Content as string == "★"));
            var free = RecentPins(chips).Where(p => p.Content as string == "☆").ToList();
            Assert.All(free, p => Assert.False(p.IsEnabled));
            Assert.Contains("Unpin one first", (string)ToolTip.GetTip(free[0])!);
            Assert.All(RecentPins(chips).Where(p => p.Content as string == "★"), p => Assert.True(p.IsEnabled));

            // Unpin the first: its star is plain again and it stays in the list.
            Click(RecentPins(chips)[0]);
            Assert.Equal(2, RecentPins(chips).Count(p => p.Content as string == "★"));
            Assert.Contains("Type: Fire", Labels());

            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task TheCopyListButtonShowsOnlyBesideANonEmptyFinderListAndIsFocusable()
    {
        await Session.Dispatch(() =>
        {
            Assert.Equal(FeatureKind.Comfort, FeatureCatalogue.Find("reference-finder-copy")!.Kind);
            var (library, _) = NewLibraryWithEmerald(hack: false);
            new AppPrefsStore(library).Choose(PlayStyle.Comfortable, "");
            var window = new MainWindow(library, _ => { });
            window.Show();
            window.SelectCard(0);
            var panel = ReferencePanel(window)!;
            var kind = Named<ComboBox>(panel, "ReferenceFinderKind");
            var value = Named<ComboBox>(panel, "ReferenceFinderValue");
            var second = Named<ComboBox>(panel, "ReferenceFinderSecondType");
            var copy = Named<Button>(panel, "ReferenceFinderCopy");
            var summary = Named<TextBlock>(panel, "ReferenceFinderSummary");

            Assert.False(copy.IsVisible); // Name is the start: no list
            var kinds = kind.ItemsSource!.Cast<string>().ToList();
            kind.SelectedIndex = kinds.IndexOf("Type");
            value.SelectedItem = "Electric";
            Assert.True(copy.IsVisible);
            Assert.True(copy.Focusable);
            Assert.Equal("Copy list", copy.Content);
            Assert.Equal("Copy this list of Pokémon", Avalonia.Automation.AutomationProperties.GetName(copy));

            value.SelectedItem = "Fire";
            second.SelectedItem = "Grass"; // no Fire and Grass in Emerald: the list is empty, the button goes
            Assert.StartsWith("No Pokémon in this game are both Fire and Grass", summary.Text);
            Assert.False(copy.IsVisible);

            second.SelectedIndex = 0;
            Assert.True(copy.IsVisible);
            kind.SelectedIndex = 0;
            Assert.False(copy.IsVisible);
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    // V162-3: Save as CSV.
    [Fact]
    public async Task TheSaveAsCsvButtonWritesTheFinderListThroughTheFilePickerAndIsOffForAnEmptyList()
    {
        await Session.Dispatch(() =>
        {
            Assert.Equal(FeatureKind.Comfort, FeatureCatalogue.Find("reference-finder-csv")!.Kind);
            var (library, _) = NewLibraryWithEmerald(hack: false);
            new AppPrefsStore(library).Choose(PlayStyle.Comfortable, "");
            var target = Path.Combine(library, $"finder-{Guid.NewGuid():N}.csv");
            string? suggested = null;
            var window = new MainWindow(library, _ => { }) { FinderCsvPicker = name => { suggested = name; return Task.FromResult<string?>(target); } };
            window.Show();
            window.SelectCard(0);
            var panel = ReferencePanel(window)!;
            var kind = Named<ComboBox>(panel, "ReferenceFinderKind");
            var value = Named<ComboBox>(panel, "ReferenceFinderValue");
            var second = Named<ComboBox>(panel, "ReferenceFinderSecondType");
            var sort = Named<ComboBox>(panel, "ReferenceFinderSort");
            var csv = Named<Button>(panel, "ReferenceFinderCsv");

            Assert.False(csv.IsVisible); // Name is the start: no list
            var kinds = kind.ItemsSource!.Cast<string>().ToList();
            kind.SelectedIndex = kinds.IndexOf("Type");
            value.SelectedItem = "Electric";
            sort.SelectedIndex = 1;
            Assert.True(csv.IsVisible);
            Assert.True(csv.Focusable);
            Assert.Equal("Save as CSV", csv.Content);
            Assert.Equal("Save this list of Pokémon as a CSV file", Avalonia.Automation.AutomationProperties.GetName(csv));

            csv.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            Assert.Equal("Pokémon Type Electric.csv", suggested);
            Assert.Equal("Saved", csv.Content);
            var lines = File.ReadAllText(target).Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
            Assert.StartsWith("Number,Pokémon,Note,", lines[0]);
            Assert.Contains(lines, l => l.Contains(",Pikachu,", StringComparison.Ordinal));

            // A cancelled dialog writes nothing and leaves the button as it was.
            File.Delete(target);
            window.FinderCsvPicker = _ => Task.FromResult<string?>(null);
            csv.Content = "Save as CSV";
            csv.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            Assert.False(File.Exists(target));
            Assert.Equal("Save as CSV", csv.Content);

            value.SelectedItem = "Fire";
            second.SelectedItem = "Grass"; // no Fire and Grass in Emerald: the list is empty, the button goes
            Assert.False(csv.IsVisible);
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task EveryFinderAndNameButtonShowsTheSpeciesIconWhenAGen3GameIsInTheLibrary()
    {
        await Session.Dispatch(async () =>
        {
            var (library, _) = NewLibraryWithEmerald(hack: false);
            var sprites = EmeraldSprites(library);
            if (sprites is null)
            {
                return 0; // no Emerald in test-games/ on this machine
            }

            new AppPrefsStore(library).Choose(PlayStyle.Comfortable, "");
            var window = new MainWindow(library, _ => { }) { BreedingSprites = sprites };
            window.Show();
            window.SelectCard(0);
            var panel = ReferencePanel(window)!;
            var matches = Named<WrapPanel>(panel, "ReferenceMatches");
            var kind = Named<ComboBox>(panel, "ReferenceFinderKind");
            var value = Named<ComboBox>(panel, "ReferenceFinderValue");

            // Name matches: each button is an icon slot plus the name, and still carries its name for screen readers.
            Named<TextBox>(panel, "ReferenceSearch").Text = "Mud";
            await sprites.Idle();
            var mud = matches.Children.OfType<Button>().ToList();
            Assert.NotEmpty(mud);
            Assert.All(mud, b =>
            {
                Assert.IsType<Grid>(b.Content);
                Assert.Contains(((Grid)b.Content!).GetLogicalDescendants(), d => d is PixelImage);
            });
            Assert.Contains(mud, b => Avalonia.Automation.AutomationProperties.GetName(b) == "Mudkip");

            // Find by Type: the same builder, so the same icon on every list row.
            kind.SelectedIndex = 1;
            value.SelectedItem = "Electric"; // a short list: the first type is a long one and made the chunked run slow enough to trip the headless dispatcher reset
            await sprites.Idle();
            var hits = matches.Children.OfType<Button>().Where(b => b.Name == "ReferenceMatch").ToList();
            Assert.NotEmpty(hits);
            Assert.All(hits, b => Assert.Contains(((Grid)b.Content!).GetLogicalDescendants(), d => d is PixelImage));
            window.Close();
            return 0;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task ClassicPlayersGetTheSortBoxToo()
    {
        await Session.Dispatch(() =>
        {
            Assert.Equal(FeatureKind.Comfort, FeatureCatalogue.Find("reference-finder-sort")!.Kind);
            // V200-6: the finder sort box follows the always-on Reference card, so a Classic player gets the card and its finder controls.
            Assert.Equal(FeatureVerdict.Merged, FeatureVerdicts.Of("reference-finder-sort"));
            var (library, _) = NewLibraryWithEmerald(hack: false);
            new AppPrefsStore(library).Choose(PlayStyle.Classic, "");
            var window = new MainWindow(library, _ => { });
            window.Show();
            window.SelectCard(0);
            Assert.NotNull(ReferencePanel(window));
            Assert.True(Extras.IsOn(new AppPrefsStore(library).Read(), "reference-finder-sort"));
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task ClassicPlayersGetTheFinderBecauseTheyGetTheReferenceCard()
    {
        await Session.Dispatch(() =>
        {
            var (library, _) = NewLibraryWithEmerald(hack: false);
            new AppPrefsStore(library).Choose(PlayStyle.Classic, "");
            var window = new MainWindow(library, _ => { });
            window.Show();
            window.SelectCard(0);
            Assert.NotNull(ReferencePanel(window)); // V200-6: the Reference card is always on, for Classic too
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }
}
