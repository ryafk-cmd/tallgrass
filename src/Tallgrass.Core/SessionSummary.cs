using System.Globalization;

namespace Tallgrass.Core;

/// <summary>
/// Task V138-1: a short plain summary of one finished play session. Built only from what was recorded inside the session window:
/// the Journal session's length, the Battle recap lines and the milestones unlocked. A part with no input (no live reader, store
/// unreadable) is null and left out; "show less rather than a wrong fact".
/// </summary>
public sealed record SessionSummary(
    TimeSpan Length,
    int? Battles,
    int? BattlesWon,
    int? BattlesLost,
    int? Caught,
    IReadOnlyList<string>? Milestones)
{
    /// <summary>True when nothing but the time is known (a game without a live reader).</summary>
    public bool TimeOnly => Battles is null && Milestones is null;

    /// <summary>Builds the summary. <paramref name="battles"/> null means battles were not tracked (no live reader); an empty list means
    /// a reader ran and saw none. <paramref name="milestones"/> null means the unlock list could not be read.</summary>
    public static SessionSummary Build(
        DateTimeOffset start,
        DateTimeOffset end,
        IEnumerable<BattleRecapEntry>? battles,
        IEnumerable<MilestoneUnlock>? milestones)
    {
        var length = end > start ? end - start : TimeSpan.Zero;
        int? total = null, won = null, lost = null, caught = null;
        if (battles is not null)
        {
            var inside = battles.Where(b => InWindow(b.At, start, end)).ToList();
            total = inside.Count;
            won = inside.Count(b => b.Outcome == nameof(BattleOutcome.Won));
            lost = inside.Count(b => b.Outcome == nameof(BattleOutcome.Lost));
            caught = inside.Count(b => b.Outcome == nameof(BattleOutcome.Caught));
        }

        List<string>? titles = null;
        if (milestones is not null)
        {
            titles = milestones.Where(m => InWindow(m.UnlockedAt, start, end)).Select(m => MilestoneIds.TitleOf(m.Id)).ToList();
        }

        return new SessionSummary(length, total, won, lost, caught, titles);
    }

    /// <summary>Reads the stores for one session. Never throws: a store that cannot be read counts as "not tracked".</summary>
    public static SessionSummary Load(string libraryRoot, string romPath, JournalSession session, bool hasLiveReader)
    {
        var start = session.StartTime ?? DateTimeOffset.MinValue;
        var end = session.EndTime ?? start;
        IReadOnlyList<BattleRecapEntry>? battles = null;
        IReadOnlyList<MilestoneUnlock>? milestones = null;
        try
        {
            if (hasLiveReader)
            {
                var store = new BattleRecapStore(libraryRoot);
                battles = store.Read(store.KeyFor(romPath)).Entries;
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            battles = null;
        }

        try
        {
            var store = new MilestoneStore(libraryRoot);
            milestones = store.Read(store.KeyFor(romPath)).Unlocked;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            milestones = null;
        }

        return Build(start, end, battles, milestones);
    }

    /// <summary>The plain sentences for the card: the time always; battles, catches and milestones only when known and not zero.</summary>
    public IEnumerable<string> Lines()
    {
        yield return "You played " + Played(Length) + ".";
        if (Battles is > 0)
        {
            var text = Battles == 1 ? "1 battle" : $"{Battles} battles";
            var parts = new List<string>();
            if (BattlesWon is > 0)
            {
                parts.Add($"{BattlesWon} won");
            }

            if (BattlesLost is > 0)
            {
                parts.Add($"{BattlesLost} lost");
            }

            yield return parts.Count == 0 ? text + "." : $"{text} ({string.Join(", ", parts)}).";
        }

        if (Caught is > 0)
        {
            yield return string.Create(CultureInfo.InvariantCulture, $"{Caught} Pokémon caught.");
        }

        if (Milestones is { Count: > 0 })
        {
            yield return "Unlocked: " + string.Join(", ", Milestones) + ".";
        }
    }

    /// <summary>"under a minute", "35 min", "1 h 20 min" (whole minutes, rounded).</summary>
    public static string Played(TimeSpan t)
    {
        if (t <= TimeSpan.Zero)
        {
            return "0 min";
        }

        if (t.TotalMinutes < 1)
        {
            return "under a minute";
        }

        var minutes = (int)Math.Round(t.TotalMinutes);
        return minutes < 60
            ? string.Create(CultureInfo.InvariantCulture, $"{minutes} min")
            : minutes % 60 == 0
                ? string.Create(CultureInfo.InvariantCulture, $"{minutes / 60} h")
                : string.Create(CultureInfo.InvariantCulture, $"{minutes / 60} h {minutes % 60} min");
    }

    private static bool InWindow(string stamp, DateTimeOffset start, DateTimeOffset end) =>
        DateTimeOffset.TryParse(stamp, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var at) && at >= start && at <= end;
}
