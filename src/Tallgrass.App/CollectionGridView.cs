using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.VisualTree;
using Tallgrass.App.Theme;
using Tallgrass.Core;

namespace Tallgrass.App;

/// <summary>Task V17-4e2: the Collection hub's page (board HubCollection). Left glass: Generation chips 1-5, Game save picker, Shiny only and
/// Missing only switches, Reset. Middle: one box of 30 species (6 x 5) with Previous and Next. Right glass: the picked species with its
/// level, nature, OT and where it lives, or the "not held" card. The numbers come from <see cref="CollectionDex"/> in Core; nothing here
/// writes a save. The Journal, the Vault and the Living Dex stay reachable from the buttons above this page in the hub.</summary>
internal sealed class CollectionGridView : Grid
{
    private LivingDexInput? _input;
    private readonly HashSet<int> _generations = [];
    private string? _save;
    private bool _shiny;
    private bool _missing;
    private int _page;
    private int _selected;
    private CollectionView _view = new(0, 0, []);
    private bool _building;

    private readonly List<ToggleButton> _genChips = [];
    private readonly ComboBox _savePicker = new() { MinWidth = 180, HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly ToggleButton _shinySwitch = new() { Content = "Shiny only", Name = "CollectionShiny" };
    private readonly ToggleButton _missingSwitch = new() { Content = "Missing only", Name = "CollectionMissing" };
    private readonly Button _reset = new() { Content = "Reset filters", Name = "CollectionReset" };
    private readonly Button _prev = Ui.BoxArrow(forward: false, "CollectionPrev");
    private readonly Button _next = Ui.BoxArrow(forward: true, "CollectionNext");
    private readonly TextBlock _boxName = Ui.H2("");
    private readonly TextBlock _boxRange = Ui.Muted("");
    private readonly TextBlock _boxOf = Ui.Muted("");
    private readonly TextBlock _ring = Ui.Strong("");
    // V150-5: spacing between cells, not a right/bottom margin on each, so the last column ends flush with the card edge
    private readonly UniformGrid _cells = new() { Columns = WideColumns, Rows = CollectionView.BoxSize / WideColumns, ColumnSpacing = 8, RowSpacing = 8, Name = "CollectionCells" };
    private readonly TextBlock _noMatch = Ui.Text("Nothing matches these filters.", "muted", "body");
    private readonly StackPanel _detail = new() { Spacing = 12, Name = "CollectionDetail" };
    private readonly List<(Border Card, CollectionEntry Entry)> _cards = [];

    private readonly string _libraryRoot;
    private readonly Func<string> _pkhexPath;
    private readonly Action<DexHolding>? _moveTo;
    private readonly SpriteImages? _sprites;
    private readonly TextBlock _actionStatus = Ui.Text("", "small", "muted");

    public CollectionGridView(string libraryRoot, IReadOnlyList<LibraryEntry> games, Func<byte[], PKHeX.Core.SaveFile?>? loadSave = null, Action<string>? log = null,
        Func<string>? pkhexPath = null, Action<DexHolding>? moveTo = null, SpriteImages? sprites = null)
    {
        _libraryRoot = libraryRoot;
        _pkhexPath = pkhexPath ?? (() => "");
        _moveTo = moveTo;
        _sprites = sprites;
        ColumnDefinitions = new ColumnDefinitions(RailColumns(false));
        ColumnSpacing = 20;
        var loading = Ui.Loading("Loading...");
        Children.Add(loading);
        Ready = LoadAsync(libraryRoot, games, loadSave, log, loading);
    }

    /// <summary>Test-only: shows the page for an input built in code.</summary>
    internal CollectionGridView(LivingDexInput input, string libraryRoot = "", Func<string>? pkhexPath = null, Action<DexHolding>? moveTo = null, SpriteImages? sprites = null)
    {
        _libraryRoot = libraryRoot;
        _pkhexPath = pkhexPath ?? (() => "");
        _moveTo = moveTo;
        _sprites = sprites;
        ColumnDefinitions = new ColumnDefinitions(RailColumns(false));
        ColumnSpacing = 20;
        Ready = Task.CompletedTask;
        Show(input);
    }

    /// <summary>Completes (on the UI thread) once the page shows its numbers or the reason it cannot.</summary>
    internal Task Ready { get; }

    /// <summary>What the page loaded (null until then, or when the read failed).</summary>
    internal LivingDexInput? Input => _input;

    private async Task LoadAsync(string libraryRoot, IReadOnlyList<LibraryEntry> games, Func<byte[], PKHeX.Core.SaveFile?>? loadSave, Action<string>? log, TextBlock loading)
    {
        LivingDexInput input;
        try
        {
            input = await Task.Run(() => LivingDexService.Load(libraryRoot, LivingDexService.Games(libraryRoot, games), loadSave, log));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CorruptManifestException or InvalidDataException or NewerSchemaException)
        {
            AppDiagnostics.Log.Error("the Collection could not be read", ex);
            loading.Text = "Your Pokémon could not be read. Your saves and games are untouched; leave this page and open it again, and use Copy diagnostics in Settings if it repeats.";
            loading.TextWrapping = Avalonia.Media.TextWrapping.Wrap;
            return;
        }

        Children.Remove(loading);
        Show(input);
    }

    private void Show(LivingDexInput input)
    {
        _input = input;
        if (input.Holdings.Count == 0 && input.Caught.Count == 0)
        {
            var empty = Ui.EmptyCard("SquaresFour", "Nothing to count yet", "Play a game once and save in it (or add a Pokémon to the Vault), then come back.", "Go to Home", AppPage.Home);
            SetColumnSpan(empty, 3);
            Children.Add(empty);
            return;
        }

        _left = BuildFilters(input);
        _middle = BuildBox();
        _right = new Border { Child = _detail, VerticalAlignment = VerticalAlignment.Top };
        _right.Classes.Add("glass");
        Children.Add(_left);
        Children.Add(_middle);
        Children.Add(_right);
        ApplyLayout(false);
        Rebuild();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == BoundsProperty)
        {
            ApplyLayout(Bounds.Width > 0 && Bounds.Width < NarrowBelow);
            if (Bounds.Width > 0)
            {
                var columns = Bounds.Width < WideFrom ? NarrowColumns : WideColumns;
                if (_cells.Columns != columns)
                {
                    _cells.Columns = columns;
                    _cells.Rows = CollectionView.BoxSize / columns;
                }
            }
        }
    }

    /// <summary>How many species wide the box is right now (5 or 6).</summary>
    internal int BoxColumns => _cells.Columns;

    /// <summary>LF2-6: filter rail 224 px, selected-Pokemon panel 320 px, the box of 30 between them.</summary>
    private static string RailColumns(bool narrow) => narrow ? "224,*" : "224,*,320";

    /// <summary>Below this width the box of 30 would be squeezed under 5 readable columns, so the detail glass drops under the box.</summary>
    private const double NarrowBelow = 1000;

    /// <summary>The page is 5 species wide (6 rows) below this width, which is a 1280 px window less its gutters, and 6 wide (5 rows) from there up.</summary>
    private const double WideFrom = 1200;

    private const int WideColumns = 6;
    private const int NarrowColumns = 5;

    private Control? _left;
    private Control? _middle;
    private Control? _right;
    private bool? _narrow;

    private void ApplyLayout(bool narrow)
    {
        if (_narrow == narrow || _left is null || _middle is null || _right is null)
        {
            return;
        }

        _narrow = narrow;
        ColumnDefinitions = new ColumnDefinitions(RailColumns(narrow));
        RowDefinitions = new RowDefinitions(narrow ? "Auto,Auto" : "Auto");
        SetRow(_left, 0);
        SetColumn(_left, 0);
        SetRow(_middle, 0);
        SetColumn(_middle, 1);
        SetRow(_right, narrow ? 1 : 0);
        SetColumn(_right, narrow ? 0 : 2);
        SetColumnSpan(_right, narrow ? 2 : 1);
        RowSpacing = narrow ? 20 : 0;
    }

    private Border BuildFilters(LivingDexInput input)
    {
        var panel = new StackPanel { Spacing = 16 };
        panel.Children.Add(Ui.Text("Generation", "tiny", "muted"));
        var chips = new UniformGrid { Columns = 5, ColumnSpacing = 8 };
        for (var g = 1; g <= 5; g++)
        {
            var gen = g;
            var chip = new ToggleButton { Content = g.ToString(System.Globalization.CultureInfo.InvariantCulture), Name = "CollectionGen" + g, Padding = new Thickness(0), HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Stretch, Height = 40 };
            chip.Classes.Add("dexchip");
            Avalonia.Automation.AutomationProperties.SetName(chip, "Generation " + g);
            chip.IsCheckedChanged += (_, _) =>
            {
                if (_building)
                {
                    return;
                }

                if (chip.IsChecked == true) _generations.Add(gen); else _generations.Remove(gen);
                _page = 0;
                _selected = 0;
                Rebuild();
            };
            _genChips.Add(chip);
            chips.Children.Add(chip);
        }

        panel.Children.Add(chips);
        panel.Children.Add(Ui.Text("Game save", "tiny", "muted"));
        List<string> saves = ["All saves", .. CollectionDex.Saves(input)];
        _savePicker.ItemsSource = saves;
        _savePicker.SelectedIndex = 0;
        Avalonia.Automation.AutomationProperties.SetName(_savePicker, "Game save");
        _savePicker.SelectionChanged += (_, _) =>
        {
            if (_building)
            {
                return;
            }

            _save = _savePicker.SelectedIndex <= 0 ? null : _savePicker.SelectedItem as string;
            _page = 0;
            _selected = 0;
            Rebuild();
        };
        panel.Children.Add(_savePicker);
        _shinySwitch.IsCheckedChanged += (_, _) => Toggle(() => _shiny = _shinySwitch.IsChecked == true);
        _missingSwitch.IsCheckedChanged += (_, _) => Toggle(() => _missing = _missingSwitch.IsChecked == true);
        panel.Children.Add(_shinySwitch);
        panel.Children.Add(_missingSwitch);
        _reset.Click += (_, _) => ResetFilters();
        panel.Children.Add(_reset);
        var host = new Border { Child = panel, VerticalAlignment = VerticalAlignment.Top };
        host.Classes.Add("glass");
        return host;
    }

    private void Toggle(Action change)
    {
        if (_building)
        {
            return;
        }

        change();
        _page = 0;
        _selected = 0;
        Rebuild();
    }

    private StackPanel BuildBox()
    {
        var title = new StackPanel { VerticalAlignment = VerticalAlignment.Center }; // ESC-7: no MinWidth, so the next-box chevron sits beside the title (it floated 150 px away)
        title.Children.Add(_boxName);
        title.Children.Add(_boxRange);
        var nav = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12 };
        _prev.Click += (_, _) => GoToBox(_page - 1);
        _next.Click += (_, _) => GoToBox(_page + 1);
        nav.Children.Add(_prev);
        nav.Children.Add(title);
        nav.Children.Add(_next);
        var counts = new StackPanel { HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
        counts.Children.Add(_ring);
        counts.Children.Add(_boxOf);
        var bar = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        bar.Children.Add(nav);
        SetColumn(counts, 1);
        bar.Children.Add(counts);
        var box = new StackPanel { Spacing = 16 };
        box.Children.Add(bar);
        var grid = new Grid();
        grid.Children.Add(_cells);
        _noMatch.HorizontalAlignment = HorizontalAlignment.Center;
        _noMatch.VerticalAlignment = VerticalAlignment.Center;
        grid.Children.Add(_noMatch);
        box.Children.Add(grid);
        return box;
    }

    private void GoToBox(int index)
    {
        _page = Math.Clamp(index, 0, _view.PageCount - 1);
        _selected = 0;
        Rebuild();
    }

    private void ResetFilters()
    {
        _building = true;
        _generations.Clear();
        _save = null;
        _shiny = false;
        _missing = false;
        foreach (var chip in _genChips) chip.IsChecked = false;
        _savePicker.SelectedIndex = 0;
        _shinySwitch.IsChecked = false;
        _missingSwitch.IsChecked = false;
        _building = false;
        _page = 0;
        _selected = 0;
        Rebuild();
    }

    private CollectionFilter Filter => new(_generations, _save, _shiny, _missing);

    private void Rebuild()
    {
        if (_input is null)
        {
            return;
        }

        _view = CollectionDex.Build(_input, Filter);
        _page = Math.Clamp(_page, 0, _view.PageCount - 1);
        var page = _view.Page(_page);
        _selected = Math.Clamp(_selected, 0, Math.Max(0, page.Entries.Count - 1));
        _boxName.Text = page.Name;
        _boxRange.Text = page.Range;
        _boxOf.Text = page.Of;
        _ring.Text = $"{_view.Caught} / {_view.Total} caught";
        _prev.IsEnabled = _page > 0;
        _next.IsEnabled = _page < _view.PageCount - 1;
        _reset.IsVisible = Filter.Active;
        _noMatch.IsVisible = page.Entries.Count == 0;

        _cells.Children.Clear();
        _cards.Clear();
        for (var i = 0; i < CollectionView.BoxSize; i++)
        {
            if (i >= page.Entries.Count)
            {
                _cells.Children.Add(new Border());
                continue;
            }

            var index = i;
            var entry = page.Entries[i];
            var card = new Border { Child = BuildCell(entry) };
            card.Classes.Add("partycard");
            card.Classes.Add("dexcell");
            _cards.Add((card, entry));
            var button = new Button { Content = card, Name = "Cell" + entry.Number, HorizontalAlignment = HorizontalAlignment.Stretch };
            button.Classes.Add("party");
            Avalonia.Automation.AutomationProperties.SetName(button,
                $"No. {entry.Number} {entry.Name}, {(entry.Held ? "held" : entry.State == DexState.CaughtGone ? "caught, not held" : "missing")}{(entry.Shiny ? ", shiny" : "")}");
            button.Click += (_, _) => Select(index);
            _cells.Children.Add(button);
        }

        Select(_selected);
    }

    /// <summary>Task V115-S1: the species' own picture from the player's Gen 3 ROM in a fixed square (held or caught = full colour,
    /// the shiny front for a held shiny; missing = a flat silhouette); the type disc when the library has no readable Gen 3 game or
    /// the ROM has no picture for this species (Gen 4+).</summary>
    private Border Picture(CollectionEntry entry, double box, bool front)
    {
        var missing = entry.State == DexState.Missing;
        var kind = (front, missing) switch
        {
            (true, true) => SpriteKind.Silhouette,
            (true, false) => entry.Shiny ? SpriteKind.FrontShiny : SpriteKind.Front,
            (false, true) => SpriteKind.IconSilhouette,
            _ => SpriteKind.Icon,
        };
        // V172-3: the card's front picture fills its slot at a whole 2x (it was 64 in an 84 slot, so Bulbasaur read smaller than
        // the grid icons above it); the type disc keeps its old 84. V200-18 A2: the grid icon rounds down too (to nearest it was
        // 3x = 76.8 epx at 125 % in its 64 epx box, over the name).
        var picture = _sprites?.Make(kind, entry.Species, box, fit: true);
        if (picture is null)
        {
            return TypeLook.Disc(entry.Types, entry.State, front ? 84 : box);
        }

        picture.HorizontalAlignment = HorizontalAlignment.Center;
        picture.VerticalAlignment = VerticalAlignment.Center;
        TypeLook.FadeForState(picture, entry.State);
        return new Border { Width = box, Height = box, Child = picture };
    }

    private StackPanel BuildCell(CollectionEntry entry)
    {
        var column = new StackPanel { Spacing = 8, HorizontalAlignment = HorizontalAlignment.Center };
        column.Children.Add(Picture(entry, 64, front: false));
        // V145-6: a long name ("Bulbasaur", "Crabominable") shrinks to fit the cell instead of being cut to "Bulba...".
        var name = Ui.Text(entry.Name, entry.Held ? "small" : "tiny", entry.Held ? "strong" : "muted");
        column.Children.Add(new Viewbox { Child = name, Stretch = Avalonia.Media.Stretch.Uniform, StretchDirection = Avalonia.Media.StretchDirection.DownOnly, HorizontalAlignment = HorizontalAlignment.Center });
        var top = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        top.Children.Add(Ui.Text(entry.Number, "tiny", "muted", "num"));
        if (entry.Shiny)
        {
            var star = TypeLook.Star();
            SetColumn(star, 1);
            top.Children.Add(star);
        }

        var body = new StackPanel { Spacing = 4 };
        body.Children.Add(top);
        body.Children.Add(column);
        return body;
    }

    private void Select(int index)
    {
        _selected = index;
        for (var i = 0; i < _cards.Count; i++)
        {
            var on = i == index;
            _cards[i].Card.Classes.Set("sel", on);
            if (on)
            {
                _cards[i].Card.BorderBrush = TypeLook.Brush(_cards[i].Entry.Types[0]);
            }
            else
            {
                _cards[i].Card.ClearValue(Border.BorderBrushProperty);
            }
        }

        FillDetail(index < _cards.Count ? _cards[index].Entry : null);
    }

    private void FillDetail(CollectionEntry? entry)
    {
        _detail.Children.Clear();
        if (entry is null)
        {
            _detail.Children.Add(Ui.Hint("Pick another generation or save, or reset the filters."));
            return;
        }

        var head = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 16 };
        head.Children.Add(Picture(entry, 128, front: true));
        var names = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Spacing = 4 };
        names.Children.Add(Ui.Text("No. " + entry.Number, "tiny", "muted"));
        names.Children.Add(Ui.H2(entry.Name));
        SetColumn(names, 1);
        head.Children.Add(names);
        _detail.Children.Add(head);
        var chips = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        foreach (var type in entry.Types)
        {
            chips.Children.Add(TypeLook.Chip(type));
        }

        if (entry.Shiny)
        {
            chips.Children.Add(TypeLook.Star("★ Shiny"));
        }

        _detail.Children.Add(chips);
        if (entry.Held)
        {
            FillHeld(entry);
        }
        else
        {
            FillNotHeld(entry);
        }
    }

    private void FillHeld(CollectionEntry entry)
    {
        var best = entry.Holdings[0];
        var facts = new UniformGrid { Columns = 3 };
        foreach (var (label, value) in new[] { ("Level", best.Level > 0 ? best.Level.ToString(System.Globalization.CultureInfo.InvariantCulture) : "-"), ("Nature", best.Nature ?? "-"), ("OT", string.IsNullOrEmpty(best.Ot) ? "-" : best.Ot) })
        {
            var cell = new StackPanel { Spacing = 4 };
            cell.Children.Add(Ui.Text(label, "tiny", "muted"));
            var text = Ui.Strong(value);
            text.TextTrimming = Avalonia.Media.TextTrimming.CharacterEllipsis;
            cell.Children.Add(text);
            facts.Children.Add(cell);
        }

        _detail.Children.Add(facts);
        var lives = new StackPanel { Spacing = 4 };
        lives.Children.Add(Ui.Text("Lives in", "tiny", "muted"));
        lives.Children.Add(Ui.Text(best.Where, "h3"));
        lives.Children.Add(Ui.Small(best.Spot));
        if (entry.Others.Length > 0)
        {
            var others = Ui.Text(entry.Others, "tiny", "muted");
            others.TextWrapping = Avalonia.Media.TextWrapping.Wrap;
            lives.Children.Add(others);
        }

        var card = Ui.Card(lives);
        card.Name = "CollectionLivesIn";
        _detail.Children.Add(card);
        AddActions(best);
    }

    /// <summary>Task V17-4e3: Move to (the Vault page on that Pokemon), Export (a copy in <library>\Exports) and Open in PKHeX.</summary>
    private void AddActions(DexHolding best)
    {
        _actionStatus.Text = "";
        _actionStatus.Name = "CollectionActionStatus";
        _actionStatus.TextWrapping = Avalonia.Media.TextWrapping.Wrap;
        var move = Ui.CompactButton("Move to");
        move.Name = "CollectionMoveTo";
        move.IsEnabled = _moveTo is not null;
        move.Click += (_, _) => _moveTo?.Invoke(best);
        var export = Ui.CompactButton("Export");
        export.Name = "CollectionExport";
        export.Click += (_, _) => ShowResult(CollectionExport.Export(_libraryRoot, best));
        var pkhex = Ui.CompactButton("Open in PKHeX");
        pkhex.Name = "CollectionPkhex";
        pkhex.Click += (_, _) => ShowResult(CollectionExport.OpenInPkhex(_libraryRoot, best, _pkhexPath()));
        var row = new WrapPanel();
        foreach (var button in new[] { move, export, pkhex })
        {
            button.Margin = new Thickness(0, 0, 8, 8);
            row.Children.Add(button);
        }

        _detail.Children.Add(row);
        _detail.Children.Add(_actionStatus);
        if (!CollectionExport.PkhexAvailable(_pkhexPath()))
        {
            ToolTip.SetTip(pkhex, CollectionExport.NeedsPathMessage);
        }
    }

    private void ShowResult(CollectionActionResult result) => _actionStatus.Text = result.Message;

    private void FillNotHeld(CollectionEntry entry)
    {
        var where = _input!.Caught.Where(c => c.Species.Contains(entry.Species)).Select(c => c.Where).ToList();
        var card = new StackPanel { Spacing = 8 };
        var title = Ui.Text(entry.State == DexState.CaughtGone
            ? $"{entry.Name} was caught in {string.Join(", ", where)}, but no save or the Vault holds it now."
            : $"You have not caught {entry.Name} yet.", "strong");
        title.TextWrapping = Avalonia.Media.TextWrapping.Wrap;
        card.Children.Add(title);
        card.Children.Add(Ui.Text("Can be held in", "tiny", "muted"));
        var holders = _input.Caught.Where(c => c.MaxSpecies >= entry.Species).Select(c => c.Where).ToList();
        var wrap = new WrapPanel();
        foreach (var holder in holders)
        {
            wrap.Children.Add(Ui.WithMargin(Ui.Small(holder), 0, 0, 14, 4));
        }

        if (holders.Count == 0)
        {
            wrap.Children.Add(Ui.Small("none of your saves"));
        }

        card.Children.Add(wrap);
        var host = Ui.Card(card);
        host.Name = "CollectionMissingCard";
        _detail.Children.Add(host);
    }

    // ---- test-only views ---------------------------------------------------------------------------------------------------------------

    internal string BoxName => _boxName.Text ?? "";

    internal string BoxRange => _boxRange.Text ?? "";

    internal string RingText => _ring.Text ?? "";

    internal int CellCount => _cards.Count;

    internal IReadOnlyList<string> CellNames => _cards.Select(c => c.Entry.Name).ToList();

    internal IReadOnlyList<string> DetailTexts => _detail.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text ?? "").ToList();

    internal bool ResetVisible => _reset.IsVisible;

    internal void PickGeneration(int generation, bool on) => _genChips[generation - 1].IsChecked = on;

    internal void PickSave(string? save) => _savePicker.SelectedItem = save ?? "All saves";

    internal void SetSwitches(bool shiny, bool missing)
    {
        _shinySwitch.IsChecked = shiny;
        _missingSwitch.IsChecked = missing;
    }

    internal void NextBox() => GoToBox(_page + 1);

    internal void PickCell(int index) => Select(index);

    internal IReadOnlyList<string> ActionButtons => _detail.GetVisualDescendants().OfType<Button>().Select(b => b.Name ?? "").ToList();

    internal string ActionStatus => _actionStatus.Text ?? "";

    /// <summary>Test-only: presses one of the detail buttons (CollectionMoveTo, CollectionExport, CollectionPkhex).</summary>
    internal void PressAction(string name) =>
        _detail.GetVisualDescendants().OfType<Button>().Single(b => b.Name == name).RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));

    internal void Reset() => ResetFilters();
}
