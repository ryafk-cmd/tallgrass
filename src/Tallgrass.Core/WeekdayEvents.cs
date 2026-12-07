using System.Text.Json;
using PKHeX.Core;

namespace Tallgrass.Core;

/// <summary>Task V139-1: one thing a game does only on certain weekdays. <see cref="Where"/> is the town or route, never a route to walk.</summary>
public sealed record WeekdayEvent(string Title, string Where);

/// <summary>Task V139-2: what the Game page card shows: the weekday on the game's clock and that day's events (never empty).</summary>
public sealed record WeekdayCard(DayOfWeek Day, IReadOnlyList<WeekdayEvent> Events);

/// <summary>
/// Task V139-1: what the weekday brings in Gold, Silver, Crystal, HeartGold and SoulSilver (Bug-Catching Contest, the weekly callers,
/// the Goldenrod and Underground shops, ships ...), from a small hand-written table (Data/weekday-events.json, sources in plans/V139-1.md).
/// A game with no table (every other game, and any ROM hack, which the caller must not pass) returns nothing: show less rather than a wrong fact.
/// </summary>
public static class WeekdayEvents
{
    private sealed record Entry(int[] Days, WeekdayEvent Event);

    private sealed record GameTable(string Id, string Name, IReadOnlyList<string> Versions, IReadOnlyList<Entry> Entries);

    private static readonly Lazy<IReadOnlyList<GameTable>> Embedded = new(Load);

    /// <summary>The ids of the games that have a table, in file order (for tests and the plan).</summary>
    public static IReadOnlyList<string> GameIds => Embedded.Value.Select(g => g.Id).ToList();

    /// <summary>True when the game has a weekday table.</summary>
    public static bool Covers(GameVersion version) => Find(version) is not null;

    /// <summary>The events of that weekday, in table order; empty for a day with none or a game with no table.</summary>
    public static IReadOnlyList<WeekdayEvent> For(GameVersion version, DayOfWeek day) =>
        Find(version) is { } game
            ? game.Entries.Where(e => e.Days.Contains((int)day)).Select(e => e.Event).ToList()
            : [];

    /// <summary>The weekday the game clock shows, from a unix time (UTC) and the player's offset from UTC in minutes
    /// (the same shift the clock settings use).</summary>
    public static DayOfWeek DayOf(long unixSeconds, int offsetMinutes = 0) =>
        DateTimeOffset.FromUnixTimeSeconds(unixSeconds).AddMinutes(offsetMinutes).DayOfWeek;

    /// <summary>Task V139-2: the Game page card for a library game, or null when it should not show (a ROM hack, a game with no table,
    /// a system with no clock we can read). <paramref name="localNow"/> is the PC's local time; a Game Boy Color Gen 2 game's own clock
    /// follows it shifted by <paramref name="clockOffsetMinutes"/> (the Game clock card), a DS game's follows it as it is.</summary>
    public static WeekdayCard? ForGame(LibraryEntry entry, DateTime localNow, int clockOffsetMinutes)
    {
        var shift = GameSettingsStore.SupportFor(entry) switch
        {
            ClockSupport.Shiftable => clockOffsetMinutes,
            ClockSupport.CoreReadsPcClock => 0,
            _ => (int?)null,
        };
        if (shift is null || DexPlanner.VersionOf(entry) is not { } version)
        {
            return null;
        }

        var day = localNow.AddMinutes(shift.Value).DayOfWeek;
        return For(version, day) is { Count: > 0 } events ? new WeekdayCard(day, events) : null;
    }

    private static GameTable? Find(GameVersion version)
    {
        var key = version.ToString();
        return Embedded.Value.FirstOrDefault(g => g.Versions.Contains(key, StringComparer.Ordinal));
    }

    private static List<GameTable> Load()
    {
        var asm = typeof(WeekdayEvents).Assembly;
        var name = asm.GetManifestResourceNames().Single(n => n.EndsWith(".weekday-events.json", StringComparison.Ordinal));
        using var stream = asm.GetManifestResourceStream(name)!;
        using var doc = JsonDocument.Parse(new StreamReader(stream).ReadToEnd());
        var sets = doc.RootElement.GetProperty("sets").EnumerateArray().ToDictionary(
            s => s.GetProperty("id").GetString()!,
            s => s.GetProperty("events").EnumerateArray().Select(e => new Entry(
                e.GetProperty("days").EnumerateArray().Select(d => d.GetInt32()).ToArray(),
                new WeekdayEvent(e.GetProperty("title").GetString()!, e.GetProperty("where").GetString()!))).ToList());
        return doc.RootElement.GetProperty("games").EnumerateArray().Select(g => new GameTable(
            g.GetProperty("id").GetString()!,
            g.GetProperty("name").GetString()!,
            g.GetProperty("versions").EnumerateArray().Select(v => v.GetString()!).ToList(),
            g.GetProperty("sets").EnumerateArray().SelectMany(s => sets[s.GetString()!]).ToList())).ToList();
    }
}
