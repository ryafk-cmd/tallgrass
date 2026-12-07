using System.Globalization;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.LogicalTree;
using Avalonia.Media;
using PKHeX.Core;
using Tallgrass.Core;

namespace Tallgrass.App;

/// <summary>Task V148-4: Collection > Box tidy. Pick a Gen 3 to 5 save, an order and one box or all; the page shows the boxes that change,
/// now and after, from <see cref="BoxTidy.Preview"/> (writes nothing). "Tidy boxes" asks once, then <see cref="BoxTidy.Apply"/> backs the save
/// up, writes and reads it back; Undo puts the backup back while the save is still the tidied one. Reads and writes run off the UI thread.</summary>
internal sealed class BoxTidyView : StackPanel
{
    /// <summary>Before/after grids shown at most; a tidy of every box in a Black save can change 24 boxes.</summary>
    internal const int MaxBoxesShown = 4;

    private static readonly BoxTidyOrder[] Orders = [BoxTidyOrder.DexNumber, BoxTidyOrder.Name, BoxTidyOrder.Level];

    private readonly string _libraryRoot;
    private readonly IReadOnlyList<LibraryEntry> _games;
    private readonly Func<bool>? _gameRunning;
    private readonly Func<byte[], SaveFile?>? _loadSave;
    private readonly Action<string> _log;
    private readonly SpriteImages? _sprites;

    private readonly ComboBox _game = new() { PlaceholderText = "Your game", HorizontalAlignment = HorizontalAlignment.Stretch, [AutomationProperties.NameProperty] = "Game" };
    private readonly ComboBox _order = new() { HorizontalAlignment = HorizontalAlignment.Stretch, [AutomationProperties.NameProperty] = "Order" };
    private readonly ComboBox _box = new() { HorizontalAlignment = HorizontalAlignment.Stretch, [AutomationProperties.NameProperty] = "Boxes" };
    private readonly StackPanel _result = new() { Spacing = 8 };

    // The boxes that change sit under the Tidy section, so the stat tiles, the button and its question stay in the first screen.
    private readonly StackPanel _boxes = new() { Spacing = 8 };
    private readonly TextBlock _message = Ui.Text("");
    private readonly Button _tidy = new() { Content = "Tidy boxes", Name = "BoxTidyButton" };
    private readonly StackPanel _confirmRow = new() { Spacing = 8, IsVisible = false };
    private readonly TextBlock _confirmText = Ui.Text("");
    private readonly Button _confirm = new() { Content = "Yes, tidy", Name = "BoxTidyConfirm" };
    private readonly Button _cancel = new() { Content = "Cancel" };
    private readonly TextBlock _status = Ui.Text("");
    private readonly Button _undo = new() { Content = "Undo tidy", Name = "BoxTidyUndo", IsVisible = false };
    private readonly StackPanel _actionButtons = new() { Orientation = Orientation.Horizontal, Spacing = 8 };
    private readonly Border _actions;

    private BoxTidyPreview? _preview;
    private (LibraryEntry Game, string Backup, string Sha)? _done;
    private bool _busy;
    private bool _filling;
    private int _version;

    public BoxTidyView(string libraryRoot, IReadOnlyList<LibraryEntry> games, Func<bool>? gameRunning = null, Func<byte[], SaveFile?>? loadSave = null,
        Action<string>? log = null, SpriteImages? sprites = null)
    {
        _libraryRoot = libraryRoot;
        _gameRunning = gameRunning;
        _loadSave = loadSave;
        _log = log ?? (_ => { });
        _sprites = sprites;
        _games = [.. games
            .Where(g => g.System is GameSystem.GameBoyAdvance or GameSystem.NintendoDS && g.Generation is 0 or (>= 3 and <= 5) && File.Exists(SavePath(g)))
            .OrderBy(g => g.Title, StringComparer.OrdinalIgnoreCase)];

        Spacing = 8;
        Children.Add(Ui.PageHeader("Box tidy",
            "Sort a save's boxes by Pokédex number, name or level. You see the new order before anything is written, "
            + "the save is backed up first and Undo puts it back. Your party stays where it is."));

        _status.TextWrapping = TextWrapping.Wrap;
        _message.TextWrapping = TextWrapping.Wrap;
        _confirmText.TextWrapping = TextWrapping.Wrap;
        _status.IsVisible = false;
        _tidy.Classes.Add("primary");
        _confirm.Classes.Add("primary");
        _confirmRow.Children.Add(_confirmText);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        buttons.Children.Add(_confirm);
        buttons.Children.Add(_cancel);
        _confirmRow.Children.Add(buttons);
        _actionButtons.Children.Add(_tidy);
        _actionButtons.Children.Add(_undo);
        _actions = Ui.PageSection("Tidy", _message, _actionButtons, _confirmRow, _status);
        _actions.IsVisible = false;

        if (_games.Count == 0)
        {
            Children.Add(Ui.EmptyState("SquaresFour", "No Gen 3 to 5 save yet",
                "Box tidy sorts the boxes of a Game Boy Advance or DS Pokémon save (Ruby to White 2). Play one and save in it, then come back."));
            Ready = Task.CompletedTask;
            return;
        }

        _game.ItemsSource = _games.Select(g => g.Title).ToList();
        _order.ItemsSource = Orders.Select(BoxTidy.OrderName).ToList();
        _box.ItemsSource = new List<string> { "All boxes" };
        Children.Add(Ui.PageSection("Pick a save",
            Ui.FieldRow(Ui.Field("Your game", _game, 280), Ui.Field("Order", _order, 200), Ui.Field("Boxes", _box, 200))));
        Children.Add(_result);
        Children.Add(_actions);
        Children.Add(_boxes);

        _filling = true;
        _game.SelectedIndex = 0;
        _order.SelectedIndex = 0;
        _box.SelectedIndex = 0;
        _filling = false;
        _game.SelectionChanged += (_, _) => OnGameChanged();
        _order.SelectionChanged += (_, _) => Refresh();
        _box.SelectionChanged += (_, _) => Refresh();
        _tidy.Click += (_, _) => AskTidy();
        _cancel.Click += (_, _) => ShowConfirm(false);
        _confirm.Click += (_, _) => Pending = TidyAsync();
        _undo.Click += (_, _) => Pending = UndoAsync();
        Refresh();
        Ready = Pending;
    }

    /// <summary>Completes once the first preview is shown (or the page says why there is none).</summary>
    internal Task Ready { get; }

    /// <summary>The preview, tidy or undo in flight (or the last one): tests await it.</summary>
    internal Task Pending { get; private set; } = Task.CompletedTask;

    /// <summary>Test seams.</summary>
    internal IReadOnlyList<string> Games => [.. _games.Select(g => g.Title)];

    internal IReadOnlyList<string> BoxChoices => _box.ItemsSource is IReadOnlyList<string> c ? c : [];

    internal BoxTidyPreview? Preview => _preview;

    internal string Message => _message.Text ?? "";

    internal string Status => _status.Text ?? "";

    internal string ConfirmText => _confirmRow.IsVisible ? _confirmText.Text ?? "" : "";

    internal bool CanTidy => _actions.IsVisible && _tidy.IsVisible && _tidy.IsEnabled;

    internal bool CanUndo => _undo.IsVisible && _undo.IsEnabled;

    /// <summary>V149-1: the Tidy section's buttons the player can see; one of them is primary, none while the question shows.</summary>
    internal IReadOnlyList<(string Text, bool Primary)> ActionButtons =>
        _actionButtons.IsVisible ? [.. new[] { _tidy, _undo }.Where(b => b.IsVisible).Select(b => (b.Content as string ?? "", b.Classes.Contains("primary")))] : [];

    internal int GridsShown => _boxes.GetLogicalDescendants().OfType<UniformGrid>().Count(g => g.Classes.Contains("boxgrid"));

    internal IReadOnlyList<string> ResultTexts => [.. _result.GetLogicalDescendants().Concat(_boxes.GetLogicalDescendants()).OfType<TextBlock>().Select(t => t.Text ?? "")];

    internal void Pick(int game, BoxTidyOrder order, int? box = null)
    {
        _filling = true;
        _game.SelectedIndex = game;
        _order.SelectedIndex = Array.IndexOf(Orders, order);
        _box.SelectedIndex = box is { } b ? b + 1 : 0;
        _filling = false;
        Refresh();
    }

    internal void PressTidy() => AskTidy();

    internal void PressConfirm() => Pending = TidyAsync();

    internal void PressUndo() => Pending = UndoAsync();

    private string RomPath(LibraryEntry game) => Path.Combine(_libraryRoot, game.LibraryFileName);

    private string SavePath(LibraryEntry game) => LibrarySavePaths.BatterySavePath(RomPath(game));

    private LibraryEntry? CurrentGame => _game.SelectedIndex >= 0 && _game.SelectedIndex < _games.Count ? _games[_game.SelectedIndex] : null;

    private BoxTidyOrder CurrentOrder => Orders[Math.Max(0, _order.SelectedIndex)];

    private int? CurrentBox => _box.SelectedIndex > 0 ? _box.SelectedIndex - 1 : null;

    private void OnGameChanged()
    {
        if (_filling)
        {
            return;
        }

        // Another save's boxes have other names; the box picker starts again at "All boxes" and an earlier tidy's Undo stays with its game.
        _filling = true;
        _box.ItemsSource = new List<string> { "All boxes" };
        _box.SelectedIndex = 0;
        _filling = false;
        Say("");
        Refresh();
    }

    private void Refresh()
    {
        if (_filling || _busy || CurrentGame is not { } game)
        {
            return;
        }

        ShowConfirm(false);
        _undo.IsVisible = _done is { } done && done.Game == game;
        var version = ++_version;
        _preview = null;
        _result.Children.Clear();
        _boxes.Children.Clear();
        _result.Children.Add(Ui.Loading("Reading the save..."));
        _actions.IsVisible = false;
        Pending = PreviewAsync(game, CurrentOrder, CurrentBox, version);
    }

    private async Task PreviewAsync(LibraryEntry game, BoxTidyOrder order, int? box, int version)
    {
        BoxTidyPreview preview;
        try
        {
            var rom = RomPath(game);
            preview = await Task.Run(() => BoxTidy.Preview(rom, order, box, _loadSave));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException)
        {
            AppDiagnostics.Log.Error("the box tidy preview could not read a save", ex);
            preview = new BoxTidyPreview(false, "This save could not be read. It is untouched; close the game if it is open and pick it again.");
        }

        if (version != _version)
        {
            return; // the player picked again while this one was read
        }

        _preview = preview;
        if (preview.BoxNames is { Count: > 0 } names && BoxChoices.Count != names.Count + 1)
        {
            _filling = true;
            var picked = _box.SelectedIndex;
            _box.ItemsSource = new List<string> { "All boxes" }.Concat(names).ToList();
            _box.SelectedIndex = Math.Max(0, picked);
            _filling = false;
        }

        Render();
    }

    private void Render()
    {
        _result.Children.Clear();
        _boxes.Children.Clear();
        if (_preview is not { } p)
        {
            return;
        }

        _message.Text = p.Message;
        if (!p.Ok)
        {
            _result.Children.Add(Ui.EmptyNote("Warning", p.Message));
            _actions.IsVisible = _undo.IsVisible || _status.Text is { Length: > 0 };
            _tidy.IsVisible = false;
            SetPrimary();
            return;
        }

        var changed = p.ChangedBoxes ?? [];
        _result.Children.Add(Ui.StatRow(
            Ui.StatTile(p.Moved.ToString(CultureInfo.InvariantCulture), p.Moved == 1 ? "Pokémon moves" : "Pokémon move"),
            Ui.StatTile(p.Pokemon.ToString(CultureInfo.InvariantCulture), "Pokémon to sort"),
            Ui.StatTile(changed.Count.ToString(CultureInfo.InvariantCulture), changed.Count == 1 ? "box changes" : "boxes change")));
        foreach (var box in changed.Take(MaxBoxesShown))
        {
            _boxes.Children.Add(BoxSection(p, box));
        }

        if (changed.Count > MaxBoxesShown)
        {
            _boxes.Children.Add(Ui.Hint($"Showing the first {MaxBoxesShown} of {changed.Count} boxes that change. Tidying sorts all of them."));
        }

        // Nothing to move: the message says so and Tidy boxes goes, rather than sitting there disabled beside Undo.
        _tidy.IsVisible = p.Moved > 0;
        _tidy.IsEnabled = true;
        SetPrimary();
        _actions.IsVisible = true;
    }

    /// <summary>One primary button in the Tidy section: Tidy boxes while there is something to tidy, else Undo tidy.</summary>
    private void SetPrimary() => _undo.Classes.Set("primary", !_tidy.IsVisible);

    /// <summary>The "Yes, tidy" question replaces the Tidy boxes and Undo row while it shows, so only one primary button is on screen.</summary>
    private void ShowConfirm(bool show)
    {
        _confirmRow.IsVisible = show;
        _actionButtons.IsVisible = !show;
    }

    /// <summary>One box now and after the tidy, side by side; a Pokemon that lands in a new slot is marked.</summary>
    private Border BoxSection(BoxTidyPreview p, int box)
    {
        var before = (p.Before ?? []).Where(s => s.Box == box).OrderBy(s => s.Slot).ToList();
        var after = (p.After ?? []).Where(s => s.Box == box).OrderBy(s => s.Slot).ToList();
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*"), ColumnSpacing = 24 };
        grid.Children.Add(Side("Now", before, null));
        var right = Side("After tidy", after, before);
        Grid.SetColumn(right, 1);
        grid.Children.Add(right);
        var name = p.BoxNames is { } names && box < names.Count ? names[box] : $"Box {box + 1}";
        return Ui.PageSection(name, grid);
    }

    private StackPanel Side(string heading, List<BoxTidySlot> slots, List<BoxTidySlot>? before)
    {
        var panel = new StackPanel { Spacing = 8 };
        panel.Children.Add(Ui.Text(heading, "small", "muted"));
        var cells = new UniformGrid { Columns = 6 };
        cells.Classes.Add("boxgrid");
        cells.Classes.Add("compact");
        for (var i = 0; i < slots.Count; i++)
        {
            var moved = before is not null && slots[i].Species != 0 && i < before.Count && before[i] != slots[i];
            cells.Children.Add(Slot(slots[i], moved));
        }

        panel.Children.Add(cells);
        return panel;
    }

    private Border Slot(BoxTidySlot slot, bool moved)
    {
        var card = new Border { Height = BoxGridPanel.CellHeight - 8, Margin = new Avalonia.Thickness(4) }; // V175-3V: as tall as a Vault slot
        card.Classes.Add("slot");
        card.Classes.Add("preview");
        if (slot.Species == 0)
        {
            // V174-3: a bare outline, as the Vault's empty slots.
            card.Classes.Add("empty");
            AutomationProperties.SetName(card, "Empty slot");
            return card;
        }

        card.Classes.Set("moved", moved);
        var name = slot.IsEgg ? "Egg" : SpeciesName.GetSpeciesName(slot.Species, (int)LanguageID.English);
        var text = Ui.Text(name, "tiny");
        text.TextTrimming = TextTrimming.CharacterEllipsis;
        text.HorizontalAlignment = HorizontalAlignment.Center;
        text.VerticalAlignment = VerticalAlignment.Center;
        card.Child = SpriteImages.IconAbove(_sprites, text, slot.IsEgg ? 0 : slot.Species);
        var tip = slot.IsEgg ? "Egg" : $"{name} Lv{slot.Level}{(slot.IsShiny ? ", shiny" : "")}";
        ToolTip.SetTip(card, $"Slot {slot.Slot + 1}: {tip}{(moved ? " (moves here)" : "")}");
        return card;
    }

    /// <summary>The status line under the buttons; hidden while empty so the section keeps no blank gap.</summary>
    private void Say(string text)
    {
        _status.Text = text;
        _status.IsVisible = text.Length > 0;
    }

    private void AskTidy()
    {
        if (_preview is not { Ok: true, Moved: > 0 } p)
        {
            return;
        }

        var boxes = p.ChangedBoxes?.Count ?? 0;
        var by = CurrentOrder switch
        {
            BoxTidyOrder.Name => "name, A to Z",
            BoxTidyOrder.Level => "level, highest first",
            _ => "Pokédex number",
        };
        _confirmText.Text = $"Sort {p.Moved} Pokémon in {boxes} {(boxes == 1 ? "box" : "boxes")} by {by}? Tallgrass backs the save up first. Close the game before you tidy.";
        ShowConfirm(true);
    }

    private async Task TidyAsync()
    {
        if (!_confirmRow.IsVisible || _busy || _preview is not { Ok: true } p || CurrentGame is not { } game)
        {
            return;
        }

        ShowConfirm(false);
        _busy = true;
        _tidy.IsEnabled = false;
        Say("Tidying...");
        var (order, box, rom) = (CurrentOrder, CurrentBox, RomPath(game));
        var result = await Task.Run(() => BoxTidy.Apply(rom, order, box, p.SaveSha256, _loadSave, _log, _gameRunning));
        _busy = false;
        Say(result.Message);
        if (result.Ok && result.Backup is { } backup)
        {
            _done = (game, backup, result.SaveSha256);
        }

        Refresh();
        await Pending;
    }

    private async Task UndoAsync()
    {
        if (_busy || _done is not { } done)
        {
            return;
        }

        _busy = true;
        _undo.IsEnabled = false;
        Say("Putting the save back...");
        var rom = RomPath(done.Game);
        var result = await Task.Run(() => BoxTidy.Undo(rom, done.Backup, done.Sha, _gameRunning, _log));
        _busy = false;
        _undo.IsEnabled = true;
        Say(result.Message);
        if (result.Ok)
        {
            _done = null;
        }

        Refresh();
        await Pending;
    }
}
