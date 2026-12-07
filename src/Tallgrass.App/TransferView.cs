using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.VisualTree;
using Tallgrass.Core;

namespace Tallgrass.App;

/// <summary>Task V112-4: the Transfer page. Pick Pal Park (Gen 3 to Gen 4) or Poke Transfer (Gen 4 to Gen 5), the game to take a Pokemon from,
/// the Pokemon, and the game that receives it. The dry run from <see cref="GameTransfer.Plan"/> shows inline (or the reason it is refused) before
/// anything is written; Move asks once more, then <see cref="GameTransfer.Run"/> backs both saves up, moves it and reads both saves back.
/// Never while a game is open; a refused move changes nothing.</summary>
internal sealed class TransferView : FlowColumnsPanel
{
    private static readonly GameTransferKind[] Kinds = [GameTransferKind.PalPark, GameTransferKind.PokeTransfer];

    private readonly string _libraryRoot;
    private readonly IReadOnlyList<LibraryEntry> _entries;
    private readonly Func<bool>? _gameRunning;
    private readonly Func<byte[], PKHeX.Core.SaveFile?>? _loadSave;
    private readonly Action<string> _log;

    private readonly ComboBox _kind = new()
    {
        ItemsSource = Kinds.Select(k => $"{GameTransfer.Name(k)} (Gen {GameTransfer.FromGeneration(k)} to Gen {GameTransfer.ToGeneration(k)})").ToList(),
        MinWidth = 260,
        [AutomationProperties.NameProperty] = "Transfer kind",
    };

    private readonly ComboBox _fromGame = new() { MinWidth = 260, PlaceholderText = "Take a Pokémon from", [AutomationProperties.NameProperty] = "From game" };
    private readonly ListBox _pokemon = new() { MaxHeight = 260, [AutomationProperties.NameProperty] = "Pokémon to move" };
    private readonly ComboBox _toGame = new() { MinWidth = 260, PlaceholderText = "Move it into", [AutomationProperties.NameProperty] = "To game" };
    private readonly TextBlock _intro = Ui.Hint("");
    private readonly TextBlock _empty = Ui.EmptyState("");
    private readonly StackPanel _report = new() { Spacing = 4 };
    private readonly Button _move = new() { Content = "Move", IsEnabled = false };
    private readonly StackPanel _confirmRow = new() { Spacing = 8, IsVisible = false };
    private readonly TextBlock _confirmText = Ui.Text("");
    private readonly Button _confirm = new() { Content = "Yes, move it" };
    private readonly Button _cancel = new() { Content = "Cancel" };
    private readonly TextBlock _status = Ui.Text("");

    private List<LibraryEntry> _fromGames = [];
    private List<LibraryEntry> _toGames = [];
    private List<(int Box, int Slot, string Label)> _slots = [];
    private GameTransferPlan? _plan;

    public TransferView(string libraryRoot, IReadOnlyList<LibraryEntry> entries, Func<bool>? gameRunning = null,
        Func<byte[], PKHeX.Core.SaveFile?>? loadSave = null, Action<string>? log = null)
    {
        _libraryRoot = libraryRoot;
        _entries = entries;
        _gameRunning = gameRunning;
        _loadSave = loadSave;
        _log = log ?? (_ => { });

        Spacing = 8;
        TwoColumnMin = FormTwoColumnMin;
        FlowPageCards = true;
        Children.Add(Ui.PageHeader("Transfer",
            "Pal Park and Poke Transfer: move one Pokémon at a time from an older game's save into a newer one, the way the games do it. "
            + "You see exactly what will happen first, both saves are backed up before anything changes, and each is read back afterwards. "
            + "Close the games first. Nothing here goes toward Pokémon Home."));
        // V115-G2: two cards on one page width. The Pokemon list only shows once there is something to list (no empty bar).
        // LF3-1b: both are PageSections (h3 plus rows at the shared 8 px rhythm).
        Children.Add(Ui.PageSection("What to move",
            Ui.FormRow("Kind", _kind),
            _intro,
            _empty,
            Ui.FormRow("From", _fromGame),
            _pokemon,
            Ui.FormRow("Into", _toGame)));

        _confirmRow.Children.Add(_confirmText);
        var buttons = new StackPanel { Orientation = Avalonia.Layout.Orientation.Horizontal, Spacing = 8 };
        buttons.Children.Add(_confirm);
        buttons.Children.Add(_cancel);
        _confirmRow.Children.Add(buttons);
        Children.Add(Ui.PageSection("What will happen", _report, _move, _confirmRow, _status));

        _kind.SelectionChanged += (_, _) => LoadKind();
        _fromGame.SelectionChanged += (_, _) => LoadPokemon();
        _pokemon.SelectionChanged += (_, _) => Refresh();
        _toGame.SelectionChanged += (_, _) => OnToChanged();
        _move.Click += (_, _) => AskToConfirm();
        _confirm.Click += (_, _) => Confirm();
        _cancel.Click += (_, _) => Cancel();

        _kind.SelectedIndex = 0;
    }

    private GameTransferKind Kind => Kinds[Math.Max(0, _kind.SelectedIndex)];

    private string RomPath(LibraryEntry game) => Path.Combine(_libraryRoot, game.LibraryFileName);

    private bool HasSave(LibraryEntry game) => File.Exists(LibrarySavePaths.BatterySavePath(RomPath(game)));

    private LibraryEntry? From => _fromGame.SelectedIndex >= 0 && _fromGame.SelectedIndex < _fromGames.Count ? _fromGames[_fromGame.SelectedIndex] : null;

    private LibraryEntry? To => _toGame.SelectedIndex >= 0 && _toGame.SelectedIndex < _toGames.Count ? _toGames[_toGame.SelectedIndex] : null;

    private (int Box, int Slot, string Label)? Chosen =>
        _pokemon.SelectedIndex >= 0 && _pokemon.SelectedIndex < _slots.Count ? _slots[_pokemon.SelectedIndex] : null;

    private List<LibraryEntry> GamesOf(int generation) =>
        [.. _entries.Where(e => e.Generation == generation && HasSave(e)).OrderBy(e => e.Title, StringComparer.OrdinalIgnoreCase)];

    private void LoadKind()
    {
        var kind = Kind;
        var name = GameTransfer.Name(kind);
        _intro.Text = kind == GameTransferKind.PalPark
            ? "Pal Park: a Gen 3 game (Ruby, Sapphire, Emerald, FireRed, LeafGreen) into a Gen 4 game (Diamond, Pearl, Platinum, HeartGold, SoulSilver)."
            : "Poke Transfer: a Gen 4 game into a Gen 5 game (Black, White, Black 2, White 2). Held items stay behind.";
        _fromGames = GamesOf(GameTransfer.FromGeneration(kind));
        _toGames = GamesOf(GameTransfer.ToGeneration(kind));
        _fromGame.ItemsSource = _fromGames.Select(g => g.Title).ToList();
        _toGame.ItemsSource = _toGames.Select(g => g.Title).ToList();
        _empty.Text = _fromGames.Count == 0
            ? $"No Gen {GameTransfer.FromGeneration(kind)} game with a save yet, so {name} has nothing to move. Play one and save in it, then come back."
            : _toGames.Count == 0
                ? $"No Gen {GameTransfer.ToGeneration(kind)} game with a save yet, so {name} has nowhere to put a Pokémon. Play one and save in it, then come back."
                : "";
        _empty.IsVisible = _empty.Text.Length > 0;
        _status.Text = "";
        _fromGame.SelectedIndex = _fromGames.Count > 0 ? 0 : -1;
        _toGame.SelectedIndex = _toGames.Count > 0 ? 0 : -1;
        LoadPokemon();
    }

    private bool _unreadable;

    private void LoadPokemon()
    {
        _slots = [];
        var picked = From;
        var view = picked is { } game ? VaultService.ReadSave(RomPath(game), _loadSave) : null;
        if (view is not null)
        {
            for (var i = 0; i < view.Party.Count; i++)
            {
                if (!view.Party[i].Empty)
                {
                    _slots.Add((VaultService.Party, i, $"Party {i + 1}: {view.Party[i].Label}"));
                }
            }

            for (var b = 0; b < view.Boxes.Count; b++)
            {
                for (var s = 0; s < view.Boxes[b].Count; s++)
                {
                    if (!view.Boxes[b][s].Empty)
                    {
                        _slots.Add((b, s, $"Box {b + 1}, slot {s + 1}: {view.Boxes[b][s].Label}"));
                    }
                }
            }
        }

        _unreadable = picked is not null && view is null;
        ShowPokemon();
        _status.Text = "";
        Refresh();
    }

    // Marks what the chosen route cannot take (Eggs, species or moves it refuses) so the list says so before a pick (v1.12 L4).
    private void ShowPokemon()
    {
        var blocked = From is { } from && To is { } to
            ? GameTransfer.Unmovable(Kind, RomPath(from), RomPath(to), _loadSave)
            : [];
        _pokemon.IsVisible = _slots.Count > 0;
        _pokemon.ItemsSource = _slots.Select(s => blocked.Contains((s.Box, s.Slot)) ? $"{s.Label} (cannot move)" : s.Label).ToList();
    }

    private void OnToChanged()
    {
        var keep = _pokemon.SelectedIndex;
        ShowPokemon();
        _pokemon.SelectedIndex = keep < _slots.Count ? keep : -1;
        Refresh();
    }

    private void Refresh()
    {
        Cancel(clearStatus: false);
        _plan = null;
        _report.Children.Clear();
        if (From is not { } from)
        {
            _report.Children.Add(Ui.EmptyState("Pick a game to take a Pokémon from."));
            _move.IsEnabled = false;
            return;
        }

        if (Chosen is not { } chosen)
        {
            _report.Children.Add(Ui.EmptyState(_unreadable ? $"Tallgrass cannot read the save of {from.Title}, so there is nothing to move."
                : _slots.Count == 0 ? $"{from.Title} has no Pokémon to move." : "Pick the Pokémon to move."));
            _move.IsEnabled = false;
            return;
        }

        if (To is not { } to)
        {
            _report.Children.Add(Ui.EmptyState("Pick the game it should go into."));
            _move.IsEnabled = false;
            return;
        }

        _plan = GameTransfer.Plan(Kind, RomPath(from), chosen.Box, chosen.Slot, RomPath(to), null, null, _loadSave, _gameRunning, _entries);
        if (_plan.Ok)
        {
            foreach (var line in _plan.Lines)
            {
                _report.Children.Add(Ui.Text(line));
            }
        }
        else
        {
            _report.Children.Add(Ui.Text($"Not possible: {_plan.Refusal}"));
        }

        _move.IsEnabled = _plan.Ok;
    }

    private void AskToConfirm()
    {
        if (_plan is not { Ok: true } plan || From is not { } from || To is not { } to)
        {
            return;
        }

        _confirmText.Text = $"Move {plan.Species} Lv{plan.Level} from {plan.FromGame} to {plan.ToGame} by {plan.Name}? "
            + $"{plan.FromGame} will no longer have it. Backups of both saves go to {Path.GetFileName(LibrarySavePaths.HistoryFolder(RomPath(from)))} "
            + $"and {Path.GetFileName(LibrarySavePaths.HistoryFolder(RomPath(to)))} (your save history) before anything changes.";
        _confirmRow.IsVisible = true;
        _move.IsEnabled = false;
        _status.Text = "";
        _cancel.Focus();
    }

    private void Cancel(bool clearStatus = true)
    {
        _confirmRow.IsVisible = false;
        if (clearStatus)
        {
            _status.Text = "";
            _move.IsEnabled = _plan is { Ok: true };
        }
    }

    internal void Confirm()
    {
        if (!_confirmRow.IsVisible || Chosen is not { } chosen || From is not { } from || To is not { } to)
        {
            return;
        }

        _confirmRow.IsVisible = false;
        GameTransferResult result;
        try
        {
            result = GameTransfer.Run(Kind, _libraryRoot, RomPath(from), chosen.Box, chosen.Slot, RomPath(to), null, null, DateTimeOffset.Now, _loadSave, _log, _gameRunning);
        }
        catch (Exception ex)
        {
            AppDiagnostics.Log.Error($"{GameTransfer.Name(Kind)} stopped between {from.Title} and {to.Title}", ex);
            LoadPokemon();
            _status.Text = "The move stopped. Check both games' saves before trying again; Tallgrass puts a save back when it cannot finish writing it. "
                + "Use Copy diagnostics in Settings if it repeats.";
            _pokemon.Focus();
            return;
        }

        var backup = result.Backup is { } b ? $" Save backup: {Path.GetFileName(b)}." : "";
        LoadPokemon();
        _status.Text = result.Ok && result.Verified
            ? $"{result.Plan.Species} went from {result.Plan.FromGame} to {result.Plan.ToGame} by {result.Plan.Name}. "
                + $"Both saves were backed up first (your save history; target backup {Path.GetFileName(result.Backup)}) and read back: they match."
            : result.Ok
                ? result.Message + backup
                : result.Message + backup + " Your save history holds a backup of both games; restore from there if something looks wrong. "
                    + "A Pokémon that left a game but did not arrive is safe in the Vault.";
        _pokemon.Focus();
    }

    internal IReadOnlyList<string> KindNames => _kind.ItemsSource?.Cast<string>().ToList() ?? [];

    internal IReadOnlyList<string> FromTitles => _fromGame.ItemsSource?.Cast<string>().ToList() ?? [];

    internal IReadOnlyList<string> ToTitles => _toGame.ItemsSource?.Cast<string>().ToList() ?? [];

    internal IReadOnlyList<string> PokemonLines => _pokemon.ItemsSource?.Cast<string>().ToList() ?? [];

    internal string ReportText => string.Join("\n", _report.Children.OfType<TextBlock>().Select(t => t.Text ?? ""));

    internal string EmptyText => _empty.IsVisible ? _empty.Text ?? "" : "";

    internal string ConfirmText => _confirmRow.IsVisible ? _confirmText.Text ?? "" : "";

    internal string StatusText => _status.Text ?? "";

    internal bool CanMove => _move.IsEnabled;

    internal bool Confirming => _confirmRow.IsVisible;

    internal void SetKind(int index) => _kind.SelectedIndex = index;

    /// <summary>V200-14 step 2.3: whether a game can take part in a transfer at all (Gen 3 to 5), so its page offers the action.</summary>
    internal static bool Handles(LibraryEntry game) =>
        Kinds.Any(k => GameTransfer.FromGeneration(k) == game.Generation || GameTransfer.ToGeneration(k) == game.Generation);

    /// <summary>V200-14 step 2.3: opened from a game's page, the page starts on that game: the kind it moves out of (else into), with
    /// the game picked on that side. A game without a save is not in the lists, so nothing is picked for it.</summary>
    internal void PresetGame(LibraryEntry game)
    {
        var from = Array.FindIndex(Kinds, k => GameTransfer.FromGeneration(k) == game.Generation);
        var kind = from >= 0 ? from : Array.FindIndex(Kinds, k => GameTransfer.ToGeneration(k) == game.Generation);
        if (kind < 0)
        {
            return;
        }

        _kind.SelectedIndex = kind;
        var list = from >= 0 ? _fromGames : _toGames;
        var index = list.FindIndex(g => g.LibraryFileName == game.LibraryFileName);
        if (index >= 0)
        {
            (from >= 0 ? _fromGame : _toGame).SelectedIndex = index;
        }
    }

    /// <summary>The games picked on each side (empty when none).</summary>
    internal string FromTitle => From?.Title ?? "";

    internal string ToTitle => _toGame.SelectedIndex >= 0 && _toGame.SelectedIndex < _toGames.Count ? _toGames[_toGame.SelectedIndex].Title : "";

    internal void SelectFrom(int index) => _fromGame.SelectedIndex = index;

    internal void SelectTo(int index) => _toGame.SelectedIndex = index;

    internal void SelectPokemon(int index) => _pokemon.SelectedIndex = index;

    internal void AskMove() => AskToConfirm();

    internal void CancelMove() => Cancel();

    internal IReadOnlyList<string> AllTexts => this.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text ?? "").ToList();

    internal IReadOnlyList<Control> Focusables =>
        [.. this.GetVisualDescendants().OfType<Control>().Where(c => c is Button or ComboBox or ListBox)];
}
