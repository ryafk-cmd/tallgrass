using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.VisualTree;
using Tallgrass.Core;

namespace Tallgrass.App;

/// <summary>Task V111-7: the Event gallery page. Pick a generation to see the Mystery Gift events PKHeX.Core ships, pick one of your DS
/// games (3DS saves are not reachable yet) and a card; the reason a card cannot go in shows inline before anything is written. Add puts it into the save's own gift
/// slots through <see cref="EventGallery.Add"/> (backup first, read back, original restored on failure) and never while the game is open.</summary>
internal sealed class EventGalleryView : FlowColumnsPanel
{
    private const int MaxListed = 200;

    private readonly string _libraryRoot;
    private readonly IReadOnlyList<LibraryEntry> _games;
    private readonly Func<bool>? _gameRunning;
    private readonly Func<byte[], PKHeX.Core.SaveFile?>? _loadSave;
    private readonly Action<string> _log;

    private readonly ComboBox _generation = new() { ItemsSource = Enumerable.Range(EventGallery.FirstGeneration, EventGallery.LastGeneration).Select(g => "Gen " + g).ToList(), MinWidth = 120, [AutomationProperties.NameProperty] = "Generation" };
    private readonly TextBlock _note = Ui.Hint("");
    private readonly TextBox _filter = new() { PlaceholderText = "Filter by Pokémon or event", MinWidth = 280, [AutomationProperties.NameProperty] = "Filter the events" };
    private readonly ListBox _cardList = new() { MaxHeight = 280, [AutomationProperties.NameProperty] = "Events" };
    private readonly TextBlock _count = Ui.Hint("");
    private readonly ComboBox _gamePicker = new() { MinWidth = 260, PlaceholderText = "Your game", [AutomationProperties.NameProperty] = "Game" };
    private readonly TextBlock _reason = Ui.Text("");
    private readonly TextBlock _status = Ui.Text("");
    private readonly Button _add = new() { Content = "Add to my save" };
    // V148-2: which events the picked save already received (Comfort, event-received; off in Classic, then nothing is read).
    private readonly bool _received;
    private readonly TextBlock _summary = Ui.Hint("");
    private EventReceipts? _receipts;
    private List<EventCard> _shown = [];
    private IReadOnlyList<EventCard> _cards = [];

    public EventGalleryView(string libraryRoot, IReadOnlyList<LibraryEntry> games, Func<bool>? gameRunning = null, Func<byte[], PKHeX.Core.SaveFile?>? loadSave = null,
        Action<string>? log = null, bool received = false)
    {
        _libraryRoot = libraryRoot;
        _gameRunning = gameRunning;
        _loadSave = loadSave;
        _log = log ?? (_ => { });
        _received = received;
        _summary.IsVisible = received;
        _games = [.. games
            .Where(g => g.System is GameSystem.NintendoDS && File.Exists(SavePath(g)))
            .OrderBy(g => g.Title, StringComparer.OrdinalIgnoreCase)];

        Spacing = 8;
        TwoColumnMin = FormTwoColumnMin;
        FlowPageCards = true;
        Children.Add(Ui.PageHeader("Event gallery",
            "The official Mystery Gift events that come with Tallgrass, nothing downloaded. Pick a game and an event and it goes into the game's own gift slots; "
            + "you then receive it from the game's Mystery Gift menu. Every add backs the save up first. Close the game before adding.", experimental: true));
        _gamePicker.ItemsSource = _games.Select(g => g.Title).ToList();

        // V150-5: the list's scrollbar auto-hides to the same thin bar as the page's (V115-G2 kept the stock 20 px bar with arrows always on).
        // V148-2: a long event line (longer with its "Received ·" mark) and the reason and status lines wrap instead of clipping at the card edge.
        _cardList.ItemTemplate = new Avalonia.Controls.Templates.FuncDataTemplate<string>((line, _) => new TextBlock { Text = line, TextWrapping = TextWrapping.Wrap });
        _reason.TextWrapping = TextWrapping.Wrap;
        _status.TextWrapping = TextWrapping.Wrap;
        // LF3-1b: both are PageSections (h3 plus rows at the shared 8 px rhythm). V148-5: the three pickers share one row, labels
        // above, so the Events list starts above the fold at 1100x800 (three label-left rows took 300 px).
        var choose = new List<Control>();
        var fields = new List<Control>();
        if (_games.Count == 0)
        {
            choose.Add(Ui.EmptyRow("Gift", "No Nintendo DS game with a save yet. Play one and save in it, then come back. You can still browse the events below."));
        }
        else
        {
            fields.Add(Ui.Field("Your game", _gamePicker, 280));
        }

        fields.Add(Ui.Field("Generation", _generation, 120));
        // V150-5: the Filter takes the rest of the row, so the row ends at the card edge.
        fields.Add(Ui.FillField("Filter", _filter, 280));
        choose.Add(Ui.FillFieldRow([.. fields]));
        choose.Add(_note);
        Children.Add(Ui.PageSection("Pick an event", [.. choose]));
        Children.Add(Ui.PageSection("Events", _summary, _cardList, _count, _reason, _add, _status));

        _generation.SelectionChanged += (_, _) => LoadGeneration();
        _filter.TextChanged += (_, _) => RefreshCards();
        _cardList.SelectionChanged += (_, _) => UpdateReason();
        _gamePicker.SelectionChanged += (_, _) => OnGameChanged();
        _add.Click += (_, _) => AddSelected();

        _generation.SelectedIndex = (_games.Count > 0 ? GenerationOf(_games[0]) : 5) - EventGallery.FirstGeneration;
        if (_games.Count > 0)
        {
            _gamePicker.SelectedIndex = 0;
        }
    }

    private string RomPath(LibraryEntry game) => Path.Combine(_libraryRoot, game.LibraryFileName);

    private string SavePath(LibraryEntry game) => LibrarySavePaths.BatterySavePath(RomPath(game));

    private static int GenerationOf(LibraryEntry game) => game.Generation is >= 4 and <= 7 ? game.Generation : game.System == GameSystem.Nintendo3DS ? 7 : 5;

    private LibraryEntry? CurrentGame => _gamePicker.SelectedIndex >= 0 && _gamePicker.SelectedIndex < _games.Count ? _games[_gamePicker.SelectedIndex] : null;

    private EventCard? CurrentCard => _cardList.SelectedIndex >= 0 && _cardList.SelectedIndex < _shown.Count ? _shown[_cardList.SelectedIndex] : null;

    private int SelectedGeneration => EventGallery.FirstGeneration + Math.Max(0, _generation.SelectedIndex);

    private void OnGameChanged()
    {
        ReadReceipts();
        if (CurrentGame is { } game && GenerationOf(game) != SelectedGeneration)
        {
            _generation.SelectedIndex = GenerationOf(game) - EventGallery.FirstGeneration; // reloads the list
            return;
        }

        RefreshCards();
    }

    private void ReadReceipts()
    {
        _receipts = null;
        if (!_received || CurrentGame is not { } game)
        {
            return;
        }

        try
        {
            _receipts = EventReceipts.Read(RomPath(game), _loadSave);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException)
        {
            AppDiagnostics.Log.Error($"the Mystery Gift record of {game.Title} could not be read", ex);
            _receipts = EventReceipts.Empty(0, "Tallgrass could not read this save's Mystery Gift record.");
        }
    }

    private EventMark MarkOf(EventCard card) => _receipts?.Mark(card) ?? EventMark.None;

    private string LineOf(EventCard card) => MarkOf(card) switch
    {
        EventMark.Received => "Received · " + card.Text,
        EventMark.InSlot => "In your save · " + card.Text,
        _ => card.Text,
    };

    private string SummaryText()
    {
        if (_receipts is not { } receipts || CurrentGame is not { } game)
        {
            return "Pick one of your games to see which of these events it already received.";
        }

        // One card id covers an event's language versions, so events are counted by id, not by listed line.
        var received = _cards.Where(c => receipts.Mark(c) == EventMark.Received).Select(c => c.CardId).Distinct().Count();
        var inSlot = _cards.Where(c => receipts.Mark(c) == EventMark.InSlot).Select(c => c.CardId).Distinct().Count();
        if (received == 0 && inSlot == 0 && receipts.Note is { } note)
        {
            return note;
        }

        if (receipts.Generation != SelectedGeneration)
        {
            return $"{game.Title} is a Gen {receipts.Generation} game: pick Gen {receipts.Generation} to see what it received.";
        }

        return received == 0 && inSlot == 0
            ? $"{game.Title} has received none of these events yet."
            : $"{game.Title} has received {received} of these events" + (inSlot > 0 ? $"; {inSlot} more {(inSlot == 1 ? "is" : "are")} in its gift slots." : ".");
    }

    private void LoadGeneration()
    {
        var generation = SelectedGeneration;
        _note.Text = EventGallery.Note(generation) ?? $"Gen {generation} events: pick one, then Add to my save.";
        _cards = EventGallery.List(generation);
        _status.Text = "";
        RefreshCards();
    }

    private void RefreshCards()
    {
        var words = (_filter.Text ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var matches = _cards.Where(c => words.All(w => c.Text.Contains(w, StringComparison.OrdinalIgnoreCase))).ToList();
        _shown = [.. matches.Take(MaxListed)];
        _cardList.ItemsSource = _shown.Select(LineOf).ToList();
        _summary.Text = _received ? SummaryText() : "";
        _count.Text = _cards.Count == 0
            ? "No events for this generation."
            : matches.Count == 0 ? "No event matches that filter."
            : matches.Count > MaxListed ? $"Showing the first {MaxListed} of {matches.Count}; type to narrow it down." : $"{matches.Count} events.";
        UpdateReason();
    }

    private void UpdateReason()
    {
        string? why = null;
        if (CurrentCard is { } card)
        {
            if (CurrentGame is not { } game)
            {
                why = "Pick one of your games to add this event to.";
            }
            else if (EventGallery.Note(card.Generation) is { } note)
            {
                why = note;
            }
            else
            {
                why = EventGallery.Check(card.Key, RomPath(game), _loadSave, _gameRunning);
            }
        }

        var mark = CurrentCard is { } picked ? MarkOf(picked) switch
        {
            EventMark.Received => $"Your save's own record says it already received event #{picked.CardId}. ",
            EventMark.InSlot => $"Event #{picked.CardId} is already in one of your save's gift slots. ",
            _ => "",
        } : "";
        _reason.Text = CurrentCard is null ? "Pick an event to see whether your game can take it." : mark + (why ?? "Ready: this event fits a free gift slot in your save.");
        _add.IsEnabled = CurrentCard is not null && why is null;
    }

    internal void AddSelected()
    {
        if (CurrentCard is not { } card || CurrentGame is not { } game)
        {
            return;
        }

        UpdateReason();
        if (!_add.IsEnabled)
        {
            _status.Text = _reason.Text;
            return;
        }

        VaultMoveResult result;
        try
        {
            result = EventGallery.Add(card.Key, RomPath(game), _loadSave, _log, _gameRunning);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException)
        {
            AppDiagnostics.Log.Error($"an event could not be added to {game.Title}", ex);
            _status.Text = "The event could not be added. Your save is untouched; use Copy diagnostics in Settings if it repeats.";
            return;
        }

        _status.Text = result.Ok ? $"Added to {game.Title}. {result.Message} Save backup: {Path.GetFileName(result.Backup ?? "")}" : result.Message;
        ReadReceipts();
        RefreshCards();
    }

    internal IReadOnlyList<string> CardLines => _cardList.ItemsSource?.Cast<string>().ToList() ?? [];

    internal IReadOnlyList<string> GameTitles => _gamePicker.ItemsSource?.Cast<string>().ToList() ?? [];

    internal string NoteText => _note.Text ?? "";

    internal string ReasonText => _reason.Text ?? "";

    internal string StatusText => _status.Text ?? "";

    internal bool CanAdd => _add.IsEnabled;

    internal string SummaryLine => _summary.IsVisible ? _summary.Text ?? "" : "";

    internal void SetGeneration(int generation) => _generation.SelectedIndex = generation - EventGallery.FirstGeneration;

    internal void SetFilter(string text)
    {
        _filter.Text = text;
        RefreshCards(); // TextChanged is raised later than a headless test reads
    }

    internal void SelectCard(int shownIndex) => _cardList.SelectedIndex = shownIndex;

    internal IReadOnlyList<string> AllTexts => this.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text ?? "").ToList();

    internal IReadOnlyList<Control> Focusables =>
        [.. this.GetVisualDescendants().OfType<Control>().Where(c => c is Button or TextBox or ComboBox or ListBox)];
}
