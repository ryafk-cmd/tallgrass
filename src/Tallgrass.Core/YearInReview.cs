using System.Globalization;

namespace Tallgrass.Core;

public enum YearPeriodKind
{
    /// <summary>1 January of this year up to today.</summary>
    Year,

    /// <summary>The last 30 calendar days, today included.</summary>
    Last30Days,
}

/// <summary>One game's hours inside the chosen period.</summary>
public sealed record YearGameLine(string Title, TimeSpan Played);

/// <summary>Which blocks the saved card shows (the four switches on the page).</summary>
public sealed record YearCardOptions(bool Games = true, bool Milestones = true, bool BusiestDay = true, bool Totals = true);

/// <summary>Task V119-8: everything the Year in review card says, as plain numbers, so the window code only draws it and a test can
/// check it without a picture. Built from the journal's sessions and milestone dates only (nothing is read from a save or fetched).
/// Hours count recorded sessions inside the period (a game played before the journal existed adds none).</summary>
public sealed record YearInReviewModel(
    YearPeriodKind Kind,
    string Title,
    string Range,
    DateOnly Start,
    DateOnly End,
    TimeSpan TotalPlayed,
    int Sessions,
    int PlayDays,
    IReadOnlyList<YearGameLine> Games,
    int OtherGames,
    DateOnly? BusiestDay,
    TimeSpan BusiestPlayed,
    int BadgeMilestones,
    int Shinies,
    int NuzlockesFinished,
    int HallOfFame)
{
    public const int MaxGames = 5;

    /// <summary>Nothing recorded in the period: the page shows its empty text and the card cannot be saved.</summary>
    public bool IsEmpty => TotalPlayed <= TimeSpan.Zero && BadgeMilestones + Shinies + NuzlockesFinished + HallOfFame == 0;

    public bool HasMilestones => BadgeMilestones + Shinies + NuzlockesFinished + HallOfFame > 0;
}

public static class YearInReview
{
    public const string EmptyText = "Play a game first; your year starts filling in here.";

    /// <summary>The first and last local day of the period, in <paramref name="now"/>'s offset.</summary>
    public static (DateOnly Start, DateOnly End) Period(YearPeriodKind kind, DateTimeOffset now)
    {
        var today = DateOnly.FromDateTime(now.DateTime);
        return kind == YearPeriodKind.Year ? (new DateOnly(today.Year, 1, 1), today) : (today.AddDays(-29), today);
    }

    public static YearInReviewModel Build(IEnumerable<JournalGameInput> inputs, YearPeriodKind kind, DateTimeOffset now)
    {
        var (start, end) = Period(kind, now);
        var perDayAll = new SortedDictionary<DateOnly, TimeSpan>();
        var perGame = new List<YearGameLine>();
        var sessions = 0;
        int badges = 0, shinies = 0, nuzlockes = 0, hall = 0;
        foreach (var input in inputs)
        {
            var gameDays = new SortedDictionary<DateOnly, TimeSpan>();
            foreach (var s in input.Journal?.Sessions ?? [])
            {
                if (s.StartTime is not { } from || s.EndTime is not { } to)
                {
                    continue;
                }

                JournalView.AddPerDay(gameDays, from.ToOffset(now.Offset), to.ToOffset(now.Offset));
                if (InPeriod(DateOnly.FromDateTime(from.ToOffset(now.Offset).DateTime), start, end))
                {
                    sessions++;
                }
            }

            var played = TimeSpan.Zero;
            foreach (var (day, length) in gameDays.Where(kv => InPeriod(kv.Key, start, end)))
            {
                played += length;
                perDayAll[day] = perDayAll.GetValueOrDefault(day) + length;
            }

            if (played > TimeSpan.Zero)
            {
                perGame.Add(new YearGameLine(input.Title, played));
            }

            foreach (var row in input.Milestones is null ? [] : MilestoneView.Rows(input.Milestones))
            {
                if (row.Date is not { } at || at <= DateTimeOffset.MinValue
                    || !InPeriod(DateOnly.FromDateTime(at.ToOffset(now.Offset).DateTime), start, end))
                {
                    continue;
                }

                switch (row.Id)
                {
                    case MilestoneIds.FirstBadge or MilestoneIds.AllBadges:
                        badges++;
                        break;
                    case MilestoneIds.FirstShiny:
                        shinies++;
                        break;
                    case MilestoneIds.NuzlockeSurvived:
                        nuzlockes++;
                        break;
                    case MilestoneIds.EliteFour:
                        hall++;
                        break;
                }
            }
        }

        var ordered = perGame.OrderByDescending(g => g.Played).ThenBy(g => g.Title, StringComparer.OrdinalIgnoreCase).ToList();
        var busiest = perDayAll.Where(kv => kv.Value > TimeSpan.Zero).OrderByDescending(kv => kv.Value).ThenBy(kv => kv.Key).Cast<KeyValuePair<DateOnly, TimeSpan>?>().FirstOrDefault();
        var title = kind == YearPeriodKind.Year
            ? string.Create(CultureInfo.InvariantCulture, $"Your {end.Year} in Tallgrass")
            : "Your last 30 days in Tallgrass";
        return new YearInReviewModel(
            kind, title, Range(start, end), start, end,
            TotalPlayed: ordered.Aggregate(TimeSpan.Zero, (sum, g) => sum + g.Played),
            Sessions: sessions,
            PlayDays: perDayAll.Count(kv => kv.Value > TimeSpan.Zero),
            Games: [.. ordered.Take(YearInReviewModel.MaxGames)],
            OtherGames: Math.Max(0, ordered.Count - YearInReviewModel.MaxGames),
            BusiestDay: busiest?.Key,
            BusiestPlayed: busiest?.Value ?? TimeSpan.Zero,
            BadgeMilestones: badges, Shinies: shinies, NuzlockesFinished: nuzlockes, HallOfFame: hall);
    }

    /// <summary>The same model for the whole library (loads every save once; call when the page opens, never per frame).</summary>
    public static YearInReviewModel Load(string libraryRoot, YearPeriodKind kind, DateTimeOffset? now = null, Action<string>? log = null) =>
        Build(JournalService.LoadInputs(libraryRoot, log), kind, now ?? DateTimeOffset.Now);

    /// <summary>"Year in review - 2026-10-09 - Your 2026 in Tallgrass.png" would be long; the file is "Tallgrass year 2026-10-09.png"
    /// or "Tallgrass last 30 days 2026-10-09.png".</summary>
    public static string FileName(YearPeriodKind kind, DateTimeOffset now) =>
        $"Tallgrass {(kind == YearPeriodKind.Year ? "year" : "last 30 days")} {now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}.png";

    public static string Hours(TimeSpan t) => JournalPage.Duration(t);

    public static string DayText(DateOnly day) => day.ToString("d MMM yyyy", CultureInfo.InvariantCulture);

    /// <summary>"1 Jan - 9 Oct 2026".</summary>
    private static string Range(DateOnly start, DateOnly end) =>
        string.Create(CultureInfo.InvariantCulture, $"{start:d MMM} - {end:d MMM yyyy}");

    private static bool InPeriod(DateOnly day, DateOnly start, DateOnly end) => day >= start && day <= end;
}
