using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Threading;
using Tallgrass.App.Theme;
using Tallgrass.Core;

namespace Tallgrass.App;

/// <summary>V200-32: the Nuzlocke run page, opened from a game's page. It fixes what live tracking missed (a catch sent to a box, a
/// faint, a lost encounter): add a catch, mark a death, mark a route used or failed, undo the last fix. Each fix is one journal entry
/// (<see cref="NuzlockeFixes"/>) and is saved at once to the run file the Player reads; the pause menu has the same four fixes.</summary>
/// <remarks>Review fixes: a game that is open keeps its own copy of the run and would save over a fix made here, so the fixes are off
/// (and refuse) while it runs and come back when it closes. Undo and the status line sit at the top (no scroll at 1100 x 720), and the
/// run shows its Pokémon as pictures (look rule 11): a card per living one, the graveyard under them, the chosen catch beside its picker.</remarks>
internal sealed class NuzlockeRunView : StackPanel
{
    private readonly string _libraryRoot;
    private readonly LibraryEntry _game;
    private readonly NuzlockeStore _store;
    private readonly string? _gameId;
    private readonly Func<bool> _gameRunning;
    private readonly SpriteImages? _sprites;
    private readonly Func<byte[], PKHeX.Core.SaveFile?>? _loadSave;
    private readonly DispatcherTimer _gameWatch = new() { Interval = TimeSpan.FromSeconds(2) };
    private readonly StackPanel _status = new();
    private readonly StackPanel _body = new() { Spacing = 16 };
    private readonly Decorator _catchPicture = new() { Width = SpriteImages.PartyFrontSize, Height = SpriteImages.PartyFrontSize, Name = "NuzlockeRunCatchPicture" };
    private bool _locked;
    private bool _buildingRules;
    private Task _graveyardMoveTask = Task.CompletedTask;
    private readonly ComboBox _species = Combo("NuzlockeRunSpecies", "Pokémon caught");
    private readonly ComboBox _catchPlace = Combo("NuzlockeRunCatchPlace", "Where it was caught");
    private readonly NumericUpDown _level = new()
    {
        Minimum = 1, Maximum = 100, Value = 5, Increment = 1, FormatString = "0", Name = "NuzlockeRunLevel", [AutomationProperties.NameProperty] = "Level",
    };
    private readonly ComboBox _living = Combo("NuzlockeRunLiving", "Pokémon that fainted");
    private readonly ComboBox _routePlace = Combo("NuzlockeRunRoutePlace", "Route to mark");
    private string? _liveMapId;
    private int _generation = 3;
    private List<string> _placeKeys = [];
    private List<NuzlockeMon> _alive = [];

    /// <param name="gameRunning">True while the game has a player window (the fixes are off then); null: never.</param>
    /// <param name="sprites">The library's Pokémon pictures; null or none: the type emblem stands in.</param>
    /// <param name="loadSave">Optional save loader override for tests.</param>
    public NuzlockeRunView(string libraryRoot, LibraryEntry game, Func<bool>? gameRunning = null, SpriteImages? sprites = null, Func<byte[], PKHeX.Core.SaveFile?>? loadSave = null)
    {
        ArgumentNullException.ThrowIfNull(game);
        _libraryRoot = libraryRoot;
        _game = game;
        _store = new NuzlockeStore(libraryRoot);
        _gameId = RunIdFor(_store, game);
        _gameRunning = gameRunning ?? (() => false);
        _sprites = sprites;
        _loadSave = loadSave;
        // The closed box asks for a null item when nothing is chosen (the last living Pokémon fainted): an empty line then.
        _species.ItemTemplate = new FuncDataTemplate<object?>((o, _) => o is int s ? SpriteImages.WithIcon(_sprites, Ui.Text(NuzlockeFixes.SpeciesName(s)), s) : new TextBlock());
        _living.ItemTemplate = new FuncDataTemplate<object?>((o, _) => o is NuzlockeMon m
            ? SpriteImages.WithIcon(_sprites, Ui.Text(m.Level > 0 ? $"{m.SpeciesName} (Lv{m.Level})" : m.SpeciesName), m.Species) : new TextBlock());
        _species.SelectionChanged += (_, _) => ShowCatchPicture();
        _gameWatch.Tick += (_, _) => CrashNet.Safe(CheckGame);
        AttachedToVisualTree += (_, _) => _gameWatch.Start();
        DetachedFromVisualTree += (_, _) => _gameWatch.Stop();
        Spacing = 8;
        Children.Add(Ui.PageHeader("Nuzlocke run", $"{game.Title}: fix what live tracking missed. Each fix is saved at once, and Undo takes back the last one."));
        Children.Add(_status);
        Children.Add(_body);
        Run = Load();
        _locked = _gameRunning();
        Rebuild();
    }

    /// <summary>Looks again whether the game is open (every 2 s while the page shows): the fixes go off when it starts and come back,
    /// with the run read fresh, when it closes.</summary>
    internal void CheckGame()
    {
        var running = _gameRunning();
        if (running == _locked)
        {
            return;
        }

        _locked = running;
        Run = Load();
        if (!running && StatusIsProblem)
        {
            Say("The game is closed, so you can fix its run here again.", false);
        }

        Rebuild();
    }

    /// <summary>The run on disk (null when the game has none).</summary>
    internal NuzlockeState? Run { get; private set; }

    internal string Status { get; private set; } = "";

    internal bool StatusIsProblem { get; private set; }

    internal string UndoText { get; private set; } = "";

    /// <summary>The map keys the two place pickers offer, in order: the run's own places, then the game's named maps.</summary>
    internal IReadOnlyList<string> PlaceKeys => _placeKeys;

    internal int SpeciesCount => NuzlockeFixes.SpeciesCount(_generation);

    /// <summary>The run's column as the Player's panel shows it.</summary>
    internal IReadOnlyList<string> RunLines => Run is null ? [] : [.. NuzlockePanelModel.Lines(Run, 60, liveMapId: _liveMapId).Select(l => l.Text)];

    internal void ChooseCatch(int species, string mapKey, int level)
    {
        _species.SelectedIndex = species - 1;
        _catchPlace.SelectedIndex = _placeKeys.IndexOf(mapKey);
        _level.Value = level;
    }

    internal void ChooseLiving(int monId) => _living.SelectedIndex = _alive.FindIndex(m => m.Id == monId);

    internal void ChoosePlace(string mapKey) => _routePlace.SelectedIndex = _placeKeys.IndexOf(mapKey);

    /// <summary>The Player keys a run "&lt;live map id&gt;-&lt;ROM file name&gt;"; the file name carries it (as on the Soul Link page).</summary>
    internal static string? RunIdFor(NuzlockeStore store, LibraryEntry game)
    {
        if (!Directory.Exists(store.FolderPath))
        {
            return null;
        }

        var name = Path.GetFileNameWithoutExtension(game.LibraryFileName);
        var suffix = "-" + new string([.. name.Select(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' ? c : '_')]) + ".json";
        return Directory.EnumerateFiles(store.FolderPath, "*" + suffix).Select(Path.GetFileNameWithoutExtension).Order(StringComparer.Ordinal).FirstOrDefault();
    }

    private NuzlockeState? Load()
    {
        try
        {
            return _gameId is null ? null : _store.Read(_gameId);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NewerSchemaException)
        {
            AppDiagnostics.Log.Error("nuzlocke run", ex);
            Say("The run file could not be read. Close the game and try again.", true);
            return null;
        }
    }

    private void Rebuild()
    {
        _body.Children.Clear();
        foreach (var kept in new Control[] { _species, _catchPlace, _level, _living, _routePlace, _catchPicture })
        {
            (kept.Parent as Panel)?.Children.Remove(kept); // the pickers are kept across rebuilds (their choice stays)
        }

        if (Run is not { } run)
        {
            _body.Children.Add(Ui.EmptyNote("Notebook", "No Nuzlocke run for this game yet. Turn Nuzlocke on in the game's pause menu and play a little, then come back."));
            return;
        }

        var map = run.Hack ? null : LiveMap.All.FirstOrDefault(m => run.GameId.StartsWith(m.Id + "-", StringComparison.Ordinal));
        _liveMapId = map?.Id;
        _generation = map?.Generation ?? 3;
        BuildPickers(run);

        // Undo first, so it and the status line above it are in the first screenful.
        UndoText = run.Fixes.Count > 0 ? $"Last fix: {NuzlockeFixes.Describe(run.Fixes[^1], _liveMapId)}" : "Undo: nothing to undo yet";
        var undo = ActionButton("NuzlockeRunUndo", "Undo last fix", "Undo the last fix", primary: false, Undo);
        undo.IsEnabled = !_locked && run.Fixes.Count > 0;
        var undoText = Ui.Text(UndoText);
        undoText.TextTrimming = Avalonia.Media.TextTrimming.CharacterEllipsis;
        var undoWords = new StackPanel { Spacing = 4, VerticalAlignment = VerticalAlignment.Center, Children = { Ui.H3("Undo"), undoText } };
        undo.VerticalAlignment = VerticalAlignment.Center;
        var undoRow = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 16 };
        Grid.SetColumn(undo, 1);
        undoRow.Children.Add(undoWords);
        undoRow.Children.Add(undo);
        _body.Children.Add(Ui.PageCard(undoRow));

        if (_locked)
        {
            var closed = Ui.Strong("Close the game to fix its run here. While it is open, use its pause menu: it has the same fixes.");
            closed.TextWrapping = Avalonia.Media.TextWrapping.Wrap;
            _body.Children.Add(closed);
        }

        var add = ActionButton("NuzlockeRunAddCatch", "Add catch", "Add this catch to the run", primary: true, AddCatch);
        add.IsEnabled = !_locked;
        var catchFields = new StackPanel { Spacing = 8 };
        // Pokémon and level on one line (a wrap put the level under the picker in the narrow column), the place under them.
        catchFields.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, Children = { Ui.Field("Pokémon", _species, 200), Ui.Field("Level", _level, 96) } });
        catchFields.Children.Add(Ui.Field("Where", _catchPlace, 308));
        catchFields.Children.Add(add);
        _catchPicture.VerticalAlignment = VerticalAlignment.Center;
        var catchRow = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 16 };
        Grid.SetColumn(catchFields, 1);
        catchRow.Children.Add(_catchPicture);
        catchRow.Children.Add(catchFields);
        ShowCatchPicture();

        var dead = ActionButton("NuzlockeRunMarkDead", "Mark fainted", "Mark this Pokémon fainted", primary: false, MarkDead);
        dead.IsEnabled = !_locked && _alive.Count > 0;
        var used = ActionButton("NuzlockeRunMarkUsed", "Mark used", "Mark this route's encounter used", primary: false, () => MarkRoute(false));
        var failed = ActionButton("NuzlockeRunMarkFailed", "Mark failed", "Mark this route's encounter failed", primary: false, () => MarkRoute(true));
        used.IsEnabled = failed.IsEnabled = !_locked;
        var routeButtons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        routeButtons.Children.Add(used);
        routeButtons.Children.Add(failed);

        var fixes = new StackPanel { Spacing = 16 };
        fixes.Children.Add(Ui.PageSection("Add a catch", Ui.Hint("For a catch live tracking did not see, such as one sent straight to a box."), catchRow));
        fixes.Children.Add(Ui.PageSection("Mark a death",
            Ui.Hint(_alive.Count > 0 ? "It moves to the graveyard." : "Every Pokémon in this run has fainted."),
            Ui.FieldRow(Ui.Field("Pokémon", _living, 280)),
            dead));
        fixes.Children.Add(Ui.PageSection("Mark a route",
            Ui.Hint("Used: the encounter is spent. Failed: it ran or fainted before you caught it."),
            Ui.FieldRow(Ui.Field("Where", _routePlace, 280)),
            routeButtons));
        fixes.Children.Add(BuildCustomRulesSection(run));

        var columns = new Grid { ColumnDefinitions = new ColumnDefinitions("3*,2*"), ColumnSpacing = 24 };
        var side = RunColumn(run);
        Grid.SetColumn(side, 1);
        columns.Children.Add(fixes);
        columns.Children.Add(side);
        _body.Children.Add(columns);
    }

    /// <summary>The run itself, as pictures: a card per living Pokémon (front at 2x), then the graveyard (box icons), then every
    /// line the Player's column shows, folded.</summary>
    private Border RunColumn(NuzlockeState run)
    {
        var alive = run.Mons.Where(m => m.Alive).ToList();
        var fallen = run.Mons.Where(m => !m.Alive).ToList();
        var team = new WrapPanel { ItemSpacing = 12, LineSpacing = 12 };
        foreach (var mon in alive)
        {
            var card = new StackPanel { Spacing = 4, Width = SpriteImages.PartyFrontSize };
            var picture = SpriteImages.FrontOr(_sprites, mon.Species, false, SpriteImages.PartyFrontSize, Emblem(mon.Species, SpriteImages.PartyFrontMin));
            picture.HorizontalAlignment = HorizontalAlignment.Center;
            card.Children.Add(new Panel { Height = SpriteImages.PartyFrontSize, Children = { picture } });
            var name = Ui.Strong(mon.SpeciesName);
            name.TextTrimming = Avalonia.Media.TextTrimming.CharacterEllipsis;
            card.Children.Add(name);
            var where = Ui.Text(MonLine(mon.Level, mon.Route), "tiny", "muted");
            where.TextTrimming = Avalonia.Media.TextTrimming.CharacterEllipsis;
            card.Children.Add(where);
            team.Children.Add(new Border { Name = $"NuzlockeRunMon{mon.Id}", Child = card });
        }

        var graveyard = new WrapPanel { ItemSpacing = 12, LineSpacing = 8 };
        foreach (var mon in fallen)
        {
            var text = new StackPanel { Spacing = 4 };
            text.Children.Add(Ui.Text(mon.SpeciesName));
            text.Children.Add(Ui.Text(MonLine(mon.DiedAtLevel > 0 ? mon.DiedAtLevel : mon.Level, mon.DiedOn ?? mon.Route), "tiny", "muted"));
            if (FormatDeathDetail(mon) is { } detail)
            {
                var killerLine = Ui.Text(detail, "tiny", "muted");
                killerLine.Name = $"NuzlockeRunFallenKiller{mon.Id}";
                killerLine.TextWrapping = Avalonia.Media.TextWrapping.Wrap;
                text.Children.Add(killerLine);
            }

            var moveButton = new Button
            {
                Content = "Move to Graveyard box",
                Name = $"NuzlockeRunMoveGraveyard{mon.Id}",
                HorizontalAlignment = HorizontalAlignment.Left,
                IsEnabled = !_locked,
                Margin = new Avalonia.Thickness(0, 4, 0, 0),
                [AutomationProperties.NameProperty] = $"Move {mon.SpeciesName} to Graveyard box",
            };
            moveButton.Classes.Add("onzone");
            moveButton.Click += (_, _) => CrashNet.SafeAsync(() => MoveToGraveyardBoxAsync(mon));
            text.Children.Add(moveButton);
            graveyard.Children.Add(new Border { Name = $"NuzlockeRunFallen{mon.Id}", Child = SpriteImages.IconBeside(_sprites, text, mon.Species) });
        }

        var lines = new StackPanel { Spacing = 4 };
        foreach (var line in NuzlockePanelModel.Lines(run, 60, liveMapId: _liveMapId).Skip(1))
        {
            lines.Children.Add(line.Kind switch
            {
                NuzlockeLineKind.Header => Ui.Strong(line.Text.Trim()),
                NuzlockeLineKind.Dim => Ui.Hint(line.Text.Trim()),
                _ => Ui.Text(line.Text.Trim()),
            });
        }

        var rows = new List<Control>
        {
            Ui.Hint($"{Count(run.Routes.Count, "route")} used, {Count(run.Fixes.Count, "fix", "fixes")} by hand."),
            Ui.Strong($"Alive ({alive.Count})"),
            alive.Count > 0 ? team : Ui.Hint("Every Pokémon in this run has fainted."),
        };
        if (fallen.Count > 0)
        {
            rows.Add(Ui.Strong($"Graveyard ({fallen.Count})"));
            rows.Add(graveyard);
        }

        rows.Add(Ui.Fold("Routes and notes", lines));
        return Ui.PageSection($"This run ({run.Rules.Preset})", [.. rows]);
    }

    private string MonLine(int level, string route) =>
        (level > 0 ? $"Lv {level}, " : "") + (route.Length > 0 && route != "start" ? NuzlockePanelModel.RouteName(route, _liveMapId) : "starter");

    private static string Count(int n, string one, string? many = null) =>
        $"{n.ToString(System.Globalization.CultureInfo.InvariantCulture)} {(n == 1 ? one : many ?? one + "s")}";

    /// <summary>The type emblem stands in where the library has no picture of the species (no Gen 3 game, or Gen 5 and later).</summary>
    private static Grid Emblem(int species, double size) =>
        TypeLook.Emblem(species is >= 1 and <= 493 ? CollectionDex.TypesOf(species)[0] : "Normal", size);

    private void ShowCatchPicture()
    {
        var species = _species.SelectedIndex + 1;
        _catchPicture.Child = species < 1 ? null
            : SpriteImages.FrontOr(_sprites, species, false, SpriteImages.PartyFrontSize, Emblem(species, SpriteImages.PartyFrontMin));
    }

    private void BuildPickers(NuzlockeState run)
    {
        var keep = (_species.SelectedIndex, Place(_catchPlace), Place(_routePlace)); // places are kept by key: the list order changes
        var own = run.Routes.Select(r => r.MapKey).Concat(run.Mons.Select(m => m.Route)).Where(k => k.Length > 0 && k != "start").Distinct().ToList();
        var named = MapNames.All(_liveMapId).Where(n => !own.Contains(n.Key)).ToList();
        _placeKeys = [.. own, .. named.Select(n => n.Key)];
        var duplicate = named.GroupBy(n => n.Value).Where(g => g.Count() > 1).Select(g => g.Key).ToHashSet();
        List<string> labels = [.. own.Select(k => NuzlockePanelModel.RouteName(k, _liveMapId)),
            .. named.Select(n => duplicate.Contains(n.Value) ? $"{n.Value} ({MapNames.IdText(n.Key)})" : n.Value)];
        _catchPlace.ItemsSource = labels;
        _routePlace.ItemsSource = labels.ToList();
        _species.ItemsSource = Enumerable.Range(1, SpeciesCount).ToList(); // drawn as icon + name (ItemTemplate)
        _alive = [.. run.Mons.Where(m => m.Alive)];
        _living.ItemsSource = _alive.ToList();
        _species.SelectedIndex = Math.Clamp(keep.Item1, 0, SpeciesCount - 1);
        _catchPlace.SelectedIndex = labels.Count == 0 ? -1 : Math.Max(0, _placeKeys.IndexOf(keep.Item2 ?? ""));
        _routePlace.SelectedIndex = labels.Count == 0 ? -1 : Math.Max(0, _placeKeys.IndexOf(keep.Item3 ?? ""));
        _living.SelectedIndex = _alive.Count == 0 ? -1 : 0;
    }

    private void AddCatch()
    {
        if (Place(_catchPlace) is not { } key || _species.SelectedIndex < 0)
        {
            Say("Pick the Pokémon and where it was caught.", true);
            return;
        }

        var species = _species.SelectedIndex + 1;
        Apply(run => NuzlockeFixes.AddCatch(run, key, species, NuzlockeFixes.SpeciesName(species), (int)(_level.Value ?? 0)));
    }

    private void MarkDead()
    {
        if (_living.SelectedIndex < 0 || _living.SelectedIndex >= _alive.Count)
        {
            Say("Pick the Pokémon that fainted.", true);
            return;
        }

        var id = _alive[_living.SelectedIndex].Id;
        Apply(run => NuzlockeFixes.MarkDead(run, id, null));
    }

    private void MarkRoute(bool failed)
    {
        if (Place(_routePlace) is not { } key)
        {
            Say("Pick the route to mark.", true);
            return;
        }

        if (Run!.Routes.Any(r => r.MapKey == key && r.Species != 0))
        {
            Say($"{NuzlockePanelModel.RouteName(key, _liveMapId)} already has its catch, so it stays as it is.", true);
            return;
        }

        Apply(run => NuzlockeFixes.MarkRoute(run, key, failed), $"{NuzlockePanelModel.RouteName(key, _liveMapId)} is marked {(failed ? "failed" : "used")} already.");
    }

    private void Undo() => Apply(NuzlockeFixes.Undo, "There is no fix to undo.", undo: true);

    private string? Place(ComboBox picker) => picker.SelectedIndex >= 0 && picker.SelectedIndex < _placeKeys.Count ? _placeKeys[picker.SelectedIndex] : null;

    /// <summary>Applies one fix to the run on disk (read fresh, so a Player save since the page opened is not lost) and saves it.</summary>
    private void Apply(Func<NuzlockeState, NuzlockeFix?> fix, string? nothing = null, bool undo = false)
    {
        if (_gameRunning())
        {
            _locked = true;
            Say("The game is open, so nothing was changed. Close it to fix its run here, or use its pause menu.", true);
            Rebuild();
            return;
        }

        try
        {
            var run = _gameId is null ? null : _store.Read(_gameId);
            if (run is null)
            {
                Run = null;
                Say("This game's run is gone: it was ended in the game.", true);
                Rebuild();
                return;
            }

            if (fix(run) is not { } done)
            {
                Run = run;
                Say(nothing ?? "Nothing changed.", true);
                Rebuild();
                return;
            }

            _store.Save(run);
            Run = run;
            var text = NuzlockeFixes.Describe(done, _liveMapId);
            Say(undo ? $"Undone: {text}." : $"{text}. Saved.", false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NewerSchemaException)
        {
            AppDiagnostics.Log.Error("nuzlocke run", ex);
            Run = Load();
            Say("That fix could not be saved. Close the game and check that the library folder can be written to.", true);
        }

        Rebuild();
    }

    private void Say(string text, bool problem)
    {
        Status = text;
        StatusIsProblem = problem;
        _status.Children.Clear();
        var line = problem ? Ui.Error(text) : Ui.Small(text);
        line.Name = "NuzlockeRunStatus";
        line.TextWrapping = Avalonia.Media.TextWrapping.Wrap;
        _status.Children.Add(line);

        // Review fix: a fix pressed lower down left the page scrolled away from the news; once the page is laid out again, its top
        // (header, this line, Undo) comes back into view.
        Dispatcher.UIThread.Post(() => this.BringIntoView(new Avalonia.Rect(0, 0, Math.Max(1, Bounds.Width), 1)), DispatcherPriority.Background);
    }

    private static ComboBox Combo(string name, string label) => new() { Name = name, [AutomationProperties.NameProperty] = label };

    internal Task GraveyardMoveTask => _graveyardMoveTask;

    internal static string? FormatDeathDetail(NuzlockeMon mon)
    {
        var killer = string.IsNullOrWhiteSpace(mon.Killer) ? null : mon.Killer.Trim();
        var cause = string.IsNullOrWhiteSpace(mon.Cause) ? null : mon.Cause.Trim();
        return (killer, cause) switch
        {
            ({ } k, { } c) => $"Fainted · vs {k} ({c})",
            ({ } k, null) => $"Fainted · vs {k}",
            (null, { } c) => $"Fainted · {c}",
            _ => null,
        };
    }

    private Border BuildCustomRulesSection(NuzlockeState run)
    {
        var r = run.Rules;
        _buildingRules = true;
        var rows = new Control[]
        {
            Ui.Hint("Switch any clause below to save custom rules for this run."),
            RuleRow("NuzlockeRuleShinyClause", "Shiny clause", "A shiny Pokémon may always be caught, even on a used route or duplicate species.", r.ShinyClause,
                on => SetCustomRules(cur => NuzlockeRules.Custom(cur.DupesClause, cur.FirstEncounterOnly, cur.LevelCaps, cur.NoBattleItems, on, cur.GiftStaticClause, cur.EvolutionFamilyDupes))),
            RuleRow("NuzlockeRuleGiftStaticClause", "Gift & static clause", "Gift and static Pokémon are free catches and keep the route's wild slot open.", r.GiftStaticClause,
                on => SetCustomRules(cur => NuzlockeRules.Custom(cur.DupesClause, cur.FirstEncounterOnly, cur.LevelCaps, cur.NoBattleItems, cur.ShinyClause, on, cur.EvolutionFamilyDupes))),
            RuleRow("NuzlockeRuleEvolutionFamilyDupes", "Evolution-family dupes", "Treats any Pokémon in the same evolution line as a duplicate.", r.EvolutionFamilyDupes,
                on => SetCustomRules(cur => NuzlockeRules.Custom(cur.DupesClause, cur.FirstEncounterOnly, cur.LevelCaps, cur.NoBattleItems, cur.ShinyClause, cur.GiftStaticClause, on))),
            RuleRow("NuzlockeRuleDupes", "Dupes clause", "A species you already own does not use up a route.", r.DupesClause,
                on => SetCustomRules(cur => NuzlockeRules.Custom(on, cur.FirstEncounterOnly, cur.LevelCaps, cur.NoBattleItems, cur.ShinyClause, cur.GiftStaticClause, cur.EvolutionFamilyDupes))),
            RuleRow("NuzlockeRuleFirstEncounter", "First encounter only", "A second new party member on a route is flagged.", r.FirstEncounterOnly,
                on => SetCustomRules(cur => NuzlockeRules.Custom(cur.DupesClause, on, cur.LevelCaps, cur.NoBattleItems, cur.ShinyClause, cur.GiftStaticClause, cur.EvolutionFamilyDupes))),
            RuleRow("NuzlockeRuleLevelCaps", "Level caps", "A party member above the next boss level is flagged.", r.LevelCaps,
                on => SetCustomRules(cur => NuzlockeRules.Custom(cur.DupesClause, cur.FirstEncounterOnly, on, cur.NoBattleItems, cur.ShinyClause, cur.GiftStaticClause, cur.EvolutionFamilyDupes))),
            RuleRow("NuzlockeRuleNoBattleItems", "No battle items", "Shown as a reminder. Tallgrass cannot see item use.", r.NoBattleItems,
                on => SetCustomRules(cur => NuzlockeRules.Custom(cur.DupesClause, cur.FirstEncounterOnly, cur.LevelCaps, on, cur.ShinyClause, cur.GiftStaticClause, cur.EvolutionFamilyDupes))),
        };
        _buildingRules = false;
        return Ui.PageSection("Custom rules", rows);
    }

    private Grid RuleRow(string name, string title, string hint, bool isOn, Action<bool> onChanged)
    {
        var text = new StackPanel { Spacing = 4, VerticalAlignment = VerticalAlignment.Center };
        text.Children.Add(Ui.Strong(title));
        var line = Ui.Hint(hint);
        line.TextWrapping = Avalonia.Media.TextWrapping.Wrap;
        text.Children.Add(line);
        var toggle = new ToggleSwitch
        {
            Classes = { "bare" },
            Name = name,
            IsChecked = isOn,
            IsEnabled = !_locked,
            OnContent = null,
            OffContent = null,
            VerticalAlignment = VerticalAlignment.Center,
            [AutomationProperties.NameProperty] = title,
        };
        toggle.IsCheckedChanged += (_, _) =>
        {
            if (!_buildingRules)
            {
                onChanged(toggle.IsChecked == true);
            }
        };
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 16 };
        row.Children.Add(text);
        Grid.SetColumn(toggle, 1);
        row.Children.Add(toggle);
        return row;
    }

    private void SetCustomRules(Func<NuzlockeRules, NuzlockeRules> update)
    {
        if (_gameRunning())
        {
            _locked = true;
            Say("The game is open, so nothing was changed. Close it to edit custom rules here.", true);
            Rebuild();
            return;
        }

        try
        {
            var run = _gameId is null ? null : _store.Read(_gameId);
            if (run is null)
            {
                Run = null;
                Say("This game's run is gone: it was ended in the game.", true);
                Rebuild();
                return;
            }

            run.Rules = update(run.Rules);
            _store.Save(run);
            Run = run;
            Say("Custom rules saved.", false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NewerSchemaException)
        {
            AppDiagnostics.Log.Error("nuzlocke custom rules", ex);
            Run = Load();
            Say("Custom rules could not be saved. Close the game and check that the library folder can be written to.", true);
        }

        Rebuild();
    }

    private Task MoveToGraveyardBoxAsync(NuzlockeMon mon)
    {
        var task = MoveToGraveyardBoxCoreAsync(mon);
        _graveyardMoveTask = task;
        return task;
    }

    private async Task MoveToGraveyardBoxCoreAsync(NuzlockeMon mon)
    {
        if (_gameRunning())
        {
            _locked = true;
            Say("The game is open, so the save was not changed. Close it first.", true);
            Rebuild();
            return;
        }

        var savePath = LibrarySavePaths.BatterySavePath(_libraryRoot, _game);
        try
        {
            var result = await Task.Run(() => NuzlockeGraveyard.MoveToGraveyardBox(
                _libraryRoot,
                savePath,
                mon.Species,
                loadSave: _loadSave,
                gameRunning: _gameRunning));
            var message = result.Moved && !string.IsNullOrWhiteSpace(result.BackupPath)
                ? $"{result.Message} Backup saved: {Path.GetFileName(result.BackupPath)}."
                : result.Message;
            Say(message, problem: !result.Moved);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            AppDiagnostics.Log.Error("nuzlocke graveyard box move", ex);
            Say("Could not move that Pokémon to the Graveyard box.", true);
        }
    }

    private static Button ActionButton(string name, string text, string label, bool primary, Action click)
    {
        var button = new Button { Content = text, Name = name, HorizontalAlignment = HorizontalAlignment.Left, [AutomationProperties.NameProperty] = label };
        button.Classes.Add(primary ? "primary" : "onzone");
        button.Click += (_, _) => click();
        return button;
    }
}
