using System.Globalization;

namespace Tallgrass.Core;

/// <summary>One dated line of the recap: a finished battle or a milestone, newest first in <see cref="WelcomeBackRecap.Recent"/>.</summary>
public sealed record WelcomeBackLine(DateTimeOffset At, string Text);

/// <summary>
/// Task V138-3: what to tell a player who opens a game after a few days away. Every part is optional and read from something the app
/// already holds: the place of the last save, the newest battle and milestone lines, the Next goal line and the challenge or Nuzlocke
/// state. A part with no input is null or empty and left out, never guessed.
/// </summary>
public sealed record WelcomeBackRecap(
    TimeSpan Away,
    string? Place,
    IReadOnlyList<WelcomeBackLine> Recent,
    string? Goal,
    string? Run)
{
    /// <summary>Whole days since the game was last played.</summary>
    public int AwayDays => (int)Away.TotalDays;

    /// <summary>The plain sentences for the card.</summary>
    public IEnumerable<string> Lines()
    {
        yield return AwayDays == 1 ? "Last played 1 day ago." : string.Create(CultureInfo.InvariantCulture, $"Last played {AwayDays} days ago.");
        if (Place is not null)
        {
            yield return "You last saved in " + Place + ".";
        }

        foreach (var line in Recent)
        {
            yield return line.Text;
        }

        if (Goal is not null)
        {
            yield return Goal;
        }

        if (Run is not null)
        {
            yield return Run;
        }
    }
}

public static class WelcomeBack
{
    /// <summary>The default number of days away before the recap is offered.</summary>
    public const int DefaultDays = 3;

    public const int MinDays = 1;

    public const int MaxDays = 30;

    /// <summary>How many Journal or Battle recap lines the recap shows.</summary>
    public const int RecentLines = 3;

    public static int NormaliseDays(int days) => Math.Clamp(days, MinDays, MaxDays);

    /// <summary>Reads everything for one library game and builds the recap, or null when it was played less than <paramref name="days"/> days
    /// ago, was never played in Tallgrass, or there is nothing to show beyond the time away. Never throws on a bad file.</summary>
    public static WelcomeBackRecap? For(string libraryRoot, LibraryEntry entry, DateTimeOffset now, int days = DefaultDays, Action<string>? log = null)
    {
        var romPath = Path.Combine(libraryRoot, entry.LibraryFileName);
        var journal = new JournalStore(libraryRoot);
        var key = journal.KeyFor(romPath);

        DateTimeOffset? lastPlayed = null;
        try
        {
            lastPlayed = journal.Read(key, m => log?.Invoke("journal: " + m)).Sessions
                .Select(s => s.EndTime ?? s.StartTime).Where(t => t is not null).DefaultIfEmpty(null).Max();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            log?.Invoke("welcome back: journal not readable: " + ex.Message);
        }

        // Cheap exit first: nothing else is read for a game played recently.
        if (!IsAway(now, lastPlayed, days))
        {
            return null;
        }

        string? place = null;
        try
        {
            place = entry.IsHack ? null : SaveSummaryReader.ReadLibrarySave(entry.System, romPath)?.Place;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException)
        {
            log?.Invoke("welcome back: save not readable: " + ex.Message);
        }

        IReadOnlyList<BattleRecapEntry> battles = [];
        IReadOnlyList<MilestoneUnlock> milestones = [];
        ChallengeState? challenge = null;
        NuzlockeState? nuzlocke = null;
        try
        {
            var recaps = new BattleRecapStore(libraryRoot);
            battles = recaps.Read(recaps.KeyFor(romPath), m => log?.Invoke("battle recap: " + m)).Entries;
            milestones = new MilestoneStore(libraryRoot).Read(key, m => log?.Invoke("milestones: " + m)).Unlocked;
            var challenges = new ChallengeStore(libraryRoot);
            challenge = FindByRomName(challenges.FolderPath, romPath, id => challenges.Read(id, m => log?.Invoke("challenges: " + m)));
            var nuzlockes = new NuzlockeStore(libraryRoot);
            nuzlocke = FindByRomName(nuzlockes.FolderPath, romPath, id => nuzlockes.Read(id, m => log?.Invoke("nuzlocke: " + m)));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            log?.Invoke("welcome back: a store is not readable: " + ex.Message);
        }

        var goal = NextGoal.ForGame(entry.Title, entry.System, romPath, isHack: entry.IsHack).Facts;
        return Build(now, lastPlayed, days, place, battles, milestones, goal, challenge, nuzlocke);
    }

    /// <summary>The pure part: joins what was read. Null when the game was not played, not played for <paramref name="days"/> days, or nothing
    /// but the time away is known.</summary>
    public static WelcomeBackRecap? Build(
        DateTimeOffset now,
        DateTimeOffset? lastPlayed,
        int days,
        string? place,
        IEnumerable<BattleRecapEntry> battles,
        IEnumerable<MilestoneUnlock> milestones,
        NextGoalFacts? goal,
        ChallengeState? challenge,
        NuzlockeState? nuzlocke)
    {
        if (!IsAway(now, lastPlayed, days))
        {
            return null;
        }

        var lines = new List<WelcomeBackLine>();
        foreach (var b in battles)
        {
            if (Stamp(b.At) is { } at && !string.IsNullOrWhiteSpace(b.Text))
            {
                lines.Add(new WelcomeBackLine(at, b.Text));
            }
        }

        foreach (var m in milestones)
        {
            if (Stamp(m.UnlockedAt) is { } at)
            {
                lines.Add(new WelcomeBackLine(at, "Unlocked: " + MilestoneIds.TitleOf(m.Id)));
            }
        }

        var recent = lines.OrderByDescending(l => l.At).Take(RecentLines).ToList();
        var recap = new WelcomeBackRecap(
            now - lastPlayed!.Value,
            string.IsNullOrWhiteSpace(place) ? null : place,
            recent,
            GoalLine(goal),
            RunLine(challenge, nuzlocke));
        return recap.Place is null && recap.Recent.Count == 0 && recap.Goal is null && recap.Run is null ? null : recap;
    }

    private static bool IsAway(DateTimeOffset now, DateTimeOffset? lastPlayed, int days) =>
        lastPlayed is { } last && now - last >= TimeSpan.FromDays(NormaliseDays(days));

    private static DateTimeOffset? Stamp(string text) =>
        DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var at) ? at : null;

    internal static string? GoalLine(NextGoalFacts? goal)
    {
        if (goal is null)
        {
            return null;
        }

        if (!goal.Detailed)
        {
            return string.Create(CultureInfo.InvariantCulture, $"{goal.BadgesOwned} of {goal.BadgesTotal} badges so far.");
        }

        return goal.NextGym is { } gym
            ? $"Next gym: {gym.Town} ({gym.Name})."
            : string.Create(CultureInfo.InvariantCulture, $"All {goal.BadgesTotal} badges earned.");
    }

    internal static string? RunLine(ChallengeState? challenge, NuzlockeState? nuzlocke)
    {
        var parts = new List<string>();
        if (challenge is { Active: true })
        {
            parts.Add(challenge.Mode switch
            {
                ChallengeSetting.Monotype => challenge.TypeName.Length > 0 ? $"Challenge: Monotype ({challenge.TypeName})" : "Challenge: Monotype",
                ChallengeSetting.SmallTeam => string.Create(CultureInfo.InvariantCulture, $"Challenge: Small team (up to {challenge.TeamLimit})"),
                ChallengeSetting.NoEvolutions => "Challenge: No evolutions",
                _ => "Challenge: " + challenge.Mode,
            });
        }

        if (nuzlocke is { Active: true })
        {
            var alive = nuzlocke.Mons.Count(m => m.Alive);
            var fallen = nuzlocke.Mons.Count - alive;
            parts.Add(nuzlocke.Failed ? "Nuzlocke: run ended" : string.Create(CultureInfo.InvariantCulture, $"Nuzlocke: {alive} alive, {fallen} fallen"));
        }

        return parts.Count == 0 ? null : string.Join(" · ", parts) + ".";
    }

    // Challenge and Nuzlocke files are keyed "<live map id>-<rom name>" (PlaySession), so a game's file is found by its ROM name.
    private static T? FindByRomName<T>(string folder, string romPath, Func<string, T?> read) where T : class
    {
        if (!Directory.Exists(folder))
        {
            return null;
        }

        var name = Path.GetFileNameWithoutExtension(romPath);
        var suffix = "-" + new string([.. name.Select(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' ? c : '_')]) + ".json";
        foreach (var file in Directory.EnumerateFiles(folder, "*" + suffix).OrderByDescending(File.GetLastWriteTimeUtc))
        {
            if (read(Path.GetFileNameWithoutExtension(file)) is { } found)
            {
                return found;
            }
        }

        return null;
    }
}
