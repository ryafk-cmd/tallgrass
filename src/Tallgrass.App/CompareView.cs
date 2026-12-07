using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.LogicalTree;
using Avalonia.Media;
using PKHeX.Core;
using Tallgrass.Core;

namespace Tallgrass.App;

/// <summary>Task V145-3: Collection > Compare two Pokemon. Pick any two Pokemon from the saves or the Vault and see them side by side
/// (<see cref="PokemonCompare"/>), each differing row tinted and marked "Different". Read off the UI thread; never changes a save.</summary>
internal sealed class CompareView : StackPanel
{
    // Label, first, second, mark: fixed outer columns so the value columns line up across every card on the page.
    private const string Columns = "160,*,*,96";

    private readonly ComboBox _left = new() { PlaceholderText = "Pick a Pokémon", Name = "CompareLeftPicker", HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly ComboBox _right = new() { PlaceholderText = "Pick a Pokémon", Name = "CompareRightPicker", HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly Border _pickers;
    private readonly StackPanel _result = new() { Spacing = 8 };
    private readonly SpriteImages? _sprites;
    private readonly string? _leftKey;
    private readonly string? _rightKey;
    private List<TeamPoolMon> _pool = [];
    private Func<TeamPoolMon, PKM?> _read = _ => null;
    private PokemonComparison? _comparison;
    private string? _error;
    private bool _loaded;
    private int _version;

    public CompareView(Func<(IReadOnlyList<TeamPoolMon> Pool, Func<TeamPoolMon, PKM?> Read)> load, SpriteImages? sprites = null,
        string? leftKey = null, string? rightKey = null)
    {
        _sprites = sprites;
        _leftKey = leftKey;
        _rightKey = rightKey;
        Spacing = 8;
        Children.Add(Ui.PageHeader("Compare two Pokémon",
            "Pick any two Pokémon from your saves and the Vault and see them side by side, differences marked. It only reads; it never changes a save."));
        Avalonia.Automation.AutomationProperties.SetName(_left, "First Pokémon");
        Avalonia.Automation.AutomationProperties.SetName(_right, "Second Pokémon");
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*"), ColumnSpacing = 12, HorizontalAlignment = HorizontalAlignment.Stretch };
        grid.Children.Add(Labelled("First Pokémon", _left));
        var second = Labelled("Second Pokémon", _right);
        Grid.SetColumn(second, 1);
        grid.Children.Add(second);
        _pickers = Ui.PageCard(grid);
        _pickers.IsVisible = false;
        Children.Add(_pickers);
        Children.Add(_result);
        _left.SelectionChanged += (_, _) => OnChoiceChanged();
        _right.SelectionChanged += (_, _) => OnChoiceChanged();
        Render();
        Ready = LoadAsync(load);
    }

    /// <summary>Completes (on the UI thread) once the pickers are filled or the page says why they cannot be.</summary>
    internal Task Ready { get; }

    /// <summary>The compare in flight (or the last one): tests await it.</summary>
    internal Task Pending { get; private set; } = Task.CompletedTask;

    /// <summary>Test seam: the shown comparison, or null until two Pokemon are picked and read.</summary>
    internal PokemonComparison? Comparison => _comparison;

    /// <summary>Test seam: the picker rows in order and the two picked indexes.</summary>
    internal IReadOnlyList<string> Choices => _left.ItemsSource is IReadOnlyList<string> c ? c : [];

    internal (int Left, int Right) Picked => (_left.SelectedIndex, _right.SelectedIndex);

    /// <summary>Test seam: picks one Pokemon on each side by its row in <see cref="Choices"/>.</summary>
    internal void Pick(int left, int right)
    {
        _left.SelectedIndex = left;
        _right.SelectedIndex = right;
    }

    /// <summary>Test seam: every text on the result area.</summary>
    internal IReadOnlyList<string> ResultTexts => [.. _result.GetLogicalDescendants().OfType<TextBlock>().Select(t => t.Text ?? "")];

    /// <summary>A picker row: "Charmander · Emerald, Box 1, slot 3 · Lv12", "(shiny)" after the name when it is.</summary>
    internal static string Label(TeamPoolMon mon) => $"{mon.Name}{(mon.Holding.Shiny ? " (shiny)" : "")} · {DuplicatesView.Place(mon)}";

    private async Task LoadAsync(Func<(IReadOnlyList<TeamPoolMon> Pool, Func<TeamPoolMon, PKM?> Read)> load)
    {
        try
        {
            var (pool, read) = await Task.Run(load);
            _pool = [.. pool.OrderBy(m => m.Name, StringComparer.OrdinalIgnoreCase).ThenBy(DuplicatesView.Place, StringComparer.OrdinalIgnoreCase)];
            _read = read;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CorruptManifestException or InvalidDataException or NewerSchemaException)
        {
            AppDiagnostics.Log.Error("the compare page pool could not be read", ex);
            _error = "Your Pokémon could not be read. Your saves and games are untouched; leave this page and open it again, and use Copy diagnostics in Settings if it repeats.";
        }

        _loaded = true;
        if (_error is null && _pool.Count > 0)
        {
            var labels = _pool.Select(Label).ToList();
            _left.ItemsSource = labels;
            _right.ItemsSource = labels;
            _pickers.IsVisible = true;
            var l = _pool.FindIndex(m => m.Key == _leftKey);
            var r = _pool.FindIndex(m => m.Key == _rightKey);
            if (l >= 0 && r >= 0)
            {
                Pick(l, r);
                await Pending;
                return;
            }
        }

        Render();
    }

    private void OnChoiceChanged()
    {
        _comparison = null;
        _error = null;
        var version = ++_version;
        if (_left.SelectedIndex < 0 || _right.SelectedIndex < 0)
        {
            Render();
            return;
        }

        var (a, b) = (_pool[_left.SelectedIndex], _pool[_right.SelectedIndex]);
        Render(loading: true);
        Pending = CompareAsync(a, b, version);
    }

    private async Task CompareAsync(TeamPoolMon a, TeamPoolMon b, int version)
    {
        PokemonComparison? result = null;
        string? error = null;
        try
        {
            result = await Task.Run(() => _read(a) is { } left && _read(b) is { } right ? PokemonCompare.Compare(left, right) : null);
            if (result is null)
            {
                error = "One of these Pokémon could not be read. Your saves and the Vault are untouched; pick another.";
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException)
        {
            AppDiagnostics.Log.Error("a compared Pokémon could not be read", ex);
            error = "One of these Pokémon could not be read. Your saves and the Vault are untouched; pick another.";
        }

        if (version != _version)
        {
            return; // the player picked again while this one was read
        }

        _comparison = result;
        _error = error;
        Render();
    }

    private void Render(bool loading = false)
    {
        _result.Children.Clear();
        if (_error is not null)
        {
            _result.Children.Add(Ui.Error(_error));
            return;
        }

        if (!_loaded || loading)
        {
            _result.Children.Add(Ui.Loading(_loaded ? "Reading both Pokémon..." : "Reading your saves and the Vault..."));
            return;
        }

        if (_pool.Count == 0)
        {
            _result.Children.Add(Ui.EmptyState("ArrowsLeftRight", "No Pokémon yet",
                "Catch some Pokémon and save, or add files to the Vault, then come back. The page reads your saves and the Vault."));
            return;
        }

        if (_comparison is not { } c)
        {
            _result.Children.Add(Ui.EmptyState("MagnifyingGlass", "Pick two Pokémon",
                "Choose one Pokémon on each side. Every field they differ in is marked Different."));
            return;
        }

        _result.Children.Add(Ui.StatRow(
            Ui.StatTile(c.Differences.ToString(CultureInfo.InvariantCulture), c.Differences == 1 ? "difference" : "differences"),
            Ui.StatTile(c.Rows.Count.ToString(CultureInfo.InvariantCulture), "fields compared")));
        _result.Children.Add(Ui.PageCard(Heads(_pool[_left.SelectedIndex], _pool[_right.SelectedIndex])));
        foreach (var group in c.Groups)
        {
            var rows = new StackPanel { Spacing = 4 };
            rows.Children.AddRange(group.Select(Row));
            _result.Children.Add(Ui.PageSection(group.Key, rows));
        }

        _result.Children.Add(Ui.Hint("Anything a game does not store reads \"Not in Gen N\" and is never marked."));
    }

    /// <summary>The two Pokemon over their columns: icon, name, where each lives.</summary>
    private Grid Heads(TeamPoolMon a, TeamPoolMon b)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions(Columns), ColumnSpacing = 12, Margin = new Thickness(8, 0) };
        grid.Children.Add(Cell(Ui.Text("Side by side", "small", "muted"), 0));
        grid.Children.Add(Cell(Head(a), 1));
        grid.Children.Add(Cell(Head(b), 2));
        return grid;
    }

    private StackPanel Head(TeamPoolMon mon)
    {
        // V146-1 (1.45 review): the icon sits above the name, so the name starts on the value column's left edge, not 40 px in.
        var text = new StackPanel { Spacing = 4 };
        text.Children.Add(SpriteImages.WithIcon(_sprites, new Panel(), mon.Species, VerticalAlignment.Top, keepSlot: true)); // V166-RL: rows keep one height
        text.Children.Add(Ui.Text(mon.Name + (mon.Holding.Shiny ? " (shiny)" : ""), "itemname"));
        var where = Ui.Text(DuplicatesView.Place(mon), "tiny", "dimmer");
        where.TextWrapping = TextWrapping.Wrap;
        text.Children.Add(where);
        return text;
    }

    private static Border Row(CompareRow r)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions(Columns), ColumnSpacing = 12 };
        var label = Ui.Text(r.Label, "small", "muted");
        label.VerticalAlignment = VerticalAlignment.Center;
        grid.Children.Add(label);
        grid.Children.Add(Cell(Value(r.Left), 1));
        grid.Children.Add(Cell(Value(r.Right), 2));
        if (r.Differs)
        {
            var word = Ui.Tiny("Different");
            word.Classes.Add("strong");
            var mark = new Border { Child = word, VerticalAlignment = VerticalAlignment.Center };
            mark.Classes.Add("mark");
            mark.Classes.Add("diff");
            grid.Children.Add(Cell(mark, 3));
        }

        var row = new Border { Child = grid, Name = "CompareRow" };
        row.Classes.Add("diffrow");
        row.Classes.Set("differs", r.Differs);
        return row;
    }

    private static TextBlock Value(string text)
    {
        var value = text.StartsWith("Not in Gen", StringComparison.Ordinal) ? Ui.Text(text, "small", "dimmer") : Ui.Text(text);
        value.TextWrapping = TextWrapping.Wrap;
        value.VerticalAlignment = VerticalAlignment.Center;
        return value;
    }

    private static Control Cell(Control control, int column)
    {
        Grid.SetColumn(control, column);
        return control;
    }

    private static StackPanel Labelled(string label, Control control)
    {
        var panel = new StackPanel { Spacing = 4 };
        panel.Children.Add(Ui.Small(label));
        panel.Children.Add(control);
        return panel;
    }
}
