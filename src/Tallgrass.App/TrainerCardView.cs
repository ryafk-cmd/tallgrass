using Avalonia.Controls;
using Avalonia.VisualTree;
using Tallgrass.Core;

namespace Tallgrass.App;

/// <summary>Task V111-3: the Trainer card and Hall of Fame page. A picker of the library's games and, for the chosen one, its card and its
/// wall. It only reads saves (<see cref="TrainerCardReader.ReadLibrary"/>), off the UI thread; the words come from <see cref="TrainerCardPage"/>.</summary>
internal sealed class TrainerCardView : FlowColumnsPanel
{
    private List<(GameTrainerCard Game, DateTimeOffset? FirstSeen)> _games = [];
    private readonly ComboBox _picker = new() { MinWidth = 280, [Avalonia.Automation.AutomationProperties.NameProperty] = "Game" };
    private readonly FlowColumnsPanel _body = new() { Spacing = 8, TwoColumnMin = FormTwoColumnMin, FlowPageCards = true };
    private IReadOnlyList<string> _cardLines = [];
    private IReadOnlyList<string> _wallLines = [];

    public TrainerCardView(string libraryRoot, IReadOnlyList<LibraryEntry> games)
    {
        Spacing = 8;
        TwoColumnMin = FormTwoColumnMin;
        FlowPageCards = true;
        Children.Add(Ui.PageHeader("Trainer card",
            "Each game's trainer card and Hall of Fame, read from its save. Nothing here changes a save."));
        var loading = Ui.Loading("Loading...");
        Children.Add(loading);
        Ready = LoadAsync(libraryRoot, games, loading);
    }

    /// <summary>Completes (on the UI thread) once the page shows its cards or the reason it cannot.</summary>
    internal Task Ready { get; }

    private async Task LoadAsync(string libraryRoot, IReadOnlyList<LibraryEntry> games, TextBlock loading)
    {
        try
        {
            _games = await Task.Run(() => TrainerCardReader.ReadLibrary(libraryRoot, games)
                .Select(g => (Game: g, FirstSeen: SafeFirstSeen(libraryRoot, g))).ToList());
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CorruptManifestException or InvalidDataException or NewerSchemaException)
        {
            AppDiagnostics.Log.Error("the trainer cards could not be read", ex);
            Children.Remove(loading);
            Children.Add(Ui.Error("The trainer cards could not be read. Your saves and games are untouched; leave this page and open it again, and use Copy diagnostics in Settings if it repeats."));
            return;
        }

        Children.Remove(loading);
        if (_games.Count == 0)
        {
            Children.Add(Ui.EmptyCard("IdentificationCard", "No games yet", "Add a game on Home, play it and save, then come back.", "Go to Home", AppPage.Home));
            return;
        }

        _picker.ItemsSource = _games.Select(g => TrainerCardPage.GameLabel(g.Game)).ToList();
        var first = _games.ToList().FindIndex(g => g.Game.Card is not null);
        Children.Add(Ui.PageSection("Game", _picker));
        Children.Add(_body);
        _picker.SelectionChanged += (_, _) => Show();
        _picker.SelectedIndex = Math.Max(first, 0);
        Show();
    }

    private static DateTimeOffset? SafeFirstSeen(string libraryRoot, GameTrainerCard g)
    {
        if (g.Card?.HallOfFame is not { Entered: true } hof || hof.Teams.All(t => t.Date is not null))
        {
            return null;
        }

        try
        {
            return TrainerCardReader.FirstSeenDate(libraryRoot, Path.Combine(libraryRoot, g.Entry.LibraryFileName));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CorruptManifestException or InvalidDataException or NewerSchemaException)
        {
            return null; // the date is a nicety; a damaged milestone file is the Journal's problem, not this page's
        }
    }

    // LF3-1b: the card's headline lines (name, money, play time, badges) become equal tiles; the rest are rows of one section.
    private static readonly string[] TilePrefixes = ["Trainer: ", "Money: ", "Play time: ", "Badges: "];

    private void Show()
    {
        _body.Children.Clear();
        _cardLines = [];
        _wallLines = [];
        if (_picker.SelectedIndex < 0 || _picker.SelectedIndex >= _games.Count)
        {
            return;
        }

        var (game, firstSeen) = _games[_picker.SelectedIndex];
        var model = TrainerCardPage.Build(game, firstSeen);
        if (model.Empty is { } empty)
        {
            _body.Children.Add(Ui.PageCard(Ui.EmptyRow("IdentificationCard", model.GameTitle + ": " + empty)));
            return;
        }

        _cardLines = model.CardLines;
        _wallLines = model.WallLines;
        var tiles = _cardLines.Where(l => TilePrefixes.Any(p => l.StartsWith(p, StringComparison.Ordinal)))
            .Select(l => l.Split(": ", 2)).Select(parts => Ui.StatTile(parts[1], parts[0])).ToArray();
        if (tiles.Length > 0)
        {
            // V163-3: StatRow's own margin (8 top, -12 right) as on every other page; a 0 margin left the row 12 px short of the
            // cards' right edge and only 8 px under the Game card, against 16 px between cards.
            _body.Children.Add(Ui.StatRow(tiles));
        }

        _body.Children.Add(Ui.PageSection(model.GameTitle,
            _cardLines.Where(l => !TilePrefixes.Any(p => l.StartsWith(p, StringComparison.Ordinal))).Select(l => (Control)Wrapped(Ui.Text(l))).ToArray()));
        _body.Children.Add(Ui.PageSection("Hall of Fame", _wallLines.Select(l => (Control)Wrapped(Ui.Text(l))).ToArray()));
    }

    private static TextBlock Wrapped(TextBlock block)
    {
        block.TextWrapping = Avalonia.Media.TextWrapping.Wrap;
        return block;
    }

    internal IReadOnlyList<string> GameNames => _picker.ItemsSource?.Cast<string>().ToList() ?? [];

    internal void PickGame(int index) => _picker.SelectedIndex = index;

    internal IReadOnlyList<string> CardLines => _cardLines;

    internal IReadOnlyList<string> WallLines => _wallLines;

    internal IReadOnlyList<string> AllTexts => this.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text ?? "").ToList();
}
