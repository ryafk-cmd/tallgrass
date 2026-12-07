using System.Net;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Tallgrass.Core;

namespace Tallgrass.App;

/// <summary>Task V122-6: the Link Room over home Wi-Fi (plans/V122-6.md, mocks artifacts/V122-1/mock-4/5/6). The left card hosts
/// (pick a game, show the pairing code and this PC's address, wait) or joins (game, host address, code); once linked it shows one
/// status line, and the "other PC went away" card when the link drops. The right card says how it works and what it never does.
/// The handshake and the game run in the Player (<see cref="LinkWireSession"/>); this page only shows its status lines.</summary>
internal sealed class LinkWifiPanel : Grid
{
    private readonly string _libraryRoot;
    private readonly IReadOnlyList<LibraryEntry> _games;
    private readonly Func<IReadOnlyList<string>, ILinkWireProcess> _start;
    private readonly Func<string, bool>? _isRunning;
    private readonly Func<IPAddress?> _thisPc;
    private readonly Func<string> _newCode;
    private readonly Action<Action> _post;
    private readonly Action<string> _log;
    private LinkWireSession? _session;

    private readonly ToggleButton _hostChip = new() { Content = "Host", IsChecked = true, HorizontalContentAlignment = HorizontalAlignment.Center, MinWidth = 80 };
    private readonly ToggleButton _joinChip = new() { Content = "Join", HorizontalContentAlignment = HorizontalAlignment.Center, MinWidth = 80 };
    private readonly ComboBox _game = new() { HorizontalAlignment = HorizontalAlignment.Stretch, [Avalonia.Automation.AutomationProperties.NameProperty] = "Your game" };

    // Host: the form before hosting, then the code plate, address and waiting line.
    private readonly StackPanel _hostForm = new() { Spacing = 12 };
    private readonly Button _hostButton = new() { Content = "Start hosting" };
    private readonly StackPanel _hosting = new() { Spacing = 12, IsVisible = false };
    private readonly TextBlock _code = new() { HorizontalAlignment = HorizontalAlignment.Center };
    private readonly TextBlock _address = new();
    private readonly TextBlock _hostGame = new();
    private readonly StackPanel _gameRow;

    // Join: the host's address and the typed code.
    private readonly StackPanel _joinForm = new() { Spacing = 12, IsVisible = false };
    private readonly TextBox _joinAddress = new() { PlaceholderText = "192.168.1.24:7071", [Avalonia.Automation.AutomationProperties.NameProperty] = "Host address" };
    private readonly TextBox _joinCode = new() { PlaceholderText = "K7QM-4TXD", MaxLength = 9, [Avalonia.Automation.AutomationProperties.NameProperty] = "Pairing code" };
    private readonly Button _joinButton = new() { Content = "Join" };

    // Shared by both sides once the Player runs.
    private readonly Border _status = new() { IsVisible = false };
    private readonly TextBlock _statusText = new() { TextWrapping = TextWrapping.Wrap };
    private readonly Button _cancelButton = new() { Content = "Cancel", IsVisible = false };
    private readonly Border _lost = new() { IsVisible = false };
    private readonly TextBlock _lostText = new() { TextWrapping = TextWrapping.Wrap };
    private readonly Button _endButton = new() { Content = "End session", IsVisible = false };
    private readonly TextBlock _problem = Ui.Error("");

    public LinkWifiPanel(string libraryRoot, IReadOnlyList<LibraryEntry> games, Func<IReadOnlyList<string>, ILinkWireProcess> start,
        Func<string, bool>? isRunning = null, Func<IPAddress?>? thisPc = null, Func<string>? newCode = null, Action<Action>? post = null,
        Action<string>? log = null)
    {
        _libraryRoot = libraryRoot;
        _games = [.. LinkRoom.Candidates(games).Where(g => LinkWireGame.Refusal(g.System) is null)];
        _start = start;
        _isRunning = isRunning;
        _thisPc = thisPc ?? LanHost.ThisPc;
        _newCode = newCode ?? PairingCode.New;
        _post = post ?? (a => Avalonia.Threading.Dispatcher.UIThread.Post(a));
        _log = log ?? (_ => { });

        ColumnDefinitions = new ColumnDefinitions("*,*");
        ColumnSpacing = 16;
        Margin = new Thickness(0, 8, 0, 0);

        _game.ItemsSource = _games.Select(g => g.Title).ToList();
        _game.ItemTemplate = new Avalonia.Controls.Templates.FuncDataTemplate<string>((title, _) => new TextBlock { Text = title, TextTrimming = TextTrimming.CharacterEllipsis });
        _game.SelectedIndex = _games.Count > 0 ? 0 : -1;
        _game.SelectionChanged += (_, _) => Refresh();
        _joinAddress.TextChanged += (_, _) => Refresh();
        _joinCode.TextChanged += (_, _) => Refresh();

        foreach (var chip in new[] { _hostChip, _joinChip })
        {
            chip.Classes.Add("chip");
        }

        _hostChip.Click += (_, _) => ShowJoin(false);
        _joinChip.Click += (_, _) => ShowJoin(true);
        foreach (var cta in new[] { _hostButton, _joinButton })
        {
            cta.Classes.Add("cta");
            cta.MinWidth = 160;
        }

        _hostButton.Click += (_, _) => Host();
        _joinButton.Click += (_, _) => Join();
        _cancelButton.Click += (_, _) => Cancel();
        _endButton.Click += (_, _) => End();

        _code.Classes.Add("display");
        _code.Classes.Add("num");
        _address.Classes.Add("strong");
        _hostGame.Classes.Add("strong");
        _status.Classes.Add("wirestatus");
        _status.Child = _statusText;
        _lost.Classes.Add("wirelost");
        var lostTitle = Ui.Text("The other PC went away", "strong", "warn");
        _lost.Child = new StackPanel { Spacing = 8, Children = { lostTitle, _lostText } };
        _problem.TextWrapping = TextWrapping.Wrap;
        _problem.IsVisible = false;

        var chips = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, Children = { _hostChip, _joinChip } };
        _gameRow = Labelled("Your game", _game);

        _hostForm.Children.Add(Ui.Hint("Tallgrass makes a pairing code and listens on your home network for 2 minutes. Read the code and address out to the other PC."));
        _hostForm.Children.Add(Row(_hostButton));

        var plate = new Border { Child = new StackPanel { Spacing = 4, Children = { _code, Centred(Ui.Hint("Pairing code. Valid for 2 minutes.")) } } };
        plate.Classes.Add("wirecode");
        _hosting.Children.Add(Ui.Hint("Share this with the other PC"));
        _hosting.Children.Add(plate);
        _hosting.Children.Add(Labelled("Address", _address));
        _hosting.Children.Add(Labelled("Game", _hostGame));

        _joinForm.Children.Add(Labelled("Host address", _joinAddress));
        _joinForm.Children.Add(Labelled("Pairing code", _joinCode));
        _joinForm.Children.Add(Ui.Hint("Only home-network addresses work (192.168.x.x, 10.x.x.x, 172.16.x.x to 172.31.x.x)."));
        _joinForm.Children.Add(Row(_joinButton));

        var left = new StackPanel { Spacing = 16 };
        left.Children.Add(chips);
        left.Children.Add(_gameRow);
        left.Children.Add(_hostForm);
        left.Children.Add(_hosting);
        left.Children.Add(_joinForm);
        left.Children.Add(_lost);
        left.Children.Add(_status);
        left.Children.Add(_problem);
        left.Children.Add(Row(_cancelButton, _endButton));
        if (_games.Count == 0)
        {
            left.Children.Add(Ui.Hint("Add a Game Boy Advance Pokémon game to your library and play it once, then come back."));
        }

        var right = new StackPanel { Spacing = 8 };
        right.Children.Add(Ui.H3("How it works"));
        right.Children.Add(Step(1, "Host on one PC", "Choose Host, then share the pairing code and address."));
        right.Children.Add(Step(2, "Join on the other", "Choose Join and type them in. Both pick the same kind of game."));
        right.Children.Add(Step(3, "Meet in the trade room", "Both go to the trade room, as in the Link Room on one PC."));
        var never = Ui.H3("What it never does");
        never.Margin = new Thickness(0, 8, 0, 0);
        right.Children.Add(never);
        right.Children.Add(Ui.Hint("It listens only while you are hosting, only on your home network, and stops after one PC joins. It never touches the internet. Both saves are backed up first."));
        var gbaOnly = Ui.Text("Game Boy Advance games only for now. Game Boy and Game Boy Color pairs run on one PC; DS games stay on one PC.", "warn");
        gbaOnly.TextWrapping = TextWrapping.Wrap;
        gbaOnly.Margin = new Thickness(0, 8, 0, 0);
        right.Children.Add(gbaOnly);

        var leftCard = Card(left);
        var rightCard = Card(right);
        Grid.SetColumn(rightCard, 1);
        Children.Add(leftCard);
        Children.Add(rightCard);
        Refresh();
    }

    /// <summary>A session that has a game window open (or about to): the Link Room page keeps it when the person goes back.</summary>
    internal bool Active => _session?.Active == true;

    internal LinkWireState? State => _session?.Status.State;

    internal bool Joining => _joinChip.IsChecked == true;

    internal string CodeText => _hosting.IsVisible ? _code.Text ?? "" : "";

    internal string AddressText => _hosting.IsVisible ? _address.Text ?? "" : "";

    internal string StatusText => _status.IsVisible ? _statusText.Text ?? "" : "";

    internal string ProblemText => _problem.IsVisible ? (_problem.Text ?? "").TrimStart('⚠', ' ') : "";

    internal bool LostShown => _lost.IsVisible;

    internal bool HostEnabled => _hostButton.IsVisible && _hostButton.IsEnabled;

    internal bool JoinEnabled => _joinForm.IsVisible && _joinButton.IsEnabled;

    internal bool CancelShown => _cancelButton.IsVisible;

    internal bool EndShown => _endButton.IsVisible;

    internal void SetJoin(string address, string code)
    {
        _joinAddress.Text = address;
        _joinCode.Text = code;
        Refresh(); // TextChanged is raised later, on the dispatcher
    }

    /// <summary>Host or Join (the two chips are one segmented choice). Switching is off while a session runs.</summary>
    internal void ShowJoin(bool join)
    {
        _hostChip.IsChecked = !join;
        _joinChip.IsChecked = join;
        if (!Active)
        {
            _session?.Dispose(); // a finished session's last line belongs to the side that ran it
            _session = null;
        }

        _problem.IsVisible = false;
        Refresh();
    }

    internal void Host()
    {
        if (Picked() is not { } game || Active)
        {
            return;
        }

        if (_thisPc() is not { } bind)
        {
            Problem("This PC is not on a home network (no 192.168.x.x, 10.x.x.x or 172.16-31.x.x address), so it cannot host.");
            return;
        }

        var code = _newCode();
        _code.Text = Display(code);
        _hostGame.Text = $"{game.Title} ({LibraryCards.ConsoleLabel(game.System)})";
        _address.Text = bind.ToString();
        Begin(game, s => s.Host(bind, code));
    }

    internal void Join()
    {
        if (Picked() is not { } game || Active)
        {
            return;
        }

        if (!IPEndPoint.TryParse(_joinAddress.Text?.Trim() ?? "", out var host) || host.Port == 0)
        {
            Problem("Type the host's address and port as the host shows it, for example 192.168.1.24:7071.");
            return;
        }

        Begin(game, s => s.Join(host.Address, host.Port, _joinCode.Text ?? ""));
    }

    /// <summary>Stops a host that is still waiting.</summary>
    internal void Cancel() => _session?.Cancel();

    /// <summary>Ends a running session: the game window closes and saves (off the UI thread: closing waits up to 5 seconds).</summary>
    internal void End() => _ = EndAsync();

    /// <summary>Ends a running session and completes once its game window has gone; a host still waiting is simply stopped.
    /// Closing the main window waits on this.</summary>
    internal Task EndAsync()
    {
        if (_session is not { Active: true } session)
        {
            return Task.CompletedTask;
        }

        _endButton.IsEnabled = false;
        return Task.Run(() =>
        {
            if (session.Status.State is LinkWireState.Starting or LinkWireState.Waiting)
            {
                session.Cancel();
            }
            else
            {
                session.End(TimeSpan.FromSeconds(5));
            }

            SpinWait.SpinUntil(() => !session.Active, TimeSpan.FromSeconds(2)); // the exit is read on the output thread
        });
    }

    private void Begin(LibraryEntry game, Func<LinkWireSession, string?> begin)
    {
        _session?.Dispose();
        var session = new LinkWireSession(new LinkGame(Path.Combine(_libraryRoot, game.LibraryFileName), game.System, game.Generation), _start, _isRunning);
        session.Changed += status => _post(() => OnChanged(session, status));
        _session = session;
        _problem.IsVisible = false;
        if (begin(session) is { } refusal)
        {
            _session = null;
            session.Dispose();
            Problem(refusal);
            return;
        }

        _log($"link wifi: {(Joining ? "joining" : "hosting")} with {game.Title}");
        Refresh();
    }

    private void OnChanged(LinkWireSession session, LinkWireStatus status)
    {
        if (!ReferenceEquals(session, _session))
        {
            return;
        }

        if (status.State == LinkWireState.Waiting && status.Address is { } address)
        {
            _address.Text = $"{address}:{status.Port}";
        }

        if (status.State is LinkWireState.Refused or LinkWireState.Ended)
        {
            _log($"link wifi: {status.State}: {status.Text}");
        }

        Refresh();
    }

    private void Refresh()
    {
        var status = _session?.Status;
        var state = status?.State;
        var running = _session?.Active == true;
        var hosting = !Joining;
        _hostChip.IsEnabled = !running;
        _joinChip.IsEnabled = !running;
        _game.IsEnabled = !running;

        _hostForm.IsVisible = hosting && !running;
        _hosting.IsVisible = hosting && running && state is LinkWireState.Starting or LinkWireState.Waiting;
        _gameRow.IsVisible = !_hosting.IsVisible; // the plate's "Game" line says it; keeps Cancel above the fold at 800 px
        _joinForm.IsVisible = !hosting && !running;
        _lost.IsVisible = state == LinkWireState.Lost;
        _lostText.Text = state == LinkWireState.Lost
            ? $"{status!.Text} The game was paused, not closed; nothing more crosses the link. End the session: your game saves, and the save from before is in its save history."
            : "";

        // The status line: waiting and linked while running, and the last word (ended, refused) after.
        var showStatus = status is not null && state != LinkWireState.Lost && (running || state == LinkWireState.Ended);
        _status.IsVisible = showStatus;
        _statusText.Text = showStatus ? status!.Text : "";
        if (state == LinkWireState.Refused)
        {
            Problem(status!.Text);
        }

        _cancelButton.IsVisible = hosting && state is LinkWireState.Starting or LinkWireState.Waiting && running;
        _endButton.IsVisible = state is LinkWireState.Connected or LinkWireState.Lost;
        _endButton.IsEnabled = _endButton.IsEnabled || !_endButton.IsVisible;
        if (_endButton.IsVisible && _endButton.Classes.Contains("cta") != (state == LinkWireState.Lost))
        {
            _endButton.Classes.Set("cta", state == LinkWireState.Lost);
        }

        var picked = Picked() is not null;
        _hostButton.IsEnabled = picked && !running;
        _joinButton.IsEnabled = picked && !running && !string.IsNullOrWhiteSpace(_joinAddress.Text) && PairingCode.Normalize(_joinCode.Text) is not null;
    }

    private LibraryEntry? Picked() => _game.SelectedIndex >= 0 && _game.SelectedIndex < _games.Count ? _games[_game.SelectedIndex] : null;

    private void Problem(string text)
    {
        _problem.Text = "⚠ " + text;
        _problem.IsVisible = true;
    }

    /// <summary>The code as people read it out: two groups of four.</summary>
    internal static string Display(string code) => code.Length == PairingCode.Length ? $"{code[..4]}-{code[4..]}" : code;

    /// <summary>V123-5d: one "how it works" step: a numbered accent disc, a Body Large lead line and a grey sentence, on a raised tile.</summary>
    private static Border Step(int number, string lead, string detail)
    {
        var disc = new Border { Child = Ui.Text(number.ToString(System.Globalization.CultureInfo.InvariantCulture), "wirenumtext") };
        disc.Classes.Add("wirenum");
        var text = new StackPanel { Spacing = 4, Children = { Ui.Text(lead, "rowhead"), Ui.Hint(detail) } };
        Grid.SetColumn(text, 1);
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 12, Children = { disc, text } };
        var tile = new Border { Child = row };
        tile.Classes.Add("wirestep");
        return tile;
    }

    private static StackPanel Labelled(string label, Control value) => new() { Spacing = 4, Children = { Ui.Hint(label), value } };

    private static StackPanel Row(params Control[] buttons)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12 };
        row.Children.AddRange(buttons);
        return row;
    }

    private static TextBlock Centred(TextBlock text)
    {
        text.HorizontalAlignment = HorizontalAlignment.Center;
        text.TextAlignment = TextAlignment.Center;
        return text;
    }

    private static Border Card(Control inner)
    {
        var card = new Border { Child = inner, VerticalAlignment = VerticalAlignment.Stretch };
        card.Classes.Add("card");
        return card;
    }
}
