using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.LogicalTree;
using Avalonia.Media;
using PKHeX.Core;
using Tallgrass.Core;

namespace Tallgrass.App;

/// <summary>Task V147-2: Collection > EV planner. Pick a Pokemon from the saves or the Vault (Gen 3 to 7) and see its EVs per stat out of
/// 252 and in all out of 510, how many are left, where to earn a stat in the game it is trained in and plain tips
/// (<see cref="EvPlanner"/>). Read once, off the UI thread; changes nothing.</summary>
internal sealed class EvPlannerView : StackPanel
{
    private const double NoteWidth = 96;

    private readonly ComboBox _picker = new() { PlaceholderText = "Pick a Pokémon", Name = "EvPlannerPicker", MinWidth = 320, HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly Border _pickerCard;
    private readonly StackPanel _result = new() { Spacing = 8 };
    private readonly SpriteImages? _sprites;
    private EvPool? _pool;
    private string? _loadError;
    private EvStat? _stat;

    public EvPlannerView(Func<(IReadOnlyList<TeamPoolMon> Pool, Func<TeamPoolMon, PKM?> Read, Func<TeamPoolMon, PKM, GameVersion?> Game)> load,
        SpriteImages? sprites = null)
    {
        _sprites = sprites;
        Spacing = 8;
        Children.Add(Ui.PageHeader("EV planner",
            "How many effort values (EVs, the hidden points battles add to each stat) a Pokémon has, how many are left and where to earn more. Gen 3 to 7; it only reads."));
        Avalonia.Automation.AutomationProperties.SetName(_picker, "Pokémon to train");
        _pickerCard = Ui.PageCard(Ui.FormRow("Pokémon to train", _picker, fill: true));
        _pickerCard.IsVisible = false;
        Children.Add(_pickerCard);
        Children.Add(_result);
        _picker.SelectionChanged += (_, _) =>
        {
            _stat = null;
            Render();
        };
        Render();
        Ready = LoadAsync(load);
    }

    /// <summary>Completes (on the UI thread) once the picker is filled or the page says why it cannot be.</summary>
    internal Task Ready { get; }

    /// <summary>Test seam: the picker's labels, in order.</summary>
    internal IReadOnlyList<string> Choices => _picker.ItemsSource is IReadOnlyList<string> c ? c : [];

    /// <summary>Test seam: every text on the result area.</summary>
    internal IReadOnlyList<string> ResultTexts => [.. _result.GetLogicalDescendants().OfType<TextBlock>().Select(t => t.Text ?? "")];

    /// <summary>Test seam: the stat chips, by stat.</summary>
    internal IReadOnlyList<ToggleButton> StatChips => [.. _result.GetLogicalDescendants().OfType<ToggleButton>().Where(b => b.Classes.Contains("chip"))];

    internal void Pick(int index) => _picker.SelectedIndex = index;

    private EvMon? Current => _pool is { } p && _picker.SelectedIndex >= 0 && _picker.SelectedIndex < p.Mons.Count ? p.Mons[_picker.SelectedIndex] : null;

    private async Task LoadAsync(Func<(IReadOnlyList<TeamPoolMon> Pool, Func<TeamPoolMon, PKM?> Read, Func<TeamPoolMon, PKM, GameVersion?> Game)> load)
    {
        try
        {
            _pool = await Task.Run(() =>
            {
                var (pool, read, game) = load();
                return EvPlanner.Load(pool, read, game);
            });
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CorruptManifestException or InvalidDataException or NewerSchemaException)
        {
            AppDiagnostics.Log.Error("the EV planner pool could not be read", ex);
            _loadError = "Your Pokémon could not be read. Your saves and games are untouched; leave this page and open it again, and use Copy diagnostics in Settings if it repeats.";
        }

        if (_pool is { Mons.Count: > 0 } pool)
        {
            _picker.ItemsSource = pool.Mons.Select(m => CompareView.Label(m.Mon)).ToList();
            _pickerCard.IsVisible = true;
            _picker.SelectedIndex = 0; // renders through SelectionChanged
            return;
        }

        Render();
    }

    private void Render()
    {
        _result.Children.Clear();
        if (_loadError is not null)
        {
            _result.Children.Add(Ui.Error(_loadError));
            return;
        }

        if (_pool is not { } pool)
        {
            _result.Children.Add(Ui.Loading("Reading your saves and the Vault..."));
            return;
        }

        if (pool.Mons.Count == 0)
        {
            _result.Children.Add(Ui.EmptyState("Barbell", "No Pokémon with EVs yet",
                "EVs as this page counts them start in Ruby, Sapphire and Emerald. Catch some Pokémon in a Gen 3 to 7 game and save, or add files to the Vault, then come back."));
            AddNotes(pool);
            return;
        }

        if (Current is not { } mon)
        {
            AddNotes(pool);
            return;
        }

        _result.Children.Add(Ui.StatRow(
            Ui.StatTile($"{N(mon.Evs.Total)} of {N(EvPlanner.MaxTotal)}", "EVs earned", "Barbell"),
            Ui.StatTile(N(mon.LeftTotal), "left to earn", mon.Full ? "Check" : "ArrowFatLinesUp"),
            Ui.StatTile("Gen " + N(mon.Generation), mon.Level > 0 ? "Level " + N(mon.Level) : "generation", "GameController")));

        _result.Children.Add(Ui.PageSection("EVs by stat", StatGrid(mon)));

        if (mon.Full)
        {
            _result.Children.Add(Ui.EmptyNote("Barbell", "This Pokémon has all 510 EVs. Battles add no more."));
            // V148-1: the Full page's lower third was empty; say what the spread is and how to change it.
            var spread = string.Join(", ", EvPlanner.Stats.Where(s => mon.Evs[s] > 0).Select(s => $"{EvPlanner.Name(s)} {N(mon.Evs[s])}"));
            _result.Children.Add(Ui.PageSection("Spread",
                Wrapped(spread + "."),
                Wrapped("To retrain a stat, feed the Berry that lowers it: Pomeg for HP, Kelpsy for Attack, Qualot for Defense, Hondew for Sp. Atk, Grepa for Sp. Def, Tamato for Speed.")));
        }
        else
        {
            var stat = _stat is { } picked && mon.Left(picked) > 0 ? picked : Suggest(mon);
            _stat = stat;
            _result.Children.Add(Ui.PageSection("Stat to train", Chips(mon, stat)));
            _result.Children.Add(Places(mon, stat));
            _result.Children.Add(Ui.PageSection("Tips", [.. EvPlanner.Tips(stat, mon.Generation).Select(t => (Control)Wrapped(t))]));
        }

        AddNotes(pool);
    }

    /// <summary>The stat already being trained (most EVs with room left); with none started, the first stat (HP) with room.</summary>
    private static EvStat Suggest(EvMon mon) =>
        EvPlanner.Stats.Where(s => mon.Left(s) > 0).OrderByDescending(s => mon.Evs[s]).First();

    /// <summary>The six stats in two columns (HP, Attack, Defense | Sp. Atk, Sp. Def, Speed) so the bars fill the card's width.</summary>
    private static Grid StatGrid(EvMon mon)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*"), RowDefinitions = new RowDefinitions("Auto,Auto,Auto"), ColumnSpacing = 32, RowSpacing = 12 };
        var stats = EvPlanner.Stats.ToList();
        for (var i = 0; i < stats.Count; i++)
        {
            var row = StatRow(mon, stats[i]);
            Grid.SetColumn(row, i / 3);
            Grid.SetRow(row, i % 3);
            grid.Children.Add(row);
        }

        return grid;
    }

    private static Grid StatRow(EvMon mon, EvStat stat)
    {
        // V147-8: the note sits on the label's line (right-aligned) and the bar spans the row under both, so label and note share a baseline.
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions($"*,{NoteWidth.ToString(CultureInfo.InvariantCulture)}"), RowDefinitions = new RowDefinitions("Auto,Auto"), ColumnSpacing = 16, RowSpacing = 4 };
        grid.Children.Add(Ui.Text($"{EvPlanner.Name(stat)} {N(mon.Evs[stat])} of {N(EvPlanner.MaxStat)}"));
        var left = mon.Left(stat);
        var note = Ui.Text(left > 0 ? $"{N(left)} left" : mon.Evs[stat] >= EvPlanner.MaxStat ? "full" : "no room left", "small", "muted");
        note.VerticalAlignment = VerticalAlignment.Center;
        note.HorizontalAlignment = HorizontalAlignment.Right;
        Grid.SetColumn(note, 1);
        grid.Children.Add(note);
        var bar = Ui.Bar(mon.Evs[stat] / (double)EvPlanner.MaxStat, 12);
        Grid.SetRow(bar, 1);
        Grid.SetColumnSpan(bar, 2);
        grid.Children.Add(bar);
        return grid;
    }

    private WrapPanel Chips(EvMon mon, EvStat current)
    {
        var wrap = new WrapPanel();
        foreach (var stat in EvPlanner.Stats.Where(s => mon.Left(s) > 0))
        {
            var chip = new ToggleButton
            {
                Content = EvPlanner.Name(stat),
                Name = "EvStat" + stat,
                IsChecked = stat == current,
                Margin = new Thickness(0, 0, 8, 8),
                [Avalonia.Automation.AutomationProperties.NameProperty] = "Train " + EvPlanner.Name(stat),
            };
            chip.Classes.Add("chip");
            chip.IsCheckedChanged += (_, _) =>
            {
                if (chip.IsChecked == true && _stat != stat)
                {
                    _stat = stat;
                    Render();
                }
                else if (chip.IsChecked != true && _stat == stat)
                {
                    chip.IsChecked = true; // one stat always picked
                }
            };
            wrap.Children.Add(chip);
        }

        return wrap;
    }

    private Border Places(EvMon mon, EvStat stat)
    {
        var name = EvPlanner.Name(stat);
        var places = EvPlanner.Places(stat, mon.Generation, mon.Version);
        if (places.HasTable)
        {
            if (places.Spots.Count == 0)
            {
                return Ui.EmptyNote("MagnifyingGlass", $"No wild Pokémon in this game gives {name} EVs.");
            }

            return Ui.PageSection($"Where to earn {name}", [.. places.Spots.Select(s => SpotRow(s, name))]);
        }

        var rows = places.Examples.Select(e => Mon(e.Species, $"{e.Name} gives {N(e.Yield)} {name}", null)).ToList();
        rows.Insert(0, Wrapped(mon.Version is null
            ? $"Tallgrass cannot tell which game this Pokémon is trained in. Gen {N(mon.Generation)} Pokémon that give {name} when beaten:"
            : $"No route table for this game yet. Gen {N(mon.Generation)} Pokémon that give {name} when beaten:"));
        return Ui.PageSection($"Pokémon that give {name}", [.. rows]);
    }

    private Control SpotRow(EvSpot s, string stat)
    {
        var (how, levels, chance) = SpeciesFinder.Parts(s.Spot);
        var where = $"{s.Spot.Map} · {(s.Spot.Time is null ? how : how + " (" + s.Spot.Time + ")")} · {levels} · {chance}";
        return Mon(s.Species, $"{s.Name} gives {N(s.Yield)} {stat}", where);
    }

    private Control Mon(int species, string title, string? detail)
    {
        var body = new StackPanel { Spacing = 4, Margin = new Thickness(0, 4) };
        body.Children.Add(Ui.Text(title, "itemname"));
        if (detail is not null)
        {
            body.Children.Add(Wrapped(detail, "small", "muted"));
        }

        // V147-8: keepSlot, so a species the player's games have no picture for (Gen 4-7 examples) keeps the icon column.
        return SpriteImages.WithIcon(_sprites, body, species, VerticalAlignment.Top, keepSlot: true);
    }

    private void AddNotes(EvPool pool)
    {
        if (pool.StatExp > 0)
        {
            _result.Children.Add(Ui.Hint($"{N(pool.StatExp)} {(pool.StatExp == 1 ? "Pokémon is" : "Pokémon are")} not listed: Gen 1 and 2 games use stat experience, not EVs."));
        }

        if (pool.Skipped > 0)
        {
            _result.Children.Add(Ui.Hint($"{N(pool.Skipped)} {(pool.Skipped == 1 ? "Pokémon is" : "Pokémon are")} not listed: the file could not be read or is from a game after Gen 7."));
        }
    }

    private static TextBlock Wrapped(string text, params string[] classes)
    {
        var t = Ui.Text(text, classes.Length == 0 ? ["small"] : classes);
        t.TextWrapping = TextWrapping.Wrap;
        return t;
    }

    private static string N(int value) => value.ToString(CultureInfo.InvariantCulture);
}
