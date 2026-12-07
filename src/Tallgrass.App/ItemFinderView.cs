using System.Globalization;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.LogicalTree;
using Tallgrass.Core;

namespace Tallgrass.App;

/// <summary>Task V135-3: Collection > Item finder. One search box over every bag, PC and held item in the saves already in the library:
/// type part of an item name and see each game, save, pocket and count. Read-only. The saves are read on a background thread (PKHeX opens
/// each file; a save that did not change since the last visit comes from the index's cache); a stale answer is dropped. What the
/// finder cannot read (Gen 4-5 PC item boxes, an unreadable save) is said on the page rather than left out silently.</summary>
internal sealed class ItemFinderView : StackPanel
{
    private const int MaxHits = 20;
    private const int MaxPlaces = 12;

    private readonly ItemFinderIndex _index;
    private readonly Func<IReadOnlyList<ItemFinderSource>> _sources;
    private readonly TextBox _search = new()
    {
        Name = "ItemFinderSearch",
        PlaceholderText = "Type an item, e.g. Rare Candy",
        MaxLength = 32,
        [AutomationProperties.NameProperty] = "Search an item",
    };

    private readonly StackPanel _result = new() { Spacing = 8 };
    private readonly TextBlock _status = Ui.Small("Reading your saves...");
    private bool _ready;
    private int _loadId;

    public ItemFinderView(ItemFinderIndex index, Func<IReadOnlyList<ItemFinderSource>> sources)
    {
        _index = index;
        _sources = sources;
        Spacing = 8;
        Children.Add(Ui.PageHeader("Item finder", "Type an item and see which game, save and pocket holds it. It only reads; it never writes a save."));

        var box = new StackPanel { Spacing = 8 };
        _search.HorizontalAlignment = HorizontalAlignment.Stretch;
        box.Children.Add(_search);
        box.Children.Add(_status);
        Children.Add(Ui.PageCard(box));
        Children.Add(_result);
        _search.TextChanged += (_, _) => Render();
        Pending = LoadAsync();
    }

    /// <summary>The save read in flight (or the last one): tests await it.</summary>
    internal Task Pending { get; private set; } = Task.CompletedTask;

    /// <summary>Test seam: every text on the result area.</summary>
    internal IReadOnlyList<string> ResultTexts => [.. _result.GetLogicalDescendants().OfType<TextBlock>().Select(t => t.Text ?? "")];

    /// <summary>Test seam: the one status line under the box.</summary>
    internal string Status => _status.Text ?? "";

    /// <summary>The item names the page shows now, best match first.</summary>
    internal IReadOnlyList<string> HitNames { get; private set; } = [];

    internal void Type(string query)
    {
        _search.Text = query;
        Render(); // TextChanged is posted, not synchronous, in the headless tests
    }

    private async Task LoadAsync()
    {
        var id = ++_loadId;
        var sources = _sources();
        await Task.Run(() => _index.Refresh(sources));
        if (id != _loadId)
        {
            return;
        }

        _ready = true;
        var read = _index.Saves.Count(s => s.Coverage is not null);
        _status.Text = _index.Saves.Count == 0
            ? "No saves in your library yet."
            : $"{read} {(read == 1 ? "save" : "saves")} read from your library.";
        Render();
    }

    private void Render()
    {
        _result.Children.Clear();
        HitNames = [];
        if (!_ready)
        {
            return;
        }

        if (_index.Saves.Count == 0)
        {
            _result.Children.Add(Ui.EmptyState("MagnifyingGlass", "No saves yet", "Play a game and save in it, then come back. The finder reads the saves in your library."));
            return;
        }

        var query = (_search.Text ?? "").Trim();
        if (query.Length == 0)
        {
            var rows = _index.Entries.Count();
            _result.Children.Add(Ui.EmptyState("MagnifyingGlass", "Find an item",
                $"Type part of a name above, like potion or ball. {rows.ToString("N0", CultureInfo.InvariantCulture)} {(rows == 1 ? "item stack is" : "item stacks are")} ready to search."));
            AddCoverage();
            return;
        }

        var hits = _index.Search(query);
        HitNames = [.. hits.Select(h => h.Item)];
        if (hits.Count == 0)
        {
            _result.Children.Add(Ui.EmptyState("MagnifyingGlass", "No match", $"No item with \"{query}\" in its name in your {_index.Saves.Count(s => s.Coverage is not null)} saves. Try fewer letters."));
            AddCoverage();
            return;
        }

        foreach (var hit in hits.Take(MaxHits))
        {
            var places = hit.Places.Take(MaxPlaces).Select(p => (Control)Line(Place(p), "x" + p.Count.ToString(CultureInfo.InvariantCulture))).ToList();
            if (hit.Places.Count > MaxPlaces)
            {
                places.Add(Ui.Small($"and {hit.Places.Count - MaxPlaces} more places"));
            }

            _result.Children.Add(Ui.PageSection($"{hit.Item}  -  {hit.Total.ToString("N0", CultureInfo.InvariantCulture)} in all", [.. places]));
        }

        if (hits.Count > MaxHits)
        {
            _result.Children.Add(Ui.Hint($"{hits.Count - MaxHits} more items match. Type more letters to narrow it down."));
        }

        AddCoverage();
    }

    private static string Place(ItemFinderEntry e) => e.Where switch
    {
        "held" => $"{e.GameKey}  -  held by {e.Holder}",
        "pc" => $"{e.GameKey}  -  PC item box",
        _ => $"{e.GameKey}  -  bag, {e.Pocket}",
    };

    /// <summary>The honest list of what the finder cannot see: said once, under the results.</summary>
    private void AddCoverage()
    {
        var notes = new List<string>();
        var pc45 = _index.Coverage.Where(c => c.Pc == ItemFinderPc.NotReadable).Select(c => c.Game).Distinct().ToList();
        if (pc45.Count > 0)
        {
            notes.Add($"PC item boxes are not readable for Gen 4 and 5 games, so items stored there do not show ({string.Join(", ", pc45)}).");
        }

        if (_index.Coverage.Any(c => c.Generation == 1))
        {
            notes.Add("Gen 1 games have no held items.");
        }

        if (_index.Unreadable.Count > 0)
        {
            notes.Add($"Could not read the save of {string.Join(", ", _index.Unreadable)}. The file may be damaged or an unsupported kind; your saves are untouched.");
        }

        // V163-3: the notes sit in one titled card like the rest of the page, not as loose lines under it.
        if (notes.Count > 0)
        {
            _result.Children.Add(Ui.PageSection("What the finder cannot see", [.. notes.Select(Ui.Hint)]));
        }
    }

    private static Grid Line(string name, string detail)
    {
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 16 };
        var left = Ui.Text(name);
        left.TextTrimming = Avalonia.Media.TextTrimming.CharacterEllipsis;
        var right = Ui.Small(detail);
        right.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(right, 1);
        row.Children.Add(left);
        row.Children.Add(right);
        return row;
    }
}
