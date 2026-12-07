using System.Globalization;
using PKHeX.Core;

namespace Tallgrass.Core;

/// <summary>Which shipped reader a Today line came from.</summary>
public enum TodayKind
{
    WelcomeBack,
    Eggs,
    Berries,
    Weekday,
}

/// <summary>Task V142-4: one line of the Home page's Today card: the game it is about and one plain sentence.</summary>
public sealed record TodayItem(string Game, TodayKind Kind, string Text);

/// <summary>
/// Task V142-4: the Home page's "Today" card, joined from readers that already ship: weekday events (<see cref="WeekdayEvents"/>), planted
/// berries (<see cref="BerryTimers"/>), party eggs (the friendship-byte counter <see cref="EggHelper"/> reads live, here from the save) and
/// the Welcome-back recap (<see cref="WelcomeBack"/>) for the game played last. Each line builder returns null when nothing is due, so a
/// library with nothing due gives an empty list and the card is not shown (no filler). ROM hacks and 3DS games are left out: their readers
/// would only guess. Read-only; never writes.
/// </summary>
public static class TodayCard
{
    /// <summary>The card shows at most this many lines.</summary>
    public const int MaxItems = 6;

    /// <summary>A berry ripening within this many minutes counts as due today.</summary>
    public const int BerryDueMinutes = 24 * 60;

    private static readonly HashSet<GameVersion> BerryGames = [GameVersion.R, GameVersion.S, GameVersion.E];

    /// <summary>Walks the library once and returns the due lines, at most <see cref="MaxItems"/>: Welcome back first, then eggs, berries and
    /// weekday events, each kind in title order. <paramref name="clockOffsetMinutes"/> is a game's Game clock offset (Gen 2 only uses it);
    /// <paramref name="loadSave"/> replaces PKHeX's save detection in tests. Never throws on a bad file.</summary>
    public static IReadOnlyList<TodayItem> For(
        string libraryRoot,
        IEnumerable<LibraryEntry> games,
        LibraryEntry? lastPlayed,
        DateTime localNow,
        Func<LibraryEntry, int> clockOffsetMinutes,
        int welcomeDays = WelcomeBack.DefaultDays,
        Func<byte[], SaveFile?>? loadSave = null,
        Action<string>? log = null)
    {
        var items = new List<TodayItem>();
        if (lastPlayed is not null)
        {
            try
            {
                var recap = WelcomeBack.For(libraryRoot, lastPlayed, new DateTimeOffset(localNow), welcomeDays, log);
                if (WelcomeLine(recap) is { } text)
                {
                    items.Add(new TodayItem(lastPlayed.Title, TodayKind.WelcomeBack, text));
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
            {
                log?.Invoke("today: welcome back failed: " + ex.Message);
            }
        }

        foreach (var game in games.OrderBy(g => g.Title, StringComparer.OrdinalIgnoreCase))
        {
            if (game.IsHack || game.System == GameSystem.Nintendo3DS)
            {
                continue;
            }

            var romPath = Path.Combine(libraryRoot, game.LibraryFileName);
            if ((EggHelper.Supports(game.Generation) || IsBerryGame(game)) && Load(romPath, loadSave, log) is { } save)
            {
                if (EggHelper.Supports(save.Sav.Generation) && EggLine(save.Sav.Generation, PartyEggs(save.Sav)) is { } eggs)
                {
                    items.Add(new TodayItem(game.Title, TodayKind.Eggs, eggs));
                }

                if (IsBerryGame(game) && BerryTimers.Read(save.Sav) is { Status: BerryTimersStatus.Read } berries
                    && BerryLine(berries.Berries, new DateTimeOffset(localNow) - save.SavedAt) is { } ripe)
                {
                    items.Add(new TodayItem(game.Title, TodayKind.Berries, ripe));
                }
            }

            if (WeekdayLine(WeekdayEvents.ForGame(game, localNow, clockOffsetMinutes(game))) is { } day)
            {
                items.Add(new TodayItem(game.Title, TodayKind.Weekday, day));
            }
        }

        return [.. items.OrderBy(i => i.Kind).Take(MaxItems)];
    }

    /// <summary>"Last played 5 days ago; you last saved in Goldenrod City." or null when the recap has nothing (played lately, never played).</summary>
    public static string? WelcomeLine(WelcomeBackRecap? recap)
    {
        if (recap is null)
        {
            return null;
        }

        var away = recap.AwayDays == 1 ? "Last played 1 day ago" : string.Create(CultureInfo.InvariantCulture, $"Last played {recap.AwayDays} days ago");
        return recap.Place is null ? away + "." : $"{away}; you last saved in {recap.Place}.";
    }

    /// <summary>The party eggs of a loaded save (slot and cycles left; the counter sits in the friendship byte for Gen 2 to 4).</summary>
    public static IReadOnlyList<EggStatus> PartyEggs(SaveFile sav)
    {
        var list = new List<EggStatus>();
        var party = sav.PartyData;
        for (var i = 0; i < party.Count; i++)
        {
            if (party[i].Species != 0 && party[i].IsEgg)
            {
                list.Add(new EggStatus(i + 1, party[i].OriginalTrainerFriendship));
            }
        }

        return list;
    }

    /// <summary>"1 egg in the party; it hatches in 1,281 to 1,536 steps." or null when there is no egg.</summary>
    public static string? EggLine(int generation, IReadOnlyList<EggStatus> eggs)
    {
        if (eggs.Count == 0 || !EggHelper.Supports(generation))
        {
            return null;
        }

        var (min, max) = EggHelper.StepRange(generation, eggs.Min(e => e.Cycles));
        var steps = string.Create(CultureInfo.InvariantCulture, $"{min:N0} to {max:N0} steps");
        return eggs.Count == 1
            ? $"1 egg in the party; it hatches in {steps}."
            : $"{eggs.Count} eggs in the party; the nearest hatches in {steps}.";
    }

    /// <summary>"2 berries ripe now." / "Next berry ripe in 5 h." / both, or null when nothing is ripe and nothing ripens within
    /// <see cref="BerryDueMinutes"/>. Times count from the save; a ripe tree left past its reset time no longer counts.</summary>
    public static string? BerryLine(IReadOnlyList<PlantedBerry> berries, TimeSpan sinceSave)
    {
        var elapsed = (int)Math.Max(0, sinceSave.TotalMinutes);
        var ripe = berries.Count(b => b.Ripe ? elapsed <= b.MinutesUntilReset : BerryTimers.MinutesLeft(b, sinceSave) == 0);
        var soon = berries.Where(b => !b.Ripe).Select(b => BerryTimers.MinutesLeft(b, sinceSave)).Where(m => m > 0 && m <= BerryDueMinutes).ToList();
        var ripeText = ripe == 1 ? "1 berry ripe now" : $"{ripe} berries ripe now";
        return (ripe, soon.Count) switch
        {
            (0, 0) => null,
            (_, 0) => ripeText + ".",
            (0, _) => $"Next berry ripe in {BerryTimers.Duration(soon.Min())}.",
            _ => $"{ripeText}; next in {BerryTimers.Duration(soon.Min())}.",
        };
    }

    /// <summary>"Tuesday: Bug-Catching Contest · National Park; +1 more." or null when the game has no event today. A dot, not brackets:
    /// some places already carry their own ("National Park (gate on Route 35 or 36)").</summary>
    public static string? WeekdayLine(WeekdayCard? card)
    {
        if (card is not { Events.Count: > 0 })
        {
            return null;
        }

        var first = card.Events[0];
        var more = card.Events.Count > 1 ? $"; +{card.Events.Count - 1} more" : "";
        return $"{card.Day}: {first.Title} · {first.Where}{more}.";
    }

    private static bool IsBerryGame(LibraryEntry game) => DexPlanner.VersionOf(game) is { } v && BerryGames.Contains(v);

    private static (SaveFile Sav, DateTimeOffset SavedAt)? Load(string romPath, Func<byte[], SaveFile?>? loadSave, Action<string>? log)
    {
        var path = LibrarySavePaths.BatterySavePath(romPath);
        if (!File.Exists(path))
        {
            return null;
        }

        try
        {
            var bytes = File.ReadAllBytes(path);
            var sav = loadSave is not null ? loadSave(bytes) : SaveUtil.TryGetSaveFile(bytes, out var found) ? found : null;
            return sav is null ? null : (sav, new DateTimeOffset(File.GetLastWriteTimeUtc(path), TimeSpan.Zero));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException)
        {
            log?.Invoke("today: save not readable: " + ex.Message);
            return null;
        }
    }
}
