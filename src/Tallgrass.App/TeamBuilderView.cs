using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.LogicalTree;
using Avalonia.VisualTree;
using Tallgrass.App.Theme;
using Tallgrass.Core;

namespace Tallgrass.App;

/// <summary>Task V111-4: the Team builder page. Every Pokemon Ryan owns (all saves and the Vault) is in a filterable pool; up to six go into a
/// team that can be saved under a name and loaded again. It only reads saves and the Vault (<see cref="TeamPool.Load"/>, off the UI thread);
/// a saved set is a small file under the library's teams folder and never a Pokemon.</summary>
internal sealed class TeamBuilderView : FlowColumnsPanel
{
    private const int MaxListed = 200;

    private readonly string _libraryRoot;
    private readonly TeamStore _store;
    private IReadOnlyList<TeamPoolMon> _pool = [];
    private readonly List<TeamPoolMon> _team = [];

    private readonly TextBox _filter = new() { PlaceholderText = "Filter by Pokémon or game", MinWidth = 280, [AutomationProperties.NameProperty] = "Filter the pool" };
    // V179-3: 360 (was 260) for the 2x icon rows; about 4.5 rows show, so the half row says the list scrolls.
    // V200-19 LF D4: "flat", the card's own rows, not a second plate in the card (look rule 8).
    private readonly ListBox _poolList = new() { MaxHeight = 360, [AutomationProperties.NameProperty] = "Pool", Classes = { "flat" } };
    private readonly TextBlock _poolCount = Ui.Hint("");
    private readonly ListBox _teamList = new() { MinHeight = 60, [AutomationProperties.NameProperty] = "Team", Classes = { "flat" } };
    private readonly TextBlock _summary = Ui.Text("");
    private readonly TextBox _name = new() { PlaceholderText = "Team name", MinWidth = 220, MaxLength = TeamStore.MaxNameLength, [AutomationProperties.NameProperty] = "Team name" };
    private readonly ComboBox _sets = new() { MinWidth = 220, PlaceholderText = "Saved teams", [AutomationProperties.NameProperty] = "Saved teams" };
    private readonly TextBlock _status = Ui.Hint("");
    private readonly Button _add = new() { Content = "Add to team" };
    private readonly Button _remove = new() { Content = "Remove from team" };
    private readonly Button _save = new() { Content = "Save team" };
    private readonly Button _load = new() { Content = "Load" };
    private readonly Button _delete = new() { Content = "Delete" };
    private readonly Button _copy = new() { Content = "Copy Showdown text" };
    private List<TeamPoolMon> _shown = [];
    private bool _ready;

    private readonly Button _asAttacker = new() { Content = "Use as attacker" };
    private readonly Button _asDefender = new() { Content = "Use as defender" };
    private readonly TextBox _defSpecies = new() { PlaceholderText = "Defender species", MinWidth = 180, [AutomationProperties.NameProperty] = "Defender species" };
    private readonly TextBox _defLevel = new() { Text = "50", MinWidth = 60, MaxLength = 3, [AutomationProperties.NameProperty] = "Defender level" };
    private readonly ComboBox _defGen = new() { ItemsSource = new[] { "Gen 1", "Gen 2", "Gen 3", "Gen 4", "Gen 5", "Gen 6", "Gen 7" }, SelectedIndex = 2, [AutomationProperties.NameProperty] = "Defender generation" };
    private readonly Button _defBySpecies = new() { Content = "Use species as defender" };
    private readonly TextBlock _attackerText = Ui.Hint("Attacker: none yet. Pick a Pokémon above and press Use as attacker (it brings its moves).");
    private readonly TextBlock _defenderText = Ui.Hint("Defender: none yet.");
    private readonly TextBlock _damageText = Ui.Text(NoDamageYet);

    // V166-2: what the estimate leaves out, for the generation compared (Gen 7 adds Z-moves and Mega forms).
    private readonly TextBlock _estimateHint = Ui.Hint(DamageCalc.EstimateFor(3));
    private DamageCombatant? _attacker;
    private DamageCombatant? _defender;

    // V167-2: "Count abilities and items" (Gen 4-7 ability, held item and a critical hit) is a Comfort feature, off until ticked.
    private const string CountLabel = "Count abilities and items (Gen 4-7)";
    private readonly bool _countOn;
    private readonly ToggleSwitch _count = new()
    {
        Name = "DamageCountModifiers",
        Classes = { "bare" },
        IsChecked = false,
        OnContent = null,
        OffContent = null,
        VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center,
        [AutomationProperties.NameProperty] = CountLabel,
    };

    private bool Counting => _countOn && _count.IsChecked == true;

    // V173-2: "Count moves whose power varies" (Gen 4-7 Low Kick, Gyro Ball, Return, Eruption and kin) is a Comfort feature, off until ticked.
    private const string VaryingLabel = "Count moves whose power varies (Gen 4-7)";
    private readonly bool _varyingOn;
    private readonly ToggleSwitch _varying = new()
    {
        Name = "DamageCountVaryingPower",
        Classes = { "bare" },
        IsChecked = false,
        OnContent = null,
        OffContent = null,
        VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center,
        [AutomationProperties.NameProperty] = VaryingLabel,
    };

    private bool VaryingPower => _varyingOn && _varying.IsChecked == true;

    // Stored Power and Power Trip count the attacker's stage pick when it is positive; the other stages have no pick.
    private int PositiveStages => Math.Max(0, Conditions?.Stage ?? 0);

    // V170-2: with the box on (Gen 5-7), the foe's held item is a typed pick (the pool read gives only the attacker's): Eviolite from Gen 5,
    // Assault Vest from Gen 6. "Foe at full HP" shows only for a known Multiscale (V172-2: or Shadow Shield) foe, the only things that read it.
    // V172-2 part 2c: the pick shows from Gen 4 and gains Soul Dew (foe Latias / Latios, Gens 4-6, the only gens it guards in), Deep Sea
    // Scale (foe Clamperl), Metal Powder (foe Ditto) and "Resist berry" (any foe); each choice shows only when it can apply.
    private readonly ComboBoxItem _eviolite = new() { Content = "Eviolite", Tag = DamageCalc.Eviolite };
    private readonly ComboBoxItem _vestItem = new() { Content = "Assault Vest", Tag = DamageCalc.AssaultVest };
    private readonly ComboBoxItem _soulDew = new() { Content = "Soul Dew", Tag = DamageCalc.SoulDew };
    private readonly ComboBoxItem _deepSeaScale = new() { Content = "Deep Sea Scale", Tag = DamageCalc.DeepSeaScale };
    private readonly ComboBoxItem _metalPowder = new() { Content = "Metal Powder", Tag = DamageCalc.MetalPowder };
    private readonly ComboBoxItem _resistBerry = new() { Content = "Resist berry", Tag = DamageCalc.ResistBerry };

    // V175-2 part 2c: they change only Gyro Ball and Electro Ball, so they show with the Speed rows (an Iron Ball grounding a foe is not counted).
    private readonly ComboBoxItem _choiceScarf = new() { Content = "Choice Scarf", Tag = MovePower.ChoiceScarf };
    private readonly ComboBoxItem _ironBall = new() { Content = "Iron Ball", Tag = MovePower.IronBall };
    private readonly ComboBox _defenderItem = new() { MinWidth = 160, Name = "DamageDefenderItem", [AutomationProperties.NameProperty] = "Foe holds" };
    private readonly StackPanel _defenderItemRow = Row();
    private readonly CheckBox _defenderFullHp = new() { Content = "Foe at full HP", IsChecked = true, IsVisible = false, [AutomationProperties.NameProperty] = "Foe at full HP" };

    // V168-2: "Battle conditions" (weather, the attacker burned, Reflect, Light Screen, the attacker's stage) is a Comfort feature; every
    // control starts clear, and the row hides while the sides compared are Gen 1-3 (it changes nothing there).
    private readonly bool _conditionsOn;
    private readonly StackPanel _conditionsRow = new() { Spacing = 8, Name = "DamageBattleConditions" };
    private readonly ComboBox _weather = new() { ItemsSource = new[] { "No weather", "Sun", "Rain", "Sandstorm", "Hail" }, SelectedIndex = 0, MinWidth = 160, [AutomationProperties.NameProperty] = "Weather" };
    private readonly CheckBox _burned = new() { Content = "Attacker burned", [AutomationProperties.NameProperty] = "Attacker burned" };
    private readonly CheckBox _reflect = new() { Content = "Reflect", [AutomationProperties.NameProperty] = "Reflect" };
    private readonly CheckBox _lightScreen = new() { Content = "Light Screen", [AutomationProperties.NameProperty] = "Light Screen" };
    private readonly NumericUpDown _stage = new() { Minimum = -6, Maximum = 6, Increment = 1, Value = 0, FormatString = "+0;-0;0", Width = 112, [AutomationProperties.NameProperty] = "Attacker's stat stage" };

    // V169-2: the defender's stage on the stat the move hits, and its status (shown only for a known Marvel Scale defender, the one thing that reads it).
    private readonly NumericUpDown _defenderStage = new() { Minimum = -6, Maximum = 6, Increment = 1, Value = 0, FormatString = "+0;-0;0", Width = 112, [AutomationProperties.NameProperty] = "Foe's stat stage" };
    private readonly CheckBox _defenderStatus = new() { Content = "Foe has a status problem", IsVisible = false, [AutomationProperties.NameProperty] = "Foe has a status problem" };

    // V175-2 part 2c (plans/V175-1.md "Inputs V175-2 adds"): both sides' Speed stage, paralysis and Tailwind, read only by Gyro Ball and Electro
    // Ball. The rows show with the varying-power box on, Gen 5+, and a listed or tried Gyro Ball / Electro Ball; hidden, they reset to clear.
    // One status per side: "Attacker paralysed" and "Attacker burned" clear each other; "Foe paralysed" also counts as the foe's status problem.
    private readonly StackPanel _speedRows = new() { Spacing = 8, IsVisible = false, Name = "DamageSpeedRows" };
    private readonly NumericUpDown _speedStage = new() { Minimum = -6, Maximum = 6, Increment = 1, Value = 0, FormatString = "+0;-0;0", Width = 112, [AutomationProperties.NameProperty] = "Attacker's Speed stage" };
    private readonly NumericUpDown _defenderSpeedStage = new() { Minimum = -6, Maximum = 6, Increment = 1, Value = 0, FormatString = "+0;-0;0", Width = 112, [AutomationProperties.NameProperty] = "Foe's Speed stage" };
    private readonly CheckBox _paralysed = new() { Content = "Attacker paralysed", [AutomationProperties.NameProperty] = "Attacker paralysed" };
    private readonly CheckBox _defenderParalysed = new() { Content = "Foe paralysed", [AutomationProperties.NameProperty] = "Foe paralysed" };
    private readonly CheckBox _tailwind = new() { Content = "Attacker's Tailwind", [AutomationProperties.NameProperty] = "Attacker's Tailwind" };
    private readonly CheckBox _defenderTailwind = new() { Content = "Foe's Tailwind", [AutomationProperties.NameProperty] = "Foe's Tailwind" };

    private BattleConditions? Conditions
    {
        get
        {
            if (!_conditionsOn)
            {
                return null;
            }

            var speed = _speedRows.IsVisible;
            var defenderParalysed = speed && _defenderParalysed.IsChecked == true;
            return new BattleConditions((BattleWeather)Math.Max(0, _weather.SelectedIndex),
                _burned.IsChecked == true, _reflect.IsChecked == true, _lightScreen.IsChecked == true, (int)(_stage.Value ?? 0),
                (int)(_defenderStage.Value ?? 0), _defenderStatus.IsVisible && _defenderStatus.IsChecked == true || defenderParalysed,
                SpeedStage: speed ? (int)(_speedStage.Value ?? 0) : 0, DefenderSpeedStage: speed ? (int)(_defenderSpeedStage.Value ?? 0) : 0,
                Paralysed: speed && _paralysed.IsChecked == true, DefenderParalysed: defenderParalysed,
                Tailwind: speed && _tailwind.IsChecked == true, DefenderTailwind: speed && _defenderTailwind.IsChecked == true);
        }
    }

    // V165-1: "Try a move" (pick any move by name; its power comes from the game's own move table and typing overrides it) is a Comfort feature.
    private readonly bool _tryOn;
    private readonly TextBox _tryMove = new() { Name = "DamageTryMove", PlaceholderText = "Try a move, for example Surf", MinWidth = 280, [AutomationProperties.NameProperty] = "Try a move" };
    private readonly TextBox _tryPower = new() { Name = "DamageTryPower", PlaceholderText = "Power", MinWidth = 80, MaxLength = 3, [AutomationProperties.NameProperty] = "Move power" };
    private readonly TextBlock _tryNote = Ui.Hint("Type a move's name: its power comes from the game's own move table, and you can type over it.");
    private readonly TextBlock _tryText = Ui.Text("");
    private PickedMove? _picked;
    private string _filledPower = "";

    // V141-4: the report card (shared weaknesses, types nobody hits hard) is a Comfort feature; members are read once per pool key.
    private readonly bool _reportOn;
    // V151-1: move coverage (types the chosen moves hit super-effectively) is its own Comfort feature inside the report card.
    private readonly bool _coverageOn;
    // V152-2: the team's speed order is its own Comfort feature inside the report card.
    private readonly bool _speedOn;
    private readonly SpriteImages? _sprites; // V143-6: box icons on the Who can learn rows
    private readonly StackPanel _report = new() { Spacing = 8 };
    private readonly Dictionary<string, TeamReportMember?> _reportMembers = [];

    // V143-2c: "Who can learn a move" (TM, HM and tutor over the whole pool) is a Comfort feature too.
    private const int MaxLearnersListed = 40;
    private readonly bool _learnOn;
    private readonly TextBox _move = new() { PlaceholderText = "Move name, for example Surf", MinWidth = 280, [AutomationProperties.NameProperty] = "Move name" };
    private readonly StackPanel _learners = new() { Spacing = 8 };

    // V146-3: "Import Showdown text" (paste a team, check each set for a generation, find the owned matches) is a Comfort feature.
    private readonly bool _importOn;
    private readonly TextBox _paste = new()
    {
        Name = "ShowdownPaste",
        AcceptsReturn = true,
        TextWrapping = Avalonia.Media.TextWrapping.NoWrap,
        MinHeight = 112,
        // A six-set paste is ~60 lines: the box scrolls instead of pushing the results a screen down.
        MaxHeight = 200,
        VerticalContentAlignment = Avalonia.Layout.VerticalAlignment.Top,
        PlaceholderText = "Paste Pokémon Showdown text, one set per block",
        [AutomationProperties.NameProperty] = "Showdown text",
    };
    private readonly ComboBox _importGen = new() { ItemsSource = new[] { "Gen 1", "Gen 2", "Gen 3", "Gen 4", "Gen 5", "Gen 6", "Gen 7" }, SelectedIndex = 2, [AutomationProperties.NameProperty] = "Check for generation" };
    private readonly Button _import = new() { Content = "Import" };
    private readonly Button _useMatches = new() { Content = "Use owned matches as team" };
    private readonly StackPanel _imported = new() { Spacing = 12, Name = "ShowdownImported" };

    // V150-4: "Save team picture" (a PNG of the team, saved on this PC) is a Comfort feature; null = off.
    private readonly Func<byte[], string, Task<string>>? _savePicture;
    private readonly Button _picture = new() { Content = "Save team picture", Name = "SaveTeamPicture" };
    private readonly TextBlock _pictureStatus = Ui.Hint("");

    public TeamBuilderView(string libraryRoot, IReadOnlyList<LibraryEntry> games, Func<byte[], PKHeX.Core.SaveFile?>? loadSave = null, bool reportCard = false,
        bool whoCanLearn = false, SpriteImages? sprites = null, bool showdownImport = false, Func<byte[], string, Task<string>>? savePicture = null,
        bool moveCoverage = false, bool speedOrder = false, bool tryMove = false, bool countModifiers = false, bool battleConditions = false,
        bool varyingPower = false)
    {
        _libraryRoot = libraryRoot;
        _tryOn = tryMove;
        _countOn = countModifiers;
        _varyingOn = varyingPower;
        _conditionsOn = battleConditions;
        _coverageOn = moveCoverage;
        _speedOn = speedOrder;
        _sprites = sprites;
        _importOn = showdownImport;
        _savePicture = savePicture;
        _pictureStatus.IsVisible = false;
        // V144-5: the pool and team rows carry the species' box icon (shared SpriteImages.WithIcon), not the text alone. V149-6: a
        // species with no icon keeps the slot, so every row's text starts at one left edge. V179-3: at the Vault cards' slot size
        // (IconCard, 2x where it fits); at 32 Treecko was a ~20 px speck beside Garchomp's larger no-icon disc.
        // V200-19 LF B1 (look rule 11): the species' front picture at a whole-number scale, at least 96 epx (SpriteImages.FrontOr, as the
        // game page's party cards), or the type emblem where the library has no picture; the box icon's broken-picture disc is gone.
        _poolList.ItemTemplate = _teamList.ItemTemplate = new Avalonia.Controls.Templates.FuncDataTemplate<TeamPoolMon>(
            (mon, _) => mon is null ? null : PoolRow(mon));
        _reportOn = reportCard;
        _learnOn = whoCanLearn;
        _store = new TeamStore(libraryRoot);
        // V144-1: an empty status line folds away; as a blank hint it held ~40 px of dead space under Saved teams.
        _status.IsVisible = false;
        _status.PropertyChanged += (_, e) =>
        {
            if (e.Property == TextBlock.TextProperty)
            {
                _status.IsVisible = !string.IsNullOrEmpty(_status.Text);
            }
        };
        Spacing = 8;
        TwoColumnMin = FormTwoColumnMin;
        FlowPageCards = true;
        Children.Add(Ui.PageHeader("Team builder",
            "Every Pokémon you own, in all your saves and the Vault. Pick up to six, save them as a named team, load them later. Nothing here changes a save."));
        var loading = Ui.Loading("Loading...");
        Children.Add(loading);
        Ready = LoadAsync(games, loadSave, loading);
    }

    /// <summary>Completes (on the UI thread) once the page shows its pool or the reason it cannot.</summary>
    internal Task Ready { get; }

    private async Task LoadAsync(IReadOnlyList<LibraryEntry> games, Func<byte[], PKHeX.Core.SaveFile?>? loadSave, TextBlock loading)
    {
        try
        {
            _pool = await Task.Run(() => TeamPool.Load(_libraryRoot, games, loadSave, AppDiagnostics.Log.Info));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CorruptManifestException or InvalidDataException or NewerSchemaException)
        {
            AppDiagnostics.Log.Error("the team builder pool could not be read", ex);
            Children.Remove(loading);
            Children.Add(Ui.Error("Your Pokémon could not be read. Your saves and games are untouched; leave this page and open it again, and use Copy diagnostics in Settings if it repeats."));
            return;
        }

        Children.Remove(loading);
        if (_pool.Count == 0)
        {
            Children.Add(Ui.EmptyCard("UsersThree", "No Pokémon yet", "Add a game on Home, play it and save, or put Pokémon in the Vault, then come back.", "Go to Home", AppPage.Home));
            return;
        }

        Build();
        _ready = true;
        RefreshPool();
        RefreshSets();
        RefreshTeam();
    }

    private void Build()
    {
        // LF3-1b: four section cards on the shared page template (the lists sit straight in their card, not in a second one).
        Children.Add(Ui.PageSection("Your Pokémon", _filter, _poolList, _poolCount, Row(_add)));
        if (_savePicture is null)
        {
            Children.Add(Ui.PageSection("Team", _teamList, _summary, Row(_remove, _copy)));
        }
        else
        {
            // its own row: three buttons side by side overflow the Team card at 1100 wide
            Children.Add(Ui.PageSection("Team", _teamList, _summary, Row(_remove, _copy), Row(_picture), _pictureStatus));
            _picture.Click += (_, _) => CrashNet.SafeAsync(SavePictureAsync);
        }
        if (_importOn)
        {
            Children.Add(Ui.PageSection("Import Showdown text",
                Wrapped(Ui.Hint("Paste a team from Pokémon Showdown. Each set is checked for the generation you pick and matched to a Pokémon you own.")),
                _paste,
                Row(_importGen, _import, _useMatches),
                _imported));
            _import.Click += (_, _) => CrashNet.SafeAsync(() => ImportAsync(_paste.Text, _importGen.SelectedIndex + 1));
            _useMatches.Click += (_, _) => UseImportMatches();
            _useMatches.IsEnabled = false;
        }

        if (_reportOn)
        {
            Children.Add(Ui.PageSection("Report card", _report));
        }

        if (_learnOn)
        {
            Children.Add(Ui.PageSection("Who can learn a move", _move, _learners));
            _move.TextChanged += (_, _) => RefreshLearners();
            RefreshLearners();
        }

        Children.Add(Ui.PageSection("Saved teams", Row(_name, _save), Row(_sets, _load, _delete), _status));
        Control[] tryRows = [];
        if (_tryOn)
        {
            // V200-19 LF3 F6 (look rule 8): the result is a line in the Damage calculator section, not a card inside its card.
            var tryCard = _tryText;
            tryCard.TextWrapping = Avalonia.Media.TextWrapping.Wrap;
            tryCard.IsVisible = false;
            _tryText.PropertyChanged += (_, e) =>
            {
                if (e.Property == TextBlock.TextProperty)
                {
                    tryCard.IsVisible = !string.IsNullOrEmpty(_tryText.Text);
                }
            };
            var tryLabel = Ui.Text("Try a move", "tiny", "muted");
            tryLabel.Margin = new Avalonia.Thickness(0, 8, 0, 0); // ties the label to its boxes, away from the result card above
            tryRows = [tryLabel, Row(_tryMove, _tryPower), _tryNote, tryCard];
            _tryMove.TextChanged += (_, _) => PickTryMove();
            _tryPower.TextChanged += (_, _) => RefreshTry();
        }

        Control[] countRows = [];
        if (_countOn)
        {
            var countRow = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 8 };
            var countText = Ui.Text(CountLabel);
            countText.VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center;
            countText.TextWrapping = Avalonia.Media.TextWrapping.Wrap;
            countRow.Children.Add(countText);
            Grid.SetColumn(_count, 1);
            countRow.Children.Add(_count);
            var itemText = Ui.Text("Foe holds");
            itemText.VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center;
            _defenderItem.ItemsSource = new[] { new ComboBoxItem { Content = "No item" }, _eviolite, _vestItem, _soulDew, _deepSeaScale, _metalPowder, _resistBerry, _choiceScarf, _ironBall };
            _defenderItem.SelectedIndex = 0;
            _defenderItemRow.Children.AddRange([itemText, _defenderItem, _defenderFullHp]);
            countRows = [countRow, _defenderItemRow];
            _count.IsCheckedChanged += (_, _) =>
            {
                RefreshDamage();
                RefreshTry();
            };
            _defenderItem.SelectionChanged += (_, _) =>
            {
                RefreshDamage();
                RefreshTry();
            };
            _defenderFullHp.IsCheckedChanged += (_, _) =>
            {
                RefreshDamage();
                RefreshTry();
            };
        }

        if (_varyingOn)
        {
            // V173-2: a sibling of the "Count abilities and items" row, built the same way.
            var varyingRow = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 8 };
            var varyingText = Ui.Text(VaryingLabel);
            varyingText.VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center;
            varyingText.TextWrapping = Avalonia.Media.TextWrapping.Wrap;
            varyingRow.Children.Add(varyingText);
            Grid.SetColumn(_varying, 1);
            varyingRow.Children.Add(_varying);
            countRows = [.. countRows, varyingRow];
            _varying.IsCheckedChanged += (_, _) =>
            {
                RefreshDamage();
                RefreshTry();
            };
        }

        if (_conditionsOn)
        {
            // V169-2: the foe's stage sits beside the attacker's; the range note moved to the section label so the row fits at 1100 px.
            var stageText = Ui.Text("Attacker's stat stage");
            stageText.VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center;
            var defenderStageText = Ui.Text("Foe's stat stage");
            defenderStageText.VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center;
            var speedText = Ui.Text("Attacker's Speed stage");
            speedText.VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center;
            var defenderSpeedText = Ui.Text("Foe's Speed stage");
            defenderSpeedText.VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center;
            _speedRows.Children.AddRange([
                Ui.Text("Speed (Gyro Ball and Electro Ball, Gen 5-7)", "tiny", "muted"),
                Row(speedText, _speedStage, defenderSpeedText, _defenderSpeedStage),
                Row(_paralysed, _defenderParalysed, _tailwind, _defenderTailwind),
            ]);
            _conditionsRow.Children.AddRange([
                Ui.Text("Battle conditions (Gen 4-7; stages -6 to +6, wheel or arrows)", "tiny", "muted"),
                Row(_weather, stageText, _stage, defenderStageText, _defenderStage),
                Row(_burned, _reflect, _lightScreen, _defenderStatus),
                _speedRows,
            ]);
            countRows = [.. countRows, _conditionsRow];
            void Changed()
            {
                RefreshDamage();
                RefreshTry();
            }

            _weather.SelectionChanged += (_, _) => Changed();
            _burned.IsCheckedChanged += (_, _) =>
            {
                if (_burned.IsChecked == true)
                {
                    _paralysed.IsChecked = false;
                }

                Changed();
            };
            _paralysed.IsCheckedChanged += (_, _) =>
            {
                if (_paralysed.IsChecked == true)
                {
                    _burned.IsChecked = false;
                }

                Changed();
            };
            _reflect.IsCheckedChanged += (_, _) => Changed();
            _lightScreen.IsCheckedChanged += (_, _) => Changed();
            _stage.ValueChanged += (_, _) => Changed();
            _defenderStage.ValueChanged += (_, _) => Changed();
            _defenderStatus.IsCheckedChanged += (_, _) => Changed();
            _speedStage.ValueChanged += (_, _) => Changed();
            _defenderSpeedStage.ValueChanged += (_, _) => Changed();
            _defenderParalysed.IsCheckedChanged += (_, _) => Changed();
            _tailwind.IsCheckedChanged += (_, _) => Changed();
            _defenderTailwind.IsCheckedChanged += (_, _) => Changed();
        }

        Children.Add(Ui.PageSection("Damage calculator",
            [
                Ui.Hint("Gen 1-7. The attacker comes from the pool and uses its own stats and moves; the defender can be a pool Pokémon or any species at a level (estimated stats)."),
                .. countRows,
                Row(_asAttacker, _asDefender),
                Row(_defSpecies, _defLevel, _defGen, _defBySpecies),
                _attackerText,
                _defenderText,
                Wrapped(_damageText), // LF3 F6 (look rule 8): a line in the section, not a card inside its card
                .. tryRows,
                _estimateHint,
            ]));
        _asAttacker.Click += (_, _) => UseAsAttacker(_poolList.SelectedIndex);
        _asDefender.Click += (_, _) => UseAsDefender(_poolList.SelectedIndex);
        _defBySpecies.Click += (_, _) => UseSpeciesAsDefender(_defGen.SelectedIndex + 1, _defSpecies.Text, _defLevel.Text);

        _filter.TextChanged += (_, _) => RefreshPool();
        _poolList.SelectionChanged += (_, _) => UpdateButtons();
        _teamList.SelectionChanged += (_, _) => UpdateButtons();
        _sets.SelectionChanged += (_, _) => UpdateButtons();
        _add.Click += (_, _) => AddSelected();
        _remove.Click += (_, _) => RemoveSelected();
        _save.Click += (_, _) => SaveTeam();
        _load.Click += (_, _) => LoadSelected();
        _delete.Click += (_, _) => DeleteSelected();
        _copy.Click += (_, _) => CrashNet.SafeAsync(CopyShowdownAsync);
    }

    private static StackPanel Row(params Control[] controls)
    {
        var row = new StackPanel { Orientation = Avalonia.Layout.Orientation.Horizontal, Spacing = 8 };
        row.Children.AddRange(controls);
        return row;
    }

    private void RefreshPool()
    {
        var words = (_filter.Text ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var matches = _pool.Where(m => words.All(w => m.Text.Contains(w, StringComparison.OrdinalIgnoreCase))).ToList();
        _shown = [.. matches.Take(MaxListed)];
        _poolList.ItemsSource = _shown.ToList();
        _poolCount.Text = matches.Count == 0
            ? "No Pokémon match that filter."
            : matches.Count > MaxListed ? $"Showing the first {MaxListed} of {matches.Count}; type to narrow it down." : $"{matches.Count} Pokémon.";
        UpdateButtons();
    }

    private void RefreshTeam()
    {
        _teamList.ItemsSource = _team.ToList();
        // V146-9: no empty list plate above "The team is empty." (it left a 74 px hole before the Showdown card).
        _teamList.IsVisible = _team.Count > 0;
        var resolved = TeamSets.Resolve(ToSet(""), _pool);
        _summary.Text = _team.Count == 0 ? "The team is empty." : TeamSets.Summary(resolved);
        RefreshReport();
        RefreshLearners();
        UpdateButtons();
    }

    /// <summary>The answer shown now for the typed move, or null when the section is off (Classic) or no move has that name.</summary>
    internal MoveLearners? Learners { get; private set; }

    private void RefreshLearners()
    {
        if (!_learnOn)
        {
            return;
        }

        var typed = (_move.Text ?? "").Trim();
        Learners = TeachableMoves.WhoCanLearn(_pool, typed);
        _learners.Children.Clear();
        if (Learners is not { } answer)
        {
            var guesses = TeachableMoves.MovesStartingWith(typed, 5);
            _learners.Children.Add(Wrapped(Ui.Hint(typed.Length == 0
                ? "Type a move's name to see which of your Pokémon can learn it by TM, HM or move tutor."
                : $"No move is called \"{typed}\"." + (guesses.Count > 0 ? " Did you mean " + string.Join(", ", guesses) + "?" : ""))));
            return;
        }

        var count = answer.Learners.Count;
        _learners.Children.Add(Wrapped(Ui.Strong(count == 0
            ? $"None of your Pokémon can learn {answer.Move} by TM, HM or tutor."
            : $"{count} of your Pokémon can learn {answer.Move}")));
        if (answer.Machines.Count > 0)
        {
            _learners.Children.Add(Wrapped(Ui.Text(string.Join(" · ", answer.Machines), "tiny", "muted")));
        }

        if (count > 0)
        {
            var inTeam = _team.Select(m => m.Key).ToHashSet();
            var list = new StackPanel { Spacing = 4, Name = "TeamLearners" };
            foreach (var mon in answer.Learners.Take(MaxLearnersListed))
            {
                list.Children.Add(SpriteImages.WithIcon(_sprites, Wrapped(Ui.Small(mon.Text + (inTeam.Contains(mon.Key) ? " - in the team" : ""))), mon.Species, keepSlot: true));
            }

            if (count > MaxLearnersListed)
            {
                list.Children.Add(Ui.Text($"and {count - MaxLearnersListed} more; narrow the pool filter above to find one.", "tiny", "muted"));
            }

            _learners.Children.Add(list);
        }

        _learners.Children.Add(Wrapped(Ui.Hint("Each Pokémon is checked in its own generation, from one game's tables per generation (Emerald for Gen 3). Level-up and egg moves are not counted."
            + (answer.Skipped > 0 ? $" {answer.Skipped} in a newer format {(answer.Skipped == 1 ? "is" : "are")} left out." : ""))));
    }

    /// <summary>The report card shown now, or null when the card is off (Classic).</summary>
    internal TeamReportCard? Report { get; private set; }

    private void RefreshReport()
    {
        if (!_reportOn)
        {
            return;
        }

        var members = new List<TeamReportMember>();
        foreach (var mon in _team)
        {
            if (!_reportMembers.TryGetValue(mon.Key, out var member))
            {
                member = TeamPool.Pokemon(_libraryRoot, mon) is { } pk ? TeamReport.Member(pk) : null;
                _reportMembers[mon.Key] = member;
            }

            if (member is not null)
            {
                members.Add(member);
            }
        }

        var card = TeamReport.Build(members);
        Report = card;
        _report.Children.Clear();
        if (card.Members == 0)
        {
            _report.Children.Add(Wrapped(Ui.Text(_team.Count == 0 ? card.Verdict : "The team's Pokémon could not be read, so there is no report card yet.", "dim")));
            return;
        }

        _report.Children.Add(Wrapped(Ui.Strong(card.Verdict)));

        if (card.SharedWeaknesses.Count > 0)
        {
            _report.Children.Add(Ui.Text("Shared weaknesses", "tiny", "muted"));
            // One grid for all rows (V141-5): the pill column takes the widest pill, so every "Weak: ..." line starts at the same x.
            var rows = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 8, RowSpacing = 8, Name = "TeamReportWeaknesses" };
            foreach (var weak in card.SharedWeaknesses)
            {
                var who = "Weak: " + string.Join(", ", weak.Weak) + (weak.Resist.Count > 0 ? ". Takes it well: " + string.Join(", ", weak.Resist) : ". Nobody resists it");
                var row = rows.RowDefinitions.Count;
                rows.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
                var chip = TypeChip(weak.Name);
                chip.HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left;
                Grid.SetRow(chip, row);
                rows.Children.Add(chip);
                var text = Wrapped(Ui.Small(who));
                Grid.SetRow(text, row);
                Grid.SetColumn(text, 1);
                rows.Children.Add(text);
            }

            _report.Children.Add(rows);
        }

        // V151-4: with move coverage on and moves to count, its section replaces this own-types list (one coverage section, not two).
        var foldedIntoCoverage = _coverageOn && card.MembersWithMoves > 0;
        if (card.Uncovered.Count > 0 && !foldedIntoCoverage)
        {
            _report.Children.Add(Ui.Text("Nobody hits these super-effectively", "tiny", "muted"));
            var wrap = new WrapPanel();
            foreach (var type in card.Uncovered)
            {
                var chip = TypeChip(TypeChart.Name(type));
                chip.Margin = new Avalonia.Thickness(0, 0, 8, 8);
                wrap.Children.Add(chip);
            }

            _report.Children.Add(wrap);
        }

        if (_coverageOn)
        {
            AddMoveCoverage(card);
        }

        if (_speedOn && card.SpeedOrder.Count > 0)
        {
            AddSpeedOrder(card);
        }

        var left = _team.Count - members.Count;
        _report.Children.Add(Wrapped(Ui.Hint(TypeChart.EraLabel(card.Era) + " type chart. Counts each Pokémon's own types and its damaging moves (moves up to Gen 3; a newer move is not counted)."
            + (left > 0 ? $" {left} that could not be read {(left == 1 ? "is" : "are")} left out." : ""))));
    }

    // V151-1: what the chosen damaging moves hit super-effectively (a pill per type, hover names who), and what none of them do.
    private void AddMoveCoverage(TeamReportCard card)
    {
        _report.Children.Add(Ui.Text("Move coverage", "tiny", "muted"));
        if (card.MembersWithMoves == 0)
        {
            _report.Children.Add(Wrapped(Ui.Small("No damaging move on the team to count yet.")));
            return;
        }

        _report.Children.Add(Wrapped(Ui.Small($"The team's chosen moves hit {card.MovesHit.Count} of {card.MovesHit.Count + card.MovesMiss.Count} types super-effectively.")));
        _report.Children.Add(MoveTypeWrap("TeamMoveCovered", card.MovesHit.Select(c => (c.Type, "Hit by " + string.Join(", ", c.By)))));
        if (card.MovesMiss.Count > 0)
        {
            _report.Children.Add(Ui.Text("No chosen move hits these super-effectively", "tiny", "muted"));
            _report.Children.Add(MoveTypeWrap("TeamMoveMissed", card.MovesMiss.Select(t => (t, "No chosen move hits it super-effectively"))));
        }
    }

    // V152-2: the team fastest to slowest (rank, name, a bar against the fastest, the figure), then one line on who outspeeds whom.
    private void AddSpeedOrder(TeamReportCard card)
    {
        _report.Children.Add(Ui.Text("Speed order", "tiny", "muted"));
        _report.Children.Add(Wrapped(Ui.Small(card.SpeedLine)));
        var rows = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), ColumnSpacing = 8, RowSpacing = 8, Name = "TeamSpeedOrder" };
        var fastest = card.SpeedOrder[0].Value;
        foreach (var entry in card.SpeedOrder)
        {
            var row = rows.RowDefinitions.Count;
            rows.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            var rank = Ui.Small(entry.Rank.ToString(System.Globalization.CultureInfo.InvariantCulture));
            rank.MinWidth = 16;
            var middle = new StackPanel { Spacing = 4 };
            middle.Children.Add(Ui.Small(entry.Name + (entry.Tied ? " (tie)" : "")));
            middle.Children.Add(Ui.Bar((double)entry.Value / fastest, 4));
            var value = Ui.Small(entry.Value.ToString(System.Globalization.CultureInfo.InvariantCulture));
            var tip = entry.Outspeeds == 0 ? "Outspeeds nobody on the team" : $"Outspeeds {entry.Outspeeds} teammate{(entry.Outspeeds == 1 ? "" : "s")}";
            foreach (var cell in new Control[] { rank, middle, value })
            {
                Grid.SetRow(cell, row);
                ToolTip.SetTip(cell, tip);
                rows.Children.Add(cell);
            }

            Grid.SetColumn(middle, 1);
            Grid.SetColumn(value, 2);
        }

        _report.Children.Add(rows);
        _report.Children.Add(Wrapped(Ui.Hint(card.SpeedBasis == "Speed"
            ? "Speed at each Pokémon's level, from its IVs, EVs and nature; moves, items, paralysis and abilities are not counted."
            : "Base Speed of each species (the Speed stat could not be worked out for every Pokémon); levels, IVs and EVs are not counted.")));
    }

    private static WrapPanel MoveTypeWrap(string name, IEnumerable<(int Type, string Tip)> types)
    {
        var wrap = new WrapPanel { Name = name };
        foreach (var (type, tip) in types)
        {
            var chip = TypeChip(TypeChart.Name(type));
            chip.Margin = new Avalonia.Thickness(0, 0, 8, 8);
            ToolTip.SetTip(chip, tip);
            wrap.Children.Add(chip);
        }

        return wrap;
    }

    // The shared type pill (its own colour, Light contrast handled, colour-safe marks), as on the Pokedex and Collection pages.
    private static Border TypeChip(string type)
    {
        var chip = TypeLook.Chip(type);
        chip.VerticalAlignment = Avalonia.Layout.VerticalAlignment.Top;
        return chip;
    }

    private static TextBlock Wrapped(TextBlock text)
    {
        text.TextWrapping = Avalonia.Media.TextWrapping.Wrap;
        return text;
    }

    /// <summary>One imported set as the page shows it: the set, its legality pair for the picked generation and the owned match.</summary>
    internal sealed record ImportRow(ImportedSet Set, bool Legal, string Note, TeamPoolMon? Match);

    /// <summary>The sets of the last import (null before one, or when the section is off in Classic).</summary>
    internal IReadOnlyList<ImportRow>? Imported { get; private set; }

    /// <summary>The blocks of the last import that were left out, each with its reason.</summary>
    internal IReadOnlyList<RejectedSet> ImportRejected { get; private set; } = [];

    /// <summary>The per-set legality check; tests swap it to prove an unexpected throw leaves the card usable.</summary>
    internal Func<PKHeX.Core.ShowdownSet, int, (bool Legal, string Note)> CheckSet { get; set; } = ShowdownImport.Check;

    internal bool ImportEnabled => _import.IsEnabled;

    /// <summary>Reads <paramref name="text"/>, checks every set for Gen <paramref name="generation"/> games off the UI thread (the
    /// encounter search takes a moment per set) and shows one row per set and one line per rejected block.</summary>
    internal async Task ImportAsync(string? text, int generation)
    {
        if (!_importOn)
        {
            return;
        }

        var read = ShowdownImport.Read(text);
        _import.IsEnabled = false;
        _imported.Children.Clear();
        _imported.Children.Add(Ui.Loading("Checking the sets..."));
        List<(bool Legal, string Note)> checks;
        try
        {
            checks = await Task.Run(() => read.Sets.Select(s => CheckSet(s.Set, generation)).ToList());
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // V146-3 review: a PKHeX throw of a type Check does not filter must not leave Import disabled under the spinner.
            AppDiagnostics.Log.Info($"team builder: Showdown import check failed: {ex.GetType().Name}: {ex.Message}");
            Imported = null;
            ImportRejected = [];
            _imported.Children.Clear();
            _imported.Children.Add(Ui.Error("The sets could not be checked. Try fewer sets, or another generation."));
            return;
        }
        finally
        {
            _import.IsEnabled = true;
        }

        var matches = ShowdownImport.Match(read.Sets, _pool);
        Imported = [.. read.Sets.Select((s, i) => new ImportRow(s, checks[i].Legal, checks[i].Note, matches[i]))];
        ImportRejected = read.Rejected;
        AppDiagnostics.Log.Info($"team builder: Showdown import for Gen {generation}: {Imported.Count} sets, {Imported.Count(r => r.Legal)} legal, "
            + $"{Imported.Count(r => r.Match is not null)} owned, {ImportRejected.Count} left out");
        _useMatches.IsEnabled = Imported.Any(r => r.Match is not null);
        ShowImport(generation);
    }

    private void ShowImport(int generation)
    {
        _imported.Children.Clear();
        var rows = Imported ?? [];
        if (rows.Count == 0 && ImportRejected.Count == 0)
        {
            _imported.Children.Add(Wrapped(Ui.Hint("Nothing to import yet. Paste the text first; sets are separated by a blank line.")));
            return;
        }

        _imported.Children.Add(Wrapped(Ui.Strong($"{rows.Count} {(rows.Count == 1 ? "set" : "sets")} read: {rows.Count(r => r.Legal)} legal for Gen {generation}, "
            + $"{rows.Count(r => r.Match is not null)} you own")));
        foreach (var row in rows)
        {
            var (title, details, moves) = ShowdownImport.Lines(row.Set.Set);
            var lines = new StackPanel { Spacing = 4 };
            lines.Children.Add(Wrapped(Ui.Strong(title)));
            if (details.Length > 0)
            {
                lines.Children.Add(Wrapped(Ui.Small(details)));
            }

            lines.Children.Add(Wrapped(Ui.Small(moves.Length == 0 ? "No moves" : moves)));
            lines.Children.Add(LegalityLine(row.Legal, row.Note));
            lines.Children.Add(Wrapped(row.Match is { } owned ? Ui.Small("You own: " + owned.Text) : Ui.Text($"You own no {row.Set.Name} yet.", "small", "muted")));
            var item = SpriteImages.WithIcon(_sprites, lines, row.Set.Set.Species, Avalonia.Layout.VerticalAlignment.Top, keepSlot: true); // V166-3: one text edge
            item.Name = "ShowdownSetRow";
            _imported.Children.Add(item);
        }

        foreach (var left in ImportRejected)
        {
            var line = Wrapped(Ui.Text($"Set {left.Index} ({left.FirstLine}): {left.Reason}", "small", "warn"));
            line.Name = "ShowdownRejected";
            _imported.Children.Add(line);
        }

        _imported.Children.Add(Wrapped(Ui.Hint("A typed set has no met place, trainer or PID, so only what it says is checked: the species, moves, item, EVs and whether a game of that generation gives a Pokémon with those moves.")));
    }

    /// <summary>V200-19 LF B2: what the "Not legal" mark means (TeamPoolMon's Legal is PKHeX's legality analysis, VaultService.IsLegal).</summary>
    internal const string NotLegalTip = "PKHeX's legality check found something the official games would not give this Pokémon, such as a move, "
        + "ball or place met. It still works in your games, and nothing is changed.";

    /// <summary>V200-19 LF B1: one pool or team row, the front picture (or type emblem) left of the row's text.</summary>
    private Grid PoolRow(TeamPoolMon mon)
    {
        var type = TypeChart.Name(BattleHelper.CalcSpeciesTypes(7, mon.Species, mon.Holding.Form).Type1);
        // V200-19 LF3 F1: a fixed-width picture column (PartyFrontSlot), so every row's text starts at one x and rows are one height;
        // the picture's own width put Starly's text 30 px right of Turtwig's.
        var slot = SpriteImages.PartyFrontInSlot(_sprites, mon.Species, mon.Holding.Shiny,
            TypeLook.Emblem(type == "?" ? "Normal" : type, SpriteImages.PartyFrontMin), out var picture);
        picture.Name = "PoolPicture";
        // V200-19 LF B2: the row reads the Pokemon's name and place; a failed legality check is a "Not legal" mark (warn edge, word not
        // colour alone) whose tooltip says what it means, in place of the raw word "flagged" at the end of the line.
        var text = new StackPanel { Spacing = 4, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center };
        text.Children.Add(new TextBlock { Text = mon.Label, TextWrapping = Avalonia.Media.TextWrapping.Wrap });
        if (!mon.Holding.Legal)
        {
            var word = Ui.Tiny("Not legal");
            word.Classes.Add("strong");
            word.Classes.Add("warn");
            var mark = new Border { Child = word, Name = "NotLegalMark" };
            mark.Classes.Add("mark");
            mark.Classes.Add("warn");
            ToolTip.SetTip(mark, NotLegalTip);
            text.Children.Add(mark);
        }

        // V200-19 LF5 H3a: the picture stands on the slot's foot, so the text is centred on the picture itself, not on the 160 epx slot
        // (centred on the slot it sat high beside a 126 px sprite): a band as tall as the picture, on the same foot, holds it.
        var band = new Panel { Name = "PoolText", VerticalAlignment = Avalonia.Layout.VerticalAlignment.Bottom, Children = { text } };
        picture.SizeChanged += (_, e) => band.MinHeight = e.NewSize.Height;
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 12 };
        row.Children.Add(slot);
        Grid.SetColumn(band, 1);
        row.Children.Add(band);
        return row;
    }

    // Word mark plus sentence, never colour alone (the Hack health rows' pill).
    private static Grid LegalityLine(bool legal, string note)
    {
        var mark = Ui.Tiny(legal ? "Legal" : "Check");
        mark.Classes.Add("strong");
        mark.Classes.Set("warn", !legal);
        mark.Classes.Set("muted", legal);
        var pill = new Border { Child = mark, HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Top };
        pill.Classes.Add("mark");
        pill.Classes.Set("warn", !legal);
        var text = Wrapped(Ui.Small(note));
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("56,*"), ColumnSpacing = 12 };
        row.Children.Add(pill);
        Grid.SetColumn(text, 1);
        row.Children.Add(text);
        return row;
    }

    /// <summary>Replaces the team with the owned matches of the last import, in paste order, skipping sets Ryan owns none of.</summary>
    internal void UseImportMatches()
    {
        var owned = (Imported ?? []).Select(r => r.Match).OfType<TeamPoolMon>().Take(TeamStore.MaxMembers).ToList();
        if (owned.Count == 0)
        {
            return;
        }

        _team.Clear();
        _team.AddRange(owned);
        _status.Text = "";
        RefreshTeam();
    }

    private void RefreshSets(string? select = null)
    {
        var names = _store.List(m => AppDiagnostics.Log.Info(m)).Select(s => s.Name).ToList();
        _sets.ItemsSource = names;
        _sets.SelectedIndex = select is null ? -1 : names.FindIndex(n => string.Equals(n, select, StringComparison.OrdinalIgnoreCase));
        UpdateButtons();
    }

    private void UpdateButtons()
    {
        if (!_ready)
        {
            return;
        }

        _asAttacker.IsEnabled = _asDefender.IsEnabled = _poolList.SelectedIndex >= 0;
        _add.IsEnabled = _poolList.SelectedIndex >= 0 && _team.Count < TeamStore.MaxMembers;
        _remove.IsEnabled = _teamList.SelectedIndex >= 0;
        _copy.IsEnabled = _team.Count > 0;
        _picture.IsEnabled = _team.Count > 0;
        _save.IsEnabled = _team.Count > 0;
        _load.IsEnabled = _sets.SelectedItem is not null;
        _delete.IsEnabled = _sets.SelectedItem is not null;
    }

    private TeamSet ToSet(string name) => new()
    {
        Name = name,
        Members = [.. _team.Select(m => new TeamSetMember { Key = m.Key, Species = m.Species, Level = m.Holding.Level, Where = m.Holding.Where, Ot = m.Holding.Ot })],
    };

    internal void AddFromPool(int shownIndex)
    {
        if (shownIndex < 0 || shownIndex >= _shown.Count)
        {
            return;
        }

        if (_team.Count >= TeamStore.MaxMembers)
        {
            _status.Text = $"A team holds at most {TeamStore.MaxMembers} Pokémon.";
            return;
        }

        if (_team.Any(m => m.Key == _shown[shownIndex].Key))
        {
            _status.Text = "That Pokémon is already in the team.";
            return;
        }

        _team.Add(_shown[shownIndex]);
        _status.Text = "";
        RefreshTeam();
    }

    private void AddSelected() => AddFromPool(_poolList.SelectedIndex);

    internal void RemoveFromTeam(int index)
    {
        if (index < 0 || index >= _team.Count)
        {
            return;
        }

        _team.RemoveAt(index);
        _status.Text = "";
        RefreshTeam();
    }

    private void RemoveSelected() => RemoveFromTeam(_teamList.SelectedIndex);

    internal void SaveAs(string name)
    {
        _name.Text = name;
        SaveTeam();
    }

    private void SaveTeam()
    {
        _status.Text = _store.Save(_name.Text ?? "", _team, DateTimeOffset.Now);
        RefreshSets(TeamStore.CleanName(_name.Text));
    }

    internal void LoadByName(string name)
    {
        var index = _sets.ItemsSource?.Cast<string>().ToList().FindIndex(n => string.Equals(n, name, StringComparison.OrdinalIgnoreCase)) ?? -1;
        _sets.SelectedIndex = index;
        LoadSelected();
    }

    private void LoadSelected()
    {
        if (_sets.SelectedItem is not string name || _store.Read(name, m => AppDiagnostics.Log.Info(m)) is not { } set)
        {
            _status.Text = "That team could not be read.";
            return;
        }

        var resolved = TeamSets.Resolve(set, _pool);
        _team.Clear();
        _team.AddRange(resolved.Where(r => r.Mon is not null).Select(r => r.Mon!));
        _name.Text = set.Name;
        var gone = resolved.Count - _team.Count;
        _status.Text = gone == 0 ? $"Loaded team \"{set.Name}\"." : $"Loaded team \"{set.Name}\"; {gone} of its Pokémon are not held any more: "
            + string.Join("; ", resolved.Where(r => r.Mon is null).Select(r => r.Text));
        RefreshTeam();
    }

    internal void DeleteByName(string name)
    {
        _sets.SelectedIndex = _sets.ItemsSource?.Cast<string>().ToList().FindIndex(n => string.Equals(n, name, StringComparison.OrdinalIgnoreCase)) ?? -1;
        DeleteSelected();
    }

    private void DeleteSelected()
    {
        if (_sets.SelectedItem is not string name)
        {
            return;
        }

        _status.Text = _store.Delete(name) ? $"Deleted team \"{name}\"." : $"The team \"{name}\" could not be deleted.";
        RefreshSets();
    }

    internal void UseAsAttacker(int shownIndex)
    {
        if (CombatantFromPool(shownIndex) is not { } side)
        {
            return;
        }

        _attacker = side;
        _defGen.SelectedIndex = side.Generation - 1; // V166-2: a species defender starts in the attacker's generation (seven to pick from now)
        RefreshDamage();
        RefreshTryForSides();
    }

    internal void UseAsDefender(int shownIndex)
    {
        if (CombatantFromPool(shownIndex) is not { } side)
        {
            return;
        }

        SetDefender(side);
    }

    internal void UseSpeciesAsDefender(int generation, string? species, string? level)
    {
        if (DamageCalc.FindSpecies(generation, species) is not { } id)
        {
            _status.Text = $"No Gen {generation} Pokémon matches \"{(species ?? "").Trim()}\".";
            return;
        }

        var lv = int.TryParse(level, out var parsed) ? parsed : 50;
        if (DamageCalc.FromSpecies(generation, id, lv) is not { } side)
        {
            _status.Text = "That species could not be sized.";
            return;
        }

        SetDefender(side);
    }

    private void SetDefender(DamageCombatant side)
    {
        _defender = side;
        RefreshDamage();
        RefreshTryForSides();
    }

    private DamageCombatant? CombatantFromPool(int shownIndex)
    {
        if (shownIndex < 0 || shownIndex >= _shown.Count)
        {
            return null;
        }

        var pk = TeamPool.Pokemon(_libraryRoot, _shown[shownIndex]);
        if (pk is null)
        {
            _status.Text = "That Pokémon could not be read.";
            return null;
        }

        var side = DamageCalc.FromPokemon(pk);
        if (side is null)
        {
            _status.Text = DamageCalc.Unsupported;
            return null;
        }

        _status.Text = "";
        return side;
    }

    // V165-3: the result card says what it is for before anything is picked (it was an empty bordered box).
    private const string NoDamageYet = "Pick an attacker and a defender to see each move's damage here.";

    private void RefreshDamage()
    {
        var counting = Counting;
        // V168-2: the conditions row only shows for Gen 4-7 sides; hidden, it counts nothing (its settings are kept for the next Gen 4-7 pair).
        _conditionsRow.IsVisible = TryGeneration >= 4;
        var speed = ShowSpeedRows();
        // V175-2: a Quick Feet foe's status raises its Speed, so the box also shows for one while the Speed rows do.
        _defenderStatus.IsVisible = _defender?.Ability == DamageCalc.MarvelScale || speed && _defender?.Ability == MovePower.QuickFeet;
        var generation = TryGeneration;
        _defenderItemRow.IsVisible = counting && generation >= 4;
        _eviolite.IsVisible = generation >= 5;
        _vestItem.IsVisible = generation >= 6;
        _soulDew.IsVisible = generation <= 6 && _defender?.Species is DamageCalc.Latias or DamageCalc.Latios;
        _deepSeaScale.IsVisible = _defender?.Species == DamageCalc.Clamperl;
        _metalPowder.IsVisible = _defender?.Species == DamageCalc.Ditto;
        if (_defenderItem.SelectedItem is ComboBoxItem { IsVisible: false })
        {
            _defenderItem.SelectedIndex = 0;
        }

        _defenderFullHp.IsVisible = _defender?.Ability is DamageCalc.Multiscale or DamageCalc.ShadowShield;
        var conditions = ConditionsFor(TryGeneration);
        _estimateHint.Text = DamageCalc.EstimateFor(TryGeneration, counting, conditions);
        // V167-2: with the box on, each side also says the ability and item the card counts ("Ability Huge Power, holds Choice Band.").
        static string Extra(DamageCombatant side, bool on, bool item) => on && (item ? side.AbilityItemText : side.AbilityText) is { Length: > 0 } text ? " " + text : "";
        if (_attacker is { } attacker)
        {
            _attackerText.Text = "Attacker: " + attacker.Label + (attacker.Moves.Length == 0 ? ". It knows no moves." : ". Moves: " + string.Join(", ", attacker.MoveNames) + ".")
                + Extra(attacker, counting, item: true);
        }

        if (_defender is { } defender)
        {
            _defenderText.Text = "Defender: " + defender.Label + "." + Extra(defender, counting, item: false);
        }

        if (_attacker is null || _defender is null)
        {
            _damageText.Text = _attacker is null && _defender is null ? NoDamageYet
                : _attacker is null ? "Pick an attacker to see its moves." : "Pick a defender to see the damage.";
            return;
        }

        if (_attacker.Generation != _defender.Generation)
        {
            _damageText.Text = $"The attacker is Gen {_attacker.Generation} and the defender Gen {_defender.Generation}: damage only compares Pokémon of the same generation.";
            return;
        }

        var results = DamageCalc.AllMoves(_attacker, _defender, counting, conditions, VaryingPower, PositiveStages);
        if (results.Count == 0)
        {
            _damageText.Text = $"{_attacker.Name} knows no moves.";
            return;
        }

        // V167-2: counted, a move takes up to three lines (damage, critical hit, counted), so a blank line keeps the moves apart.
        // Off, Lines is the one damage line, so the card reads as before. V168-2: set conditions add a "Counted:" line too.
        // V171-2: so do Foul Play and a Psyshock kin ("uses <foe>'s Attack", "hits Defence") with nothing set.
        var lines = results.Select(r => r.Lines.ToList()).ToList();
        var spaced = counting || conditions is { IsClear: false } || lines.Any(l => l.Count > 1);
        var blocks = lines.Select(l => string.Join(Environment.NewLine, l)).ToList();
        IReadOnlyList<string> notes = [.. counting ? DamageCalc.Notes(_attacker, _defender, conditions) : [], .. DamageCalc.ConditionNotes(_attacker, conditions, _defender)];
        if (notes.Count > 0)
        {
            blocks.Add(string.Join(Environment.NewLine, notes));
        }

        _damageText.Text = string.Join(spaced ? Environment.NewLine + Environment.NewLine : Environment.NewLine, blocks);
    }

    /// <summary>V175-2 part 2c: shows the Speed rows and the foe's Choice Scarf / Iron Ball only while a Gyro Ball or Electro Ball (listed or
    /// tried) can use them: the varying-power box on and Gen 5+. Hidden, the Speed picks reset to clear (no change event fires when already clear).</summary>
    private bool ShowSpeedRows()
    {
        static bool UsesSpeed(int move) => move is MovePower.GyroBall or MovePower.ElectroBall;
        var shown = _conditionsOn && VaryingPower && TryGeneration >= 5
            && ((_attacker?.Moves.Any(UsesSpeed) ?? false) || (_tryOn && _picked is { } picked && UsesSpeed(picked.Id)));
        _speedRows.IsVisible = shown;
        _choiceScarf.IsVisible = _ironBall.IsVisible = shown;
        if (!shown)
        {
            _speedStage.Value = 0;
            _defenderSpeedStage.Value = 0;
            _paralysed.IsChecked = false;
            _defenderParalysed.IsChecked = false;
            _tailwind.IsChecked = false;
            _defenderTailwind.IsChecked = false;
        }

        return shown;
    }

    // The generation the "Try a move" row answers for: the attacker's, else the defender's, else Gen 3.
    private int TryGeneration => _attacker?.Generation ?? _defender?.Generation ?? 3;

    /// <summary>The conditions both cards count for <paramref name="generation"/>: the "Battle conditions" row (Gen 4-7), plus V170-2's
    /// "Foe holds" pick and "Foe at full HP" box while the "Count abilities and items" box is on, even when the row is off.</summary>
    private BattleConditions? ConditionsFor(int generation)
    {
        if (generation < 4)
        {
            return null;
        }

        var conditions = Conditions;
        if (!Counting)
        {
            return conditions;
        }

        var item = _defenderItem.SelectedItem is ComboBoxItem { IsVisible: true, Tag: int id } ? id : 0;
        var fullHp = !_defenderFullHp.IsVisible || _defenderFullHp.IsChecked != false;
        return item == 0 && fullHp ? conditions : (conditions ?? BattleConditions.Clear) with { DefenderItem = item, DefenderFullHp = fullHp };
    }

    /// <summary>V165-1: resolves the typed move and fills the power box from the generation's move table (blank when it has none).
    /// A power the player typed over the filled one stays until the move changes.</summary>
    private void PickTryMove()
    {
        if (!_tryOn)
        {
            return;
        }

        _picked = DamageCalc.PickMove(TryGeneration, _tryMove.Text);
        _filledPower = _picked?.Power?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "";
        _tryPower.Text = _filledPower; // TextChanged is posted, so refresh here too
        RefreshDamage(); // V175-2: a tried Gyro Ball or Electro Ball shows the Speed rows
        RefreshTry();
    }

    private void RefreshTry()
    {
        if (!_tryOn)
        {
            return;
        }

        var typed = (_tryMove.Text ?? "").Trim();
        if (typed.Length == 0)
        {
            _tryNote.Text = "Type a move's name: its power comes from the game's own move table, and you can type over it.";
            _tryText.Text = "";
            return;
        }

        if (_picked is null)
        {
            // PickMove already takes any move of this generation that starts with the text, so name guesses here would only be newer moves.
            var later = TeachableMoves.FindMove(typed);
            _tryNote.Text = later > 0
                ? $"{PKHeX.Core.GameInfo.Strings.movelist[later]} came after Gen {TryGeneration}, so Gen {TryGeneration} games do not have it."
                : $"No Gen {TryGeneration} move is called \"{typed}\".";
            _tryText.Text = "";
            return;
        }

        var powerText = (_tryPower.Text ?? "").Trim();
        int? power = int.TryParse(powerText, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var parsed) && parsed > 0 ? parsed : null;
        // V173-2 part 2c: with "Count moves whose power varies" on, a power still as filled from the table gives way to the move's own formula;
        // a power the player typed stays as typed.
        var formula = VaryingPower && powerText == _filledPower && _attacker is not null && MovePower.Varies(_attacker.Generation, _picked.Id);
        _tryText.Text = _attacker is null || _defender is null ? "Pick an attacker and a defender to see this move's damage."
            : _attacker.Generation != _defender.Generation ? "The attacker and defender are from different generations."
            : _picked.Status ? $"{_picked.Name}: no damage (a status move)."
            : power is null && !formula ? $"{_picked.Name}: no damage estimate without a power."
            : string.Join(Environment.NewLine, DamageCalc.Move(_attacker, _defender, _picked.Id, _picked.Name, formula ? null : power, Counting, ConditionsFor(TryGeneration),
                VaryingPower, PositiveStages).Lines);
        // A power the formula worked out replaces "type a power to try it"; a NO-GO case (no "Counted:" line) keeps the table's note.
        _tryNote.Text = formula && _tryText.Text.Contains($"Counted: {_picked.Name} ", StringComparison.Ordinal)
            ? $"{_picked.Name}'s power varies, so it is worked out for this pair (type a power to try your own)."
            : power is { } own && own != _picked.Power
            ? $"Typed power {own}" + (_picked.Power is { } table ? $" (the Gen {_picked.Generation} move table says {table})." : $" ({_picked.Name} has no set power in Gen {_picked.Generation}).")
            : power is null && _picked.Power is { } cleared
                ? $"Power cleared: type a power to see damage (the Gen {_picked.Generation} move table says {cleared})."
                : _picked.PowerNote;
    }

    /// <summary>Attacker or defender changed: a power still as filled follows the new generation's table, a typed one is kept.</summary>
    private void RefreshTryForSides()
    {
        if (!_tryOn)
        {
            return;
        }

        if (_picked?.Generation != TryGeneration && (_tryPower.Text ?? "").Trim() == _filledPower)
        {
            PickTryMove();
            return;
        }

        if (_picked?.Generation != TryGeneration)
        {
            _picked = DamageCalc.PickMove(TryGeneration, _tryMove.Text);
        }

        RefreshTry();
    }

    /// <summary>The team as Pokemon Showdown text, or null when it is empty or unreadable.</summary>
    internal string? ShowdownText() => TeamSets.Showdown(_libraryRoot, _team);

    /// <summary>V150-4: reads the team again (PKHeX, off the UI thread), draws the picture and hands it to the page's save step, which
    /// asks for a folder and never overwrites an older picture.</summary>
    internal async Task SavePictureAsync()
    {
        if (_savePicture is null || _team.Count == 0)
        {
            return;
        }

        _picture.IsEnabled = false;
        try
        {
            var team = _team.ToList();
            var name = _name.Text; // read on the UI thread: a TextBox touched inside Task.Run throws
            var now = DateTimeOffset.Now;
            var model = await Task.Run(() => TeamPicture.ForTeam(_libraryRoot, name, team, now));
            var png = await TeamCardRenderer.RenderAsync(model, _sprites);
            _pictureStatus.Text = await _savePicture(png, TeamPicture.FileName(model.Title, now));
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            AppDiagnostics.Log.Error("the team picture could not be saved", ex);
            _pictureStatus.Text = $"The team picture could not be saved ({ex.Message}).";
        }
        finally
        {
            _pictureStatus.IsVisible = _pictureStatus.Text?.Length > 0;
            UpdateButtons();
        }
    }

    private async Task CopyShowdownAsync()
    {
        var text = ShowdownText();
        if (text is null)
        {
            _status.Text = "The team's Pokémon could not be read.";
            return;
        }

        var clipboard = TopLevel.GetTopLevel(this)?.Clipboard;
        if (clipboard is null)
        {
            _status.Text = "Could not reach the clipboard.";
            return;
        }

        var data = new DataTransfer();
        data.Add(DataTransferItem.CreateText(text));
        await clipboard.SetDataAsync(data);
        _status.Text = "Copied the team as Showdown text.";
    }

    internal IReadOnlyList<string> PoolLines => _poolList.ItemsSource?.Cast<TeamPoolMon>().Select(m => m.Text).ToList() ?? [];

    internal IReadOnlyList<string> TeamLines => _teamList.ItemsSource?.Cast<TeamPoolMon>().Select(m => m.Text).ToList() ?? [];

    internal IReadOnlyList<string> SavedTeamNames => _sets.ItemsSource?.Cast<string>().ToList() ?? [];

    internal string SummaryText => _summary.Text ?? "";

    internal string StatusText => _status.Text ?? "";

    internal void SetFilter(string text) => _filter.Text = text;

    internal void SetMove(string text) => _move.Text = text;

    internal IReadOnlyList<string> LearnerTexts => _learners.GetLogicalDescendants().OfType<TextBlock>().Select(t => t.Text ?? "").ToList();

    internal string DamageLines => _damageText.Text ?? "";

    internal string EstimateHint => _estimateHint.Text ?? "";

    internal int DefenderGeneration => _defGen.SelectedIndex + 1;

    /// <summary>V165-1: types into the "Try a move" boxes and runs the posted TextChanged handlers' work now.</summary>
    internal void SetTryMove(string text)
    {
        _tryMove.Text = text;
        PickTryMove();
    }

    internal void SetTryPower(string text)
    {
        _tryPower.Text = text;
        RefreshTry();
    }

    internal string TryPowerText => _tryPower.Text ?? "";

    internal string TryNote => _tryNote.Text ?? "";

    internal string TryLine => _tryText.Text ?? "";

    internal bool TryShown => _tryMove.Parent is not null;

    internal string AttackerText => _attackerText.Text ?? "";

    internal string DefenderText => _defenderText.Text ?? "";

    internal bool CountShown => _count.Parent is not null;

    internal void SetCount(bool on) => _count.IsChecked = on;

    internal bool VaryingShown => _varying.Parent is not null;

    internal bool VaryingChecked => _varying.IsChecked == true;

    internal void SetVarying(bool on) => _varying.IsChecked = on;

    internal bool ConditionsShown => _conditionsRow.Parent is not null && _conditionsRow.IsVisible;

    /// <summary>V168-2: sets the "Battle conditions" row as a player would (each change refreshes the card).</summary>
    internal void SetConditions(BattleConditions conditions)
    {
        _weather.SelectedIndex = (int)conditions.Weather;
        _burned.IsChecked = conditions.Burned;
        _reflect.IsChecked = conditions.Reflect;
        _lightScreen.IsChecked = conditions.LightScreen;
        _stage.Value = conditions.Stage;
        _defenderStage.Value = conditions.DefenderStage;
        _defenderStatus.IsChecked = conditions.DefenderStatus;
        _speedStage.Value = conditions.SpeedStage;
        _defenderSpeedStage.Value = conditions.DefenderSpeedStage;
        _paralysed.IsChecked = conditions.Paralysed;
        _defenderParalysed.IsChecked = conditions.DefenderParalysed;
        _tailwind.IsChecked = conditions.Tailwind;
        _defenderTailwind.IsChecked = conditions.DefenderTailwind;
    }

    /// <summary>V176-2: the weather pick's choices in order (index = BattleWeather) and the one picked now.</summary>
    internal IReadOnlyList<string> WeatherChoices => [.. _weather.Items.OfType<string>()];

    internal string? WeatherPick => _weather.SelectedItem as string;

    internal bool DefenderStatusShown => _defenderStatus.IsVisible;

    internal bool SpeedRowsShown => _speedRows.Parent is not null && _speedRows.IsVisible && _conditionsRow.IsVisible;

    internal bool BurnedChecked => _burned.IsChecked == true;

    internal bool ParalysedChecked => _paralysed.IsChecked == true;

    internal void SetBurned(bool on) => _burned.IsChecked = on;

    internal void SetParalysed(bool on) => _paralysed.IsChecked = on;

    /// <summary>V175-2: the Speed picks as they stand (stages, paralysis, Tailwind; both sides), clear when the rows are hidden.</summary>
    internal BattleConditions SpeedPicks => new(SpeedStage: (int)(_speedStage.Value ?? 0), DefenderSpeedStage: (int)(_defenderSpeedStage.Value ?? 0),
        Paralysed: _paralysed.IsChecked == true, DefenderParalysed: _defenderParalysed.IsChecked == true, Tailwind: _tailwind.IsChecked == true,
        DefenderTailwind: _defenderTailwind.IsChecked == true);

    /// <summary>V170-2: the "Foe holds" pick as a player would (0 no item, 1 Eviolite, 2 Assault Vest; V172-2: 3 Soul Dew, 4 Deep Sea Scale,
    /// 5 Metal Powder, 6 Resist berry; V175-2: 7 Choice Scarf, 8 Iron Ball) and the "Foe at full HP" box.</summary>
    internal void SetDefenderItem(int index, bool fullHp = true)
    {
        _defenderItem.SelectedIndex = index;
        _defenderFullHp.IsChecked = fullHp;
    }

    internal bool DefenderItemShown => _defenderItemRow.Parent is not null && _defenderItemRow.IsVisible;

    internal bool AssaultVestShown => _vestItem.IsVisible;

    /// <summary>V172-2: the "Foe holds" choices a player can see now.</summary>
    internal IReadOnlyList<string> DefenderItemChoices => [.. _defenderItem.Items.OfType<ComboBoxItem>().Where(i => i.IsVisible).Select(i => (string)i.Content!)];

    internal string? DefenderItemPick => (_defenderItem.SelectedItem as ComboBoxItem)?.Content as string;

    internal bool DefenderFullHpShown => _defenderFullHp.IsVisible;

    internal IReadOnlyList<Control> Focusables =>
        [_filter, _poolList, _add, _teamList, _remove, _copy, .. (_importOn ? new Control[] { _paste, _importGen, _import, _useMatches } : []), .. (_learnOn ? new Control[] { _move } : []), _name, _save, _sets, _load, _delete, .. (_countOn ? new Control[] { _count, _defenderItem, _defenderFullHp } : []), .. (_conditionsOn ? new Control[] { _weather, _stage, _defenderStage, _burned, _reflect, _lightScreen, _defenderStatus, _speedStage, _defenderSpeedStage, _paralysed, _defenderParalysed, _tailwind, _defenderTailwind } : []), _asAttacker, _asDefender, _defSpecies, _defLevel, _defGen, _defBySpecies, .. (_tryOn ? new Control[] { _tryMove, _tryPower } : [])];

    internal IReadOnlyList<string> AllTexts => this.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text ?? "").ToList();
}
