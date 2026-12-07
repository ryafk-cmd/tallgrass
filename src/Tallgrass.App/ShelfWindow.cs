using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Tallgrass.Core;

namespace Tallgrass.App;

/// <summary>What the shelf dialog hands back: the new or edited shelf (name, kind, filter), or a request to delete it.</summary>
internal sealed record ShelfEdit(string Name, ShelfKind Kind, ShelfFilter Filter, bool Delete);

/// <summary>Task V119-3 (screen 09 of plans/V119-1.md): the New shelf / Edit shelf dialog. A name, "By hand" or "Saved filter" (fixed once the shelf
/// exists), the filter chips and a live "Matches N games" line. Closes with a <see cref="ShelfEdit"/>, or null on Cancel.</summary>
internal sealed class ShelfWindow : Window
{
    private static readonly GameSystem[] FilterSystems =
        [GameSystem.GameBoy, GameSystem.GameBoyColor, GameSystem.GameBoyAdvance, GameSystem.NintendoDS, GameSystem.Nintendo3DS];

    private readonly ShelfStore _store;
    private readonly OwnShelf? _editing;
    private readonly IReadOnlyList<LibraryEntry> _games;
    private readonly Func<LibraryEntry, bool> _hasNuzlockeRun;
    private readonly TextBox _name = new() { Name = "ShelfName", MaxLength = ShelfStore.MaxNameLength, PlaceholderText = "Shelf name" };
    private readonly TextBlock _problem = Ui.Hint("");
    private readonly TextBlock _matches = Ui.Hint("");
    private const string DeleteAsk = "Delete shelf? Click again";
    private readonly ToggleButton _byHand = new() { Content = "By hand", Name = "ShelfByHand" };
    private readonly ToggleButton _byFilter = new() { Content = "Saved filter", Name = "ShelfByFilter" };
    private readonly StackPanel _filterPanel = new() { Spacing = 8, Name = "ShelfFilterPanel" };
    private readonly Dictionary<GameSystem, ToggleButton> _systems = [];
    private readonly ToggleButton _official = new() { Content = "Official", Name = "ShelfOfficial" };
    private readonly ToggleButton _hacks = new() { Content = "Hacks", Name = "ShelfHacks" };
    private readonly ToggleButton _nuzlocke = new() { Content = "Has a Nuzlocke run", Name = "ShelfNuzlocke" };
    private readonly Button _save = DialogShell.Primary("Save shelf");
    private ShelfKind _kind;

    internal ShelfWindow(ShelfStore store, OwnShelf? editing, IReadOnlyList<LibraryEntry> games, Func<LibraryEntry, bool> hasNuzlockeRun)
    {
        _store = store;
        _editing = editing;
        _games = games;
        _hasNuzlockeRun = hasNuzlockeRun;
        Title = editing is null ? "New shelf" : "Edit shelf";
        SizeToContent = SizeToContent.Height;
        DialogShell.Style(this, 520);

        _kind = editing?.Kind ?? ShelfKind.Manual;
        _name.Text = editing?.Name ?? "";
        foreach (var chip in new[] { _byHand, _byFilter, _official, _hacks, _nuzlocke })
        {
            chip.Classes.Add("chip");
        }

        var kindRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { _byHand, _byFilter } };
        if (editing is not null)
        {
            // the kind is fixed once a shelf exists: changing it would silently drop the hand-picked games
            _byHand.IsEnabled = false;
            _byFilter.IsEnabled = false;
        }

        var systemRow = new WrapPanel { Orientation = Orientation.Horizontal };
        foreach (var system in FilterSystems)
        {
            var chip = new ToggleButton { Content = system.DisplayName(), Name = "ShelfSystem" + system, Margin = new Avalonia.Thickness(0, 0, 8, 8) };
            chip.Classes.Add("chip");
            chip.IsChecked = editing?.Filter.Systems.Contains(system) == true;
            chip.Click += (_, _) => Update();
            _systems[system] = chip;
            systemRow.Children.Add(chip);
        }

        _official.IsChecked = editing?.Filter.Hack == HackFacet.OfficialOnly;
        _hacks.IsChecked = editing?.Filter.Hack == HackFacet.HacksOnly;
        _nuzlocke.IsChecked = editing?.Filter.HasNuzlockeRun == true;
        _official.Click += (_, _) => { if (_official.IsChecked == true) _hacks.IsChecked = false; Update(); };
        _hacks.Click += (_, _) => { if (_hacks.IsChecked == true) _official.IsChecked = false; Update(); };
        _nuzlocke.Click += (_, _) => Update();
        _byHand.Click += (_, _) => { _kind = ShelfKind.Manual; Update(); };
        _byFilter.Click += (_, _) => { _kind = ShelfKind.Filter; Update(); };
        _name.PropertyChanged += (_, e) => { if (e.Property == TextBox.TextProperty) Update(); };

        var otherRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { _official, _hacks, _nuzlocke } };
        _filterPanel.Children.Add(Ui.Strong("Show games that are"));
        _filterPanel.Children.Add(systemRow);
        _filterPanel.Children.Add(otherRow);
        _filterPanel.Children.Add(_matches);

        var buttons = new List<Button> { _save };
        _save.Click += (_, _) => Close(Result(delete: false));
        var cancel = DialogShell.Ghost("Cancel");
        cancel.Click += (_, _) => Close(null);
        buttons.Add(cancel);
        if (editing is not null)
        {
            var delete = DialogShell.Ghost("Delete shelf", isCancel: false);
            delete.Name = "ShelfDelete";
            delete.Click += (_, _) =>
            {
                if (delete.Content as string == DeleteAsk)
                {
                    Close(Result(delete: true));
                    return;
                }

                delete.Content = DeleteAsk; // the first click only asks; the games stay in the library either way
            };
            buttons.Add(delete);
        }

        var body = new StackPanel
        {
            Spacing = 12,
            Children = { _name, _problem, kindRow, Ui.Hint(editing is null ? "By hand: add games with right-click > Add to shelf. Saved filter: games that match show up on their own." : editing.Kind == ShelfKind.Manual ? "Add games with right-click > Add to shelf." : "Games that match show up on their own."), _filterPanel },
        };
        Content = DialogShell.Build("Books", editing is null ? "New shelf" : "Edit shelf", body, buttons);
        Update();
    }

    private ShelfFilter CurrentFilter() => new()
    {
        Systems = FilterSystems.Where(s => _systems[s].IsChecked == true).ToList(),
        Hack = _hacks.IsChecked == true ? HackFacet.HacksOnly : _official.IsChecked == true ? HackFacet.OfficialOnly : HackFacet.Any,
        HasNuzlockeRun = _nuzlocke.IsChecked == true,
    };

    private ShelfEdit Result(bool delete) => new((_name.Text ?? "").Trim(), _kind, CurrentFilter(), delete);

    private void Update()
    {
        _byHand.IsChecked = _kind == ShelfKind.Manual;
        _byFilter.IsChecked = _kind == ShelfKind.Filter;
        _filterPanel.IsVisible = _kind == ShelfKind.Filter;
        var problem = _store.NameProblem(_name.Text, _editing?.Id);
        // an empty box is not an error yet: the Save button is simply off until a name is typed
        _problem.Text = string.IsNullOrWhiteSpace(_name.Text) ? "" : problem ?? "";
        _problem.IsVisible = _problem.Text.Length > 0;
        _save.IsEnabled = problem is null;
        if (_kind == ShelfKind.Filter)
        {
            var filter = CurrentFilter();
            var count = _games.Count(g => filter.Matches(g, _hasNuzlockeRun));
            _matches.Text = filter.IsEmpty ? $"Matches all {_games.Count} games" : $"Matches {count} {(count == 1 ? "game" : "games")}";
        }
    }

    internal TextBox NameBox => _name;

    internal Button SaveButton => _save;

    internal string MatchesText => _matches.Text ?? "";

    internal void ChooseKind(ShelfKind kind)
    {
        _kind = kind;
        Update();
    }

    internal void ToggleSystem(GameSystem system)
    {
        _systems[system].IsChecked = _systems[system].IsChecked != true;
        Update();
    }

    internal ShelfEdit Current => Result(delete: false);
}
