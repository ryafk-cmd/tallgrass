using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Tallgrass.Core;

namespace Tallgrass.App;

/// <summary>Task V121-5: Collection > Save compare. Pick one game and two copies of its save (the copies its save history kept, plus the live
/// save) and see what moved between them: play time, badges, Pokemon added and gone, changed Pokemon, items, money and Pokedex. Read-only: it
/// never writes a save. The two reads run on a background thread (PKHeX opens each file); a stale answer is dropped.</summary>
internal sealed class SaveCompareView : StackPanel
{
    private const int MaxListed = 40;

    private readonly string _libraryRoot;
    private readonly IReadOnlyList<LibraryEntry> _games;
    private readonly Func<CompareChoice, SaveSnapshot?> _read;
    private readonly ComboBox _gamePicker = new() { PlaceholderText = "Your game", [AutomationProperties.NameProperty] = "Game" };
    private readonly ComboBox _fromPicker = new() { [AutomationProperties.NameProperty] = "From (older)" };
    private readonly ComboBox _toPicker = new() { [AutomationProperties.NameProperty] = "To (newer)" };
    private readonly Button _swap = new() { Content = "Swap", Name = "SaveCompareSwap" };
    private readonly StackPanel _result = new() { Spacing = 8 };
    private IReadOnlyList<CompareChoice> _choices = [];
    private bool _building;
    private int _loadId;

    public SaveCompareView(string libraryRoot, IReadOnlyList<LibraryEntry> games, Func<CompareChoice, SaveSnapshot?>? read = null)
    {
        _libraryRoot = libraryRoot;
        _read = read ?? (c => SaveCompareService.Read(c));
        _games = [.. games
            .Where(g => g.System != GameSystem.Nintendo3DS && VersionsOf(g).Count > 0)
            .OrderBy(g => g.Title, StringComparer.OrdinalIgnoreCase)];

        Spacing = 8;
        Children.Add(Ui.PageHeader("Save compare", "Pick two copies of one save and see what changed between them. It only reads; it never writes a save."));
        if (_games.Count == 0)
        {
            Children.Add(Ui.EmptyNote("FloppyDisk", "No game has a save yet. Play one and save in it, then come back."));
            return;
        }

        _gamePicker.ItemsSource = _games.Select(g => g.Title).ToList();
        Avalonia.Automation.AutomationProperties.SetName(_swap, "Swap the two copies");
        _swap.VerticalAlignment = VerticalAlignment.Bottom;
        _swap.Click += (_, _) => Swap();
        // V160-4: the game sits on its own full-width row so the longest title is never cut ("Pokémon Emerald Versior" in a third-width box).
        var pickers = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto,*,Auto"), RowDefinitions = new RowDefinitions("Auto,Auto"), ColumnSpacing = 12, RowSpacing = 12, HorizontalAlignment = HorizontalAlignment.Stretch };
        var game = Labelled("Game", _gamePicker);
        Grid.SetColumnSpan(game, 4);
        pickers.Children.Add(game);
        Add(pickers, Labelled("From (older)", _fromPicker), 0, 1);
        var to = Ui.Small("to");
        to.VerticalAlignment = VerticalAlignment.Bottom;
        to.Margin = new Thickness(0, 0, 0, 12);
        Add(pickers, to, 1, 1);
        Add(pickers, Labelled("To (newer)", _toPicker), 2, 1);
        Add(pickers, _swap, 3, 1);
        _fromPicker.PlaceholderText = "No older copy yet";
        foreach (var picker in new[] { _gamePicker, _fromPicker, _toPicker })
        {
            picker.HorizontalAlignment = HorizontalAlignment.Stretch;
        }

        Children.Add(Ui.PageCard(pickers));
        Children.Add(_result);
        _gamePicker.SelectionChanged += (_, _) => OnGameChanged();
        _fromPicker.SelectionChanged += (_, _) => OnChoiceChanged();
        _toPicker.SelectionChanged += (_, _) => OnChoiceChanged();
        _gamePicker.SelectedIndex = 0;
    }

    /// <summary>The load in flight (or the last one): tests await it.</summary>
    internal Task Pending { get; private set; } = Task.CompletedTask;

    /// <summary>The games the page offers (every non-3DS game with a save or a kept copy).</summary>
    internal IReadOnlyList<string> GameTitles => [.. _games.Select(g => g.Title)];

    internal IReadOnlyList<CompareChoice> Choices => _choices;

    /// <summary>The diff the page shows now; null while loading, when one copy cannot be read, or when the game has fewer than two copies.</summary>
    internal SaveCompareDiff? Diff { get; private set; }

    /// <summary>The one line the page says when there is no diff to show (one copy only, unreadable copy); empty otherwise.</summary>
    internal string Note { get; private set; } = "";

    /// <summary>The four tiles' values, left to right, as the page reads them.</summary>
    internal IReadOnlyList<string> TileValues => [.. _result.GetLogicalDescendants().OfType<TextBlock>().Where(t => t.Classes.Contains("num")).Select(t => t.Text ?? "")];

    /// <summary>Test seam: every text on the result.</summary>
    internal IReadOnlyList<string> ResultTexts => [.. _result.GetLogicalDescendants().OfType<TextBlock>().Select(t => t.Text ?? "")];

    internal void ChooseGame(int index) => _gamePicker.SelectedIndex = index;

    /// <summary>V200-14 step 2.3: opened from a game's page, the page starts on that game (when it has saves to compare).</summary>
    internal void PresetGame(LibraryEntry game)
    {
        var index = _games.ToList().FindIndex(g => g.LibraryFileName == game.LibraryFileName);
        if (index >= 0)
        {
            ChooseGame(index);
        }
    }

    /// <summary>The game picked (empty when none).</summary>
    internal string ChosenTitle => _gamePicker.SelectedIndex >= 0 && _gamePicker.SelectedIndex < _games.Count ? _games[_gamePicker.SelectedIndex].Title : "";

    internal void Choose(int from, int to)
    {
        _building = true;
        _fromPicker.SelectedIndex = from;
        _toPicker.SelectedIndex = to;
        _building = false;
        Reload();
    }

    internal void Swap()
    {
        var (from, to) = (_fromPicker.SelectedIndex, _toPicker.SelectedIndex);
        Choose(to, from);
    }

    private static void Add(Grid grid, Control control, int column, int row = 0)
    {
        Grid.SetColumn(control, column);
        Grid.SetRow(control, row);
        grid.Children.Add(control);
    }

    private static StackPanel Labelled(string label, Control control)
    {
        var panel = new StackPanel { Spacing = 4 };
        panel.Children.Add(Ui.Small(label));
        panel.Children.Add(control);
        return panel;
    }

    private string RomPath(LibraryEntry game) => Path.Combine(_libraryRoot, game.LibraryFileName);

    private IReadOnlyList<CompareChoice> VersionsOf(LibraryEntry game)
    {
        var rom = RomPath(game);
        return SaveCompareService.Versions(LibrarySavePaths.HistoryFolder(rom), LibrarySavePaths.BatterySavePath(rom));
    }

    private void OnGameChanged()
    {
        if (_gamePicker.SelectedIndex < 0 || _gamePicker.SelectedIndex >= _games.Count)
        {
            return;
        }

        _choices = VersionsOf(_games[_gamePicker.SelectedIndex]);
        var labels = _choices.Select(c => c.Label).ToList();
        _building = true;
        _fromPicker.ItemsSource = labels;
        _toPicker.ItemsSource = labels;
        // The newest kept copy against the live save: what the player did since the last backup.
        _fromPicker.SelectedIndex = labels.Count > 1 ? 1 : -1;
        _toPicker.SelectedIndex = labels.Count > 0 ? 0 : -1;
        _building = false;
        Reload();
    }

    private void OnChoiceChanged()
    {
        if (!_building)
        {
            Reload();
        }
    }

    private void Reload()
    {
        var id = ++_loadId;
        Diff = null;
        Note = "";
        _result.Children.Clear();
        int from = _fromPicker.SelectedIndex, to = _toPicker.SelectedIndex;
        if (_choices.Count < 2 || from < 0 || to < 0)
        {
            Note = "This game has one copy of its save so far. Play and save again, or let Tallgrass keep a backup, then come back.";
            _result.Children.Add(Ui.EmptyNote("FloppyDisk", Note));
            Pending = Task.CompletedTask;
            return;
        }

        _result.Children.Add(Ui.Loading("Reading both copies..."));
        Pending = LoadAsync(id, _choices[from], _choices[to]);
    }

    private async Task LoadAsync(int id, CompareChoice from, CompareChoice to)
    {
        var read = _read;
        var (a, b) = await Task.Run(() => (read(from), read(to)));
        if (id != _loadId)
        {
            return; // the player picked something else meanwhile
        }

        _result.Children.Clear();
        if (a is null || b is null)
        {
            Note = $"Could not read {(a is null ? from.Label : to.Label)}. The file may be gone or damaged; your saves are untouched.";
            _result.Children.Add(Ui.EmptyNote("Warning", Note));
            return;
        }

        Diff = SaveCompare.Diff(a, b);
        Render(Diff, a, b);
    }

    private void Render(SaveCompareDiff d, SaveSnapshot a, SaveSnapshot b)
    {
        if (d.IsEmpty)
        {
            Note = "These two copies are the same: nothing changed between them.";
            _result.Children.Add(Ui.EmptyNote("Check", Note));
            return;
        }

        _result.Children.Add(Ui.StatRow(
            Ui.StatTile(Delta(d.PlayTime), "play time"),
            Ui.StatTile(d.Badges.Stored ? Move(d.Badges.From!.Value, d.Badges.To!.Value) : "Not stored", d.Badges.Stored ? "badges" : "badges: not stored in this game", word: !d.Badges.Stored),
            Ui.StatTile($"+{d.Added.Count} and -{d.Gone.Count}", "Pokémon added, gone"),
            Ui.StatTile(d.DexCaught.Stored ? Delta(d.DexCaught.From!.Value, d.DexCaught.To!.Value) : "Not stored", d.DexCaught.Stored ? "Pokédex caught" : "Pokédex: not stored in this game", word: !d.DexCaught.Stored)));

        var addedRows = d.Added.Select(m => (Control)Line(m.Name, $"Lv {m.Level}")).ToList();
        var goneRows = d.Gone.Select(m => (Control)Line(m.Name, $"Lv {m.Level}")).ToList();

        var changedRows = d.Changed.Select(c => (Control)Line(c.Name, string.Join(", ", c.Lines))).ToList();
        var itemRows = d.Items.Select(i => (Control)Line(i.Name, ItemMove(i))).ToList();

        // Only the groups that have something in them get a card; when none does, one "No changes" line says so (V123-4).
        var sections = new List<Border>();
        if (d.Added.Count > 0)
        {
            sections.Add(Ui.PageSection($"Added ({d.Added.Count})", Capped(addedRows, d.Added.Count)));
        }

        if (d.Gone.Count > 0)
        {
            sections.Add(Ui.PageSection($"Gone ({d.Gone.Count})", [.. Capped(goneRows, d.Gone.Count), Ui.Small("Released or traded away. The save cannot say which.")]));
        }

        if (d.Changed.Count > 0)
        {
            sections.Add(Ui.PageSection($"Changed ({d.Changed.Count})", Capped(changedRows, d.Changed.Count)));
        }

        if (d.Items.Count > 0)
        {
            sections.Add(Ui.PageSection($"Items ({d.Items.Count})", Capped(itemRows, d.Items.Count)));
        }

        var rowCount = (sections.Count + 1) / 2;
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*"), RowDefinitions = new RowDefinitions(string.Join(",", Enumerable.Repeat("Auto", rowCount + 1))), ColumnSpacing = 16 };
        for (var i = 0; i < sections.Count; i++)
        {
            // An odd last card spans the row instead of leaving half of it empty.
            Cell(grid, i / 2, i % 2, sections[i], i == sections.Count - 1 && sections.Count % 2 == 1 ? 2 : 1);
        }

        var trainer = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*,*"), ColumnSpacing = 16 };
        Add(trainer, Fact("Money", d.Money.Stored ? Same(d.Money.From!.Value, d.Money.To!.Value, v => v.ToString("N0", CultureInfo.InvariantCulture)) : "not stored in this game"), 0);
        Add(trainer, Fact("Trainer", d.TrainerFrom == d.TrainerTo ? d.TrainerTo ?? "" : $"{d.TrainerFrom} to {d.TrainerTo}"), 1);
        Add(trainer, Fact("Dex seen", Same(a.DexSeen, b.DexSeen, v => v.ToString(CultureInfo.InvariantCulture))), 2);
        if (sections.Count == 0)
        {
            _result.Children.Add(Ui.EmptyState("Check", "No changes", "No changes to Pokémon or items."));
        }

        Cell(grid, rowCount, 0, Ui.PageSection("Trainer", trainer), 2);
        _result.Children.Add(grid);
        _result.Children.Add(Ui.Hint("Anything this game's save does not store shows as 'not stored in this game'."));
    }

    private static void Cell(Grid grid, int row, int column, Control control, int span = 1)
    {
        Grid.SetRow(control, row);
        Grid.SetColumn(control, column);
        Grid.SetColumnSpan(control, span);
        grid.Children.Add(control);
    }

    /// <summary>The rows, or a plain "None" for an empty list, and a "+ N more" line past <see cref="MaxListed"/>.</summary>
    private static Control[] Capped(List<Control> rows, int total)
    {
        if (rows.Count == 0)
        {
            return [Ui.Muted("None")];
        }

        var shown = rows.Take(MaxListed).ToList();
        if (total > MaxListed)
        {
            shown.Add(Ui.Small($"and {total - MaxListed} more"));
        }

        return [.. shown];
    }

    private static Grid Line(string name, string detail)
    {
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 16 };
        var left = Ui.Text(name);
        left.TextTrimming = TextTrimming.CharacterEllipsis;
        var right = Ui.Small(detail);
        right.VerticalAlignment = VerticalAlignment.Center;
        right.TextWrapping = TextWrapping.Wrap;
        right.TextAlignment = TextAlignment.Right;
        Grid.SetColumn(right, 1);
        row.Children.Add(left);
        row.Children.Add(right);
        return row;
    }

    private static StackPanel Fact(string label, string value)
    {
        var panel = new StackPanel { Spacing = 4 };
        panel.Children.Add(Ui.Small(label));
        var text = Ui.Text(value);
        text.TextWrapping = TextWrapping.Wrap;
        panel.Children.Add(text);
        return panel;
    }

    private static string Move(int from, int to) => from == to ? from.ToString(CultureInfo.InvariantCulture) : $"{from} to {to}";

    private static string Same<T>(T from, T to, Func<T, string> format) where T : IEquatable<T> => from.Equals(to) ? $"{format(to)}, no change" : $"{format(from)} to {format(to)}";

    private static string Delta(int from, int to) => to == from ? "No change" : $"{(to > from ? "+" : "-")}{Math.Abs(to - from)}";

    private static string Delta(CompareValue<TimeSpan> time)
    {
        if (!time.Stored || time.From == time.To)
        {
            return "No change";
        }

        var d = time.To!.Value - time.From!.Value;
        var abs = d.Duration();
        return $"{(d < TimeSpan.Zero ? "-" : "+")}{(int)abs.TotalHours}h {abs.Minutes:00}m";
    }

    private static string ItemMove(CompareItemChange i) => i.From == 0 ? $"new, {i.To}" : i.To == 0 ? $"gone, had {i.From}" : $"{i.From} to {i.To}";
}
