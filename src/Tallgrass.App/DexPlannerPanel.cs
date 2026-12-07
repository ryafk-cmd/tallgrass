using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.VisualTree;
using Tallgrass.Core;

namespace Tallgrass.App;

/// <summary>Task V121-4: the Plan half of the Living Dex page (mock-1 in plans/V121-2.md). Four tiles (missing, your games can supply, need a
/// trade, no game can supply), one card per game of the library with a few of the Pokemon to play it for, a fold for the long tail and a card
/// for Pokemon no game of the library has. How to get a Pokemon is a spoiler, so every card hides it until "Show how" is pressed on that card
/// or the page switch "Show how to get them" is on. Read only: nothing here opens a game or writes a save.</summary>
internal sealed class DexPlannerPanel : StackPanel
{
    private const int CardsBeforeFold = 5;
    private const int SamplesPerCard = 3;

    private readonly HashSet<string> _open = new(StringComparer.Ordinal);
    private DexPlan? _plan;
    private bool _hasGames;
    private bool _showAll;

    public DexPlannerPanel()
    {
        Spacing = 8;
    }

    /// <summary>Raised when a card's Show how needs the reasons and the plan in hand does not carry them; the page plans again.</summary>
    public event Action? ReasonsWanted;

    /// <summary>True when any card has its reasons open, so the next plan must carry them.</summary>
    internal bool AnyOpen => _open.Count > 0;

    /// <summary>Test seam: the text of every label on the panel, in order.</summary>
    internal IReadOnlyList<string> Texts => this.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text ?? "").Where(t => t.Length > 0).ToList();

    /// <summary>Test seam: the titles of the game cards (not the folded rows).</summary>
    internal IReadOnlyList<string> CardTitles => Children.OfType<Border>().Select(b => b.Tag as string).Where(t => t is not null).Select(t => t!).ToList();

    /// <summary>Test seam: presses Show how / Hide how on a game's card.</summary>
    internal void ToggleHow(string game) => Toggle(game);

    internal void ShowWorking()
    {
        Children.Clear();
        Children.Add(Ui.Loading("Working out what your games can supply..."));
    }

    internal void ShowError()
    {
        Children.Clear();
        Children.Add(Ui.Error("The plan could not be worked out. Your saves and games are untouched; leave this page and open it again."));
    }

    public void Render(DexPlan plan, bool hasGames, bool showAll)
    {
        _plan = plan;
        _hasGames = hasGames;
        _showAll = showAll;
        Children.Clear();
        var c = plan.Counts;
        Children.Add(Ui.StatRow(Ui.StatTile(c.Missing.ToString("N0", System.Globalization.CultureInfo.InvariantCulture), "missing"), Ui.StatTile(c.CanSupply.ToString("N0", System.Globalization.CultureInfo.InvariantCulture), "your games can supply"),
            Ui.StatTile(c.NeedTrade.ToString("N0", System.Globalization.CultureInfo.InvariantCulture), "need a trade"), Ui.StatTile(c.NoGame.ToString("N0", System.Globalization.CultureInfo.InvariantCulture), "no game can supply")));

        if (c.Missing == 0)
        {
            Children.Add(Ui.EmptyNote("Check","Nothing is missing in " + plan.Scope.Name + " with these filters."));
        }
        else if (!hasGames)
        {
            Children.Add(Ui.EmptyNote("Warning","Tallgrass found no official Game Boy to DS game in your library, so it cannot say which game could supply a Pokémon. Add one and this page fills in."));
        }
        else
        {
            var bySpecies = plan.Supplies.ToDictionary(s => s.Species);
            foreach (var group in plan.Groups.Take(CardsBeforeFold))
            {
                Children.Add(GameCard(group, bySpecies));
            }

            var rest = plan.Groups.Skip(CardsBeforeFold).ToList();
            if (rest.Count > 0)
            {
                var rows = rest.Select(g => (Control)Ui.Text(g.Game + " - " + g.Species.Count + " Pokémon", "dim")).ToArray();
                var total = rest.Sum(g => g.Species.Count);
                var fold = Ui.Fold(rest.Count + (rest.Count == 1 ? " more game (" : " more games (") + total + " Pokémon)", rows);
                Children.Add(Ui.PageCard(fold));
            }

            if (c.NoGame > 0)
            {
                Children.Add(NoGameCard(plan));
            }
        }

        Children.Add(Ui.WithMargin(Ui.Hint("Read only. Nothing here opens a game or changes a save."), 0, 8, 0, 0));
    }

    private bool IsOpen(string game) => _showAll || _open.Contains(game);

    private Border GameCard(DexGameGroup group, Dictionary<int, DexSupply> bySpecies)
    {
        var open = IsOpen(group.Game);
        var body = new StackPanel { Spacing = 8 };
        var head = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto"), ColumnSpacing = 16 };
        head.Children.Add(Ui.H3(group.Game));
        var count = Ui.Text(group.Species.Count + " Pokémon", "dim");
        count.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(count, 1);
        head.Children.Add(count);
        var how = Ui.CompactButton(open ? "Hide how" : "Show how");
        how.IsEnabled = !_showAll;
        Avalonia.Automation.AutomationProperties.SetName(how, (open ? "Hide how for " : "Show how for ") + group.Game);
        how.Click += (_, _) => Toggle(group.Game);
        Grid.SetColumn(how, 2);
        head.Children.Add(how);
        body.Children.Add(head);

        var samples = new WrapPanel { Orientation = Orientation.Horizontal };
        foreach (var species in group.Species.Take(SamplesPerCard))
        {
            var s = bySpecies[species];
            samples.Children.Add(Sample(s.Species, s.Name, open && s.Reason is not (DexReason.Hidden or DexReason.None) ? ReasonText(s.Reason) : null));
        }

        if (group.Species.Count > SamplesPerCard)
        {
            samples.Children.Add(More(group.Species.Count - SamplesPerCard));
        }

        body.Children.Add(samples);

        var card = Ui.PageCard(body);
        card.Tag = group.Game;
        return card;
    }

    private Border NoGameCard(DexPlan plan)
    {
        var body = new StackPanel { Spacing = 8 };
        var none = plan.Supplies.Where(s => s.Games.Count == 0).ToList();
        body.Children.Add(Ui.H3("Needs a game you do not have"));
        body.Children.Add(Ui.Text(none.Count + " Pokémon that none of your games can supply.", "dim"));
        var samples = new WrapPanel { Orientation = Orientation.Horizontal };
        foreach (var s in none.Take(SamplesPerCard))
        {
            samples.Children.Add(Sample(s.Species, s.Name, _showAll && s.Elsewhere.Count > 0 ? string.Join(", ", s.Elsewhere.Take(3)) : null));
        }

        if (none.Count > SamplesPerCard)
        {
            samples.Children.Add(More(none.Count - SamplesPerCard));
        }

        body.Children.Add(samples);

        var card = Ui.PageCard(body);
        card.Tag = "Needs a game you do not have";
        return card;
    }

    /// <summary>One Pokemon of a card: its number and name, then the reason chip when the card shows how. Items wrap, like the mock.</summary>
    private static StackPanel Sample(int species, string name, string? reason)
    {
        var item = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new Thickness(0, 0, 24, 8) };
        var label = Ui.Text("#" + species.ToString("000", System.Globalization.CultureInfo.InvariantCulture) + " " + name);
        label.VerticalAlignment = VerticalAlignment.Center; // sits on the chip's centre line, not its top edge (V123-4)
        item.Children.Add(label);
        if (reason is not null)
        {
            item.Children.Add(Chip(reason));
        }

        return item;
    }

    /// <summary>The "and N more" tail of a card's samples, on the same centre line as the chip rows.</summary>
    private static TextBlock More(int count)
    {
        var more = Ui.WithMargin(Ui.Text("and " + count + " more", "dim"), 0, 0, 0, 8);
        more.VerticalAlignment = VerticalAlignment.Center;
        return more;
    }

    private static Border Chip(string text)
    {
        var chip = new Border { Child = Ui.Tiny(text), VerticalAlignment = VerticalAlignment.Center };
        chip.Classes.Add("chip");
        return chip;
    }

    internal static string ReasonText(DexReason reason) => reason switch
    {
        DexReason.Native => "In this game",
        DexReason.VersionExclusive => "Version exclusive",
        DexReason.TradeEvolution => "Trade evolution",
        DexReason.PalPark => "Through Pal Park",
        DexReason.PokeTransfer => "Through Poke Transfer",
        _ => "",
    };

    private void Toggle(string game)
    {
        if (!_open.Add(game))
        {
            _open.Remove(game);
        }

        if (_plan is null)
        {
            return;
        }

        if (_open.Contains(game) && !_plan.RevealedHow)
        {
            ReasonsWanted?.Invoke();
            return;
        }

        Render(_plan, _hasGames, _showAll);
    }
}
