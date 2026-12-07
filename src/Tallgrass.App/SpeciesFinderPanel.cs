using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.VisualTree;
using Tallgrass.Core;

namespace Tallgrass.App;

/// <summary>Task V141-3b: the Find half of the Living Dex page ("Where do I find it?"). A box for a name or National Dex number, a row of
/// matching names, then one card per library game where the Pokemon is wild (place, how, levels, chance) from <see cref="SpeciesFinder"/>.
/// When no game has it wild, the cards are for the first Pokemon it evolves from that is. Read only: nothing here opens a game or writes a save.</summary>
internal sealed class SpeciesFinderPanel : StackPanel
{
    private const int SpotsBeforeFold = 6;

    private readonly IReadOnlyList<DexPlannerGame> _games;
    private readonly Func<int, IReadOnlyList<string>> _heldIn;
    private readonly TextBox _box = new()
    {
        Name = "DexFindBox",
        PlaceholderText = "Name or number, e.g. Pikachu or 25",
        MaxLength = 24,
        [Avalonia.Automation.AutomationProperties.NameProperty] = "Find a Pokémon",
    };

    private readonly WrapPanel _matches = new() { Name = "DexFindMatches", ItemSpacing = 8, LineSpacing = 8 };
    private readonly StackPanel _result = new() { Spacing = 8 };
    private int _picked;

    public SpeciesFinderPanel(IReadOnlyList<DexPlannerGame> games, Func<int, IReadOnlyList<string>> heldIn)
    {
        Spacing = 8;
        _games = games;
        _heldIn = heldIn;
        Children.Add(Ui.PageSection("Find a Pokémon", Ui.Text("Where it lives in the wild in your games: the place, how to meet it, its levels and how often it shows up.", "dim"), _box, _matches));
        Children.Add(_result);
        Children.Add(Ui.WithMargin(Ui.Hint("Read only. Nothing here opens a game or changes a save."), 0, 8, 0, 0));
        _box.PropertyChanged += (_, e) =>
        {
            if (e.Property == TextBox.TextProperty)
            {
                Search();
            }
        };
        _box.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter && _matches.Children.FirstOrDefault() is Button first)
            {
                first.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
                e.Handled = true;
            }
        };
        Search();
    }

    /// <summary>The species the cards show, 0 when none.</summary>
    internal int Picked => _picked;

    /// <summary>Test seam: types into the box.</summary>
    internal void Type(string text) => _box.Text = text;

    /// <summary>Test seam: the names offered under the box.</summary>
    internal IReadOnlyList<string> Matches => _matches.Children.OfType<Button>().Select(b => b.Content as string ?? "").ToList();

    /// <summary>Test seam: presses a name under the box.</summary>
    internal void PickMatch(int index) => _matches.Children.OfType<Button>().ElementAt(index).RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));

    /// <summary>Test seam: the titles of the game cards.</summary>
    internal IReadOnlyList<string> CardTitles => _result.Children.OfType<Border>().Select(b => b.Tag as string).Where(t => t is not null).Select(t => t!).ToList();

    /// <summary>Test seam: the text of every label of the result, in order (folded rows included once opened).</summary>
    internal IReadOnlyList<string> Texts => _result.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text ?? "").Where(t => t.Length > 0).ToList();

    private void Search()
    {
        var typed = (_box.Text ?? "").Trim();
        _matches.Children.Clear();
        var found = SpeciesFinder.Suggest(typed);
        foreach (var species in found)
        {
            // V141-5: a match is a pill like the Counts | Plan | Find chips above it, and the one the cards show stays lit.
            var button = new ToggleButton { Content = SpeciesFinder.NameOf(species), Name = "DexFindMatch", Tag = species, Height = 32, Padding = new Thickness(12, 0) };
            button.Classes.Add("chip");
            button.Classes.Add("dexchip");
            button.VerticalContentAlignment = Avalonia.Layout.VerticalAlignment.Center;
            button.Click += (_, _) => Show(species);
            _matches.Children.Add(button);
        }

        // A number or an exact name wins over the first name that starts with the letters ("Mew" is not "Mewtwo").
        var exact = SpeciesFinder.Resolve(typed);
        Show(exact > 0 ? exact : found.Count > 0 ? found[0] : 0, typed);
    }

    private void Show(int species) => Show(species, null);

    private void Show(int species, string? typed)
    {
        _picked = species;
        foreach (var chip in _matches.Children.OfType<ToggleButton>())
        {
            chip.IsChecked = chip.Tag is int s && s == species;
        }

        _result.Children.Clear();
        if (species == 0)
        {
            if (!string.IsNullOrEmpty(typed))
            {
                _result.Children.Add(Ui.EmptyNote("MagnifyingGlass", "No Pokémon is called \"" + typed + "\". Try a name such as Pikachu or a number from 1 to " + SpeciesFinder.LastSpecies + "."));
            }

            return;
        }

        var r = SpeciesFinder.Find(species, _games, _heldIn(species));
        _result.Children.Add(Ui.PageCard(Header(r)));
        if (r.Games.Count == 0)
        {
            var why = _games.Count == r.NoTable
                ? "None of your games has a wild table Tallgrass can read (it has them for Red to Emerald, FireRed and LeafGreen)."
                : r.Name + " is not wild in any of your games, and nor is a Pokémon it evolves from. It may come from a gift, an egg, a trade or an event.";
            _result.Children.Add(Ui.EmptyNote("MagnifyingGlass", why));
            return;
        }

        foreach (var game in r.Games)
        {
            _result.Children.Add(GameCard(game));
        }
    }

    /// <summary>The number and name, where the player already holds one, and the evolve-from and no-table notes.</summary>
    private static StackPanel Header(SpeciesFinderResult r)
    {
        var head = new StackPanel { Spacing = 8 };
        head.Children.Add(Ui.H3("#" + r.Species.ToString("000", System.Globalization.CultureInfo.InvariantCulture) + " " + r.Name));
        head.Children.Add(Ui.Text(r.HeldIn.Count > 0 ? "You have it in: " + string.Join(", ", r.HeldIn) : "You do not hold one yet.", "dim"));
        if (r.Ancestor > 0)
        {
            head.Children.Add(Ui.Text(r.Name + " is not wild in your games. It evolves from " + r.AncestorName + ", which you can catch here:"));
        }

        if (r.NoTable > 0)
        {
            head.Children.Add(Ui.Hint(r.NoTable + (r.NoTable == 1 ? " of your games has" : " of your games have") + " no wild table yet (Gen 4 and 5), so "
                + (r.NoTable == 1 ? "it is" : "they are") + " not listed."));
        }

        return head;
    }

    /// <summary>One game: its title, then a row per place (place, how, levels, chance) in four aligned columns; past six rows the rest fold.</summary>
    private static Border GameCard(SpeciesFinderGame game)
    {
        var body = new StackPanel { Spacing = 8 };
        var head = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 16 };
        head.Children.Add(Ui.H3(game.Title));
        var count = Ui.Text(game.Spots.Count + (game.Spots.Count == 1 ? " place" : " places"), "dim");
        count.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(count, 1);
        head.Children.Add(count);
        body.Children.Add(head);
        body.Children.Add(Spots(game.Spots.Take(SpotsBeforeFold)));
        var rest = game.Spots.Skip(SpotsBeforeFold).ToList();
        if (rest.Count > 0)
        {
            body.Children.Add(Ui.Fold(rest.Count + (rest.Count == 1 ? " more place" : " more places"), Spots(rest)));
        }

        var card = Ui.PageCard(body);
        card.Tag = game.Title;
        return card;
    }

    private static Grid Spots(IEnumerable<SpeciesSpot> spots)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto,Auto"), ColumnSpacing = 24, RowSpacing = 4 };
        var row = 0;
        foreach (var s in spots)
        {
            grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            var (how, levels, chance) = SpeciesFinder.Parts(s);
            Cell(grid, Ui.Text(s.Map), row, 0).TextWrapping = Avalonia.Media.TextWrapping.Wrap;
            Cell(grid, Ui.Text(s.Time is null ? how : how + " (" + s.Time + ")", "dim"), row, 1);
            Cell(grid, Ui.Text(levels, "dim"), row, 2);
            Cell(grid, Ui.Text(chance), row, 3).HorizontalAlignment = HorizontalAlignment.Right;
            row++;
        }

        return grid;
    }

    private static TextBlock Cell(Grid grid, TextBlock text, int row, int column)
    {
        Grid.SetRow(text, row);
        Grid.SetColumn(text, column);
        grid.Children.Add(text);
        return text;
    }
}
