using System.Globalization;

namespace Tallgrass.Core;

/// <summary>One play session. <see cref="End"/> is moved forward at every tick while the game runs, so a session cut off by a
/// crash or a killed process is closed at its last tick instead of being lost or left open.</summary>
public sealed class JournalSession
{
    public string Start { get; set; } = "";
    public string End { get; set; } = "";

    public DateTimeOffset? StartTime => Parse(Start);

    public DateTimeOffset? EndTime => Parse(End);

    /// <summary>Time played; never negative (a clock set back between ticks counts as zero).</summary>
    public TimeSpan Length => StartTime is { } s && EndTime is { } e && e > s ? e - s : TimeSpan.Zero;

    internal static DateTimeOffset? Parse(string text) =>
        DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.None, out var t) ? t : null;

    public static string Format(DateTimeOffset t) => t.ToString("o", CultureInfo.InvariantCulture);
}

/// <summary>A game's play sessions. Title and System are copied in at play time so the journal still names a game whose ROM
/// has left the library.</summary>
public sealed class JournalGameState
{
    public string GameId { get; set; } = "";
    public string Title { get; set; } = "";
    public string System { get; set; } = "";
    public List<JournalSession> Sessions { get; set; } = [];
}

/// <summary>Task V15-1: reads and writes each game's sessions as JSON under the library's journal folder (never inside a save).
/// The folder sits in the library and is listed in <see cref="LibraryBackup.TallgrassDataFolders"/>, so backups carry it.</summary>
public sealed class JournalStore(string libraryRoot)
{
    public const string FolderName = "journal";

    private readonly MilestoneStore keys = new(libraryRoot);

    public string FolderPath { get; } = Path.Combine(libraryRoot, FolderName);

    /// <summary>The game's key, the same one milestones use (library path without extension).</summary>
    public string KeyFor(string romPath) => keys.KeyFor(romPath);

    public string PathFor(string gameId)
    {
        var safe = new string([.. gameId.Select(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' ? c : '_')]);
        return Path.Combine(FolderPath, (safe.Length == 0 ? "game" : safe) + ".json");
    }

    public JournalGameState Read(string gameId, Action<string>? onQuarantined = null)
    {
        var path = PathFor(gameId);
        var state = File.Exists(path) ? ManifestRecovery.ReadOrQuarantine<JournalGameState?>(path, null, onQuarantined) : null;
        return state ?? new JournalGameState { GameId = gameId };
    }

    public void Save(JournalGameState state)
    {
        Directory.CreateDirectory(FolderPath);
        VersionedJson.Write(PathFor(state.GameId), state);
    }

    /// <summary>Every game that has a journal file (a missing or unreadable file is skipped, never fatal).</summary>
    public IReadOnlyList<JournalGameState> ReadAll(Action<string>? onQuarantined = null)
    {
        if (!Directory.Exists(FolderPath))
        {
            return [];
        }

        var all = new List<JournalGameState>();
        foreach (var file in Directory.EnumerateFiles(FolderPath, "*.json").OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
        {
            try
            {
                if (ManifestRecovery.ReadOrQuarantine<JournalGameState?>(file, null, onQuarantined) is { } state)
                {
                    all.Add(state);
                }
            }
            catch (IOException)
            {
            }
        }

        return all;
    }
}

/// <summary>Writes one running play session: a record at the start, the end moved on at each tick, a last write at quit.
/// A write that fails (locked file, full disk) never stops the game: it is reported and tried again at the next tick.</summary>
public sealed class JournalRecorder
{
    /// <summary>Wall-clock gap between writes while playing; a crash loses at most this much.</summary>
    public static readonly TimeSpan TickEvery = TimeSpan.FromSeconds(30);

    private readonly JournalStore store;
    private readonly JournalGameState state;
    private readonly JournalSession session;
    private readonly Action<string>? log;
    private DateTimeOffset lastWrite;

    private JournalRecorder(JournalStore store, JournalGameState state, JournalSession session, DateTimeOffset now, Action<string>? log)
    {
        this.store = store;
        this.state = state;
        this.session = session;
        this.log = log;
        lastWrite = now;
    }

    public JournalSession Session => session;

    /// <summary>Opens a session for the game at <paramref name="romPath"/> and writes it at once.</summary>
    public static JournalRecorder Begin(string libraryRoot, string romPath, string title, GameSystem system, DateTimeOffset now, Action<string>? log = null)
    {
        var store = new JournalStore(libraryRoot);
        var state = store.Read(store.KeyFor(romPath), m => log?.Invoke($"journal: {m}"));
        state.Title = title;
        state.System = system.ToString();
        var session = new JournalSession { Start = JournalSession.Format(now), End = JournalSession.Format(now) };
        state.Sessions.Add(session);
        var recorder = new JournalRecorder(store, state, session, now, log);
        recorder.Write();
        return recorder;
    }

    /// <summary>Like <see cref="Begin"/> for a game launch: a journal file that cannot be read (locked by an antivirus or a sync copy,
    /// or written by a newer Tallgrass) means no journal this session, never a failed launch and never an overwrite of that file.</summary>
    public static JournalRecorder? TryBegin(string libraryRoot, string romPath, string title, GameSystem system, DateTimeOffset now, Action<string>? log = null)
    {
        try
        {
            return Begin(libraryRoot, romPath, title, system, now, log);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NewerSchemaException or CorruptManifestException)
        {
            log?.Invoke($"journal: not recording this session ({ex.Message})");
            return null;
        }
    }

    /// <summary>Moves the session's end to <paramref name="now"/> once <see cref="TickEvery"/> has passed since the last write.</summary>
    public void Tick(DateTimeOffset now)
    {
        if (now - lastWrite >= TickEvery)
        {
            session.End = JournalSession.Format(now);
            lastWrite = now;
            Write();
        }
    }

    /// <summary>The final write at quit.</summary>
    public void End(DateTimeOffset now)
    {
        session.End = JournalSession.Format(now);
        lastWrite = now;
        Write();
    }

    private void Write()
    {
        try
        {
            store.Save(state);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            log?.Invoke($"journal: could not save ({ex.Message})");
        }
    }
}

/// <summary>What the journal knows about one game besides its sessions: filled from the library entry, the newest save and the
/// milestones store by <see cref="JournalService"/>, or built directly in tests.</summary>
public sealed record JournalGameInput(
    string GameId,
    string Title,
    string System,
    bool IsHack,
    string? BaseTitle,
    JournalGameState? Journal,
    MilestoneState? Milestones,
    SaveSummary? Save);

/// <summary>One game's line in the journal. <see cref="Played"/> is the larger of the session total and the save's own play time,
/// so a game played before the journal existed still shows its hours (<see cref="HasSessionHistory"/> says whether sessions back it).</summary>
public sealed record JournalGameTotals(
    string GameId,
    string Title,
    string System,
    bool IsHack,
    string? BaseTitle,
    TimeSpan Played,
    TimeSpan SessionTime,
    TimeSpan? SavePlayTime,
    int Sessions,
    bool HasSessionHistory,
    DateTimeOffset? FirstPlayed,
    DateTimeOffset? LastPlayed,
    int? Badges,
    DateTimeOffset? HallOfFame);

public enum JournalEventKind
{
    FirstPlayed,
    Milestone,
    HallOfFame,
}

/// <summary>One dated moment in the cross-game timeline.</summary>
public sealed record JournalEvent(DateTimeOffset At, string GameId, string GameTitle, JournalEventKind Kind, string Text);

/// <summary>The journal's read model: totals per game, hours per local day, play-day streaks and the timeline.</summary>
public sealed record JournalReadModel(
    IReadOnlyList<JournalGameTotals> Games,
    IReadOnlyDictionary<DateOnly, TimeSpan> PerDay,
    int CurrentStreak,
    int LongestStreak,
    IReadOnlyList<JournalEvent> Timeline,
    TimeSpan TotalPlayed,
    int TotalSessions,
    DateTimeOffset? LastPlayed);

public static class JournalView
{
    /// <summary>Builds the read model. Days are the local calendar days of <paramref name="now"/>'s offset; a session across midnight
    /// is split between the two days. The current streak counts consecutive play days up to today, or up to yesterday while today
    /// has no session yet (so the streak is still alive until a whole day is missed).</summary>
    public static JournalReadModel Build(IEnumerable<JournalGameInput> inputs, DateTimeOffset now)
    {
        var games = new List<JournalGameTotals>();
        var events = new List<JournalEvent>();
        var perDay = new SortedDictionary<DateOnly, TimeSpan>();
        foreach (var input in inputs)
        {
            var sessions = input.Journal?.Sessions.Where(s => s.StartTime is not null && s.EndTime is not null).ToList() ?? [];
            var sessionTime = sessions.Aggregate(TimeSpan.Zero, (sum, s) => sum + s.Length);
            var savePlay = input.Save is { PlayTime: var t } && t > TimeSpan.Zero ? t : (TimeSpan?)null;
            DateTimeOffset? first = sessions.Count == 0 ? null : sessions.Min(s => s.StartTime!.Value);
            DateTimeOffset? last = sessions.Count == 0 ? null : sessions.Max(s => s.EndTime!.Value);
            var hall = HallOfFameDate(input.Milestones);
            games.Add(new JournalGameTotals(
                input.GameId, input.Title, input.System, input.IsHack, input.BaseTitle,
                Played: savePlay is { } sp && sp > sessionTime ? sp : sessionTime,
                SessionTime: sessionTime,
                SavePlayTime: savePlay,
                Sessions: sessions.Count,
                HasSessionHistory: sessions.Count > 0,
                FirstPlayed: first,
                LastPlayed: last,
                Badges: input.Save?.BadgeCount,
                HallOfFame: hall));

            foreach (var s in sessions)
            {
                AddPerDay(perDay, s.StartTime!.Value.ToOffset(now.Offset), s.EndTime!.Value.ToOffset(now.Offset));
            }

            if (first is { } f)
            {
                events.Add(new JournalEvent(f, input.GameId, input.Title, JournalEventKind.FirstPlayed, "First played"));
            }

            foreach (var row in input.Milestones is null ? [] : MilestoneView.Rows(input.Milestones).Where(r => r.Date is { } d && d > DateTimeOffset.MinValue))
            {
                var kind = row.Id == MilestoneIds.EliteFour ? JournalEventKind.HallOfFame : JournalEventKind.Milestone;
                events.Add(new JournalEvent(row.Date!.Value, input.GameId, input.Title, kind, row.Title));
            }
        }

        var days = perDay.Where(kv => kv.Value > TimeSpan.Zero).Select(kv => kv.Key).ToList();
        var (current, longest) = Streaks(days, DateOnly.FromDateTime(now.DateTime));
        return new JournalReadModel(
            Games: [.. games.OrderByDescending(g => g.LastPlayed ?? DateTimeOffset.MinValue).ThenBy(g => g.Title, StringComparer.OrdinalIgnoreCase)],
            PerDay: perDay,
            CurrentStreak: current,
            LongestStreak: longest,
            Timeline: [.. events.OrderBy(e => e.At).ThenBy(e => e.GameTitle, StringComparer.OrdinalIgnoreCase)],
            TotalPlayed: games.Aggregate(TimeSpan.Zero, (sum, g) => sum + g.Played),
            TotalSessions: games.Sum(g => g.Sessions),
            LastPlayed: games.Max(g => g.LastPlayed));
    }

    private static DateTimeOffset? HallOfFameDate(MilestoneState? state)
    {
        var row = state is null ? null : MilestoneView.Rows(state).FirstOrDefault(r => r.Id == MilestoneIds.EliteFour);
        return row?.Date is { } d && d > DateTimeOffset.MinValue ? d : null;
    }

    internal static void AddPerDay(SortedDictionary<DateOnly, TimeSpan> perDay, DateTimeOffset start, DateTimeOffset end)
    {
        if (end <= start)
        {
            return;
        }

        var cursor = start;
        while (cursor < end)
        {
            var nextMidnight = new DateTimeOffset(cursor.Date.AddDays(1), cursor.Offset);
            var stop = end < nextMidnight ? end : nextMidnight;
            var day = DateOnly.FromDateTime(cursor.DateTime);
            perDay[day] = perDay.GetValueOrDefault(day) + (stop - cursor);
            cursor = stop;
        }
    }

    /// <summary>Longest run of consecutive days in <paramref name="playDays"/> (sorted, distinct), and the run that reaches
    /// <paramref name="today"/> or yesterday (0 when the last play day is older).</summary>
    public static (int Current, int Longest) Streaks(IReadOnlyList<DateOnly> playDays, DateOnly today)
    {
        int longest = 0, run = 0;
        DateOnly? previous = null;
        foreach (var day in playDays.Distinct().Order())
        {
            run = previous is { } p && day == p.AddDays(1) ? run + 1 : 1;
            longest = Math.Max(longest, run);
            previous = day;
        }

        var current = previous is { } last && (last == today || last == today.AddDays(-1)) ? run : 0;
        return (current, longest);
    }
}

/// <summary>The library side of the journal: gathers each game's sessions, newest save and milestones into one read model.</summary>
public static class JournalService
{
    public static JournalReadModel Load(string libraryRoot, DateTimeOffset? now = null, Action<string>? log = null,
        Func<GameSystem, string, SaveSummary?>? readSave = null) =>
        JournalView.Build(LoadInputs(libraryRoot, log, readSave), now ?? DateTimeOffset.Now);

    /// <summary>Task V132-2: the Journal page with its local badges, reading every game once.</summary>
    public static JournalPageModel LoadPage(string libraryRoot, DateTimeOffset now, Action<string>? log = null,
        Func<GameSystem, string, SaveSummary?>? readSave = null, bool battles = false)
    {
        var inputs = LoadInputs(libraryRoot, log, readSave);
        var model = JournalView.Build(inputs, now);
        var page = JournalPage.From(model, now, LocalBadges.Evaluate(inputs, model, now.Offset));
        // Task V136-5: the Battles section only when the Battle recap switch is on (the caller passes AppPrefs.BattleRecapOn).
        return battles ? page with { Battles = JournalPage.BattleLines(new BattleRecapStore(libraryRoot).ReadAll(log), now.Offset) } : page;
    }

    /// <summary>Each library game's sessions, milestones and newest save (and the sessions of games whose ROM has left): the
    /// input of <see cref="JournalView.Build"/>, also read by the Year in review card.</summary>
    public static List<JournalGameInput> LoadInputs(string libraryRoot, Action<string>? log = null,
        Func<GameSystem, string, SaveSummary?>? readSave = null)
    {
        var importer = new LibraryImporter(libraryRoot);
        var manifest = importer.ReadManifest();
        var journal = new JournalStore(libraryRoot);
        var milestones = new MilestoneStore(libraryRoot);
        var inputs = new List<JournalGameInput>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in manifest)
        {
            var romPath = Path.Combine(libraryRoot, entry.LibraryFileName);
            var key = milestones.KeyFor(romPath);
            seen.Add(key);
            var baseTitle = entry.IsHack && entry.BaseSha256 is { Length: > 0 } hash
                ? manifest.FirstOrDefault(e => !e.IsHack && string.Equals(e.Sha256, hash, StringComparison.OrdinalIgnoreCase))?.Title
                : null;
            SaveSummary? save = null;
            try
            {
                save = (readSave ?? SaveSummaryReader.ReadLibrarySave)(entry.System, romPath);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException)
            {
                log?.Invoke($"journal: could not read the save of {entry.Title} ({ex.Message})");
            }

            inputs.Add(new JournalGameInput(
                key, entry.Title, entry.System.ToString(), entry.IsHack, baseTitle,
                journal.Read(key, m => log?.Invoke($"journal: {m}")),
                milestones.Read(key, m => log?.Invoke($"milestones: {m}")),
                save));
        }

        // A game whose ROM has left the library keeps its sessions (the journal file carries its title).
        foreach (var orphan in journal.ReadAll(m => log?.Invoke($"journal: {m}")).Where(j => !seen.Contains(j.GameId)))
        {
            inputs.Add(new JournalGameInput(orphan.GameId, orphan.Title.Length == 0 ? orphan.GameId : orphan.Title, orphan.System, false, null,
                orphan, milestones.Read(orphan.GameId), null));
        }

        return inputs;
    }

    /// <summary>One line per game then the totals, for the --journal verb and the real check.</summary>
    public static IEnumerable<string> Describe(JournalReadModel model)
    {
        foreach (var g in model.Games)
        {
            yield return string.Create(CultureInfo.InvariantCulture,
                $"{g.Title} | played {Hours(g.Played)} | {g.Sessions} sessions ({(g.HasSessionHistory ? Hours(g.SessionTime) : "no session history")}) | save {(g.SavePlayTime is { } p ? Hours(p) : "none")} | badges {g.Badges?.ToString(CultureInfo.InvariantCulture) ?? "?"} | hall of fame {g.HallOfFame?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "no"} | last {g.LastPlayed?.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) ?? "never"}");
        }

        yield return string.Create(CultureInfo.InvariantCulture,
            $"total {Hours(model.TotalPlayed)} in {model.TotalSessions} sessions; streak {model.CurrentStreak} (longest {model.LongestStreak}); {model.PerDay.Count} play days; timeline {model.Timeline.Count} events");
        foreach (var e in model.Timeline)
        {
            yield return $"  {e.At.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)} {e.GameTitle}: {e.Text}";
        }
    }

    private static string Hours(TimeSpan t) => string.Create(CultureInfo.InvariantCulture, $"{t.TotalHours:F2}h");
}

/// <summary>One game's two lines on the Journal page: <see cref="Label"/> is its own title (a hack says so), <see cref="Detail"/> the figures.</summary>
public sealed record JournalGameLine(string Label, string Detail, string? GameId = null);

/// <summary>A base game and the hacks built on it, so a hack's hours sit under the game it plays like.</summary>
public sealed record JournalGameGroup(string Heading, IReadOnlyList<JournalGameLine> Games)
{
    /// <summary>LF2-10: a group of one game that carries the heading's own name would print that name twice (heading, then line); it shows the line only.</summary>
    public bool ShowHeading =>
        !(Games.Count == 1 && (string.Equals(Games[0].Label, Heading, StringComparison.OrdinalIgnoreCase)
            || string.Equals(Games[0].Label, Heading + " (hack)", StringComparison.OrdinalIgnoreCase)));
}

/// <summary>One day of the recent-days chart: <see cref="Fraction"/> is the day's hours over the busiest shown day (0 to 1).</summary>
public sealed record JournalDayBar(string Label, string Hours, double Fraction);

/// <summary>Task V136-5: one battle line on the Journal page; Note is the faint "N fainted" part, empty when nobody fainted.</summary>
public sealed record JournalBattleLine(string Text, string Note);

/// <summary>Task V15-2: everything the Journal page shows, as plain text, so the window only lays it out and a verb can print it.</summary>
public sealed record JournalPageModel(
    bool Empty,
    string Headline,
    IReadOnlyList<string> Stats,
    IReadOnlyList<JournalGameGroup> Groups,
    IReadOnlyList<JournalDayBar> Days,
    IReadOnlyList<string> Timeline,
    IReadOnlyList<LocalBadge>? Badges = null)
{
    /// <summary>Task V136-5: the last battle lines, newest first (empty unless the Battle recap switch is on).</summary>
    public IReadOnlyList<JournalBattleLine> Battles { get; init; } = [];

    public const string EmptyText = "Nothing here yet. Play a game and your journey will show up here.";

    /// <summary>The page as lines, for the verb and the tests (the window draws the same strings).</summary>
    public IEnumerable<string> Lines()
    {
        yield return Headline;
        if (Empty)
        {
            yield break;
        }

        foreach (var s in Stats)
        {
            yield return s;
        }

        yield return "Hours per game";
        foreach (var g in Groups)
        {
            if (g.ShowHeading)
            {
                yield return g.Heading;
            }

            foreach (var game in g.Games)
            {
                yield return "  " + game.Label + ": " + game.Detail;
            }
        }

        if (Days.Count > 0)
        {
            yield return "Last " + Days.Count + " days";
            foreach (var d in Days)
            {
                yield return d.Label + "  " + d.Hours;
            }
        }

        if (Badges is { Count: > 0 })
        {
            yield return "Badges: " + LocalBadges.Summary(Badges);
            foreach (var b in Badges)
            {
                yield return "  " + (b.Earned ? "[x] " : "[ ] ") + b.Title + " - " + b.Detail;
            }
        }

        if (Battles.Count > 0)
        {
            yield return "Battles";
            foreach (var b in Battles)
            {
                yield return b.Note.Length == 0 ? b.Text : b.Text + " (" + b.Note + ")";
            }
        }

        yield return "Timeline";
        foreach (var t in Timeline)
        {
            yield return t;
        }
    }
}

public static class JournalPage
{
    public const int RecentDays = 14;

    public const int WeekDays = 7;

    public const int BattleLinesShown = 20;

    /// <summary>Task V136-5: the newest <see cref="BattleLinesShown"/> battle lines over all games, newest first. An entry whose date cannot be read sorts last.</summary>
    public static IReadOnlyList<JournalBattleLine> BattleLines(IEnumerable<BattleRecapGameState> games, TimeSpan offset) =>
    [
        .. games
            .SelectMany(g => g.Entries.Select(e => (Game: g, Entry: e, At: JournalSession.Parse(e.At))))
            .OrderByDescending(x => x.At ?? DateTimeOffset.MinValue)
            .Take(BattleLinesShown)
            .Select(x => new JournalBattleLine(
                (x.At is { } at ? Date(at, offset) + " - " : "") + (x.Game.Title.Length == 0 ? "" : x.Game.Title + ": ") + x.Entry.Text,
                x.Entry.Fainted > 0 ? string.Create(CultureInfo.InvariantCulture, $"{x.Entry.Fainted} fainted") : "")),
    ];

    /// <summary>Task V131-2: play time over today and the six days before it (the weekly line beside the break reminder).</summary>
    internal static string LastWeekLine(JournalReadModel model, DateTimeOffset now)
    {
        var today = DateOnly.FromDateTime(now.DateTime);
        var week = Enumerable.Range(0, WeekDays).Aggregate(TimeSpan.Zero, (sum, i) => sum + model.PerDay.GetValueOrDefault(today.AddDays(-i)));
        return "Last 7 days: " + (week == TimeSpan.Zero ? "no play" : Duration(week));
    }

    public static JournalPageModel From(JournalReadModel model, DateTimeOffset now, IReadOnlyList<LocalBadge>? badges = null)
    {
        if (model.TotalPlayed == TimeSpan.Zero && model.Timeline.Count == 0)
        {
            return new JournalPageModel(true, JournalPageModel.EmptyText, [], [], [], []);
        }

        var gameCount = model.Games.Count(g => g.Played > TimeSpan.Zero || g.HasSessionHistory);
        var headline = string.Create(CultureInfo.InvariantCulture, $"{Duration(model.TotalPlayed)} across {gameCount} {(gameCount == 1 ? "game" : "games")}");
        var stats = new List<string>
        {
            model.TotalSessions <= 0
                ? "Sessions: not recorded"
                : string.Create(CultureInfo.InvariantCulture, $"Sessions: {model.TotalSessions}"),
            LastWeekLine(model, now),
            "Current streak: " + Days(model.CurrentStreak),
            "Longest streak: " + Days(model.LongestStreak),
            "Last played: " + (model.LastPlayed is { } last ? Date(last, now.Offset) : "not recorded"),
        };

        // A hack groups under its base game's name; a hack whose base is not in the library groups under its own title.
        var groups = model.Games
            .GroupBy(g => g.BaseTitle ?? g.Title, StringComparer.OrdinalIgnoreCase)
            .OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase)
            .Select(g => new JournalGameGroup(
                g.Key,
                [.. g.OrderBy(x => x.IsHack).ThenBy(x => x.Title, StringComparer.OrdinalIgnoreCase).Select(x => Line(x, now.Offset))]))
            .ToList();

        var today = DateOnly.FromDateTime(now.DateTime);
        var shown = Enumerable.Range(0, RecentDays).Select(i => today.AddDays(i - (RecentDays - 1))).ToList();
        var busiest = shown.Max(d => model.PerDay.GetValueOrDefault(d)).TotalHours;
        var days = shown
            .Select(d => (Day: d, Time: model.PerDay.GetValueOrDefault(d)))
            .Select(x => new JournalDayBar(
                x.Day.ToString("ddd d MMM", CultureInfo.InvariantCulture),
                x.Time == TimeSpan.Zero ? "-" : Duration(x.Time),
                busiest <= 0 ? 0 : x.Time.TotalHours / busiest))
            .ToList();

        var timeline = model.Timeline.Reverse().Select(e => $"{Date(e.At, now.Offset)} - {e.GameTitle}: {e.Text}").ToList();
        return new JournalPageModel(false, headline, stats, groups, days, timeline, badges);
    }

    private static JournalGameLine Line(JournalGameTotals g, TimeSpan offset)
    {
        var parts = new List<string>
        {
            g.Played == TimeSpan.Zero && !g.HasSessionHistory ? "not played yet" : Duration(g.Played),
        };
        parts.Add(g.HasSessionHistory
            ? string.Create(CultureInfo.InvariantCulture, $"{g.Sessions} {(g.Sessions == 1 ? "session" : "sessions")}")
            : g.SavePlayTime is null ? "no sessions yet" : "no session history (hours from the save)");
        if (g.Badges is { } badges)
        {
            parts.Add(string.Create(CultureInfo.InvariantCulture, $"{badges} {(badges == 1 ? "badge" : "badges")}"));
        }

        if (g.HallOfFame is { } hall)
        {
            parts.Add("Hall of Fame " + Date(hall, offset));
        }

        if (g.LastPlayed is { } last)
        {
            parts.Add("last played " + Date(last, offset));
        }

        return new JournalGameLine(g.IsHack ? g.Title + " (hack)" : g.Title, string.Join(" · ", parts), g.GameId);
    }

    /// <summary>"12.5 hours", "1 hour", "34 minutes", "under a minute".</summary>
    public static string Duration(TimeSpan t)
    {
        if (t.TotalMinutes < 1)
        {
            return t > TimeSpan.Zero ? "under a minute" : "0 minutes";
        }

        if (t.TotalHours < 1)
        {
            var m = (int)Math.Round(t.TotalMinutes);
            return string.Create(CultureInfo.InvariantCulture, $"{m} {(m == 1 ? "minute" : "minutes")}");
        }

        var h = Math.Round(t.TotalHours, 1);
        return string.Create(CultureInfo.InvariantCulture, $"{h:0.#} {(h == 1 ? "hour" : "hours")}");
    }

    private static string Days(int n) => string.Create(CultureInfo.InvariantCulture, $"{n} {(n == 1 ? "day" : "days")}");

    private static string Date(DateTimeOffset t, TimeSpan offset) => t.ToOffset(offset).ToString("d MMM yyyy", CultureInfo.InvariantCulture);
}
