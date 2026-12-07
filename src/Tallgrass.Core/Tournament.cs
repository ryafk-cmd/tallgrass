namespace Tallgrass.Core;

/// <summary>One thing that happened in a couch tournament: a match won ("win"), a match drawn ("draw", so it is played again) or
/// a player leaving ("withdraw"). The whole tournament is these events replayed over the player list, so the saved file is
/// just the list and a stored result can always be replayed or corrected.</summary>
public sealed class TournamentEvent
{
    public const string Win = "win";
    public const string Draw = "draw";
    public const string Withdraw = "withdraw";

    public string Kind { get; set; } = Win;

    /// <summary>The match id (<c>R1M2</c>) for win and draw; empty for withdraw.</summary>
    public string Match { get; set; } = "";

    /// <summary>The winner for win, the leaver for withdraw; empty for draw.</summary>
    public string Player { get; set; } = "";
}

/// <summary>The saved state of the couch tournament (tournament.json): the players in seed order and the events so far.</summary>
public sealed class TournamentState
{
    public List<string> Players { get; set; } = [];

    public List<TournamentEvent> Events { get; set; } = [];
}

public enum MatchStatus
{
    /// <summary>Waiting for an earlier match to say who plays.</summary>
    Waiting,

    /// <summary>Both players known, still to be played (this is what the page offers to start).</summary>
    Ready,

    /// <summary>Played and decided.</summary>
    Played,

    /// <summary>Decided without a battle: a bye (no opponent in round 1) or a walkover (the opponent withdrew).</summary>
    Walkover,
}

/// <summary>One match of the bracket. <see cref="A"/> and <see cref="B"/> are null while undecided (round 2 onwards) or for a bye
/// (round 1); <see cref="Draws"/> counts battles that ended level and must be played again.</summary>
public sealed record TournamentMatch(string Id, int Round, int Number, string? A, string? B, string? Winner, MatchStatus Status, int Draws);

/// <summary>One row of the wins table.</summary>
public sealed record TournamentStanding(int Place, string Player, int Seed, int Wins, int Losses, int Walkovers, int RoundReached, bool Withdrawn);

/// <summary>Why a tournament call was refused, in words fit for the page.</summary>
public sealed record TournamentResult(bool Ok, string Message)
{
    public static TournamentResult Fine(string message = "") => new(true, message);

    public static TournamentResult Refused(string message) => new(false, message);
}

/// <summary>Task V127-2, couch tournament: a single-elimination bracket for 3-8 local players. Pure logic, no UI and no clock.
/// <para>Seeds are the order the players were given (1 = first). The bracket has 4 slots for 3-4 players and 8 for 5-8; seeds
/// above the player count are byes, so the top seeds skip round 1. A seed that meets a withdrawn player wins by walkover.</para>
/// <para>Tie rules: a drawn battle does not decide anything and the match is played again (the draw count is shown). The wins
/// table orders the champion first, then by the furthest round reached, then more wins, then fewer losses, then the better
/// seed, so every order is decided and the same every time. Byes and walkovers are not wins or losses.</para>
/// <para>A stored result can be replayed (same winner: nothing changes) or corrected (other winner: accepted only when every
/// later event still makes sense, otherwise refused and nothing changes).</para></summary>
public sealed class Tournament
{
    public const int MinPlayers = 3;
    public const int MaxPlayers = 8;
    public const int MaxNameLength = 24;

    private readonly List<string> players;
    private readonly List<TournamentEvent> events;
    private IReadOnlyList<IReadOnlyList<TournamentMatch>> rounds = [];
    private HashSet<string> withdrawn = new(StringComparer.OrdinalIgnoreCase);

    private Tournament(List<string> players, List<TournamentEvent> events)
    {
        this.players = players;
        this.events = events;
        Rebuild(events);
    }

    /// <summary>The players in seed order.</summary>
    public IReadOnlyList<string> Players => players;

    public IReadOnlyList<IReadOnlyList<TournamentMatch>> Rounds => rounds;

    public IEnumerable<TournamentMatch> Matches => rounds.SelectMany(r => r);

    public bool IsComplete => Final.Winner is not null;

    public string? Champion => Final.Winner;

    private TournamentMatch Final => rounds[^1][0];

    /// <summary>The first match that is ready to be played, or null when the tournament is finished.</summary>
    public TournamentMatch? NextMatch => Matches.FirstOrDefault(m => m.Status == MatchStatus.Ready);

    public bool IsWithdrawn(string player) => withdrawn.Contains(player);

    public TournamentState ToState() => new()
    {
        Players = [.. players],
        Events = [.. events.Select(e => new TournamentEvent { Kind = e.Kind, Match = e.Match, Player = e.Player })],
    };

    /// <summary>Builds a new tournament, or says plainly why not (3-8 different names, up to 24 characters each).</summary>
    public static TournamentResult TryCreate(IEnumerable<string> names, out Tournament? tournament)
    {
        tournament = null;
        var list = names.Select(n => (n ?? "").Trim()).ToList();
        if (list.Count is < MinPlayers or > MaxPlayers)
        {
            return TournamentResult.Refused($"A tournament needs {MinPlayers} to {MaxPlayers} players; {list.Count} were given.");
        }

        if (list.Any(n => n.Length == 0))
        {
            return TournamentResult.Refused("Every player needs a name.");
        }

        if (list.Any(n => n.Length > MaxNameLength))
        {
            return TournamentResult.Refused($"Names can be up to {MaxNameLength} characters.");
        }

        var duplicate = list.GroupBy(n => n, StringComparer.OrdinalIgnoreCase).FirstOrDefault(g => g.Count() > 1);
        if (duplicate is not null)
        {
            return TournamentResult.Refused($"Two players are called {duplicate.Key}; give each a different name.");
        }

        tournament = new Tournament(list, []);
        return TournamentResult.Fine();
    }

    /// <summary>Restores a saved tournament by replaying its events; null when the state does not describe a valid one.</summary>
    public static Tournament? FromState(TournamentState? state)
    {
        // A hand-edited or half-written file can parse with null lists or null fields; none of that may throw.
        if (state?.Players is null || state.Events is null || !TryCreate(state.Players, out var fresh).Ok || fresh is null)
        {
            return null;
        }

        var list = new List<TournamentEvent>();
        foreach (var saved in state.Events)
        {
            if (saved is null)
            {
                return null;
            }

            var e = new TournamentEvent { Kind = saved.Kind ?? "", Match = saved.Match ?? "", Player = saved.Player ?? "" };
            var next = new List<TournamentEvent>(list) { e };
            if (fresh.TryRebuild(next) is not null)
            {
                return null;
            }

            list = next;
        }

        return new Tournament(fresh.players, list);
    }

    /// <summary>Records who won a ready match. The same winner again changes nothing; another winner for a played match is a
    /// correction (see the class remarks).</summary>
    public TournamentResult RecordWin(string matchId, string winner)
    {
        var match = Matches.FirstOrDefault(m => string.Equals(m.Id, matchId, StringComparison.OrdinalIgnoreCase));
        if (match is null)
        {
            return TournamentResult.Refused($"There is no match {matchId}.");
        }

        var name = players.FirstOrDefault(p => string.Equals(p, winner, StringComparison.OrdinalIgnoreCase));
        if (name is null || (!Same(match.A, name) && !Same(match.B, name)))
        {
            return TournamentResult.Refused($"{winner} is not playing in {match.Id}.");
        }

        if (match.Status == MatchStatus.Played)
        {
            if (Same(match.Winner, name))
            {
                return TournamentResult.Fine($"{name} already won {match.Id}; nothing changed.");
            }

            var index = events.FindIndex(e => e.Kind == TournamentEvent.Win && string.Equals(e.Match, match.Id, StringComparison.Ordinal));
            var corrected = new List<TournamentEvent>(events);
            corrected[index] = new TournamentEvent { Kind = TournamentEvent.Win, Match = match.Id, Player = name };
            return Commit(corrected, $"{match.Id} corrected: {name} won.");
        }

        if (match.Status == MatchStatus.Walkover)
        {
            return TournamentResult.Refused($"{match.Id} was settled by a walkover; there is no result to record.");
        }

        if (match.Status != MatchStatus.Ready)
        {
            return TournamentResult.Refused($"{match.Id} cannot be played yet.");
        }

        return Commit([.. events, new TournamentEvent { Kind = TournamentEvent.Win, Match = match.Id, Player = name }], $"{name} won {match.Id}.");
    }

    /// <summary>Records a battle that ended level: the match stays ready and is played again.</summary>
    public TournamentResult RecordDraw(string matchId)
    {
        var match = Matches.FirstOrDefault(m => string.Equals(m.Id, matchId, StringComparison.OrdinalIgnoreCase));
        if (match is null || match.Status != MatchStatus.Ready)
        {
            return TournamentResult.Refused($"{matchId} is not a match waiting to be played.");
        }

        return Commit([.. events, new TournamentEvent { Kind = TournamentEvent.Draw, Match = match.Id }], $"{match.Id} was level; play it again.");
    }

    /// <summary>A player leaves: every match they still have is won by the opponent as a walkover.</summary>
    public TournamentResult Withdraw(string player)
    {
        var name = players.FirstOrDefault(p => string.Equals(p, player, StringComparison.OrdinalIgnoreCase));
        if (name is null)
        {
            return TournamentResult.Refused($"{player} is not in this tournament.");
        }

        if (withdrawn.Contains(name))
        {
            return TournamentResult.Fine($"{name} had already left; nothing changed.");
        }

        if (IsComplete)
        {
            return TournamentResult.Refused("The tournament is finished.");
        }

        return Commit([.. events, new TournamentEvent { Kind = TournamentEvent.Withdraw, Player = name }], $"{name} left the tournament.");
    }

    /// <summary>The wins table, best first (see the class remarks for the order).</summary>
    public IReadOnlyList<TournamentStanding> Standings()
    {
        var rows = players.Select((p, i) =>
        {
            var mine = Matches.Where(m => Same(m.A, p) || Same(m.B, p)).ToList();
            var played = mine.Where(m => m.Status == MatchStatus.Played).ToList();
            return new
            {
                Player = p,
                Seed = i + 1,
                Wins = played.Count(m => Same(m.Winner, p)),
                Losses = played.Count(m => !Same(m.Winner, p)),
                Walkovers = mine.Count(m => m.Status == MatchStatus.Walkover && Same(m.Winner, p)),
                Reached = mine.Count == 0 ? 0 : mine.Max(m => m.Round),
                Champion = Same(Champion, p),
            };
        })
        .OrderByDescending(r => r.Champion).ThenByDescending(r => r.Reached).ThenByDescending(r => r.Wins)
        .ThenBy(r => r.Losses).ThenBy(r => r.Seed)
        .ToList();

        return [.. rows.Select((r, i) => new TournamentStanding(i + 1, r.Player, r.Seed, r.Wins, r.Losses, r.Walkovers, r.Reached, withdrawn.Contains(r.Player)))];
    }

    private static bool Same(string? a, string? b) => a is not null && b is not null && string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    private TournamentResult Commit(List<TournamentEvent> candidate, string message)
    {
        var problem = TryRebuild(candidate);
        if (problem is not null)
        {
            return TournamentResult.Refused(problem);
        }

        events.Clear();
        events.AddRange(candidate);
        Rebuild(events);
        return TournamentResult.Fine(message);
    }

    private void Rebuild(List<TournamentEvent> list)
    {
        var built = Build(list, out _, out var left);
        rounds = built!;
        withdrawn = left;
    }

    /// <summary>Replays <paramref name="list"/> on a scratch bracket; null when every event is valid, else the reason.</summary>
    private string? TryRebuild(List<TournamentEvent> list)
    {
        Build(list, out var problem, out _);
        return problem;
    }

    private static readonly int[] Seeds4 = [1, 4, 2, 3];
    private static readonly int[] Seeds8 = [1, 8, 4, 5, 2, 7, 3, 6];

    private sealed class Slot
    {
        public string? A, B, Winner;
        public bool Decided, Walkover;
        public int Draws;
    }

    private List<IReadOnlyList<TournamentMatch>>? Build(List<TournamentEvent> list, out string? problem, out HashSet<string> left)
    {
        problem = null;
        var gone = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        left = gone;
        var order = players.Count <= 4 ? Seeds4 : Seeds8;
        var roundCount = order.Length == 4 ? 2 : 3;
        var grid = new List<Slot[]>();
        for (var r = 0; r < roundCount; r++)
        {
            grid.Add([.. Enumerable.Range(0, order.Length >> (r + 1)).Select(_ => new Slot())]);
        }

        string? SeedName(int seed) => seed <= players.Count ? players[seed - 1] : null;
        for (var i = 0; i < grid[0].Length; i++)
        {
            grid[0][i].A = SeedName(order[i * 2]);
            grid[0][i].B = SeedName(order[i * 2 + 1]);
        }

        int SeedOf(string p) => players.FindIndex(x => Same(x, p));

        void Settle()
        {
            for (var changed = true; changed;)
            {
                changed = false;
                for (var r = 0; r < roundCount; r++)
                {
                    for (var i = 0; i < grid[r].Length; i++)
                    {
                        var m = grid[r][i];
                        if (m.Decided)
                        {
                            continue;
                        }

                        string? win = null;
                        if (r == 0 && (m.A is null || m.B is null))
                        {
                            win = m.A ?? m.B;
                        }
                        else if (m.A is not null && m.B is not null)
                        {
                            // One withdrawal is applied per Settle, so both players can never be gone at once.
                            if (gone.Contains(m.A) || gone.Contains(m.B))
                            {
                                win = gone.Contains(m.A) ? m.B : m.A;
                            }
                        }

                        if (win is null)
                        {
                            continue;
                        }

                        Decide(r, i, win, walkover: true);
                        changed = true;
                    }
                }
            }
        }

        void Decide(int r, int i, string winner, bool walkover)
        {
            var m = grid[r][i];
            m.Decided = true;
            m.Walkover = walkover;
            m.Winner = winner;
            if (r + 1 < roundCount)
            {
                var next = grid[r + 1][i / 2];
                if (i % 2 == 0)
                {
                    next.A = winner;
                }
                else
                {
                    next.B = winner;
                }
            }
        }

        Slot? Find(string id, out int r, out int i)
        {
            r = i = -1;
            // Digits only: int.TryParse alone would take "R+1M1" or "R 1M1" as R1M1.
            var k = id.IndexOfAny(['M', 'm']);
            if (id.Length >= 4 && id[0] is 'R' or 'r' && k > 1 && int.TryParse(id[1..k], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var round)
                && int.TryParse(id[(k + 1)..], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var number)
                && round >= 1 && round <= roundCount && number >= 1 && number <= grid[round - 1].Length)
            {
                r = round - 1;
                i = number - 1;
                return grid[r][i];
            }

            return null;
        }

        Settle();
        foreach (var e in list)
        {
            switch (e.Kind)
            {
                case TournamentEvent.Win or TournamentEvent.Draw:
                    int r = -1, i = -1;
                    var m = Find(e.Match, out r, out i);
                    if (m is null)
                    {
                        problem = $"There is no match {e.Match}.";
                        return null;
                    }

                    if (m.Decided || m.A is null || m.B is null)
                    {
                        problem = $"{e.Match} is not a match waiting to be played, so a later result no longer fits.";
                        return null;
                    }

                    if (e.Kind == TournamentEvent.Draw)
                    {
                        m.Draws++;
                    }
                    else if (Same(e.Player, m.A) || Same(e.Player, m.B))
                    {
                        Decide(r, i, Same(e.Player, m.A) ? m.A : m.B, walkover: false);
                    }
                    else
                    {
                        problem = $"{e.Player} is not playing in {e.Match}, so that later result no longer fits.";
                        return null;
                    }

                    break;
                case TournamentEvent.Withdraw:
                    if (SeedOf(e.Player) < 0)
                    {
                        problem = $"{e.Player} is not in this tournament.";
                        return null;
                    }

                    gone.Add(players[SeedOf(e.Player)]);
                    break;
                default:
                    problem = $"Unknown event {e.Kind}.";
                    return null;
            }

            Settle();
        }

        return [.. grid.Select((row, r) => (IReadOnlyList<TournamentMatch>)[.. row.Select((m, i) => new TournamentMatch(
            $"R{r + 1}M{i + 1}", r + 1, i + 1, m.A, m.B, m.Winner,
            m.Decided ? (m.Walkover ? MatchStatus.Walkover : MatchStatus.Played)
                : m.A is not null && m.B is not null ? MatchStatus.Ready : MatchStatus.Waiting,
            m.Draws))])];
    }
}

/// <summary>The couch tournament file (tournament.json) under the library, one tournament at a time.</summary>
public sealed class TournamentStore(string libraryRoot)
{
    public const string FileName = "tournament.json";

    public string FilePath { get; } = Path.Combine(libraryRoot, FileName);

    /// <summary>The saved tournament, or null when there is none (a damaged file is moved aside and reads as none).</summary>
    public Tournament? Read(Action<string>? onQuarantined = null)
    {
        if (!File.Exists(FilePath))
        {
            return null;
        }

        var state = ManifestRecovery.ReadOrQuarantine<TournamentState?>(FilePath, null, onQuarantined);
        var tournament = Tournament.FromState(state);
        if (tournament is null && state is not null)
        {
            // Valid JSON that does not replay: the file stays (a new tournament replaces it), but the player is told.
            onQuarantined?.Invoke("The saved tournament could not be restored (its results do not fit the bracket). Starting a new one replaces it.");
        }

        return tournament;
    }

    public void Save(Tournament tournament) => VersionedJson.Write(FilePath, tournament.ToState());

    public void End()
    {
        if (File.Exists(FilePath))
        {
            File.Delete(FilePath);
        }
    }
}
