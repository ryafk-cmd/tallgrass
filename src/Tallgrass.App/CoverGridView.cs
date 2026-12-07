using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Tallgrass.App.Theme;
using Tallgrass.Core;

namespace Tallgrass.App;

/// <summary>Task V17-6c3a: the library as a game grid (boards Main and HubGame): console pills and a sort box on top, a wrapped grid of
/// <see cref="CoverCardView"/> below. What it shows comes from <see cref="LibraryCards"/>. A click picks a card (<see cref="Selected"/>),
/// a click on the picked card plays it (<see cref="Activated"/>). V17-6c3b: the library window shows it in place of the per-system lists.</summary>
internal sealed class CoverGridView : StackPanel
{
    private static readonly (LibrarySort Sort, string Label)[] SortChoices =
    [
        (LibrarySort.RecentlyPlayed, "Recently played"),
        (LibrarySort.Title, "Title"),
        (LibrarySort.Console, "Console"),
    ];

    private readonly string _libraryRoot;
    private readonly StackPanel _pills = new() { Orientation = Orientation.Horizontal, Spacing = 8, Name = "CoverPills" };
    private readonly ComboBox _sortBox = new() { Name = "CoverSort", MinWidth = 180 };
    private readonly CoverTilePanel _cards = new() { Name = "CoverCards" };
    private readonly StackPanel _shelfRowsPanel = new() { Name = "HomeShelves", Spacing = 8 };
    private readonly CoverTilePanel _recentCards = new() { Name = "RecentCards", OneRow = true };
    private readonly CoverTilePanel _pinnedCards = new() { Name = "PinnedCards", OneRow = true };
    private readonly CoverTilePanel _hackCards = new() { Name = "HackCards", OneRow = true };
    private readonly Control _recentHeader;
    private readonly Control _pinnedHeader;
    private readonly Control _hackHeader;
    private readonly Button _pinnedSeeAll;
    private bool _showShelves = true;
    private readonly MenuItem _newShelf = new() { Header = "New shelf...", Name = "NewShelfMenuItem", IsVisible = false };
    private readonly FoldingStrip _strip;
    private readonly List<(OwnShelf Shelf, Control Header, Control Body, CoverTilePanel? Cards)> _shelfRows = [];
    private IReadOnlyList<LibraryEntry> _games = [];
    private TvConsole _pill = TvConsole.All;
    private LibrarySort _sort = LibrarySort.RecentlyPlayed;
    private LibraryEntry? _selected;
    private bool _building;

    public CoverGridView(string libraryRoot)
    {
        _libraryRoot = libraryRoot;
        Name = "CoverGrid";
        Spacing = 12;
        foreach (var choice in SortChoices)
        {
            _sortBox.Items.Add(choice.Label);
        }

        _sortBox.SelectedIndex = 0;
        AutomationProperties.SetName(_sortBox, "Sort games");
        _sortBox.SelectionChanged += (_, _) =>
        {
            if (!_building && _sortBox.SelectedIndex >= 0)
            {
                _sort = SortChoices[_sortBox.SelectedIndex].Sort;
                RefreshCards();
            }
        };

        _newShelf.Click += (_, _) => NewShelfRequested?.Invoke();
        // V200-13 (Manager, item A): the pills, the sort box and "New shelf" sit in the window's one All games row (PillStrip, SortBox,
        // NewShelfItem), not on a row of their own above the covers.
        _strip = new FoldingStrip { Child = _pills, Name = "CoverPillStrip" };
        Children.Add(_cards);

        // V200-13 (plans/V200-12.md section 2): Home's shelves above All games: Recent, Pinned, Hacks, then the player's own; each a
        // heading and one row of covers ending in "See all". They live in their own panel, which the window puts above All games.
        _recentHeader = ShelfHeading("Recent", "RecentSeeAll", () => SeeAll?.Invoke(HomeShelf.Recent), out _);
        _pinnedHeader = ShelfHeading("Pinned", "PinnedSeeAll", () =>
        {
            _pinnedCards.OneRow = !_pinnedCards.OneRow; // no filter names the pins, so their "See all" opens the row in place
            _pinnedSeeAll!.Content = _pinnedCards.OneRow ? "See all" : "Show fewer";
        }, out _pinnedSeeAll);
        // V200-14 step 2.6: the Tools page's "Add a ROM hack" and "Add Hack Studio hacks" live on the Hacks shelf heading (plans/V200-12.md
        // section 1); the window wires their clicks and shows the Studio one only beside a Studio folder with hacks.
        _hackHeader = ShelfHeading("Hacks", "HacksSeeAll", () => SeeAll?.Invoke(HomeShelf.Hacks), out _, AddHackButton, StudioHacksButton);
    }

    /// <summary>V200-14 step 2.6: "Add a ROM hack" on the Hacks shelf heading.</summary>
    internal Button AddHackButton { get; } = ShelfAction("Add a ROM hack", "HomeAddHackButton");

    /// <summary>V200-14 step 2.6: "Studio hacks" on the Hacks shelf heading (hidden until the Hack Studio has finished hacks).</summary>
    internal Button StudioHacksButton { get; } = ShelfAction("Studio hacks", "HomeStudioHacksButton", "Add Hack Studio hacks", visible: false);

    /// <summary>A quiet heading action, the same size as "See all".</summary>
    private static Button ShelfAction(string text, string name, string? automationName = null, bool visible = true)
    {
        var button = new Button { Content = text, Name = name, IsVisible = visible };
        button.Classes.Add("ghost");
        button.Classes.Add("sm");
        AutomationProperties.SetName(button, automationName ?? text);
        return button;
    }

    /// <summary>V200-13: the console pills, for the window's All games row; they fold away whole when the row has no room for all.</summary>
    internal FoldingStrip PillStrip => _strip;

    /// <summary>V200-13: the sort box, for the window's All games row.</summary>
    internal ComboBox SortBox => _sortBox;

    /// <summary>V200-13: "New shelf..." for the All games row's More menu; hidden while shelves are off.</summary>
    internal MenuItem NewShelfItem => _newShelf;

    /// <summary>The Home shelves (Recent, Pinned, Hacks, own shelves), for the window to place above All games.</summary>
    internal StackPanel ShelfRows => _shelfRowsPanel;

    /// <summary>A shelf whose "See all" sets All games' filter or sort.</summary>
    internal enum HomeShelf { Recent, Hacks }

    /// <summary>"See all" on the Recent or Hacks shelf: the window sets All games' filter (or sort) to match.</summary>
    public event Action<HomeShelf>? SeeAll;

    /// <summary>False while a search or filter is on: Recent and Hacks step aside so the results come first.</summary>
    internal bool ShowShelves
    {
        get => _showShelves;
        set
        {
            _showShelves = value;
            FitShelfVisibility();
        }
    }

    /// <summary>Recent shows from two played games (one is only the Continue hero again, and a one-cover row pushed every other cover
    /// off the 1100 x 800 first screen, V200-19 LF A3), Hacks from one hack; neither while filtered.</summary>
    private void FitShelfVisibility()
    {
        var recent = _showShelves && _recentCards.Items.Count >= 2;
        _recentHeader.IsVisible = _recentCards.IsVisible = recent;
        var hacks = _showShelves && _hackCards.Items.Count > 0;
        _hackHeader.IsVisible = _hackCards.IsVisible = hacks;
        var pinned = _pinnedCards.Items.Count > 0;
        _pinnedHeader.IsVisible = _pinnedCards.IsVisible = pinned;
        _shelfRowsPanel.IsVisible = recent || hacks || pinned || _shelfRows.Count > 0;
    }

    /// <summary>A shelf heading: the name in Subtitle type on the left, "See all" at the right edge.</summary>
    private static Grid ShelfHeading(string title, string seeAllName, Action seeAll, out Button button, params Button[] actions)
    {
        var heading = Ui.Text(title, "h2");
        heading.VerticalAlignment = VerticalAlignment.Center;
        button = new Button { Content = "See all", Name = seeAllName, Margin = new Thickness(0, 0, -SmallGhostInset, 0) };
        button.Classes.Add("ghost");
        button.Classes.Add("sm"); // 32 tall, so the heading row is the h2 line and the shelf keeps one whole row at 1100 x 800
        AutomationProperties.SetName(button, "See all: " + title);
        button.Click += (_, _) => seeAll();
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Name = title + "ShelfHeading" };
        row.Children.Add(heading);
        Control right = button;
        if (actions.Length > 0)
        {
            var strip = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
            foreach (var action in actions)
            {
                strip.Children.Add(action);
            }

            strip.Children.Add(button);
            right = strip;
        }

        Grid.SetColumn(right, 1);
        row.Children.Add(right);
        return row;
    }

    /// <summary>The cards of the Recent row (empty when it has none).</summary>
    internal IReadOnlyList<CoverCardView> RecentViews => _recentCards.Items.OfType<CoverCardView>().ToList();

    /// <summary>The cards of the Hacks row (empty when it has none).</summary>
    internal IReadOnlyList<CoverCardView> HackViews => _hackCards.Items.OfType<CoverCardView>().ToList();

    /// <summary>The headings of the Home shelves shown now, top to bottom.</summary>
    internal IReadOnlyList<string> ShownShelfHeadings => _shelfRowsPanel.IsVisible
        ? _shelfRowsPanel.Children.Where(c => c.IsVisible && c is Grid).Select(c => ((Grid)c).Children.OfType<TextBlock>().FirstOrDefault()?.Text ?? "").ToList()
        : [];

    /// <summary>V17-8b L6: the arrow keys move between cover cards (left and right by one, up and down to the nearest card in the
    /// next row), so the grid works from the keyboard and the gamepad's D-pad.</summary>
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || e.Key is not (Key.Left or Key.Right or Key.Up or Key.Down))
        {
            return;
        }

        var views = CardViews;
        var from = views.ToList().FindIndex(v => v.IsFocused);
        if (from < 0)
        {
            return;
        }

        // V200-4: the slots, not the cards' bounds, so a card in a row not shown yet is still a neighbour
        var to = Neighbour(Enumerable.Range(0, views.Count).Select(_cards.SlotOf).ToList(), from, e.Key);
        if (to >= 0)
        {
            _cards.Realise(to);
            views[to].Focus();
            _cards.BringIntoView(_cards.SlotOf(to));
        }

        e.Handled = true;
    }

    /// <summary>The card the arrow key moves to from card <paramref name="index"/>, or -1 to stay (the edge of the grid).
    /// Cards are in reading order; Up and Down pick the closest card by x in the nearest row above or below.</summary>
    internal static int Neighbour(IReadOnlyList<Rect> cards, int index, Key key) =>
        CoverGridNavigation.Neighbour(cards, index, key);

    /// <summary>The right-click menu of a card (the hack update menu), or null for none; read when the cards are built.</summary>
    public Func<LibraryEntry, ContextMenu?>? CardMenu { get; set; }

    /// <summary>V119-2: the pinned games among those shown, in pin order; null while pins are off (Classic), so no star and no Pinned row.</summary>
    public Func<IReadOnlyList<LibraryEntry>, IReadOnlyList<LibraryEntry>>? PinnedOf { get; set; }

    /// <summary>V119-2: the Ready badge text for a game, or null while the badge is off.</summary>
    public Func<LibraryEntry, string?>? ReadinessOf { get; set; }

    /// <summary>V119-3: Ryan's own shelves with the games each shows now, in shelf order; the func returns null while shelves are off (Classic), so no shelf row and no button.</summary>
    public Func<IReadOnlyList<LibraryEntry>, IReadOnlyList<ResolvedShelf>?>? ShelvesOf { get; set; }

    /// <summary>V182-2: true while a game's versions share one tile ("2 versions"; comfort on); read when the cards are built. Pinned and shelf rows never group.</summary>
    public Func<bool>? GroupRevisions { get; set; }

    /// <summary>V119-3: "+ New shelf" was pressed.</summary>
    public event Action? NewShelfRequested;

    /// <summary>V119-3: a shelf's Edit button was pressed.</summary>
    public event Action<OwnShelf>? EditShelfRequested;

    /// <summary>The cards of the Pinned row (empty when there is none).</summary>
    internal IReadOnlyList<CoverCardView> PinnedViews => _pinnedCards.Items.OfType<CoverCardView>().ToList();

    /// <summary>The cards of one own shelf (by shelf name); empty when the shelf has no games or is not shown.</summary>
    internal IReadOnlyList<CoverCardView> ShelfViews(string name) =>
        _shelfRows.Where(r => r.Shelf.Name == name).SelectMany(r => r.Cards?.Items.OfType<CoverCardView>() ?? []).ToList();

    /// <summary>The names of the own shelves drawn on Home, in order.</summary>
    internal IReadOnlyList<string> ShelfNames => _shelfRows.Select(r => r.Shelf.Name).ToList();

    private IEnumerable<CoverCardView> ExtraViews => RecentViews.Concat(PinnedViews).Concat(HackViews).Concat(_shelfRows.SelectMany(r => r.Cards?.Items.OfType<CoverCardView>() ?? []));

    /// <summary>V200-18: the card on screen a pick of <paramref name="entry"/> came from (the focused one when the game shows on two shelves:
    /// a click or Enter focuses it), or null when none is on screen.</summary>
    internal CoverCardView? PickedView(LibraryEntry entry) =>
        CardViews.Concat(ExtraViews).Where(v => ReferenceEquals(v.Card.Entry, entry) && v.IsEffectivelyVisible)
            .OrderByDescending(v => v.IsFocused).FirstOrDefault();

    /// <summary>The first card of All games (the search and filter results), or null when none is. V200-13: the shelves above it are
    /// not results.</summary>
    internal CoverCardView? FirstView => CardViews is { Count: > 0 } views ? views[0] : null;

    /// <summary>V164-3: a console pill was clicked (the window brings the first row of results into view).</summary>
    public event Action? PillChosen;

    /// <summary>A card was picked (or the pick was cleared, null).</summary>
    public event Action<LibraryEntry?>? Selected;

    /// <summary>The picked card was clicked again: play it.</summary>
    public event Action<LibraryEntry>? Activated;

    public IReadOnlyList<string> PillLabels => _pills.Children.OfType<ToggleButton>().Select(b => (string)b.Content!).ToList();

    public string CheckedPill => _pills.Children.OfType<ToggleButton>().Single(b => b.IsChecked == true).Content!.ToString()!;

    public IReadOnlyList<string> CardTitles => CardViews.Select(c => c.Card.Entry.Title).ToList();

    public LibrarySort Sort => _sort;

    public LibraryEntry? SelectedEntry => _selected;

    internal IReadOnlyList<CoverCardView> CardViews => _cards.Items.OfType<CoverCardView>().ToList();

    /// <summary>Shows these games (all of them, before the pill): pills for the consoles present, cards under the current pill and sort.
    /// V200-4: with <paramref name="keepCards"/> the same games (the very same entries, in order) keep the cards already built.</summary>
    public void SetGames(IReadOnlyList<LibraryEntry> games, bool keepCards = false)
    {
        ArgumentNullException.ThrowIfNull(games);
        if (keepCards && _cards.Items.Count > 0 && games.Count == _games.Count && games.Select((g, i) => ReferenceEquals(g, _games[i])).All(same => same))
        {
            return;
        }

        _games = games;
        var pills = LibraryCards.Pills(games);
        if (!pills.Contains(_pill))
        {
            _pill = TvConsole.All;
        }

        if (_selected is not null && !games.Contains(_selected))
        {
            _selected = null;
        }

        _pills.Children.Clear();
        foreach (var pill in pills)
        {
            var button = new ToggleButton { Content = TvShelf.PillLabel(pill), IsChecked = pill == _pill, Name = "CoverPill" + pill };
            button.Classes.Add("chip");
            Avalonia.Automation.AutomationProperties.SetName(button, TvShelf.PillSpokenName(pill));
            var chosen = pill;
            button.Click += (_, _) =>
            {
                ChoosePill(chosen);
                PillChosen?.Invoke();
            };
            _pills.Children.Add(button);
        }

        _strip.KeepOpen = _pill != TvConsole.All;
        _strip.Refold();
        RefreshCards();
    }

    /// <summary>Picks a console pill, as a click on it would.</summary>
    public void ChoosePill(TvConsole pill)
    {
        _pill = pill;
        _strip.KeepOpen = pill != TvConsole.All;
        foreach (var button in _pills.Children.OfType<ToggleButton>())
        {
            button.IsChecked = (string)button.Content! == TvShelf.PillLabel(pill);
        }

        RefreshCards();
    }

    /// <summary>Sorts the cards, as the sort box would.</summary>
    public void ChooseSort(LibrarySort sort)
    {
        _building = true;
        _sortBox.SelectedIndex = Array.FindIndex(SortChoices, c => c.Sort == sort);
        _building = false;
        _sort = sort;
        RefreshCards();
    }

    /// <summary>Rebuilds the cards (a pin or a readiness changed) keeping the pill, sort and pick.</summary>
    public void Refresh() => RefreshCards();

    /// <summary>The title picture for this game was just written: the one card picks it up.</summary>
    public void ReloadPicture(LibraryEntry entry)
    {
        foreach (var view in CardViews.Where(v => v.Card.Entry.LibraryFileName == entry.LibraryFileName))
        {
            if (_cards.IsRealised(view))
            {
                view.Reload();
            }
            else
            {
                view.Unrealised(); // V200-4: a card not shown loads the new picture when it comes near the screen
            }
        }
    }

    /// <summary>What a click on card <paramref name="index"/> does (public so a test and the keyboard route share it).</summary>
    public void Click(int index)
    {
        var entry = CardViews[index].Card.Entry;
        if (ReferenceEquals(entry, _selected))
        {
            Activated?.Invoke(entry);
            return;
        }

        Select(entry);
    }

    /// <summary>Picks this game without playing it (Enter on a focused card, tests).</summary>
    public void SelectEntry(LibraryEntry entry) => Select(entry);

    /// <summary>Picks the card at <paramref name="index"/> without playing it, even if it was already picked.</summary>
    internal void SelectAt(int index) => Select(CardViews[index].Card.Entry);

    /// <summary>Drops the pick (a rebuild of the library): <see cref="Selected"/> hears null when something was picked.</summary>
    public void ClearSelection()
    {
        if (_selected is not null)
        {
            Select(null);
        }
    }

    private void Select(LibraryEntry? entry)
    {
        _selected = entry;
        foreach (var view in CardViews.Concat(ExtraViews))
        {
            view.Classes.Set("sel", ReferenceEquals(view.Card.Entry, entry));
        }

        Selected?.Invoke(entry);
    }

    private void RefreshCards()
    {
        var pinned = PinnedOf?.Invoke(_games) ?? [];
        var shelvesOrNull = ShelvesOf?.Invoke(_games);
        var shelves = shelvesOrNull ?? [];
        _newShelf.IsVisible = shelvesOrNull is not null;
        foreach (var old in CardViews.Concat(ExtraViews))
        {
            old.ReleasePictures();
        }

        _cards.SetItems([]);
        _pinnedCards.SetItems([]);
        _recentCards.SetItems([]);
        _hackCards.SetItems([]);
        var misses = new List<LibraryEntry>();
        string? Accent(LibraryEntry entry)
        {
            // V200-4: never decode a cover on the UI thread for its accent; a miss is sampled off-thread and given to the card after
            if (CoverAccent.TryCached(_libraryRoot, entry, out var hex))
            {
                return hex;
            }

            misses.Add(entry);
            return null;
        }

        _shelfRowsPanel.Children.Clear();
        _shelfRows.Clear();
        var group = GroupRevisions?.Invoke() == true;
        var recent = LibraryCards.LastPlayedLookup(_libraryRoot);
        var now = DateTimeOffset.Now;
        List<Control> ShelfViews(IReadOnlyList<LibraryEntry> games, string prefix, bool pinnedRow)
        {
            var cards = LibraryCards.Build(games, TvConsole.All, LibrarySort.RecentlyPlayed, now, entry => LibraryCards.SavedAtOf(_libraryRoot, entry), recent, Accent);
            var at = 0;
            var built = new List<Control>(cards.Count);
            foreach (var card in cards)
            {
                var view = NewView(card, at++, pinnedRow || pinned.Contains(card.Entry));
                view.Name = prefix + (at - 1);
                view.Click += (_, _) => ClickEntry(card.Entry);
                built.Add(view);
            }

            return built;
        }

        // Recent: the games played, newest first (one row); Pinned; Hacks; then the player's own shelves.
        // V200-19 LF A3: a save written before Tallgrass counts as played, as for the Continue hero and the "Recently played" sort.
        var played = _games.Where(g => recent(g) is not null || LibraryCards.SavedAtOf(_libraryRoot, g) is not null).ToList();
        _shelfRowsPanel.Children.Add(_recentHeader);
        _shelfRowsPanel.Children.Add(_recentCards);
        if (played.Count >= 2)
        {
            _recentCards.SetItems(ShelfViews(played, "RecentCard", false));
        }

        _shelfRowsPanel.Children.Add(_pinnedHeader);
        _shelfRowsPanel.Children.Add(_pinnedCards);
        if (pinned.Count > 0)
        {
            _pinnedCards.SetItems(ShelfViews(pinned, "PinnedCard", true));
        }

        var hacks = _games.Where(g => g.IsHack).ToList();
        _shelfRowsPanel.Children.Add(_hackHeader);
        _shelfRowsPanel.Children.Add(_hackCards);
        if (hacks.Count > 0)
        {
            _hackCards.SetItems(ShelfViews(hacks, "HackCard", false));
        }

        foreach (var resolved in shelves)
        {
            var row = BuildShelfRow(resolved, recent, Accent);
            _shelfRows.Add(row);
            _shelfRowsPanel.Children.Add(row.Header);
            _shelfRowsPanel.Children.Add(row.Body);
        }

        FitShelfVisibility();

        StartupTrace.Mark("build");
        var cards = LibraryCards.Build(_games, _pill, _sort, DateTimeOffset.Now, entry => LibraryCards.SavedAtOf(_libraryRoot, entry),
            _sort == LibrarySort.RecentlyPlayed || group ? recent : null, Accent, group);
        StartupTrace.Mark("built");
        var index = 0;
        var views = new List<Control>(cards.Count);
        foreach (var card in cards)
        {
            var at = index++;
            var view = NewView(card, at, pinned.Contains(card.Entry));
            view.Click += (_, _) => Click(at);
            views.Add(view);
        }

        _cards.SetItems(views);
        StartupTrace.Mark("views");
        if (_selected is not null && !cards.Any(c => ReferenceEquals(c.Entry, _selected)))
        {
            Select(null);
        }

        SampleAccents(misses);
    }

    // V200-25b S6: a lambda, so each call asks the UI dispatcher of that moment. A method group bound the dispatcher that existed when
    // this static constructor ran: in the tests a pure Neighbour test on a pool thread could run it first, and that stale dispatcher
    // then said false on the UI thread and true on its own pool thread (CoverCardViewTests' accent count flaked).
    static CoverGridView() => CoverAccent.IsUiThread ??= static () => Avalonia.Threading.Dispatcher.UIThread.CheckAccess();

    private int _accentRound;

    /// <summary>V200-4: samples the accents the cards could not have yet on a pool thread, then gives each card its own (no rebuild, so
    /// focus, scroll and pictures stay). Only a hack or an unknown title with a cover picture ever needs this.</summary>
    private void SampleAccents(List<LibraryEntry> misses)
    {
        var round = ++_accentRound;
        if (misses.Count == 0)
        {
            return;
        }

        var root = _libraryRoot;
        var todo = misses.Distinct().ToList();
        AccentsSampling = Task.Run(() => todo.Select(e => (Entry: e, Hex: CoverAccent.For(root, e))).Where(x => x.Hex is { Length: > 0 }).ToList())
            .ContinueWith(t =>
            {
                if (t.IsCompletedSuccessfully && t.Result.Count > 0)
                {
                    Avalonia.Threading.Dispatcher.UIThread.Post(() =>
                    {
                        if (round != _accentRound)
                        {
                            return;
                        }

                        var found = t.Result.ToDictionary(x => x.Entry, x => x.Hex!);
                        foreach (var view in CardViews.Concat(ExtraViews))
                        {
                            if (found.TryGetValue(view.Card.Entry, out var hex) && !GameAccent.Known(view.Card.Entry.Title))
                            {
                                view.UseAccent(hex);
                            }
                        }
                    });
                }
            }, TaskScheduler.Default);
    }

    /// <summary>The running accent sampling, for tests.</summary>
    internal Task AccentsSampling { get; private set; } = Task.CompletedTask;

    /// <summary>One own shelf: a header (name, count, Edit) and its cards, or one plain line when it has no games yet.</summary>
    /// <summary>A ghost button's own horizontal padding: pulling it out by this much puts its label, not its box, on the grid edge.</summary>
    private const double GhostButtonInset = 20;

    private const double SmallGhostInset = 12; // the "sm" button's side padding

    private (OwnShelf Shelf, Control Header, Control Body, CoverTilePanel? Cards) BuildShelfRow(ResolvedShelf resolved, Func<LibraryEntry, DateTimeOffset?>? recent,
        Func<LibraryEntry, string?> accent)
    {
        var shelf = resolved.Shelf;
        var title = Ui.Text(shelf.Name, "h2");
        title.VerticalAlignment = VerticalAlignment.Center;
        var count = Ui.Muted(resolved.Games.Count == 1 ? "1 game" : resolved.Games.Count + " games");
        count.VerticalAlignment = VerticalAlignment.Center;
        count.Margin = new Thickness(12, 0, 0, 0);
        var edit = new Button { Content = "Edit", Name = "EditShelf" + shelf.Id, Margin = new Thickness(0, 0, -GhostButtonInset, 0) }; // the label lines up with the grid edge
        edit.Classes.Add("ghost");
        AutomationProperties.SetName(edit, "Edit shelf " + shelf.Name);
        edit.Click += (_, _) => EditShelfRequested?.Invoke(shelf);
        var header = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), Name = "ShelfHeader" + shelf.Id };
        header.Children.Add(title);
        Grid.SetColumn(count, 1);
        header.Children.Add(count);
        Grid.SetColumn(edit, 2);
        header.Children.Add(edit);
        if (resolved.Games.Count == 0)
        {
            var note = Ui.Hint(shelf.Kind == ShelfKind.Manual ? "Nothing here yet. Right-click a game and choose Add to shelf." : "No game matches this shelf's filter.");
            note.Name = "ShelfEmpty" + shelf.Id;
            return (shelf, header, note, null);
        }

        var panel = new CoverTilePanel { Name = "ShelfCards" + shelf.Id };
        var cards = LibraryCards.Build(resolved.Games, TvConsole.All, LibrarySort.RecentlyPlayed, DateTimeOffset.Now,
            entry => LibraryCards.SavedAtOf(_libraryRoot, entry), recent, accent);
        var at = 0;
        var views = new List<Control>();
        foreach (var card in cards)
        {
            var view = NewView(card, at++, false);
            view.Name = "ShelfCard" + shelf.Id + "_" + (at - 1);
            view.Click += (_, _) => ClickEntry(card.Entry);
            views.Add(view);
        }

        panel.SetItems(views);

        return (shelf, header, panel, panel);
    }

    private CoverCardView NewView(LibraryCard card, int at, bool pinned)
    {
        var view = new CoverCardView(_libraryRoot, card, at, pinned);
        view.Classes.Set("sel", ReferenceEquals(card.Entry, _selected));
        view.AskWhenShown(ReadinessOf, CardMenu); // V200-4: asked when the card's face is built, not for every card up front
        return view;
    }

    private void ClickEntry(LibraryEntry entry)
    {
        if (ReferenceEquals(entry, _selected))
        {
            Activated?.Invoke(entry);
            return;
        }

        Select(entry);
    }
}

/// <summary>Pure geometry navigation between cover cards — lives outside <see cref="CoverGridView"/> so calling it from
/// non-UI tests never triggers <see cref="StackPanel"/>/<see cref="AvaloniaObject"/> static initialization on a pool thread.</summary>
internal static class CoverGridNavigation
{
    /// <summary>The card the arrow key moves to from card <paramref name="index"/>, or -1 to stay (the edge of the grid).
    /// Cards are in reading order; Up and Down pick the closest card by x in the nearest row above or below.</summary>
    internal static int Neighbour(IReadOnlyList<Rect> cards, int index, Key key)
    {
        switch (key)
        {
            case Key.Left:
                return index > 0 ? index - 1 : -1;
            case Key.Right:
                return index < cards.Count - 1 ? index + 1 : -1;
        }

        var here = cards[index];
        var down = key == Key.Down;
        var rowY = double.NaN;
        var best = -1;
        for (var i = 0; i < cards.Count; i++)
        {
            var dy = cards[i].Y - here.Y;
            if (down ? dy <= 1 : dy >= -1)
            {
                continue;
            }

            // the nearest row in that direction: smallest |dy|, then the card with the closest x inside it
            if (double.IsNaN(rowY) || Math.Abs(dy) < Math.Abs(rowY - here.Y) - 1)
            {
                rowY = cards[i].Y;
                best = i;
            }
            else if (Math.Abs(cards[i].Y - rowY) <= 1 && Math.Abs(cards[i].X - here.X) < Math.Abs(cards[best].X - here.X))
            {
                best = i;
            }
        }

        return best;
    }
}
