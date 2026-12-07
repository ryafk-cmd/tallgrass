using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Tallgrass.Core;

namespace Tallgrass.App;

/// <summary>Task V16-3: the Link Room page. Two pickers for two of Ryan's own games; a pair that cannot link says why inline and the
/// Start button stays off. Start runs <see cref="LinkSession"/> (both saves backed up first, one window holding both games) off the
/// UI thread, and when the window closes the page shows what moved, read from the saves with PKHeX (<see cref="LinkRoom"/>), and the
/// backup names. Never while a game window is open, a save sync runs or a Vault move is under way.</summary>
internal sealed class LinkRoomView : StackPanel
{
    private readonly string _libraryRoot;
    private readonly IReadOnlyList<LibraryEntry> _games;
    private readonly bool _dsOn; // V118-4: the DS trade switch (comfort features) was on when the page opened
    private readonly List<TextBlock> _cableSteps = [];
    private readonly List<TextBlock> _dsSteps = [];
    private readonly Func<string, bool>? _isRunning;
    private readonly Func<bool>? _syncing;
    private readonly Func<bool>? _vaultMoving;
    private readonly Func<LinkGame, LinkGame, LinkPlan, ILinkProcess> _start;
    private readonly Func<byte[], PKHeX.Core.SaveFile?>? _loadSave;
    private readonly Action<string> _log;
    private readonly Func<bool>? _couchOn;
    private readonly Action<bool>? _setCouch;
    private readonly Func<int>? _padCount;
    private readonly Action<string, string, bool>? _remember;
    private readonly LinkTableStrip? _table;
    private readonly TextBlock _lastTime = new() { TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
    private readonly Button _pickAnother = Ui.CompactButton("Pick another");
    private readonly Grid _lastRow = new() { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 12, IsVisible = false };
    private (int First, int Second)? _lastPair;
    private readonly ToggleSwitch _couch = new() { Content = "Couch mode (each player on their own controller)", IsChecked = false };
    private readonly TextBlock _couchNote = new() { TextWrapping = TextWrapping.Wrap, IsVisible = false };
    private readonly Func<IReadOnlyList<string>>? _padNames;
    // V116-3: the seat badges (P1/P2 and the device each reads from) and the plug-in-a-pad empty state under the couch checkbox.
    private readonly StackPanel _seats = new() { Spacing = 8, IsVisible = false };
    private string _seatsKey = "";
    private string _seatsText = "";
    private string _emptyText = "";
    private string _emptyTitle = "";
    private readonly ComboBox _first = new() { HorizontalAlignment = HorizontalAlignment.Stretch, [Avalonia.Automation.AutomationProperties.NameProperty] = "Game 1 (left)" };
    private readonly ComboBox _second = new() { HorizontalAlignment = HorizontalAlignment.Stretch, [Avalonia.Automation.AutomationProperties.NameProperty] = "Game 2 (right)" };
    // LF2-8: Trade / Battle is a two-chip segmented choice between the seat cards (mutually exclusive in code, Trade by default).
    private readonly ToggleButton _tradeChip = new() { Content = "Trade", IsChecked = true, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Center };
    private readonly ToggleButton _battleChip = new() { Content = "Battle", HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Center };
    private readonly TextBlock _firstInfo = new() { TextWrapping = TextWrapping.Wrap, MinHeight = 20 };
    private readonly TextBlock _secondInfo = new() { TextWrapping = TextWrapping.Wrap, MinHeight = 20 };
    private readonly ContentControl _firstSeat = new();
    private readonly ContentControl _secondSeat = new();
    private bool _seatsShown;
    private readonly TextBlock _note = new() { TextWrapping = TextWrapping.Wrap, MinHeight = 24 };
    private readonly Button _startButton = new() { Content = "Start the link", IsEnabled = false };
    private readonly Button _stopButton = new() { Content = "Stop and save", IsVisible = false };
    private readonly StackPanel _result = new() { Spacing = 4 };
    private volatile bool _stopRequested;
    private volatile bool _running; // read from the sync and Vault threads (a session in its first second is "starting")
    private TaskCompletionSource? _ended;
    private Avalonia.Threading.DispatcherTimer? _timer;

    public LinkRoomView(string libraryRoot, IReadOnlyList<LibraryEntry> games, Func<LinkGame, LinkGame, LinkPlan, ILinkProcess> start,
        Func<string, bool>? isRunning = null, Func<bool>? syncing = null, Func<bool>? vaultMoving = null, Action<string>? log = null,
        Func<byte[], PKHeX.Core.SaveFile?>? loadSave = null, Func<bool>? couchOn = null, Action<bool>? setCouch = null, Func<int>? padCount = null,
        Func<LinkPairMemory?>? recall = null, Action<string, string, bool>? remember = null, Func<IReadOnlyList<string>>? padNames = null, Func<bool>? dsOn = null,
        Func<bool>? tableOn = null, LinkWifiPanel? wifi = null, Action? openTournament = null)
    {
        _dsOn = dsOn?.Invoke() == true;
        _table = tableOn?.Invoke() == true ? new LinkTableStrip() : null; // V122-4: the Link Table is a comfort feature, off for Classic
        _padNames = padNames;
        _remember = remember;
        _couchOn = couchOn;
        _setCouch = setCouch;
        _padCount = padCount;
        _libraryRoot = libraryRoot;
        _games = LinkRoom.Candidates(games, _dsOn);
        _start = start;
        _isRunning = isRunning;
        _syncing = syncing;
        _vaultMoving = vaultMoving;
        _loadSave = loadSave;
        _log = log ?? (_ => { });

        Spacing = 8;
        Children.Add(Ui.PageHeader("Link Room",
            _dsOn ? "Trade or battle between two of your own saves over an emulated link cable, or trade between two Nintendo DS games (Gen 4 and 5) over local wireless. Pick two games of the same kind. "
                + "Both saves are backed up first."
            : "Trade or battle between two of your own saves over an emulated link cable. Pick two Game Boy games or two Game Boy Advance games. "
                + "Both saves are backed up first."));

        var titles = _games.Select(g => g.Title).ToList();
        _first.ItemsSource = titles;
        _second.ItemsSource = titles;
        // LF2-10 (ESC-7 item 3): long titles trim with an ellipsis instead of clipping at 1100 wide.
        var trimmed = new Avalonia.Controls.Templates.FuncDataTemplate<string>((title, _) => new TextBlock { Text = title, TextTrimming = TextTrimming.CharacterEllipsis });
        _first.ItemTemplate = trimmed;
        _second.ItemTemplate = trimmed;
        _first.SelectionChanged += (_, _) => Refresh();
        _second.SelectionChanged += (_, _) => Refresh();
        foreach (var chip in new[] { _tradeChip, _battleChip })
        {
            chip.Classes.Add("chip");
        }

        _tradeChip.Click += (_, _) => SetBattle(false);
        _battleChip.Click += (_, _) => SetBattle(true);
        Avalonia.Automation.AutomationProperties.SetName(_tradeChip, "Trade");
        Avalonia.Automation.AutomationProperties.SetName(_battleChip, "Battle");
        _firstInfo.Classes.Add("hint");
        _secondInfo.Classes.Add("hint");
        _startButton.Classes.Add("cta");
        _startButton.MinWidth = 240;
        // 56 px tall with the label centred: a fixed Height alone leaves the ink 5.7 px high (QaLayout text-centre, measured).
        _startButton.Height = 56;
        _startButton.VerticalContentAlignment = VerticalAlignment.Center;
        _startButton.Padding = new Thickness(36, 12, 36, 12); // explicit: without it the label measures 4.3 px low
        _stopButton.Height = 56;
        _stopButton.VerticalContentAlignment = VerticalAlignment.Center;
        _stopButton.Padding = new Thickness(24, 12, 24, 12);
        _startButton.Click += (_, _) => CrashNet.SafeAsync(StartAsync);
        _stopButton.Click += (_, _) => _stopRequested = true;

        // LF2-8: the Link Room is a two-seat table: the left game's card, the link and the Trade / Battle choice, the right game's card.
        var form = new StackPanel { Spacing = 12 };
        _couchNote.Classes.Add("hint");
        // V116-1: the remembered pair is already picked; this row says so and "Pick another" empties both pickers.
        _lastTime.Classes.Add("hint");
        _pickAnother[Avalonia.Automation.AutomationProperties.NameProperty] = "Pick another pair of games";
        _pickAnother.Click += (_, _) => PickAnother();
        Grid.SetColumn(_pickAnother, 1);
        _lastRow.Children.Add(_lastTime);
        _lastRow.Children.Add(_pickAnother);
        form.Children.Add(_lastRow);
        if (_table is not null)
        {
            form.Children.Add(_table);
        }

        form.Children.Add(BuildTable());
        _couch.IsChecked = _couchOn?.Invoke() == true;
        _couch.IsCheckedChanged += (_, _) =>
        {
            _setCouch?.Invoke(_couch.IsChecked == true);
            Refresh();
        };
        // LF3-1c: below the two seat cards the page is PageSections (h3 plus rows at the shared 8 px rhythm), and the five steps
        // are always shown as the last one, so the page no longer ends in an empty lower third.
        // D-19: the reason the Start button is off sits right under it, in the hint style, not a floating body line above it.
        _note.Classes.Add("hint");
        var steps = new List<Control>();
        steps.Add(Ui.Hint("1. Pick two games and choose Trade or Battle."));
        foreach (var step in new[]
        {
            "2. Press Start the link. One window opens holding both games.",
            "3. Walk both characters to the Cable Club (or the Pokémon Center's cable counter).",
            "4. Keyboard: Tab picks the side you play. Pad 1 plays the left game, pad 2 the right.",
            "5. Close the window when you are done and both games save.",
        })
        {
            var line = Ui.Hint(step);
            _cableSteps.Add(line);
            steps.Add(line);
        }

        // V118-4: a DS pair opens two windows and meets in the Union Room, so the cable steps would be wrong for it.
        if (_dsOn)
        {
            foreach (var step in new[]
            {
                "2. Press Start the link. Two windows open, one per game.",
                "3. In each, go up to the Pokémon Center's second floor, talk to the Union Room attendant, then talk to the other trainer and pick Trade.",
                "4. Click a window to play that game.",
                "5. Close both windows when you are done and both games save.",
            })
            {
                var line = Ui.Hint(step);
                line.IsVisible = false;
                _dsSteps.Add(line);
                steps.Add(line);
            }
        }

        form.Margin = new Avalonia.Thickness(0, 8, 0, 0);
        Children.Add(form);
        Children.Add(Ui.PageSection("Options", _couch, _couchNote, _seats));
        Children.Add(Ui.PageSection("Start", new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, Children = { _startButton, _stopButton } }, _note));
        if (openTournament is not null)
        {
            // V127-3: the couch tournament page (Comfort, so the caller passes null for Classic players). After the Start section: the main action stays first.
            // V130-2: the button says what it does, so it no longer repeats its section heading.
            var tournament = new Button { Content = "Set up a tournament", Name = "LinkRoomTournamentButton", HorizontalAlignment = HorizontalAlignment.Left };
            Avalonia.Automation.AutomationProperties.SetName(tournament, "Set up a tournament");
            tournament.Click += (_, _) => openTournament();
            Children.Add(Ui.PageSection("Couch tournament", Ui.Hint("Three to eight people take turns on this PC: a bracket, a wins table, and a Link Room match for each pairing."), tournament));
        }

        Children.Add(Ui.PageSection("How linking works", [.. steps]));
        Children.Add(_result);
        if (wifi is not null)
        {
            AddWifi(wifi);
        }

        if (_games.Count < 2)
        {
            _note.Text = _dsOn
                ? "The Link Room needs two Pokémon games of the same kind in your library (Game Boy, Game Boy Advance or DS generation 4 and 5), each with a save. Add games and play them once, then come back."
                : "The Link Room needs two Game Boy or Game Boy Advance Pokémon games in your library (generation 1 to 3), each with a save. Add games and play them once, then come back.";
        }
        else
        {
            var memory = recall?.Invoke();
            if (LinkRoom.RememberedPair(_games, memory) is { } last)
            {
                _first.SelectedIndex = last.First;
                _second.SelectedIndex = last.Second;
                SetBattle(memory!.Battle);
                _lastTime.Text = $"Last time: {_games[last.First].Title} and {_games[last.Second].Title}.";
                _lastPair = (last.First, last.Second);
                _lastRow.IsVisible = true;
            }
            else
            {
                var (first, second) = LinkRoom.DefaultPair(_games, _libraryRoot);
                _first.SelectedIndex = first;
                _second.SelectedIndex = second;
            }
        }
    }

    /// <summary>V122-6: the "This PC / Wi-Fi" switch beside the title. Wi-Fi swaps the header (Experimental) and every cable section for
    /// the <see cref="LinkWifiPanel"/>; the cable page stays as it was, only hidden.</summary>
    private void AddWifi(LinkWifiPanel wifi)
    {
        _wifi = wifi;
        var cableHeader = Children[0];
        Children.RemoveAt(0);
        _cableParts.AddRange(Children);
        _wifiHeader = Ui.PageHeader("Link Room over Wi-Fi", "Two PCs on the same home network. No internet, no account; nothing leaves your network.", experimental: true);
        _wifiHeader.IsVisible = false;
        _cableParts.Add(cableHeader);
        foreach (var chip in new[] { _thisPcChip, _wifiChip })
        {
            chip.Classes.Add("chip");
        }

        _thisPcChip.Click += (_, _) => ShowWifi(false);
        _wifiChip.Click += (_, _) => ShowWifi(true);
        var heads = new Panel { Children = { cableHeader, _wifiHeader } };
        var chips = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, VerticalAlignment = VerticalAlignment.Top, Children = { _thisPcChip, _wifiChip } };
        Grid.SetColumn(chips, 1);
        Children.Insert(0, new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 16, Children = { heads, chips } });
        wifi.IsVisible = false;
        Children.Add(wifi);
    }

    /// <summary>V122-6: show the Wi-Fi panel (true) or the one-PC Link Room (false). The switch is off while either side runs a session.</summary>
    internal void ShowWifi(bool on)
    {
        if (_wifi is null || _running || _wifi.Active)
        {
            _thisPcChip.IsChecked = _wifi?.IsVisible != true;
            _wifiChip.IsChecked = _wifi?.IsVisible == true;
            return;
        }

        _thisPcChip.IsChecked = !on;
        _wifiChip.IsChecked = on;
        foreach (var part in _cableParts)
        {
            part.IsVisible = !on;
        }

        _wifiHeader!.IsVisible = on;
        _wifi.IsVisible = on;
    }

    internal bool WifiShown => _wifi?.IsVisible == true;

    internal bool WifiOffered => _wifi is not null;

    internal LinkWifiPanel? Wifi => _wifi;

    private LinkWifiPanel? _wifi;
    private StackPanel? _wifiHeader;
    private readonly List<Control> _cableParts = [];
    private readonly ToggleButton _thisPcChip = new() { Content = "This PC", IsChecked = true, HorizontalContentAlignment = HorizontalAlignment.Center, MinWidth = 80 };
    private readonly ToggleButton _wifiChip = new() { Content = "Wi-Fi", HorizontalContentAlignment = HorizontalAlignment.Center, MinWidth = 80 };

    /// <summary>"Pick another": both pickers empty (Start stays off until two games are chosen again) and focus on Game 1.</summary>
    internal void PickAnother()
    {
        _first.SelectedIndex = -1;
        _second.SelectedIndex = -1;
        _lastRow.IsVisible = false;
        Refresh();
        _first.Focus();
    }

    /// <summary>The "Last time" line, or empty when no remembered pair is on the page (tests).</summary>
    internal string LastTimeText => _lastRow.IsVisible ? _lastTime.Text ?? "" : "";

    internal bool PickAnotherVisible => _lastRow.IsVisible;

    internal int FirstIndex => _first.SelectedIndex;

    internal int SecondIndex
    {
        get => _second.SelectedIndex;
        set => _second.SelectedIndex = value;
    }

    private LibraryEntry? Pick(ComboBox box) => box.SelectedIndex >= 0 && box.SelectedIndex < _games.Count ? _games[box.SelectedIndex] : null;

    private string RomPath(LibraryEntry game) => Path.Combine(_libraryRoot, game.LibraryFileName);

    /// <summary>Test seam (V118-4): the "How linking works" lines now shown (steps 2 to 5 follow the picked pair).</summary>
    internal IReadOnlyList<string> VisibleStepLines => [.. _cableSteps.Concat(_dsSteps).Where(l => l.IsVisible).Select(l => l.Text ?? "")];

    private LinkMode Mode => _battleChip.IsChecked == true ? LinkMode.Battle : LinkMode.Trade;

    /// <summary>The two chips are one segmented choice: exactly one is on.</summary>
    private void SetBattle(bool battle)
    {
        _tradeChip.IsChecked = !battle;
        _battleChip.IsChecked = battle;
        Refresh();
    }

    /// <summary>LF2-8: the table. Left seat card, the link and the Trade / Battle chips in the middle, right seat card.</summary>
    private Grid BuildTable()
    {
        var chips = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*"), ColumnSpacing = 4 };
        Grid.SetColumn(_battleChip, 1);
        chips.Children.Add(_tradeChip);
        chips.Children.Add(_battleChip);
        var middle = new StackPanel { Spacing = 12, VerticalAlignment = VerticalAlignment.Center, Children = { chips } };
        if (_table is null)
        {
            // V130-2: with the Link Table above, its cable is the one link icon on the page; the chain here only stays for Classic, which has no strip.
            var link = Ui.Icon("LinkSimple", 32);
            link.HorizontalAlignment = HorizontalAlignment.Center;
            middle.Children.Insert(0, link);
        }
        else
        {
            // ...and the strip already names console and generation, so the seat cards drop the same line.
            _firstInfo.IsVisible = false;
            _secondInfo.IsVisible = false;
        }
        var table = new Grid { ColumnDefinitions = new ColumnDefinitions("*,224,*"), ColumnSpacing = 16 };
        Grid.SetColumn(middle, 1);
        var right = SeatCard("RIGHT GAME", _second, _secondInfo, _secondSeat);
        Grid.SetColumn(right, 2);
        table.Children.Add(SeatCard("LEFT GAME", _first, _firstInfo, _firstSeat));
        table.Children.Add(middle);
        table.Children.Add(right);
        return table;
    }

    private static Border SeatCard(string caption, ComboBox picker, TextBlock info, ContentControl seat)
    {
        var head = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { Ui.Icon("GameController", 20), Ui.Hint(caption) } };
        seat.IsVisible = false;
        seat.HorizontalAlignment = HorizontalAlignment.Left;
        var card = new Border { Child = new StackPanel { Spacing = 12, Children = { head, picker, info, seat } } };
        card.Classes.Add("card");
        return card;
    }

    private static string InfoLine(LibraryEntry? game) => game is null ? "Pick a game." : $"{LibraryCards.ConsoleLabel(game.System)} · generation {game.Generation}";

    /// <summary>Why the chosen pair cannot start right now, or null.</summary>
    private string? Refusal()
    {
        if (_running)
        {
            return "A link session is running. Close its window (or press Stop and save) first.";
        }

        if (Pick(_first) is not { } a || Pick(_second) is not { } b)
        {
            return "Pick two games.";
        }

        if (_vaultMoving?.Invoke() == true)
        {
            return "A Vault move is in progress. Try again in a moment.";
        }

        if (_syncing?.Invoke() == true)
        {
            return "Save sync is running right now. Try again in a moment.";
        }

        return LinkRoom.PairRefusal(a, b, _libraryRoot, _isRunning, Mode);
    }

    /// <summary>The extra Player arguments for a link session: couch mode gives each player their own controller (task V113-5).</summary>
    internal static string[] PlayerExtraArgs(bool couch) => couch ? ["--show-errors", "--couch"] : ["--show-errors"];

    /// <summary>Couch mode checkbox state, for tests.</summary>
    internal bool CouchOn => _couch.IsChecked == true;

    internal void SetCouchOn(bool on) => _couch.IsChecked = on;

    /// <summary>The couch-mode line under the checkbox; empty while the box is off.</summary>
    internal string CouchText => _couchNote.IsVisible ? $"{_couchNote.Text} {_emptyText}".Trim() : "";

    /// <summary>The seat badges as shown ("P1 Xbox Controller", one per line); empty while there are none.</summary>
    internal string SeatsText => _seatsShown ? _seatsText : "";

    /// <summary>The empty state's title ("Plug in a controller"), or empty when couch mode has what it needs.</summary>
    internal string CouchEmptyTitle => _seatsShown ? _emptyTitle : "";

    private IReadOnlyList<string> PadNames()
    {
        var count = _padCount?.Invoke() ?? 0;
        var names = _padNames?.Invoke() ?? [];
        return [.. Enumerable.Range(0, count).Select(i => i < names.Count && names[i].Length > 0 ? names[i] : $"Controller {i + 1}")];
    }

    private void RefreshCouch()
    {
        var on = _couch.IsChecked == true;
        _couchNote.IsVisible = on;
        _seats.IsVisible = false;
        _seatsShown = false;
        _firstSeat.IsVisible = false;
        _secondSeat.IsVisible = false;
        if (!on)
        {
            return;
        }

        var picked = Pick(_first) is not null && Pick(_second) is not null;
        var kind = Pick(_first) is { } a && Pick(_second) is { } b ? LinkRoute.For(a.System, b.System).Kind : LinkKind.None;
        var view = CouchAssignment.Seats(kind, PadNames());
        // LF2-8: P1 sits under the left card and P2 under the right one; _seats keeps only the "Plug in a controller" card below the table.
        _seatsShown = view.Badges.Count > 0;
        _seats.IsVisible = _seatsShown && view.EmptyTitle is not null;
        _firstSeat.IsVisible = _seatsShown;
        _secondSeat.IsVisible = view.Badges.Count > 1;
        _emptyText = view.EmptyBody ?? "";
        _emptyTitle = view.EmptyTitle ?? "";
        // The empty card already says what to plug in, so the note keeps only the line about where the pads are handed out.
        // V116-4 D4: with no pair picked there is nothing to say about linking yet (the old text claimed the games cannot link).
        const string handedOut = "The controllers are handed out in the game window, not here.";
        _couchNote.Text = !picked ? "Pick two games to see how couch mode seats the players. " + handedOut
            : kind == LinkKind.DsLocalWireless ? "Couch mode does not apply to DS trades yet: you play each window yourself."
            : view.EmptyTitle is not null ? handedOut
            : CouchAssignment.PageText(kind, _padCount?.Invoke() ?? 0) + " " + handedOut;
        var key = string.Join('|', view.Badges.Select(b => $"{b.Seat}:{b.Device}:{b.Ready}")) + "|" + view.EmptyTitle;
        _seatsText = string.Join('\n', view.Badges.Select(b => $"{b.Seat} {b.Device}")) + (view.EmptyTitle is null ? "" : "\n" + view.EmptyTitle);
        if (key == _seatsKey)
        {
            return;
        }

        _seatsKey = key;
        _seats.Children.Clear();
        _firstSeat.Content = view.Badges.Count > 0 ? SeatRow(view.Badges[0]) : null;
        _secondSeat.Content = view.Badges.Count > 1 ? SeatRow(view.Badges[1]) : null;

        if (view.EmptyTitle is not null)
        {
            var title = Ui.H3(view.EmptyTitle);
            var body = Ui.Hint(view.EmptyBody ?? "");
            body.TextWrapping = TextWrapping.Wrap;
            var card = new Border { Child = new StackPanel { Spacing = 4, Children = { title, body } } };
            card.Classes.Add("glass");
            _seats.Children.Add(card);
        }
    }

    private static StackPanel SeatRow(CouchBadge badge)
    {
        var seat = new TextBlock { Text = badge.Seat };
        seat.Classes.Add("seattext");
        var pill = new Border { Child = seat };
        pill.Classes.Add("seatpill");
        if (!badge.Ready)
        {
            pill.Classes.Add("idle");
        }

        var device = new TextBlock { Text = badge.Device, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
        if (!badge.Ready)
        {
            device.Classes.Add("hint");
        }

        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { pill, device } };
        Avalonia.Automation.AutomationProperties.SetName(row, $"Player {badge.Seat[1..]}: {badge.Device}");
        return row;
    }

    private void Refresh()
    {
        // V116-5 S3: "Last time: A and B" stops being true once the pickers hold another pair.
        if (_lastPair is { } remembered && (_first.SelectedIndex, _second.SelectedIndex) != remembered)
        {
            _lastRow.IsVisible = false;
        }

        _firstInfo.Text = InfoLine(Pick(_first));
        _secondInfo.Text = InfoLine(Pick(_second));
        if (_table is not null && !_running)
        {
            _table.SetGames(Pick(_first), Pick(_second));
        }

        var dsPair = Pick(_first)?.System == GameSystem.NintendoDS || Pick(_second)?.System == GameSystem.NintendoDS;
        foreach (var line in _cableSteps) line.IsVisible = !dsPair;
        foreach (var line in _dsSteps) line.IsVisible = dsPair;
        RefreshCouch();
        var refusal = Refusal();
        _startButton.IsEnabled = refusal is null;
        _note.Text = refusal
            ?? (Pick(_first) is { } a && Pick(_second) is { } b ? LinkRoom.PairNote(a, b, Mode) : null)
            ?? LinkRoom.Hint(Mode, Pick(_first)?.Generation ?? 1);
    }

    /// <summary>Starts the session and shows the result when it ends. Returns when the session is over (the Start button awaits it;
    /// tests await it too).</summary>
    internal async Task StartAsync()
    {
        if (Refusal() is { } refusal)
        {
            _note.Text = refusal;
            _startButton.IsEnabled = false;
            return;
        }

        var (a, b) = (Pick(_first)!, Pick(_second)!);
        _remember?.Invoke(a.LibraryFileName, b.LibraryFileName, Mode == LinkMode.Battle);
        var (romA, romB) = (RomPath(a), RomPath(b));
        var before = new[] { LinkRoom.Snapshot(romA, _loadSave), LinkRoom.Snapshot(romB, _loadSave) };
        var session = new LinkSession(new LinkGame(romA, a.System, a.Generation), new LinkGame(romB, b.System, b.Generation), _start, _isRunning,
            _loadSave is null ? null : path => LinkSession.IsReadableSave(path, _loadSave));

        _ended = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _running = true;
        _stopRequested = false;
        _result.Children.Clear();
        _table?.Reset(true);
        _startButton.IsEnabled = false;
        _stopButton.IsVisible = true;
        _first.IsEnabled = false;
        _second.IsEnabled = false;
        _tradeChip.IsEnabled = false;
        _battleChip.IsEnabled = false;
        var mode = Mode;
        _note.Text = a.System == GameSystem.NintendoDS
            ? $"Linking {a.Title} and {b.Title}. Two windows opened, one per game. Talk to each other in the Union Room and trade; close both windows when you are done."
            : $"Linking {a.Title} and {b.Title}. Walk both characters to the cable {(mode == LinkMode.Battle ? "counter and battle" : "machine and trade")}; close the window when you are done.";
        _log($"link room: {a.Title} + {b.Title} starting");

        LinkSessionResult result;
        try
        {
            // Backups and the wait both touch disk or block, so they run off the UI thread; this one task owns the session.
            result = await Task.Run(() =>
            {
                var refused = session.Start();
                if (refused is not null)
                {
                    return refused;
                }

                while (true)
                {
                    if (_stopRequested)
                    {
                        return session.Stop(TimeSpan.FromSeconds(10));
                    }

                    if (session.WaitForEnd(TimeSpan.FromSeconds(1)) is { } ended)
                    {
                        return ended;
                    }
                }
            });
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            _log($"link room: session failed: {ex}");
            result = new LinkSessionResult(LinkOutcome.Crashed, $"The link stopped unexpectedly ({ex.Message}). Check both games' saves; the backups are in each game's save history.", []);
        }

        try
        {
            IReadOnlyList<LinkTrade> trades = [];
            if (result.Outcome != LinkOutcome.Refused)
            {
                trades = await Task.Run(() => LinkRoom.Summarise(result, before, _loadSave));
            }

            if (result.Outcome == LinkOutcome.Refused)
            {
                _table?.Reset(false);
            }
            else if (mode == LinkMode.Battle)
            {
                _table?.ShowBattled();
            }
            else
            {
                _table?.Play(trades);
            }

            _log($"link room: {result.Outcome}: {result.Message}");
            foreach (var line in result.Outcome == LinkOutcome.Refused ? [result.Message] : LinkRoom.Lines(result, trades, mode))
            {
                _result.Children.Add(new TextBlock { Text = line, TextWrapping = TextWrapping.Wrap });
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // The summary is a convenience: a save PKHeX chokes on must never take the app down or leave the page stuck (V16-6 M2).
            _log($"link room: summary failed: {ex}");
            _table?.Reset(false);
            _result.Children.Add(new TextBlock { Text = result.Message, TextWrapping = TextWrapping.Wrap });
            _result.Children.Add(new TextBlock { Text = $"The summary of what changed could not be read ({ex.Message}). Look at both games' Pokémon lists; the backups are in each game's save history.", TextWrapping = TextWrapping.Wrap });
        }
        finally
        {
            _running = false;
            _stopButton.IsVisible = false;
            _first.IsEnabled = true;
            _second.IsEnabled = true;
            _tradeChip.IsEnabled = true;
            _battleChip.IsEnabled = true;
            Refresh();
            _ended?.TrySetResult();
        }
    }

    /// <summary>True from Start until the session has ended and its summary is shown. The sync, Vault and launch checks treat it as
    /// "a game window may be about to open": the link player's first second has no claim on its games yet (V16-6 L10).</summary>
    internal bool Running => _running || _wifi?.Active == true;

    /// <summary>Ends a running session the way the Stop button does (the player gets 10 s to flush both saves) and completes when its
    /// summary is shown; completes at once when nothing runs. The main window waits on this before it closes (V16-6 L2).</summary>
    internal Task EndSessionAsync()
    {
        var wifi = _wifi?.EndAsync() ?? Task.CompletedTask; // V122-6: a Wi-Fi session's game window closes and saves too
        if (!_running || _ended is not { } ended)
        {
            return wifi;
        }

        _stopRequested = true;
        return Task.WhenAll(ended.Task, wifi);
    }

    /// <summary>The page's own state (a game closed, a sync finished) goes stale while it sits open: look again every 2 s while it is on
    /// screen (V16-6 L6). Never while a session runs, which has its own note.</summary>
    internal void RefreshNow()
    {
        if (!_running)
        {
            Refresh();
        }
    }

    protected override void OnAttachedToVisualTree(Avalonia.VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _timer ??= new Avalonia.Threading.DispatcherTimer(TimeSpan.FromSeconds(2), Avalonia.Threading.DispatcherPriority.Background, (_, _) => CrashNet.Safe(RefreshNow));
        _timer.Start();
    }

    protected override void OnDetachedFromVisualTree(Avalonia.VisualTreeAttachmentEventArgs e)
    {
        _timer?.Stop();
        base.OnDetachedFromVisualTree(e);
    }

    // ---- test hooks ----

    internal IReadOnlyList<string> GameNames => _games.Select(g => g.Title).ToList();

    internal string NoteText => _note.Text ?? "";

    /// <summary>V122-4: the Link Table strip, null when the comfort feature is off.</summary>
    internal LinkTableStrip? Table => _table;

    internal bool CanStart => _startButton.IsEnabled;

    internal IReadOnlyList<string> ResultLines => _result.Children.OfType<TextBlock>().Select(t => t.Text ?? "").ToList();

    /// <summary>LF2-8: the Game page's "Link with another game": the left seat is that game, the right seat is empty for the player to fill.</summary>
    internal void PresetLeft(LibraryEntry game)
    {
        var index = _games.ToList().FindIndex(g => string.Equals(g.LibraryFileName, game.LibraryFileName, StringComparison.Ordinal));
        if (index >= 0)
        {
            PickGames(index, -1);
        }
    }

    internal string LeftTitle => Pick(_first)?.Title ?? "";

    internal void PickGames(int firstIndex, int secondIndex)
    {
        _first.SelectedIndex = firstIndex;
        _second.SelectedIndex = secondIndex;
    }

    internal void PickMode(LinkMode mode) => SetBattle(mode == LinkMode.Battle);

    internal void RequestStop() => _stopRequested = true;
}
