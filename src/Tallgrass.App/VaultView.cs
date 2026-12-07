using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.VisualTree;
using Tallgrass.App.Theme;
using Tallgrass.Core;

namespace Tallgrass.App;

/// <summary>Where a Vault move starts or ends: the Vault list as a whole, one Vault Pokemon, or one slot of a game's save
/// (<see cref="VaultService.Party"/> as the box means the party).</summary>
internal abstract record VaultRef;

internal sealed record VaultListRef : VaultRef;

internal sealed record VaultItemRef(string Id) : VaultRef;

internal sealed record SlotRef(string RomPath, int Box, int Slot) : VaultRef;

/// <summary>Task V15-6: the Vault page. Left: the Pokemon in the Vault. Right: a save picker, a box picker and the party and box
/// slots of the chosen game. Drag a Pokemon (or click it, then click where it should go) between a box and the Vault, or between
/// two games' boxes. A refused move shows its reason inline before anything is written; every write makes a backup of the save
/// first (VaultService) and the page shows the backup's name. Never while a game is open.</summary>
internal sealed class VaultView : StackPanel
{
    private readonly string _libraryRoot;
    private readonly IReadOnlyList<LibraryEntry> _allGames;
    private readonly IReadOnlyList<LibraryEntry> _games;
    private readonly Func<bool>? _gameRunning;
    private readonly Func<bool>? _syncing;
    private readonly SpriteImages? _sprites;
    private readonly Func<byte[], PKHeX.Core.SaveFile?>? _loadSave;
    private readonly Action<string> _log;
    // V131-4: the status sits under the save card's boxes and shows only with text, so there is no empty band under the page intro and a
    // message appearing cannot move the boxes the player is about to click.
    private readonly TextBlock _status = new() { TextWrapping = TextWrapping.Wrap, IsVisible = false };
    private readonly TextBlock _exportNote = Ui.Hint("");
    private readonly StackPanel _vaultList = new() { Spacing = 4, MinHeight = 44, Background = Brushes.Transparent };
    private readonly StackPanel _saveHost = new() { Spacing = 8 };
    private readonly ComboBox _gamePicker = new() { MinWidth = 260, [Avalonia.Automation.AutomationProperties.NameProperty] = "Game" };
    private readonly Dictionary<(VaultRef, VaultRef), string?> _reasons = [];
    private readonly StackPanel _right = new() { Spacing = 12 };
    private readonly Border _saveCard = new() { VerticalAlignment = VerticalAlignment.Top, Name = "VaultSaveSection" };
    // V148-1: the left-rail actions carry a leading glyph (Ui.WithIcon), so the rail reads as a launcher, not a form.
    private readonly Button _editButton = Ui.WithIcon(new Button { Name = "VaultEditButton" }, "Wrench", "Edit a copy");
    private readonly Button _exportButton = Ui.WithIcon(new Button { Name = "VaultExportCsvButton" }, "FloppyDisk", "Export list (CSV)");
    private Button? _dupesButton;
    private Button? _compareButton;
    private Button? _tidyButton;
    // V145-L1: a disabled Find duplicates says why under it (the greyed button looked the same as Put selected in Vault); short, small
    // type, so the empty card stays above the fold at 1100x800.
    private readonly TextBlock _dupesNote = Ui.Text("Needs a save or a Vault Pokémon.", "tiny", "muted");
    private readonly Button _intoVault = Ui.WithIcon(new Button { Name = "VaultPutInButton" }, "Vault", "Put selected in Vault");
    private readonly Func<DateTimeOffset>? _now;
    // V142-2: the filter row (Comfort, vault-filters). Facts are read once per Pokemon file and kept by entry id.
    private readonly bool _filtersOn;
    private readonly StackPanel _filterBox = new() { Spacing = 12, Name = "VaultFilters", IsVisible = false };
    private readonly ComboBox _pokerusPick = FilterPick("Pokerus", ["Any", "None", "Carrying", "Cured"]);
    private readonly ComboBox _hpPick = FilterPick("Hidden Power", ["Any", .. BattleHelper.TypeNames.Skip(1).Take(16)]);
    private readonly ComboBox _ribbonPick = FilterPick("Ribbons", ["Any", .. Enumerable.Range(1, 8).Select(n => $"{n} or more")]);
    private readonly TextBlock _filterCount = Ui.Text("", "tiny", "muted");
    private readonly List<Control> _filterRows = [];
    private readonly TextBlock _filterNone = Ui.Text("Pokerus and Hidden Power start in Gen 2 (Gold, Silver, Crystal); ribbons in Gen 3 (Ruby, Sapphire, Emerald). None of these Pokémon has them.", "tiny", "muted");
    private readonly Dictionary<string, VaultFacts?> _facts = new(StringComparer.Ordinal);
    // V149-3: a star on each Vault card and a Starred filter (Comfort, vault-stars); the star is kept in the Vault index only.
    private readonly bool _starsOn;
    private readonly CheckBox _starredOnly = new() { Content = "Starred only", Name = "VaultStarredOnly", [Avalonia.Automation.AutomationProperties.NameProperty] = "Starred only" };
    private readonly TextBlock _starHint = Ui.Text("Press the star on a card to mark a Pokémon you want to keep.", "tiny", "muted");
    // V145-5: the ribbon checklist card (Comfort, ribbon-checklist) under the save card, for the picked Vault Pokemon.
    private readonly bool _ribbonsOn;
    private readonly Border _ribbonCard = new() { Name = "VaultRibbonCard", IsVisible = false, Margin = new Thickness(0, 24, 0, 0), VerticalAlignment = VerticalAlignment.Top };
    // V147-3: the stat and IV card (Comfort, stat-card) between the save card and the ribbon card, for the picked Vault Pokemon.
    private readonly bool _statsOn;
    // V151-2: the Characteristic line on the stat card (Comfort, stat-characteristic).
    private readonly bool _characteristicOn;
    private readonly Border _lineageCard = new() { Name = "VaultLineageCard", IsVisible = false, Margin = new Thickness(0, 24, 0, 0), VerticalAlignment = VerticalAlignment.Top };
    private readonly Border _statCard = new() { Name = "VaultStatCard", IsVisible = false, Margin = new Thickness(0, 24, 0, 0), VerticalAlignment = VerticalAlignment.Top };
    private string? _statId;
    private Task _statLoad = Task.CompletedTask;
    // V149-4: the move reminder card (Comfort, move-reminder) between the stat card and the ribbon card.
    private readonly bool _movesOn;
    // V150-2: the ability card (Comfort, ability-card) between the stat card and the move card.
    private readonly bool _abilityOn;
    private readonly Border _abilityCard = new() { Name = "VaultAbilityCard", IsVisible = false, Margin = new Thickness(0, 24, 0, 0), VerticalAlignment = VerticalAlignment.Top };
    private string? _abilityId;
    private Task _abilityLoad = Task.CompletedTask;
    // V150-3: the Where it came from card (Comfort, origin-card) between the ability card and the move card.
    private readonly bool _originOn;
    private readonly Border _originCard = new() { Name = "VaultOriginCard", IsVisible = false, Margin = new Thickness(0, 24, 0, 0), VerticalAlignment = VerticalAlignment.Top };
    private string? _originId;
    private Task _originLoad = Task.CompletedTask;
    private readonly Border _moveCard = new() { Name = "VaultMoveCard", IsVisible = false, Margin = new Thickness(0, 24, 0, 0), VerticalAlignment = VerticalAlignment.Top };
    private string? _moveId;
    private Task _moveLoad = Task.CompletedTask;
    private IReadOnlyList<VaultEntry> _entries = [];
    private string? _ribbonId;
    private Task _ribbonLoad = Task.CompletedTask;
    private VaultFilter _filter = new();
    private bool _settingFilter;
    private VaultEditorPanel? _editor;
    private string? _editingId;
    private readonly List<(Control Control, VaultRef Ref)> _refs = [];
    private int _box;
    private VaultRef? _selected;
    private (VaultRef Ref, Point Start, PointerPressedEventArgs Args)? _pressed;
    private bool _dragging;

    public VaultView(string libraryRoot, IReadOnlyList<LibraryEntry> games, Func<bool>? gameRunning = null, Action<string>? log = null,
        Func<byte[], PKHeX.Core.SaveFile?>? loadSave = null, Func<bool>? syncing = null, SpriteImages? sprites = null, bool editor = false, Func<DateTimeOffset>? now = null, bool filters = false,
        Action? findDuplicates = null, Action? compareTwo = null, bool ribbons = false, bool stats = false, Action? tidyBoxes = null, bool stars = false, bool moves = false,
        bool ability = false, bool origin = false, bool characteristic = false)
    {
        _starsOn = stars;
        _movesOn = moves;
        _abilityOn = ability;
        _originOn = origin;
        _ribbonsOn = ribbons;
        _statsOn = stats;
        _characteristicOn = characteristic;
        _now = now;
        _filtersOn = filters;
        _sprites = sprites;
        _syncing = syncing;
        _libraryRoot = libraryRoot;
        _gameRunning = gameRunning;
        _loadSave = loadSave;
        _log = log ?? (_ => { });
        _allGames = games;
        _games = [.. games
            .Where(g => g.System is not (GameSystem.Nintendo3DS or GameSystem.Unknown) && File.Exists(SavePath(g)))
            .OrderBy(g => g.Title, StringComparer.OrdinalIgnoreCase)];

        Spacing = 8;
        Children.Add(Ui.PageHeader("Vault",
            "Keep Pokémon here and move them between your saves. Drag one onto a free slot, or click it and then click where it goes. "
            + "Every move backs the save up first. Close the game before moving anything."));
        _status.PropertyChanged += (_, e) =>
        {
            if (e.Property != TextBlock.TextProperty) return;
            _status.IsVisible = !string.IsNullOrEmpty(_status.Text);
            if (_status.IsVisible) _exportNote.Text = ""; // V138-6: a newer message replaces the export note under the button
        };
        _exportNote.TextWrapping = TextWrapping.Wrap;
        _exportNote.IsVisible = false;
        _exportNote.Name = "VaultExportNote";
        _exportNote.PropertyChanged += (_, e) =>
        {
            if (e.Property == TextBlock.TextProperty) _exportNote.IsVisible = !string.IsNullOrEmpty(_exportNote.Text);
        };

        var left = new StackPanel { Spacing = 8 };
        left.Children.Add(Ui.H3("In the Vault"));
        var intoVault = _intoVault;
        intoVault.HorizontalAlignment = HorizontalAlignment.Stretch;
        intoVault.HorizontalContentAlignment = HorizontalAlignment.Center;
        intoVault.Click += (_, _) => ClickTarget(new VaultListRef());
        _refs.Add((intoVault, new VaultListRef()));
        left.Children.Add(intoVault);
        // V121-7: Edit a copy is a Comfort feature (vault-editor): the button exists only with it on.
        if (editor)
        {
            _editButton.HorizontalAlignment = HorizontalAlignment.Stretch;
            _editButton.HorizontalContentAlignment = HorizontalAlignment.Center;
            Avalonia.Automation.AutomationProperties.SetName(_editButton, "Edit a copy");
            ToolTip.SetTip(_editButton, "Change the nickname, held item, moves or ribbons of the selected Pokémon on a copy. The original stays as it is.");
            _editButton.Click += (_, _) => OpenEditor();
            left.Children.Add(_editButton);

            // V138-5: Export list (CSV) is a Comfort feature (vault-csv), shown with the editor: one file in the library's Exports folder.
            _exportButton.HorizontalAlignment = HorizontalAlignment.Stretch;
            _exportButton.HorizontalContentAlignment = HorizontalAlignment.Center;
            Avalonia.Automation.AutomationProperties.SetName(_exportButton, "Export list (CSV)");
            ToolTip.SetTip(_exportButton, "Write every Pokémon in the Vault to a spreadsheet file (species, level, nature, ability, IVs, ball, shiny, OT, game) in your library's Exports folder. Nothing is uploaded.");
            _exportButton.Click += (_, _) => ExportCsv();
            left.Children.Add(_exportButton);
            left.Children.Add(_exportNote);
        }

        // V144-2: Find duplicates is a Comfort feature (vault-duplicates): it opens the Duplicate finder page; the window passes it only with Comfort on.
        if (findDuplicates is not null)
        {
            var dupes = Ui.WithIcon(new Button
            {
                Name = "VaultFindDuplicatesButton",
                HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Center,
            }, "SquaresFour", "Find duplicates");
            Avalonia.Automation.AutomationProperties.SetName(dupes, "Find duplicates");
            ToolTip.SetTip(dupes, "List Pokémon you hold more than once across your saves and the Vault, and where each copy lives. Nothing is changed.");
            dupes.Click += (_, _) => findDuplicates();
            left.Children.Add(dupes);
            _dupesButton = dupes;
            // V145-3: Compare two (Comfort, pokemon-compare) sits under it with the same rule: nothing to pick without a save or a Vault Pokemon.
            if (compareTwo is not null)
            {
                var compare = Ui.WithIcon(new Button
                {
                    Name = "VaultCompareTwoButton",
                    HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Center,
                }, "ArrowsLeftRight", "Compare two");
                Avalonia.Automation.AutomationProperties.SetName(compare, "Compare two Pokémon");
                ToolTip.SetTip(compare, "Pick any two Pokémon from your saves and the Vault and see them side by side, differences marked. Nothing is changed.");
                compare.Click += (_, _) => compareTwo();
                left.Children.Add(compare);
                _compareButton = compare;
            }

            // V148-4: Tidy boxes (Comfort, box-tidy) under them, same rule; the page itself says when no Gen 3 to 5 save is there.
            if (tidyBoxes is not null)
            {
                var tidy = Ui.WithIcon(new Button
                {
                    Name = "VaultTidyBoxesButton",
                    HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Center,
                }, "CirclesFour", "Tidy boxes");
                Avalonia.Automation.AutomationProperties.SetName(tidy, "Tidy boxes");
                ToolTip.SetTip(tidy, "Sort a save's boxes by Pokédex number, name or level. You see the new order first; the save is backed up and Undo puts it back.");
                tidy.Click += (_, _) => tidyBoxes();
                left.Children.Add(tidy);
                _tidyButton = tidy;
            }

            _dupesNote.TextWrapping = TextWrapping.Wrap;
            _dupesNote.Name = "VaultFindDuplicatesNote";
            _dupesNote.IsVisible = false;
            left.Children.Add(_dupesNote);
        }

        // V142-2: Pokerus, Hidden Power and ribbon filters (Comfort, vault-filters), shown only when the Vault has Pokemon.
        // V149-3: the Starred filter (vault-stars) sits in the same block.
        if (filters || stars)
        {
            BuildFilterBox();
            left.Children.Add(_filterBox);
        }

        // V129-2: the empty state's icon touched the buttons above it. V145-L1: 16 + the column's 8 spacing = the 24 px grid gap between
        // the cards, so the list or empty block reads as its own group under the buttons.
        _vaultList.Margin = new Thickness(0, 16, 0, 0);
        left.Children.Add(_vaultList);
        // V161-3: stacked full-width buttons with different label lengths put each icon at a different x; one icon column reads as a list.
        foreach (var action in left.Children.OfType<Button>())
        {
            if (action.Content is StackPanel row)
            {
                row.HorizontalAlignment = HorizontalAlignment.Left;
                action.HorizontalContentAlignment = HorizontalAlignment.Left;
            }
        }

        var vaultCard = new Border { Child = left, Width = 232, VerticalAlignment = VerticalAlignment.Top };
        vaultCard.Classes.Add("card");
        AllowDrop(vaultCard, new VaultListRef(), vaultCard);

        var right = _right;
        _gamePicker.ItemsSource = _games.Select(g => g.Title).ToList();
        _gamePicker.SelectionChanged += (_, _) =>
        {
            _box = 0;
            _selected = null;
            BuildSave();
            UpdateLineage();
            UpdateStats(); // a Vault pick lets go with the game change, so its cards go too
            UpdateAbility();
            UpdateOrigin();
            UpdateMoves();
            UpdateRibbons();
        };
        // V115-G2: no blank Game box when there is no game to pick; the save card fills the width beside the Vault card.
        if (_games.Count > 0)
        {
            right.Children.Add(Ui.FormRow("Game", _gamePicker));
        }

        right.Children.Add(_saveHost);
        right.Children.Add(_status);
        var saveCard = _saveCard;
        // V200-19 LF D4 (look rule 8): no card in a card: the game's party and box slots are cards, so their section sits on the ground.
        saveCard.Child = right;

        var columns = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,24,*"), HorizontalAlignment = HorizontalAlignment.Stretch, Margin = new Thickness(0, 8, 0, 0) };
        // V145-5: column 2 holds the save card and, under it, the stat card (V147-3) and the ribbon card (each collapsed while hidden).
        // V149-4: the move card sits between the stat card and the ribbon card; V150-2: the ability card between stats and moves;
        // V150-3: the origin card between ability and moves.
        var rightColumn = new Grid { RowDefinitions = new RowDefinitions("*,Auto,Auto,Auto,Auto,Auto,Auto") };
        Grid.SetColumn(rightColumn, 2);
        Grid.SetRow(_lineageCard, 1);
        _lineageCard.Classes.Add("card");
        Grid.SetRow(_statCard, 2);
        _statCard.Classes.Add("card");
        Grid.SetRow(_abilityCard, 3);
        _abilityCard.Classes.Add("card");
        Grid.SetRow(_originCard, 4);
        _originCard.Classes.Add("card");
        Grid.SetRow(_moveCard, 5);
        _moveCard.Classes.Add("card");
        Grid.SetRow(_ribbonCard, 6);
        _ribbonCard.Classes.Add("card");
        rightColumn.Children.Add(saveCard);
        rightColumn.Children.Add(_lineageCard);
        rightColumn.Children.Add(_statCard);
        rightColumn.Children.Add(_abilityCard);
        rightColumn.Children.Add(_originCard);
        rightColumn.Children.Add(_moveCard);
        rightColumn.Children.Add(_ribbonCard);
        columns.Children.Add(vaultCard);
        columns.Children.Add(rightColumn);
        Children.Add(columns);

        BuildVault();
        UpdateIntoVault();
        if (_games.Count == 0)
        {
            // V133-5b: with no save the right card is only this notice; stretch it to the Vault card's height so the two sit level.
            _saveCard.VerticalAlignment = VerticalAlignment.Stretch;
            // V144-7 review: left-aligned from the top like the Vault card beside it (one alignment, not a centred block next to a
            // left-aligned one); the preview of what a save shows fills the wide card instead of 700 px of blank (V139-5).
            _right.VerticalAlignment = VerticalAlignment.Top;
            var notice = Ui.EmptyPreview("FloppyDisk", "No game with a save yet.", "Play a game once and save in it, then come back.",
                "Each save will show", ["Party and boxes", "Pokémon you can move"], "Go to Home", Ui.GoToPage(AppPage.Home), card: false);
            _saveHost.Children.Add(notice);
        }
        else
        {
            _gamePicker.SelectedIndex = DefaultGameIndex();
        }
    }

    private string SavePath(LibraryEntry game) => LibrarySavePaths.BatterySavePath(RomPath(game));

    private string RomPath(LibraryEntry game) => Path.Combine(_libraryRoot, game.LibraryFileName);

    private LibraryEntry? CurrentGame => _gamePicker.SelectedIndex >= 0 && _gamePicker.SelectedIndex < _games.Count ? _games[_gamePicker.SelectedIndex] : null;

    // ---- building ----

    private void BuildVault()
    {
        _vaultList.Children.Clear();
        _refs.RemoveAll(r => r.Ref is VaultItemRef);
        IReadOnlyList<VaultEntry> entries;
        try
        {
            entries = VaultService.List(_libraryRoot, _log);
            _entries = entries;
            _ribbonId = null; // a rebuilt list (move, edit) reads the picked Pokemon's ribbons again
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CorruptManifestException or NewerSchemaException)
        {
            AppDiagnostics.Log.Error("the Vault could not be read", ex);
            _vaultList.Children.Add(new TextBlock { Text = "The Vault could not be read. Your saves and games are untouched; leave this page and open it again, and use Copy diagnostics in Settings if it repeats.", TextWrapping = TextWrapping.Wrap });
            return;
        }

        _filterBox.IsVisible = (_filtersOn || _starsOn) && entries.Count > 0;
        // V144-5: Edit a copy and Export list act only on Vault Pokemon, so an empty Vault shows neither (the card stays short).
        _editButton.IsVisible = entries.Count > 0;
        _exportButton.IsVisible = entries.Count > 0;
        // V144-7 review minor 3: with no Vault Pokemon and no game save there is nothing to compare.
        if (_dupesButton is not null)
        {
            _dupesButton.IsEnabled = entries.Count > 0 || _games.Count > 0;
            _dupesNote.IsVisible = !_dupesButton.IsEnabled;
            if (_compareButton is not null)
            {
                _compareButton.IsEnabled = _dupesButton.IsEnabled;
            }

            if (_tidyButton is not null)
            {
                _tidyButton.IsEnabled = _dupesButton.IsEnabled;
            }
        }
        if (entries.Count == 0)
        {
            // LF3-3: a preview of a Vault card (the lines VaultCard really shows); the button above already does the one next step.
            // V144-7 review: with no game to take from, the save card beside it carries the preview, so this card stays short
            // (it ran past the fold at 1100x800 with a scrollbar).
            const string Title = "The Vault is empty.";
            const string Body = "Pick a Pokémon in a box, then press Put selected in Vault, or drag it here.";
            _vaultList.Children.Add(_games.Count == 0
                ? Ui.EmptyBlock("Vault", Title, Body)
                : Ui.EmptyPreview("Vault", Title, Body, "Each Pokémon will show", ["Name and level", "Where it came from"], stacked: true, card: false));
            return;
        }

        var all = entries.OrderBy(e => e.DepositedAt, StringComparer.Ordinal).ToList();
        var shown = all;
        var lackingNote = "";
        var factsOn = false;
        if (_filtersOn)
        {
            var facts = all.Select(Facts).ToList();
            UpdateFilterControls(facts);
            shown = [.. all.Where((_, i) => _filter.Matches(facts[i]))];
            var lacking = facts.Count(_filter.LacksField);
            factsOn = !_filter.IsEmpty;
            lackingNote = !factsOn || lacking == 0 ? "" : lacking == 1 ? " 1 is from a game without this field." : $" {lacking} are from games without this field.";
        }

        var starredOnly = _starsOn && _starredOnly.IsChecked == true;
        if (_starsOn)
        {
            _starHint.IsVisible = !all.Any(e => e.Starred);
            shown = VaultPage.Starred(shown, starredOnly);
        }

        if (_filterBox.Children.Count > 0)
        {
            _filterCount.Text = factsOn || starredOnly ? $"Showing {shown.Count} of {all.Count}." + lackingNote : "";
        }

        if (_selected is VaultItemRef picked && !shown.Any(e => e.Id == picked.Id))
        {
            _selected = null; // a hidden card cannot stay picked up
        }

        if (shown.Count == 0)
        {
            var clear = new Button { Content = "Clear filters", HorizontalAlignment = HorizontalAlignment.Left, Name = "VaultClearFilters" };
            Avalonia.Automation.AutomationProperties.SetName(clear, "Clear filters");
            clear.Click += (_, _) => ClearFilters();
            _vaultList.Children.Add(new StackPanel { Spacing = 8, Children = { Ui.EmptyRow("MagnifyingGlass", "No Pokémon match these filters.", stacked: true), clear } });
            return;
        }

        foreach (var entry in shown)
        {
            _vaultList.Children.Add(VaultCard(entry));
        }
    }

    // ---- V142-2: filters ----

    private static ComboBox FilterPick(string name, IReadOnlyList<string> items) => new()
    {
        ItemsSource = items,
        SelectedIndex = 0,
        HorizontalAlignment = HorizontalAlignment.Stretch,
        [Avalonia.Automation.AutomationProperties.NameProperty] = name,
    };

    private void BuildFilterBox()
    {
        _filterBox.Margin = new Thickness(0, 8, 0, 0);
        _filterBox.Children.Add(Ui.Text("Filter", "small", "strong"));
        if (_starsOn)
        {
            _starredOnly.IsCheckedChanged += (_, _) => OnFilterPicked();
            _starHint.TextWrapping = TextWrapping.Wrap;
            _starHint.Name = "VaultStarHint";
            _filterBox.Children.Add(new StackPanel { Spacing = 4, Children = { _starredOnly, _starHint } });
        }

        foreach (var (label, pick) in _filtersOn ? new[] { ("Pokerus", _pokerusPick), ("Hidden Power", _hpPick), ("Ribbons", _ribbonPick) } : [])
        {
            ToolTip.SetShowOnDisabled(pick, true);
            pick.SelectionChanged += (_, _) => OnFilterPicked();
            var reason = Ui.Text("", "tiny", "muted");
            reason.TextWrapping = TextWrapping.Wrap;
            reason.IsVisible = false;
            // The reason line under a greyed control follows its enabled state, so it can never disagree with the control.
            pick.PropertyChanged += (_, e) =>
            {
                if (e.Property == IsEnabledProperty) reason.IsVisible = !pick.IsEnabled;
                if (e.Property == ToolTip.TipProperty) reason.Text = ToolTip.GetTip(pick) as string;
            };
            var row = new StackPanel { Spacing = 4, Children = { Ui.Text(label, "tiny", "muted"), pick, reason } };
            _filterRows.Add(row);
            _filterBox.Children.Add(row);
        }

        _filterCount.Name = "VaultFilterCount";
        _filterCount.IsVisible = false;
        _filterCount.PropertyChanged += (_, e) =>
        {
            if (e.Property == TextBlock.TextProperty) _filterCount.IsVisible = !string.IsNullOrEmpty(_filterCount.Text);
        };
        _filterCount.TextWrapping = TextWrapping.Wrap;
        _filterNone.TextWrapping = TextWrapping.Wrap;
        _filterNone.IsVisible = false;
        _filterBox.Children.Add(_filterNone);
        _filterBox.Children.Add(_filterCount);
    }

    private VaultFacts? Facts(VaultEntry entry)
    {
        if (!_facts.TryGetValue(entry.Id, out var facts))
        {
            facts = VaultFacts.Read(_libraryRoot, entry);
            _facts[entry.Id] = facts;
        }

        return facts;
    }

    /// <summary>Greys out a control whose field none of the listed Pokemon has (with the generation reason), and drops its choice so
    /// a hidden filter never empties the list.</summary>
    private void UpdateFilterControls(IReadOnlyList<VaultFacts?> facts)
    {
        var pokerus = facts.Any(f => f is { Pokerus: not VaultPokerus.NotInGame });
        var hp = facts.Any(f => f?.HiddenPowerType is not null);
        var ribbons = facts.Any(f => f?.RibbonCount is not null);
        _settingFilter = true;
        try
        {
            SetAvailable(_pokerusPick, pokerus, VaultFacts.PokerusReason);
            SetAvailable(_hpPick, hp, VaultFacts.HiddenPowerReason);
            SetAvailable(_ribbonPick, ribbons, VaultFacts.RibbonReason);
        }
        finally
        {
            _settingFilter = false;
        }

        // One line instead of three greyed controls with long reasons when no listed Pokemon has any of the fields (V143-1).
        var none = !pokerus && !hp && !ribbons;
        foreach (var row in _filterRows)
        {
            row.IsVisible = !none;
        }

        _filterNone.IsVisible = none;
        _filter = ReadPicks();
    }

    private static void SetAvailable(ComboBox pick, bool available, string reason)
    {
        if (!available)
        {
            pick.SelectedIndex = 0;
        }

        pick.IsEnabled = available;
        ToolTip.SetTip(pick, available ? null : reason);
    }

    private VaultFilter ReadPicks() => new(
        (VaultPokerusFilter)Math.Max(0, _pokerusPick.SelectedIndex),
        _hpPick.SelectedIndex > 0 ? _hpPick.SelectedItem as string : null,
        Math.Max(0, _ribbonPick.SelectedIndex));

    private void OnFilterPicked()
    {
        if (_settingFilter)
        {
            return;
        }

        _filter = ReadPicks();
        BuildVault();
        Highlight();
    }

    internal void ClearFilters()
    {
        _settingFilter = true;
        try
        {
            _pokerusPick.SelectedIndex = 0;
            _hpPick.SelectedIndex = 0;
            _ribbonPick.SelectedIndex = 0;
            _starredOnly.IsChecked = false;
        }
        finally
        {
            _settingFilter = false;
        }

        _filter = new VaultFilter();
        BuildVault();
        Highlight();
    }

    internal static Border Chips(IReadOnlyList<string> types)
    {
        // V178-3: wraps, so a second type chip stays inside a narrow card (the 64 px card icon left "Ground" past the edge).
        var row = new WrapPanel { ItemSpacing = 4, LineSpacing = 4 };
        foreach (var type in types)
        {
            var chip = new Border { Child = Ui.Tiny(type) };
            chip.Classes.Add("slotchip");
            row.Children.Add(chip);
        }

        return new Border { Child = row, HorizontalAlignment = HorizontalAlignment.Left, MinHeight = 16 };
    }

    /// <summary>A Vault Pokemon as a card: name and level, type chips, where it came from, and a flag when PKHeX calls it illegal.</summary>
    private Border VaultCard(VaultEntry entry)
    {
        var body = new StackPanel { Spacing = 4 };
        if (entry.Id == _editingId)
        {
            body.Children.Add(Ui.Text("Editing a copy", "tiny", "strong"));
        }

        var name = Ui.Small(entry.SpeciesName + (entry.Nickname.Length > 0 && !string.Equals(entry.Nickname, entry.SpeciesName, StringComparison.OrdinalIgnoreCase) ? $" \"{entry.Nickname}\"" : ""));
        name.Classes.Add("itemname");
        name.TextTrimming = TextTrimming.CharacterEllipsis;
        body.Children.Add(name);
        body.Children.Add(Ui.WithMargin(Ui.Text($"Lv{entry.Level}" + (entry.IsShiny ? " - shiny" : ""), "tiny", "muted"), 0, 0, 0, 2));
        body.Children.Add(Chips(VaultPage.Types(entry.Generation, entry.Species)));
        // V149-6: a no-break space keeps "(Gen 3)" whole when the line wraps (it left an orphan "3)").
        var from = Ui.Text(entry.FromGame.Length == 0 ? $"Gen {entry.Generation}" : $"from {VaultService.FromGameTitle(entry.FromGame, _games)} (Gen {entry.Generation})", "tiny", "muted");
        from.TextWrapping = TextWrapping.Wrap;
        body.Children.Add(from);
        if (entry.CopiedFrom.Length > 0)
        {
            body.Children.Add(Ui.Text($"Edited copy of {entry.CopiedFrom}", "tiny", "muted"));
        }

        if (!entry.Legal)
        {
            var flag = Ui.Text(entry.LegalityNote.Length == 0 ? "⚠ flagged" : $"⚠ flagged: {entry.LegalityNote}", "tiny", "warn");
            flag.TextWrapping = TextWrapping.Wrap;
            body.Children.Add(flag);
        }

        Control content = SpriteImages.IconCard(_sprites, body, entry.Species); // V149-6 one text edge; V178-3 slot-size icon
        if (_starsOn)
        {
            var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 4 };
            grid.Children.Add(content);
            var star = StarButton(entry);
            Grid.SetColumn(star, 1);
            grid.Children.Add(star);
            content = grid;
        }

        var card = new Border { Child = content, Tag = VaultPage.Row(entry, _games) };
        card.Classes.Add("slot");
        if (!entry.Legal)
        {
            card.Classes.Add("attention");
        }

        // V115-3b: no tooltip on a Vault card. One that opens under a resting cursor (a card built by a deposit sits under it)
        // swallowed the next real mouse press, so the card never started a drag; the flag note is printed on the card instead.
        Wire(card, new VaultItemRef(entry.Id), true);
        return card;
    }

    /// <summary>V149-3: the star at a Vault card's top right, filled in the accent when starred. A button press never reaches the card
    /// (Button handles the pointer), so starring does not pick the card up. No tooltip (V115-3b); the automation name says what it does.</summary>
    private Button StarButton(VaultEntry entry)
    {
        var icon = Ui.Icon("Star", 16, fill: entry.Starred);
        icon.Bind(Avalonia.Controls.Primitives.TemplatedControl.ForegroundProperty, icon.GetResourceObservable(entry.Starred ? "TgAccentBrush" : "TgMutedBrush"));
        var star = new Button { Content = icon, Name = "VaultStarButton", Tag = entry.Starred, Padding = new Thickness(4), VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, -12, -4, 0) }; // keeps the 40 px hit target while the star's ink lines up with the name (V149-6: -8 sat 3.6 px low) and the card's 9 px inset
        star.Classes.Add("ghost");
        Avalonia.Automation.AutomationProperties.SetName(star, (entry.Starred ? "Unstar " : "Star ") + entry.SpeciesName);
        star.Click += (_, _) => ToggleStar(entry.Id, !entry.Starred);
        return star;
    }

    internal void ToggleStar(string id, bool starred)
    {
        var result = VaultService.SetStarred(_libraryRoot, id, starred, _log);
        if (!result.Ok)
        {
            _status.Text = result.Message;
            return;
        }

        BuildVault();
        Highlight();
    }

    internal IReadOnlyList<bool> StarMarks => _vaultList.GetVisualDescendants().OfType<Button>().Where(b => b.Name == "VaultStarButton").Select(b => b.Tag is true).ToList();

    internal void ShowStarredOnly(bool on) => _starredOnly.IsChecked = on;

    // ---- V121-7: the editor replaces the box pane ----

    private void OpenEditor()
    {
        if (_selected is not VaultItemRef item)
        {
            _status.Text = "Click a Pokémon in the Vault first, then press Edit a copy.";
            return;
        }

        var opened = VaultEditor.Open(_libraryRoot, item.Id, _log);
        if (opened is not { Ok: true, Form: { } form })
        {
            _status.Text = opened.Message;
            return;
        }

        _editingId = item.Id;
        _editor = new VaultEditorPanel(_libraryRoot, form, _now, _log, _games);
        _editor.Saved += result =>
        {
            CloseEditor();
            _status.Text = result.Message;
        };
        _editor.Closed += CloseEditor;
        _saveCard.Child = _editor;
        _editButton.IsEnabled = false;
        _status.Text = "";
        BuildVault();
        UpdateLineage();
        UpdateStats();
        UpdateAbility();
        UpdateOrigin();
        UpdateMoves();
        UpdateRibbons();
    }

    private void CloseEditor()
    {
        _editor = null;
        _editingId = null;
        _saveCard.Child = _right;
        _editButton.IsEnabled = true;
        _selected = null;
        BuildVault();
        UpdateLineage();
        UpdateStats();
        UpdateAbility();
        UpdateOrigin();
        UpdateMoves();
        UpdateRibbons();
    }

    internal VaultEditorPanel? Editor => _editor;

    internal bool ExportButtonShown => _exportButton.GetVisualParent() is not null;

    internal bool EditButtonShown => _editButton.GetVisualParent() is not null;

    internal void PressEdit() => OpenEditor();

    internal const string UnreadableLine = "Tallgrass cannot read this save. Save once in the game, then come back.";

    private VaultSaveView? ReadSave(LibraryEntry game)
    {
        try
        {
            return VaultService.ReadSave(RomPath(game), _loadSave);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException)
        {
            AppDiagnostics.Log.Error($"the save of {game.Title} could not be read for the Vault", ex);
            return null;
        }
    }

    /// <summary>V200-19 LF4 G4: the Vault opens on the most recently played game (its last session or its save, as Home's Recently played
    /// counts) whose save can be read; it opened on the first title, a blank Crystal save, and showed no slots. No readable save: the most
    /// recent game, which shows the one-line notice.</summary>
    private int DefaultGameIndex()
    {
        var lastPlayed = LibraryCards.LastPlayedLookup(_libraryRoot);
        DateTimeOffset At(LibraryEntry g)
        {
            var (played, saved) = (lastPlayed(g), LibraryCards.SavedAtOf(_libraryRoot, g));
            return (played > saved ? played : saved ?? played) ?? DateTimeOffset.MinValue;
        }

        var order = _games.Select((g, i) => (Game: g, Index: i)).OrderByDescending(x => At(x.Game)).ToList(); // stable: ties stay by title
        return order.FirstOrDefault(x => ReadSave(x.Game) is not null, order[0]).Index;
    }

    private void BuildSave()
    {
        _saveHost.Children.Clear();
        _refs.RemoveAll(r => r.Ref is SlotRef);
        _reasons.Clear();
        UpdateIntoVault();
        if (CurrentGame is not { } game)
        {
            return;
        }

        if (ReadSave(game) is not { } view)
        {
            // V200-19 LF4 G4: one plain line (the picker above names the game).
            _saveHost.Children.Add(new TextBlock { Text = UnreadableLine, Name = "VaultUnreadable", TextWrapping = TextWrapping.Wrap });
            return;
        }

        var rom = RomPath(game);
        var columns = view.SlotsPerBox % 6 == 0 ? 6 : 5;
        // V200-19 LF B3 (look rule 10): the catalogue title, never the ROM's file or header name (view.Title is the file's name).
        _saveHost.Children.Add(Ui.Strong($"{game.Title} (Gen {view.Generation})"));
        _saveHost.Children.Add(Ui.Muted("Party"));
        var party = BoxGrid(columns, BoxGridPanel.PartyCellHeight, party: true);
        _partyScale = new PixelGroup(SpriteImages.PartyFrontSlot); // V200-19 LF5 H3c: the party's fronts at one whole multiple
        for (var i = 0; i < view.Party.Count; i++)
        {
            party.Children.Add(SlotCard(view.Party[i], view.Generation, new SlotRef(rom, VaultService.Party, i), party: true));
        }

        _saveHost.Children.Add(party);

        _box = Math.Clamp(_box, 0, Math.Max(0, view.BoxCount - 1));
        var nav = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new Thickness(0, 4, 0, 0) };
        var previous = Ui.BoxArrow(forward: false);
        var next = Ui.BoxArrow(forward: true);
        previous.IsEnabled = _box > 0;
        next.IsEnabled = _box < view.BoxCount - 1;
        previous.Click += (_, _) => ShowBox(_box - 1);
        next.Click += (_, _) => ShowBox(_box + 1);
        var boxLabel = Ui.Strong($"Box {_box + 1} of {view.BoxCount}");
        boxLabel.Width = 104;
        boxLabel.TextAlignment = TextAlignment.Center;
        boxLabel.VerticalAlignment = VerticalAlignment.Center;
        nav.Children.Add(previous);
        nav.Children.Add(boxLabel);
        nav.Children.Add(next);
        _saveHost.Children.Add(nav);

        var grid = BoxGrid(columns);
        for (var s = 0; s < view.Boxes[_box].Count; s++)
        {
            grid.Children.Add(SlotCard(view.Boxes[_box][s], view.Generation, new SlotRef(rom, _box, s)));
        }

        _saveHost.Children.Add(grid);
    }

    private static BoxGridPanel BoxGrid(int columns, double rowHeight = BoxGridPanel.CellHeight, bool party = false)
    {
        // V150-5: -4 takes back the slot cards' own 4 px margin, so the grid's outer edges line up with the labels above it.
        var grid = new BoxGridPanel { Columns = columns, RowHeight = rowHeight, Party = party, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(-4) };
        grid.Classes.Add("boxgrid");
        return grid;
    }

    private void ShowBox(int box)
    {
        _box = box;
        BuildSave();
    }

    /// <summary>One box or party slot as a card: name, level, type chips. An empty slot is a bare outline that only takes drops.</summary>
    private Border SlotCard(VaultSlotView slot, int generation, SlotRef reference, bool party = false)
    {
        // V175-3V: 96 tall (was 72) so the icon draws at 2x above the name: 64 + 4 + a tiny line + 4 padding and the 1 px edge.
        var card = new Border { Height = (party ? BoxGridPanel.PartyCellHeight : BoxGridPanel.CellHeight) - 8, Margin = new Thickness(4), Tag = slot.Empty ? "(empty)" : slot.Label };
        card.Classes.Add("slot");
        if (slot.Empty)
        {
            // V174-3: no "Empty" word in each free slot (a near-empty box read as a wall of 30 words); the outline alone shows the slot.
            card.Classes.Add("empty");
            Avalonia.Automation.AutomationProperties.SetName(card, "Empty slot");
        }
        else if (party && !slot.Egg)
        {
            card.Child = PartyBody(slot, generation);
            ToolTip.SetTip(card, slot.Label);
        }
        else
        {
            var body = new StackPanel { Spacing = 4 };
            var name = Ui.Small(slot.Egg ? "Egg" : slot.Name);
            name.Classes.Add("itemname");
            name.TextTrimming = TextTrimming.CharacterEllipsis;
            body.Children.Add(name);
            if (!slot.Egg)
            {
                body.Children.Add(Ui.Text($"Lv{slot.Level}" + (slot.Shiny ? " - shiny" : ""), "tiny", "muted"));
                body.Children.Add(Chips(VaultPage.Types(generation, slot.Species)));
            }

            // V148-5: a narrow box grid (BoxGridPanel "compact") shows the icon above the name instead; the theme picks one body.
            var wide = SpriteImages.IconBeside(_sprites, body, slot.Egg ? 0 : slot.Species);
            wide.Classes.Add("slotwide");
            var shortName = Ui.Text(slot.Egg ? "Egg" : slot.Name, "tiny");
            shortName.TextTrimming = TextTrimming.CharacterEllipsis;
            shortName.HorizontalAlignment = HorizontalAlignment.Center;
            shortName.VerticalAlignment = VerticalAlignment.Center; // with no icon the name sits mid-slot
            var compact = SpriteImages.IconAbove(_sprites, shortName, slot.Egg ? 0 : slot.Species);
            compact.Classes.Add("slotcompact");
            card.Child = new Panel { Children = { wide, compact } };

            ToolTip.SetTip(card, slot.Label);
        }

        Wire(card, reference, !slot.Empty);
        return card;
    }

    /// <summary>V200-19 LF B3 (look rule 11): a party slot's body, one look at every grid width: the species' front picture at 1x (64 or 80
    /// epx, whole device pixels; Gen 4 from the library's DS game, as the game page's party cards) or the first type's emblem where the
    /// library has none, above the name and level. The box icon's 32 px frame had no Gen 4 picture, so a Platinum party showed names only.</summary>
    private PixelGroup? _partyScale;

    private StackPanel PartyBody(VaultSlotView slot, int generation)
    {
        // V200-19 LF3 F2 (look rule 11): the trimmed front at the party size (whole-number scale, at least 96 epx; Turtwig 3x) in the
        // fixed 160 slot, centred on the slot's foot; the 1x frame drew the Pokémon about 42 px tall.
        var types = VaultPage.Types(generation, slot.Species);
        var slotBox = SpriteImages.PartyFrontInSlot(_sprites, slot.Species, slot.Shiny,
            TypeLook.Emblem(types.Count > 0 ? types[0] : "Normal", SpriteImages.PartyFrontMin), out var picture, _partyScale);
        picture.Name = "PartySlotPicture";
        slotBox.HorizontalAlignment = HorizontalAlignment.Center;
        var name = Ui.Small(slot.Name);
        name.Classes.Add("itemname");
        name.TextTrimming = TextTrimming.CharacterEllipsis;
        name.HorizontalAlignment = HorizontalAlignment.Center;
        var level = Ui.Text($"Lv{slot.Level}" + (slot.Shiny ? " - shiny" : ""), "tiny", "muted");
        level.HorizontalAlignment = HorizontalAlignment.Center;
        var body = new StackPanel { Spacing = 4, VerticalAlignment = VerticalAlignment.Center };
        body.Children.Add(slotBox);
        body.Children.Add(name);
        body.Children.Add(level);
        return body;
    }

    /// <summary>Hooks one card up as clickable, droppable and (when it holds a Pokemon) draggable.</summary>
    private void Wire(Border tile, VaultRef reference, bool canPick)
    {
        tile.Cursor = canPick ? new Cursor(StandardCursorType.Hand) : Cursor.Default;
        _refs.Add((tile, reference));
        if (reference is not VaultItemRef)
        {
            AllowDrop(tile, reference, tile);
        }

        if (canPick)
        {
            tile.PointerPressed += (_, e) =>
            {
                if (e.GetCurrentPoint(tile).Properties.IsLeftButtonPressed)
                {
                    _pressed = (reference, e.GetPosition(this), e);
                }
            };
            tile.PointerMoved += (_, e) => CrashNet.SafeAsync(async () =>
            {
                if (_pressed is { } p && p.Ref == reference && !_dragging && Math.Abs((e.GetPosition(this) - p.Start).X) + Math.Abs((e.GetPosition(this) - p.Start).Y) > 6)
                {
                    await StartDragAsync(p.Args, reference);
                }
            });
        }

        tile.PointerReleased += (_, _) =>
        {
            _pressed = null;
            if (!_dragging)
            {
                Click(reference);
            }
        };
    }

    // ---- drag and click ----

    private async Task StartDragAsync(PointerPressedEventArgs e, VaultRef source)
    {
        _dragging = true;
        _reasons.Clear();
        try
        {
            var data = new DataTransfer();
            data.Add(DataTransferItem.CreateText("tallgrass-vault"));
            _selected = source;
            Highlight();
            await DragDrop.DoDragDropAsync(e, data, DragDropEffects.Move);
        }
        finally
        {
            _dragging = false;
            _pressed = null;
        }
    }

    private readonly HashSet<(VaultRef, VaultRef)> _checking = [];

    /// <summary>Test-only: completes when the last hover check has been stored.</summary>
    internal Task LastHoverCheck { get; private set; } = Task.CompletedTask;

    /// <summary>The cached answer for a hovered target, or false after starting the background check that will store it.</summary>
    internal bool TryHover(VaultRef source, VaultRef target, out string? reason)
    {
        if (_reasons.TryGetValue((source, target), out reason))
        {
            return true;
        }

        CheckInBackground(source, target);
        return false;
    }

    private void CheckInBackground(VaultRef source, VaultRef target)
    {
        if (_checking.Add((source, target)))
        {
            _status.Text = "Checking...";
            LastHoverCheck = CheckAsync(source, target);
        }
    }

    private async Task CheckAsync(VaultRef source, VaultRef target)
    {
        try
        {
            var reason = await Task.Run(() => Compute(source, target));
            if (Equals(_selected, source))
            {
                _reasons[(source, target)] = reason;
                _status.Text = reason ?? "";
            }
        }
        finally
        {
            _checking.Remove((source, target));
        }
    }

    private void AllowDrop(Control control, VaultRef target, Border? highlight = null)
    {
        DragDrop.SetAllowDrop(control, true);
        void Mark(bool? allowed)
        {
            highlight?.Classes.Set("over", allowed == true);
            highlight?.Classes.Set("refused", allowed == false);
        }

        control.AddHandler(DragDrop.DragOverEvent, (_, e) =>
        {
            e.Handled = true;
            if (_selected is not { } source)
            {
                e.DragEffects = DragDropEffects.None;
                return;
            }

            // Review L9: the first look at a target reads saves and runs checks, so it happens off the UI thread; until it
            // answers the target is refused with "Checking..." and the next mouse move uses the cached answer.
            if (!TryHover(source, target, out var reason))
            {
                e.DragEffects = DragDropEffects.None;
                return;
            }

            e.DragEffects = reason is null ? DragDropEffects.Move : DragDropEffects.None;
            Mark(reason is null);
            if (reason is not null)
            {
                _status.Text = reason;
            }
        });
        control.AddHandler(DragDrop.DragLeaveEvent, (_, _) => Mark(null));
        control.AddHandler(DragDrop.DropEvent, (_, e) =>
        {
            e.Handled = true;
            Mark(null);
            if (_selected is { } source)
            {
                MoveTo(source, target);
            }
        });
    }

    private void Click(VaultRef reference)
    {
        if (_selected is null)
        {
            if (reference is VaultListRef)
            {
                _status.Text = "Pick a Pokémon first (click it), then click here.";
                return;
            }

            if (reference is SlotRef slot && SlotLabel(slot).Length == 0)
            {
                return; // an empty slot with nothing selected
            }

            _selected = reference;
            _status.Text = "Selected. Now click a free slot, or the button that moves it into the Vault. Click it again to let go.";
            Highlight();
            return;
        }

        ClickTarget(reference);
    }

    private void ClickTarget(VaultRef target)
    {
        if (_selected is not { } source)
        {
            _status.Text = "Pick a Pokémon first (click it), then click where it goes.";
            return;
        }

        if (Equals(source, target))
        {
            _selected = null;
            _status.Text = "";
            Highlight();
            return;
        }

        MoveTo(source, target);
    }

    /// <summary>V144-5: "Put selected in Vault" is the bright primary only while a Pokemon from a save is picked up; with no game with a
    /// save there is nothing to pick, so it is off. Otherwise a plain button that says what to do when pressed.</summary>
    private void UpdateIntoVault()
    {
        _intoVault.IsEnabled = _games.Count > 0;
        _intoVault.Classes.Set("primary", _selected is SlotRef);
    }

    internal bool PutInVaultIsPrimary => _intoVault.Classes.Contains("primary");

    internal bool PutInVaultEnabled => _intoVault.IsEnabled;

    internal bool EditAndExportVisible => _editButton.IsVisible && _exportButton.IsVisible;

    internal bool FindDuplicatesEnabled => _dupesButton?.IsEnabled == true;

    /// <summary>V145-3 test seam: null when the window passed no Compare two (Classic), else whether it can be pressed.</summary>
    internal bool? CompareTwoEnabled => _compareButton?.IsEnabled;

    /// <summary>V148-4 test seam: null when the window passed no Tidy boxes (Classic), else whether it can be pressed.</summary>
    internal bool? TidyBoxesEnabled => _tidyButton?.IsEnabled;

    internal string FindDuplicatesNote => _dupesButton is not null && _dupesNote.IsVisible ? _dupesNote.Text ?? "" : "";

    internal Thickness VaultListMargin => _vaultList.Margin;

    private string SlotLabel(SlotRef slot) =>
        _refs.Where(r => Equals(r.Ref, slot)).Select(r => (r.Control as Border)?.Tag as string).FirstOrDefault() is { } t && t != "(empty)" ? t : "";

    private void Highlight()
    {
        UpdateIntoVault();
        UpdateLineage();
        UpdateStats();
        UpdateAbility();
        UpdateOrigin();
        UpdateMoves();
        UpdateRibbons();
        foreach (var (control, reference) in _refs)
        {
            if (control is Border border)
            {
                border.Classes.Set("selected", Equals(reference, _selected));
            }
        }
    }

    // ---- Cross-gen living journey lineage strip ----

    private void UpdateLineage()
    {
        var id = _editor is null && _selected is VaultItemRef item ? item.Id : null;
        var entry = id is null ? null : _entries.FirstOrDefault(e => e.Id == id);
        var journey = entry is null ? "" : PokemonLineage.FormatJourney(entry, _allGames);
        if (entry is null || string.IsNullOrWhiteSpace(journey))
        {
            _lineageCard.Child = null;
            _lineageCard.IsVisible = false;
            return;
        }

        var panel = new StackPanel { Spacing = 8 };
        var header = new WrapPanel { ItemSpacing = 8, LineSpacing = 4 };
        header.Children.Add(Ui.H3("Journey"));
        var badge = PokemonLineage.FormatBadge(entry);
        if (!string.IsNullOrWhiteSpace(badge))
        {
            var chip = new Border
            {
                Name = "VaultLineageBadge",
                VerticalAlignment = VerticalAlignment.Center,
                Child = Ui.Small(badge),
            };
            chip.Classes.Add("chip");
            header.Children.Add(chip);
        }

        panel.Children.Add(header);
        var line = Ui.Small($"Journey: {journey}");
        line.Name = "VaultLineageText";
        line.TextWrapping = TextWrapping.Wrap;
        panel.Children.Add(line);
        _lineageCard.Child = panel;
        _lineageCard.IsVisible = true;
    }

    /// <summary>Test seam: whether the cross-gen lineage card is visible.</summary>
    internal bool LineageVisible => _lineageCard.IsVisible;

    /// <summary>Test seam: every text on the cross-gen lineage card; empty while hidden.</summary>
    internal IReadOnlyList<string> LineageTexts => _lineageCard.IsVisible && _lineageCard.Child is { } child
        ? [.. child.GetLogicalDescendants().OfType<TextBlock>().Select(t => t.Text ?? "")] : [];

    // ---- V147-3: stat and IV card ----

    /// <summary>Shows the stat card for the picked Vault Pokemon (not while the editor is open); hidden otherwise. The file is read off
    /// the UI thread, only when the pick changes.</summary>
    private void UpdateStats()
    {
        if (!_statsOn)
        {
            return;
        }

        var id = _editor is null && _selected is VaultItemRef item ? item.Id : null;
        if (id == _statId && _statCard.IsVisible == (id is not null))
        {
            return;
        }

        _statId = id;
        var entry = id is null ? null : _entries.FirstOrDefault(e => e.Id == id);
        _statLoad = Task.CompletedTask;
        _statCard.Child = entry is null ? null : VaultStatCard.Build(entry, null, reading: true);
        if (entry is not null)
        {
            _statLoad = LoadStatsAsync(entry);
        }

        _statCard.IsVisible = _statCard.Child is not null;
    }

    private async Task LoadStatsAsync(VaultEntry entry)
    {
        StatCard? card;
        try
        {
            card = await Task.Run(() => StatCards.ForVault(_libraryRoot, entry));
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            card = null; // a PKHeX parse fault shows "could not be read", never "reading" forever
        }

        if (_statId == entry.Id)
        {
            _statCard.Child = VaultStatCard.Build(entry, card, characteristic: _characteristicOn);
        }
    }

    /// <summary>V147-3 test seam: completes when the stat card has its content.</summary>
    internal Task StatLoad => _statLoad;

    /// <summary>V147-3 test seam: every text on the stat card; empty while it is hidden.</summary>
    internal IReadOnlyList<string> StatTexts => _statCard.IsVisible && _statCard.Child is { } child
        ? [.. child.GetLogicalDescendants().OfType<TextBlock>().Select(t => t.Text ?? "")] : [];

    // ---- V150-2: ability card ----

    /// <summary>Shows the ability card for the picked Vault Pokemon (not while the editor is open); hidden otherwise. Reads the file off
    /// the UI thread, only when the pick changes.</summary>
    private void UpdateAbility()
    {
        if (!_abilityOn)
        {
            return;
        }

        var id = _editor is null && _selected is VaultItemRef item ? item.Id : null;
        if (id == _abilityId && _abilityCard.IsVisible == (id is not null))
        {
            return;
        }

        _abilityId = id;
        var entry = id is null ? null : _entries.FirstOrDefault(e => e.Id == id);
        _abilityLoad = Task.CompletedTask;
        _abilityCard.Child = entry is null ? null : VaultAbilityCard.Build(entry, null, reading: true);
        if (entry is not null)
        {
            _abilityLoad = LoadAbilityAsync(entry);
        }

        _abilityCard.IsVisible = _abilityCard.Child is not null;
    }

    private async Task LoadAbilityAsync(VaultEntry entry)
    {
        AbilityCard? card;
        try
        {
            card = await Task.Run(() => AbilityReader.ForVault(_libraryRoot, entry));
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            card = null; // a PKHeX parse fault shows "could not be read", never "reading" forever
        }

        if (_abilityId == entry.Id)
        {
            _abilityCard.Child = VaultAbilityCard.Build(entry, card);
        }
    }

    /// <summary>V150-2 test seam: completes when the ability card has its content.</summary>
    internal Task AbilityLoad => _abilityLoad;

    /// <summary>V150-2 test seam: every text on the ability card; empty while it is hidden.</summary>
    internal IReadOnlyList<string> AbilityTexts => _abilityCard.IsVisible && _abilityCard.Child is { } child
        ? [.. child.GetLogicalDescendants().OfType<TextBlock>().Select(t => t.Text ?? "")] : [];

    // ---- V150-3: where it came from card ----

    /// <summary>Shows the origin card for the picked Vault Pokemon (not while the editor is open); hidden otherwise. Reads the file off
    /// the UI thread, only when the pick changes.</summary>
    private void UpdateOrigin()
    {
        if (!_originOn)
        {
            return;
        }

        var id = _editor is null && _selected is VaultItemRef item ? item.Id : null;
        if (id == _originId && _originCard.IsVisible == (id is not null))
        {
            return;
        }

        _originId = id;
        var entry = id is null ? null : _entries.FirstOrDefault(e => e.Id == id);
        _originLoad = Task.CompletedTask;
        _originCard.Child = entry is null ? null : VaultOriginCard.Build(entry, null, reading: true);
        if (entry is not null)
        {
            _originLoad = LoadOriginAsync(entry);
        }

        _originCard.IsVisible = _originCard.Child is not null;
    }

    private async Task LoadOriginAsync(VaultEntry entry)
    {
        OriginCard? card;
        try
        {
            card = await Task.Run(() => OriginReader.ForVault(_libraryRoot, entry));
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            card = null; // a PKHeX parse fault shows "could not be read", never "reading" forever
        }

        if (_originId == entry.Id)
        {
            _originCard.Child = VaultOriginCard.Build(entry, card);
        }
    }

    /// <summary>V150-3 test seam: completes when the origin card has its content.</summary>
    internal Task OriginLoad => _originLoad;

    /// <summary>V150-3 test seam: every text on the origin card; empty while it is hidden.</summary>
    internal IReadOnlyList<string> OriginTexts => _originCard.IsVisible && _originCard.Child is { } child
        ? [.. child.GetLogicalDescendants().OfType<TextBlock>().Select(t => t.Text ?? "")] : [];

    // ---- V149-4: move reminder card ----

    /// <summary>Shows the move card for the picked Vault Pokemon (not while the editor is open); hidden otherwise. Reads the file off
    /// the UI thread, only when the pick changes.</summary>
    private void UpdateMoves()
    {
        if (!_movesOn)
        {
            return;
        }

        var id = _editor is null && _selected is VaultItemRef item ? item.Id : null;
        if (id == _moveId && _moveCard.IsVisible == (id is not null))
        {
            return;
        }

        _moveId = id;
        var entry = id is null ? null : _entries.FirstOrDefault(e => e.Id == id);
        _moveLoad = Task.CompletedTask;
        _moveCard.Child = entry is null ? null : VaultMoveCard.Build(entry, null, reading: true);
        if (entry is not null)
        {
            _moveLoad = LoadMovesAsync(entry);
        }

        _moveCard.IsVisible = _moveCard.Child is not null;
    }

    private async Task LoadMovesAsync(VaultEntry entry)
    {
        MoveReminderCard? card;
        try
        {
            card = await Task.Run(() => MoveReminder.ForVault(_libraryRoot, entry));
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            card = null; // a PKHeX parse fault shows "could not be read", never "reading" forever
        }

        if (_moveId == entry.Id)
        {
            _moveCard.Child = VaultMoveCard.Build(entry, card);
        }
    }

    /// <summary>V149-4 test seam: completes when the move card has its content.</summary>
    internal Task MoveLoad => _moveLoad;

    /// <summary>V149-4 test seam: every text on the move card (chips, labels, buttons); empty while it is hidden.</summary>
    internal IReadOnlyList<string> MoveTexts => _moveCard.IsVisible && _moveCard.Child is { } child
        ? [.. child.GetLogicalDescendants().OfType<TextBlock>().Select(t => t.Text ?? "")] : [];

    /// <summary>V149-4 test seam: the move card's "Show all" buttons.</summary>
    internal IReadOnlyList<Button> MoveMoreButtons => _moveCard.IsVisible && _moveCard.Child is { } card
        ? [.. card.GetLogicalDescendants().OfType<Button>().Where(b => b.IsVisible)] : [];

    // ---- V145-5: ribbon checklist card ----

    /// <summary>Shows the ribbon card for the picked Vault Pokemon (not while the editor is open); hidden otherwise. Reads the file
    /// only when the pick changes.</summary>
    private void UpdateRibbons()
    {
        if (!_ribbonsOn)
        {
            return;
        }

        var id = _editor is null && _selected is VaultItemRef item ? item.Id : null;
        if (id == _ribbonId && _ribbonCard.IsVisible == (id is not null))
        {
            return;
        }

        _ribbonId = id;
        var entry = id is null ? null : _entries.FirstOrDefault(e => e.Id == id);
        _ribbonLoad = Task.CompletedTask;
        if (entry is null)
        {
            _ribbonCard.Child = null;
        }
        else if (entry.Generation is > 0 and < 3)
        {
            _ribbonCard.Child = RibbonCard(entry, null);
        }
        else
        {
            // The file read and ribbon flags go off the UI thread (V145-8 review blocker 2); the card shows its title meanwhile.
            _ribbonCard.Child = RibbonCard(entry, null, reading: true);
            _ribbonLoad = LoadRibbonsAsync(entry);
        }

        _ribbonCard.IsVisible = _ribbonCard.Child is not null;
    }

    private async Task LoadRibbonsAsync(VaultEntry entry)
    {
        RibbonChecklist? list;
        try
        {
            list = await Task.Run(() => RibbonChecklists.ForVault(_libraryRoot, entry));
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            // A PKHeX parse fault falls back to the "could not be read" card instead of "reading" forever (1.45 re-pass minor).
            list = null;
        }

        if (_ribbonId == entry.Id)
        {
            _ribbonCard.Child = RibbonCard(entry, list);
        }
    }

    private StackPanel RibbonCard(VaultEntry entry, RibbonChecklist? list, bool reading = false)
    {
        var card = new StackPanel { Spacing = 12 };
        card.Children.Add(Ui.H3("Ribbons"));
        if (entry.Generation is > 0 and < 3)
        {
            card.Children.Add(Wrapped(Ui.Text($"{entry.SpeciesName} · {RibbonChecklists.Gen1Or2Reason}", "small", "muted")));
            return card;
        }

        if (reading)
        {
            card.Children.Add(Wrapped(Ui.Text($"{entry.SpeciesName} · reading its ribbons…", "small", "muted")));
            return card;
        }

        if (list is null)
        {
            card.Children.Add(Wrapped(Ui.Text($"{entry.SpeciesName} · its ribbons could not be read.", "small", "muted")));
            return card;
        }

        card.Children.Add(Ui.Small($"{list.PokemonName} · {list.HeldCount} held, {list.ToEarnCount} to earn"));
        var toEarn = list.ToEarn.ToList();
        if (toEarn.Count > 0)
        {
            var rows = new StackPanel { Spacing = 12, Name = "VaultRibbonToEarn" };
            rows.Children.Add(Ui.Text("To earn", "tiny", "dimmer"));
            rows.Children.AddRange(toEarn.Select(RibbonRow));
            card.Children.Add(rows);
        }
        else if (list.HeldCount == 0)
        {
            card.Children.Add(Wrapped(Ui.Text("No ribbon left to earn in its own generation's games.", "small", "muted")));
        }

        var held = list.Held.ToList();
        if (held.Count > 0)
        {
            // V146-1 (1.45 review): 24 px above "Held" after the To earn rows (12 px apart), so the label groups with its chips
            var block = new StackPanel { Spacing = 8, Name = "VaultRibbonHeldBlock", Margin = new Thickness(0, toEarn.Count > 0 ? 12 : 0, 0, 0) };
            block.Children.Add(Ui.Text("Held", "tiny", "dimmer"));
            var chips = new WrapPanel { Name = "VaultRibbonHeld" };
            foreach (var r in held)
            {
                // V146-2: each held chip leads with its ribbon glyph (C8 was 2 with text only)
                var content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
                // V146-2b: the ribbon's own picture from the player's Platinum where there is one (24 epx), else the glyph
                content.Children.Add(SpriteImages.WithRibbon(_sprites, RibbonLook.Glyph(RibbonHow.Kind(r.Name), 16), r.Name, r.Value, 24));
                content.Children.Add(Ui.Text(r.Max > 1 ? $"{r.Label} ({r.Value})" : r.Label, "small"));
                var chip = new Border { Child = content, Margin = new Thickness(0, 0, 8, 8) };
                chip.Classes.Add("chip");
                chips.Children.Add(chip);
            }

            block.Children.Add(chips);
            card.Children.Add(block);
        }

        if (list.Missed > 0)
        {
            card.Children.Add(Wrapped(Ui.Text(list.Missed == 1 ? "1 more was only awarded in games it has left behind."
                : $"{list.Missed} more were only awarded in games it has left behind.", "tiny", "muted")));
        }

        if (list.LaterNote is { } later)
        {
            card.Children.Add(Wrapped(Ui.Text(later, "tiny", "muted")));
        }

        return card;
    }

    private Control RibbonRow(RibbonCheck r)
    {
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), ColumnSpacing = 12 };
        var glyph = RibbonLook.Glyph(RibbonHow.Kind(r.Name), 24);
        glyph.VerticalAlignment = VerticalAlignment.Top;
        // the ribbon still to win is the next contest rank of a Hoenn counter
        row.Children.Add(SpriteImages.WithRibbon(_sprites, glyph, r.Name, Math.Min(r.Value + 1, 4), 32));
        var left = new StackPanel { Spacing = 4 };
        Grid.SetColumn(left, 1);
        left.Children.Add(Wrapped(Ui.Small(r.Label)));
        if (r.How.Length > 0)
        {
            left.Children.Add(Wrapped(Ui.Text(r.How, "tiny", "muted")));
        }

        var chip = new Border
        {
            Child = Ui.Tiny(r.Status == RibbonStatus.InProgress ? (r.Name.StartsWith("RibbonCountG3", StringComparison.Ordinal) ? $"Rank {r.Value} of {r.Max}" : $"{r.Value} of {r.Max}") : "Can earn"),
            VerticalAlignment = VerticalAlignment.Top,
        };
        chip.Classes.Add("chip");
        Grid.SetColumn(chip, 2);
        row.Children.Add(left);
        row.Children.Add(chip);
        return row;
    }

    private static TextBlock Wrapped(TextBlock block)
    {
        block.TextWrapping = TextWrapping.Wrap;
        return block;
    }

    /// <summary>V145-8 test seam: completes when the ribbon card has its content (the read runs off the UI thread).</summary>
    internal Task RibbonLoad => _ribbonLoad;

    /// <summary>V145-5 test seam: every text on the ribbon card; empty while it is hidden.</summary>
    internal IReadOnlyList<string> RibbonTexts => _ribbonCard.IsVisible && _ribbonCard.Child is { } child
        ? [.. child.GetLogicalDescendants().OfType<TextBlock>().Select(t => t.Text ?? "")] : [];

    /// <summary>V146-2 test seam: the kind of every ribbon glyph on the card, in order (To earn rows, then Held chips).</summary>
    internal IReadOnlyList<RibbonKind> RibbonGlyphs => _ribbonCard.IsVisible && _ribbonCard.Child is { } card
        ? [.. card.GetLogicalDescendants().OfType<Viewbox>().Where(v => v.Classes.Contains("ribbon-glyph")).Select(v => (RibbonKind)v.Tag!)] : [];
    // ---- moves ----

    /// <summary>Why <paramref name="source"/> cannot go to <paramref name="target"/> (plain English), or null when it can. Cached while
    /// one Pokemon is picked up, so a drag does not re-read the save on every mouse move.</summary>
    internal string? Reason(VaultRef source, VaultRef target)
    {
        if (_reasons.TryGetValue((source, target), out var cached))
        {
            return cached;
        }

        var reason = Compute(source, target);
        _reasons[(source, target)] = reason;
        return reason;
    }

    /// <summary>Exceptions a damaged, locked or newer-format file can raise inside a Vault read or move; they become a line on the
    /// page, never a crash (review M3b).</summary>
    private static bool IsFileProblem(Exception ex) =>
        ex is IOException or UnauthorizedAccessException or NewerSchemaException or CorruptManifestException or ArgumentException or InvalidOperationException or InvalidDataException;

    private string? Compute(VaultRef source, VaultRef target)
    {
        try
        {
            return ComputeCore(source, target);
        }
        catch (Exception ex) when (IsFileProblem(ex))
        {
            _log($"vault: could not check a move: {ex.Message}");
            return $"The Vault could not read a save or its own files just now ({ex.Message}). Nothing was changed; try again.";
        }
    }

    private string? ComputeCore(VaultRef source, VaultRef target)
    {
        if ((_gameRunning ?? PlayerProcessCheck.AnyPlayerRunningFromInstall)())
        {
            return VaultService.GameRunningMessage;
        }

        if (_syncing?.Invoke() == true)
        {
            return "Save sync is running right now. Try again in a moment.";
        }

        switch (source, target)
        {
            case (VaultItemRef item, SlotRef slot):
                if (slot.Box == VaultService.Party)
                {
                    return "The Vault puts Pokémon into boxes, not the party. Pick a free box slot.";
                }

                return VaultService.CheckWithdraw(_libraryRoot, item.Id, slot.RomPath, slot.Box, slot.Slot, _loadSave, () => false);
            case (SlotRef from, VaultListRef):
                var view = VaultService.ReadSave(from.RomPath, _loadSave);
                return view is { Party.Count: <= 1 } && from.Box == VaultService.Party
                    ? "That is the last Pokémon in the party; the game needs at least one."
                    : null;
            case (SlotRef from, SlotRef to):
                if (to.Box == VaultService.Party)
                {
                    return "Pokémon go into boxes, not the party. Pick a free box slot.";
                }

                return VaultService.CheckTransfer(from.RomPath, from.Box, from.Slot, to.RomPath, to.Box, to.Slot, _loadSave, () => false);
            case (VaultItemRef, VaultListRef):
                return "That Pokémon is already in the Vault.";
            default:
                return "That move is not possible.";
        }
    }

    /// <summary>Does the move, or says why not. Returns the line shown on the page.</summary>
    internal string MoveTo(VaultRef source, VaultRef target)
    {
        _reasons.Clear();
        string message;
        if (Reason(source, target) is { } reason)
        {
            message = reason;
        }
        else
        {
            using var moving = new MoveScope();
            var now = DateTimeOffset.Now;
            var running = _gameRunning;
            VaultMoveResult result;
            try
            {
                result = (source, target) switch
                {
                    (VaultItemRef item, SlotRef slot) => VaultService.Withdraw(_libraryRoot, item.Id, slot.RomPath, slot.Box, slot.Slot, _loadSave, _log, running),
                    (SlotRef from, VaultListRef) => VaultService.Deposit(_libraryRoot, from.RomPath, from.Box, from.Slot, now, _loadSave, _log, running),
                    (SlotRef from, SlotRef to) => VaultService.Transfer(_libraryRoot, from.RomPath, from.Box, from.Slot, to.RomPath, to.Box, to.Slot, now, _loadSave, _log, running),
                    _ => new VaultMoveResult(false, "That move is not possible."),
                };
            }
            catch (Exception ex) when (IsFileProblem(ex))
            {
                _log($"vault: move failed: {ex}");
                result = new VaultMoveResult(false, $"The move stopped ({ex.Message}). Check both games' saves before trying again; the service restores a save it could not finish writing.");
            }

            message = result.Ok && result.Backup is { } backup && !result.Message.Contains("Backups:", StringComparison.Ordinal)
                ? $"{result.Message} Save backed up first as {backup}."
                : result.Message;
        }

        _selected = null;
        _status.Text = message;
        BuildVault();
        BuildSave();
        UpdateLineage();
        UpdateStats(); // the moved Pokemon is no longer picked: no stale Stats or Ribbons card
        UpdateAbility();
        UpdateOrigin();
        UpdateMoves();
        UpdateRibbons();
        return message;
    }

    private static int _movesRunning;

    /// <summary>True while any Vault page is writing a move (task V16-3: the Link Room never starts then).</summary>
    internal static bool MoveRunning => Volatile.Read(ref _movesRunning) > 0;

    private sealed class MoveScope : IDisposable
    {
        public MoveScope() => Interlocked.Increment(ref _movesRunning);

        public void Dispose() => Interlocked.Decrement(ref _movesRunning);
    }

    // ---- test hooks ----

    /// <summary>Task V138-5: writes the Vault list as a CSV file and says where it went (or why not) on the status line.</summary>
    internal void ExportCsv()
    {
        var result = CollectionCsv.ExportVault(_libraryRoot, _now?.Invoke() ?? DateTimeOffset.Now, _log);
        // V138-6: the answer sits under the button (a narrow rail), so the long path becomes the file name.
        var message = result.File is null
            ? result.Message
            : result.Message.Replace($" to {result.File}.", $". Saved as {Path.GetFileName(result.File)} in the library's Exports folder.", StringComparison.Ordinal);
        _status.Text = "";
        _exportNote.Text = message;
    }

    /// <summary>V142-2: true when the filter block is on the page and visible.</summary>
    internal bool FiltersShown => _filterBox.GetVisualParent() is not null && _filterBox.IsVisible;

    /// <summary>V142-2: per control, null when it can be used, else the reason it is greyed out.</summary>
    internal (string? Pokerus, string? HiddenPower, string? Ribbons) FilterReasons =>
        (Why(_pokerusPick), Why(_hpPick), Why(_ribbonPick));

    /// <summary>Test-only: how many filter controls are on screen, and whether the single "none of these have it" line is.</summary>
    internal (int Rows, bool OneLine) FilterLayout => (_filterRows.Count(r => r.IsVisible), _filterNone.IsVisible);

    private static string? Why(ComboBox pick) => pick.IsEnabled ? null : ToolTip.GetTip(pick) as string ?? "";

    /// <summary>V142-2: picks by index, as the player would (0 = Any).</summary>
    internal void PickFilters(int pokerus = 0, int hiddenPower = 0, int ribbons = 0)
    {
        _pokerusPick.SelectedIndex = pokerus;
        _hpPick.SelectedIndex = hiddenPower;
        _ribbonPick.SelectedIndex = ribbons;
    }

    internal string FilterCountText => _filterCount.IsVisible ? _filterCount.Text ?? "" : "";

    internal string StatusText => string.IsNullOrEmpty(_exportNote.Text) ? _status.Text ?? "" : _exportNote.Text;

    internal IReadOnlyList<string> VaultRows => _vaultList.GetVisualDescendants().SelectMany(v => v is Border { Tag: string tag } ? [tag] : v is TextBlock t ? new[] { t.Text ?? "" } : Array.Empty<string>()).ToList();

    internal bool AnyVaultCardHasTip => _vaultList.GetVisualDescendants().OfType<Border>().Any(b => b.Tag is string && ToolTip.GetTip(b) is not null);

    internal IReadOnlyList<string> GameNames => _games.Select(g => g.Title).ToList();

    internal IReadOnlyList<string> SaveTexts => _saveHost.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text ?? "").ToList();

    internal IReadOnlyList<string> SlotLabels => _saveHost.GetVisualDescendants().OfType<Border>().Where(b => b.Tag is string).Select(b => (string)b.Tag!).ToList();

    internal void PickGame(int index) => _gamePicker.SelectedIndex = index;

    /// <summary>Task V17-4e3: Collection's Move to opens the Vault on the game that holds the Pokemon. False when no game has that title.</summary>
    internal bool PickGameByTitle(string title)
    {
        var index = _games.Select(g => g.Title).ToList().IndexOf(title);
        if (index < 0)
        {
            return false;
        }

        _gamePicker.SelectedIndex = index;
        return true;
    }

    /// <summary>LF3-7: the Game page's Open in Vault selects that game's save (by library file, so two games with one title stay apart).
    /// False when the game has no save the Vault lists.</summary>
    internal bool PickGameByFile(string libraryFileName)
    {
        var index = _games.Select(g => g.LibraryFileName).ToList().IndexOf(libraryFileName);
        if (index < 0)
        {
            return false;
        }

        _gamePicker.SelectedIndex = index;
        return true;
    }

    internal string SelectedGameTitle => _gamePicker.SelectedItem as string ?? "";

    internal void SelectBox(int box) => ShowBox(box);

    /// <summary>Test-only: the click path, as a person would take it.</summary>
    internal void ClickRef(VaultRef reference) => Click(reference);

    internal string RomOf(int gameIndex) => RomPath(_games[gameIndex]);
}
