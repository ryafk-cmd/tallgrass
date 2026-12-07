using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.LogicalTree;
using Tallgrass.Core;

namespace Tallgrass.App;

/// <summary>Task V127-3: the couch tournament page (Tools > Connect, also reached from the Link Room). Three to eight people on one PC:
/// pick the players, see the bracket, play each match in the Link Room and say who won, read the wins table. The bracket itself is
/// <see cref="Tournament"/> (V127-2); the page only draws it and saves every step to tournament.json under the library, so a
/// closed app resumes where it was. A Comfort feature: Classic play style hides the page. Local only, nothing is sent anywhere.</summary>
internal sealed class TournamentView : StackPanel
{
    private readonly TournamentStore _store;
    private readonly Action? _openLinkRoom;
    private List<string> _setup = ["", "", "", ""];
    private Tournament? _tournament;
    private bool _endArmed;
    private string? _withdrawArmed;

    public TournamentView(string libraryRoot, Action? openLinkRoom = null)
    {
        _store = new TournamentStore(libraryRoot);
        _openLinkRoom = openLinkRoom;
        _tournament = _store.Read(message => Say(message, true));
        Spacing = 8;
        Rebuild();
    }

    /// <summary>The tournament in play, or null while the page is setting one up.</summary>
    internal Tournament? Current => _tournament;

    /// <summary>The one line the page says about the last action (empty when none).</summary>
    internal string Status { get; private set; } = "";

    /// <summary>True when the last status line was a refusal.</summary>
    internal bool StatusIsProblem { get; private set; }

    /// <summary>Test seam: every text on the page.</summary>
    internal IReadOnlyList<string> Texts => [.. this.GetLogicalDescendants().OfType<TextBlock>().Select(t => t.Text ?? "")];

    internal IReadOnlyList<string> SetupNames => _setup;

    internal Button? Find(string name) => this.GetLogicalDescendants().OfType<Button>().FirstOrDefault(b => b.Name == name);

    /// <summary>Replaces the name boxes (the page lets a player have 3 to 8 boxes; a test may give other counts to see the refusal).</summary>
    internal void SetNames(params string[] names)
    {
        _setup = [.. names];
        Rebuild();
    }

    internal void AddPlayer()
    {
        if (_tournament is null && _setup.Count < Tournament.MaxPlayers)
        {
            _setup.Add("");
            Rebuild();
        }
    }

    internal void RemovePlayer()
    {
        if (_tournament is null && _setup.Count > Tournament.MinPlayers)
        {
            _setup.RemoveAt(_setup.Count - 1);
            Rebuild();
        }
    }

    /// <summary>"Start tournament": builds the bracket from the boxes, or says in one line why not.</summary>
    internal void Start()
    {
        var made = Tournament.TryCreate(_setup.Where(n => !string.IsNullOrWhiteSpace(n)), out var tournament);
        if (!made.Ok || tournament is null)
        {
            Say(made.Message, true);
            Rebuild();
            return;
        }

        _tournament = tournament;
        Save();
        Say($"Tournament started with {tournament.Players.Count} players.", false);
        Rebuild();
    }

    /// <summary>Records the winner of the next match: side A (the first name) or side B.</summary>
    internal void Win(bool sideA)
    {
        if (_tournament?.NextMatch is not { A: { } a, B: { } b } match)
        {
            return;
        }

        Apply(_tournament.RecordWin(match.Id, sideA ? a : b), $"{(sideA ? a : b)} won.");
    }

    /// <summary>A level battle: nothing is decided and the match is played again.</summary>
    internal void Draw()
    {
        if (_tournament?.NextMatch is { } match)
        {
            // The next-match callout already says "the last battle was level", so no second line above it.
            Apply(_tournament.RecordDraw(match.Id), "");
        }
    }

    /// <summary>Takes a player out (two presses: the first arms). Their next opponent goes through by walkover.</summary>
    internal void Withdraw(string player)
    {
        if (_tournament is null)
        {
            return;
        }

        if (_withdrawArmed != player)
        {
            _withdrawArmed = player;
            Say($"Press Withdraw again to take {player} out. Their next opponent goes through.", false);
            Rebuild();
            return;
        }

        Apply(_tournament.Withdraw(player), $"{player} withdrew.");
    }

    /// <summary>Ends the tournament and clears the saved file (two presses: the first arms).</summary>
    internal void End()
    {
        if (_tournament is null)
        {
            return;
        }

        if (!_endArmed)
        {
            _endArmed = true;
            Say("Press again to end this tournament. Its results are cleared.", false);
            Rebuild();
            return;
        }

        _store.End();
        _tournament = null;
        _setup = ["", "", "", ""];
        Say("Tournament ended.", false);
        Rebuild();
    }

    private void Apply(TournamentResult result, string done)
    {
        if (result.Ok && _tournament is not null)
        {
            Save();
            Say(_tournament.IsComplete ? $"{_tournament.Champion} wins the tournament." : done, false);
        }
        else
        {
            Say(result.Message, true);
        }

        Rebuild();
    }

    private void Save()
    {
        try
        {
            _store.Save(_tournament!);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Say("The tournament could not be saved; it carries on until you close the app.", true);
        }
    }

    private void Say(string text, bool problem)
    {
        Status = text;
        StatusIsProblem = problem;
    }

    private void Rebuild()
    {
        Children.Clear();
        Children.Add(Ui.PageHeader("Couch tournament",
            "Three to eight people, one PC. Play each match in the Link Room, say who won, and the bracket and wins table follow. Saved on this PC only."));
        if (Status.Length > 0)
        {
            var line = Ui.Hint(Status);
            line.Name = "TournamentStatus";
            line.TextWrapping = TextWrapping.Wrap;
            line.Margin = new Thickness(0, 8, 0, 0);
            if (StatusIsProblem)
            {
                line.Classes.Add("warn");
            }

            Children.Add(line);
        }

        if (_tournament is null)
        {
            _endArmed = false;
            _withdrawArmed = null;
            BuildSetup();
            return;
        }

        if (_tournament.IsComplete)
        {
            Children.Add(Ui.Callout("CHAMPION", Ui.H2(_tournament.Champion!), Ui.Hint("Won the final. Everyone's place is in the wins table.")));
        }
        else if (_tournament.NextMatch is { } next)
        {
            Children.Add(BuildNext(next));
        }

        Children.Add(Ui.PageSection("Bracket", BuildBracket(_tournament)));
        Children.Add(Ui.PageSection("Wins table", BuildTable(_tournament)));
        Children.Add(BuildFooter());
    }

    private void BuildSetup()
    {
        var rows = new List<Control>();
        for (var i = 0; i < _setup.Count; i++)
        {
            var index = i;
            var box = new TextBox { Text = _setup[i], MaxLength = Tournament.MaxNameLength, PlaceholderText = $"Player {i + 1}", Name = "TournamentName" + i, [AutomationProperties.NameProperty] = $"Player {i + 1} name" };
            box.TextChanged += (_, _) => _setup[index] = box.Text ?? "";
            rows.Add(Ui.FormRow($"Seed {i + 1}", box));
        }

        var add = new Button { Content = "Add a player", Name = "TournamentAdd", IsEnabled = _setup.Count < Tournament.MaxPlayers };
        add.Click += (_, _) => AddPlayer();
        var remove = new Button { Content = "Remove the last", Name = "TournamentRemove", IsEnabled = _setup.Count > Tournament.MinPlayers };
        remove.Click += (_, _) => RemovePlayer();
        var start = new Button { Content = "Start tournament", Name = "TournamentStart", [AutomationProperties.NameProperty] = "Start tournament" };
        start.Classes.Add("primary");
        start.Click += (_, _) => Start();
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new Thickness(0, 8, 0, 0), Children = { add, remove, start } }; // V128-2: set apart from the last seed field
        rows.Add(buttons);
        rows.Add(Ui.Hint("Seed 1 is the top seed. With five to seven players the top seeds skip the first round."));
        Children.Add(Ui.PageSection("Who is playing", [.. rows]));
    }

    private Border BuildNext(TournamentMatch match)
    {
        var a = match.A!;
        var b = match.B!;
        var versus = Ui.H2($"{a}  vs  {b}");
        versus.TextWrapping = TextWrapping.Wrap;
        var rows = new List<Control> { versus };
        if (match.Draws > 0)
        {
            rows.Add(Ui.Hint(match.Draws == 1 ? "The last battle was level. Play it again." : $"{match.Draws} battles were level. Play it again."));
        }

        var buttons = new WrapPanel { Orientation = Orientation.Horizontal, ItemSpacing = 8, LineSpacing = 8 };
        if (_openLinkRoom is not null)
        {
            var link = new Button { Content = "Open the Link Room", Name = "TournamentOpenLinkRoom", [AutomationProperties.NameProperty] = "Open the Link Room for this match" };
            link.Click += (_, _) => _openLinkRoom();
            buttons.Children.Add(link);
        }

        var winA = new Button { Content = $"{a} won", Name = "TournamentWinA", [AutomationProperties.NameProperty] = $"{a} won" };
        winA.Classes.Add("primary");
        winA.Click += (_, _) => Win(true);
        var winB = new Button { Content = $"{b} won", Name = "TournamentWinB", [AutomationProperties.NameProperty] = $"{b} won" };
        winB.Classes.Add("primary");
        winB.Click += (_, _) => Win(false);
        var draw = new Button { Content = "Level, play again", Name = "TournamentDraw", [AutomationProperties.NameProperty] = "The battle was level" };
        draw.Click += (_, _) => Draw();
        buttons.Children.Add(winA);
        buttons.Children.Add(winB);
        buttons.Children.Add(draw);
        rows.Add(buttons);
        return Ui.Callout($"NEXT MATCH · {RoundName(_tournament!, match.Round)}", [.. rows]);
    }

    /// <summary>"Quarterfinals", "Semifinals", "Final": named by the distance from the last round (V127-4: was one off, the last round read "Semifinals").</summary>
    internal static string RoundName(Tournament tournament, int round) =>
        (tournament.Rounds.Count - 1 - round) switch
        {
            0 => "Final",
            1 => "Semifinals",
            2 => "Quarterfinals",
            _ => "Round " + (round + 1),
        };

    private static ScrollViewer BuildBracket(Tournament tournament)
    {
        // V127-4: one row per first-round card; a later round's card spans the rows of its two feeders and centres in them, and a
        // 24 px elbow column between rounds joins each pair to the card it feeds. Row 0 holds the round names (one baseline).
        var rounds = tournament.Rounds;
        var rows = Math.Max(1, rounds[0].Count);
        var columns = new Grid { RowSpacing = 8 };
        columns.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        for (var i = 0; i < rows; i++)
        {
            columns.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        }

        for (var r = 0; r < rounds.Count; r++)
        {
            if (r > 0)
            {
                columns.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(24)));
            }

            columns.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto) { MinWidth = 168 });
            var column = columns.ColumnDefinitions.Count - 1;
            var head = Ui.Text(RoundName(tournament, r), "kicker");
            Grid.SetColumn(head, column);
            columns.Children.Add(head);
            var span = Math.Max(1, rows / Math.Max(1, rounds[r].Count));
            for (var i = 0; i < rounds[r].Count; i++)
            {
                var match = rounds[r][i];
                var top = Math.Min(1 + i * span, rows);
                var rowSpan = Math.Min(span, rows + 1 - top);
                var card = MatchCard(match, tournament.NextMatch?.Id == match.Id);
                card.VerticalAlignment = VerticalAlignment.Center;
                Place(columns, card, column, top, rowSpan);
                if (r > 0)
                {
                    Place(columns, Elbow(), column - 1, top, rowSpan);
                }
            }
        }

        return new ScrollViewer { HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto, VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled, Content = columns };
    }

    /// <summary>Two feeder lines meeting at a vertical, with one stub out to the card they feed (quarter, half and three-quarter marks of its rows).</summary>
    private static Grid Elbow()
    {
        var grid = new Grid { RowDefinitions = new RowDefinitions("*,*,*,*"), ColumnDefinitions = new ColumnDefinitions("*,*") };
        (int Row, int Column, string Edge)[] parts = [(1, 0, "feedtop"), (2, 0, "feedbottom"), (2, 1, "stub")];
        foreach (var (row, column, edge) in parts)
        {
            var line = new Border();
            line.Classes.Add("connector");
            line.Classes.Add(edge);
            Place(grid, line, column, row);
        }

        return grid;
    }

    private static Border MatchCard(TournamentMatch match, bool isNext)
    {
        var rows = new StackPanel { Spacing = 4 };
        rows.Children.Add(MatchLine(match.A, match, match.A is not null && match.A == match.Winner));
        rows.Children.Add(MatchLine(match.B, match, match.B is not null && match.B == match.Winner));
        if (match.Status == MatchStatus.Walkover && match.Winner is not null && match.A is not null && match.B is not null)
        {
            rows.Children.Add(Ui.Tiny("walkover"));
        }

        var card = new Border { Child = rows, Padding = new Thickness(12, 8), MinHeight = 64, Name = "TournamentMatch" + match.Id };
        card.Classes.Add("tile");
        if (isNext)
        {
            card.Classes.Add("attention");
        }

        return card;
    }

    private static TextBlock MatchLine(string? player, TournamentMatch match, bool won)
    {
        var text = player ?? (match.Status == MatchStatus.Waiting ? "To be decided" : "Bye");
        var label = Ui.Text(text, won ? "strong" : player is null ? "muted" : "body");
        label.TextTrimming = TextTrimming.CharacterEllipsis;
        return label;
    }

    private Grid BuildTable(Tournament tournament)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto,Auto,Auto"), ColumnSpacing = 16, RowSpacing = 8, MaxWidth = 720, HorizontalAlignment = HorizontalAlignment.Left };
        string[] heads = ["#", "Player", "Wins", "Losses", ""];
        for (var c = 0; c < heads.Length; c++)
        {
            grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            var head = Ui.Text(heads[c], "kicker");
            Grid.SetColumn(head, c);
            grid.Children.Add(head);
        }

        var row = 1;
        foreach (var s in tournament.Standings())
        {
            grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            var name = Ui.Text(s.Withdrawn ? s.Player + " (withdrew)" : s.Player, s.Place == 1 && tournament.IsComplete ? "strong" : "body");
            name.TextTrimming = TextTrimming.CharacterEllipsis;
            name.VerticalAlignment = VerticalAlignment.Center;
            Place(grid, Ui.Text(s.Place.ToString(System.Globalization.CultureInfo.InvariantCulture), "num"), 0, row);
            Place(grid, name, 1, row);
            Place(grid, Ui.Text(s.Wins.ToString(System.Globalization.CultureInfo.InvariantCulture), "num"), 2, row);
            Place(grid, Ui.Text(s.Losses.ToString(System.Globalization.CultureInfo.InvariantCulture), "num"), 3, row);
            if (!tournament.IsComplete && !s.Withdrawn && s.Losses == 0) // a player already knocked out has nothing left to withdraw from
            {
                var armed = _withdrawArmed == s.Player;
                var withdraw = Ui.CompactButton(armed ? "Press again" : "Withdraw");
                withdraw.Name = "TournamentWithdraw" + s.Seed;
                withdraw[AutomationProperties.NameProperty] = "Withdraw " + s.Player;
                var player = s.Player;
                withdraw.Click += (_, _) => Withdraw(player);
                Place(grid, withdraw, 4, row);
            }

            row++;
        }

        return grid;
    }

    private static void Place(Grid grid, Control control, int column, int row, int rowSpan = 1)
    {
        Grid.SetColumn(control, column);
        Grid.SetRow(control, row);
        Grid.SetRowSpan(control, rowSpan);
        grid.Children.Add(control);
    }

    private Button BuildFooter()
    {
        var end = new Button
        {
            Content = _endArmed ? "Press again to end it" : _tournament!.IsComplete ? "New tournament" : "End this tournament",
            Name = "TournamentEnd",
            HorizontalAlignment = HorizontalAlignment.Left,
            [AutomationProperties.NameProperty] = "End this tournament",
        };
        end.Click += (_, _) => End();
        return end;
    }
}
