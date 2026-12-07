using System.Globalization;

namespace Tallgrass.Core;

/// <summary>Task V132-2: one local badge on the Journal page. <see cref="Detail"/> is when and where it was earned, or how close the
/// best game is; <see cref="Fraction"/> (0 to 1) fills the thin bar of a locked, countable badge.</summary>
public sealed record LocalBadge(string Id, string Group, string Title, string Meaning, bool Earned, string Detail, double Fraction);

/// <summary>Task V132-2: badges with no account and no new tracking. Every rule reads what the Journal already holds (stored
/// milestones, the newest save's Pokedex count, hours played), so a badge can never be earned by anything Tallgrass did not already
/// record, and a badge once earned stays earned because the milestone store never takes an unlock back.</summary>
public static class LocalBadges
{
    public const string GroupJourney = "Journey";
    public const string GroupCollection = "Collection";
    public const string GroupPlay = "Play";

    /// <summary>Pokedex sizes that earn a badge, by the best Pokedex count among the saves.</summary>
    public static readonly int[] DexSteps = [50, 100, 150];

    /// <summary>Total hours across every game that earn a badge.</summary>
    public static readonly int[] HourSteps = [10, 50, 100];

    /// <summary>How many different games must reach the Hall of Fame for "Three champions".</summary>
    public const int ChampionGames = 3;

    public static IReadOnlyList<LocalBadge> Evaluate(IReadOnlyList<JournalGameInput> inputs, JournalReadModel model, TimeSpan offset)
    {
        var list = new List<LocalBadge>
        {
            FromMilestone(inputs, offset, MilestoneIds.FirstBadge, GroupJourney, "First badge", "Win a gym badge in any game."),
            FromMilestone(inputs, offset, MilestoneIds.AllBadges, GroupJourney, "Eight badges", "Win all eight gym badges of one game's main region."),
            FromMilestone(inputs, offset, MilestoneIds.EliteFour, GroupJourney, "Hall of Fame", "Beat the Elite Four and enter the Hall of Fame."),
            Champions(inputs),
            FromMilestone(inputs, offset, MilestoneIds.FirstShiny, GroupCollection, "First shiny", "Own a shiny Pokémon."),
            FromMilestone(inputs, offset, MilestoneIds.FullParty, GroupCollection, "Full party", "Have six Pokémon in the party."),
        };

        var bestDex = inputs.Select(i => i.Save?.DexCaught ?? 0).DefaultIfEmpty(0).Max();
        foreach (var step in DexSteps)
        {
            list.Add(Counted("dex-" + step.ToString(CultureInfo.InvariantCulture), GroupCollection, $"Pokédex {step}",
                $"Catch {step} Pokémon in one game's Pokédex.", bestDex, step,
                bestDex >= step ? $"Best game: {bestDex} caught" : bestDex == 0 ? "No Pokédex read from a save yet" : $"Best game: {bestDex} of {step}"));
        }

        list.Add(FromMilestone(inputs, offset, MilestoneIds.NuzlockeSurvived, GroupPlay, "Nuzlocke survived", "Enter the Hall of Fame on a Nuzlocke run with no whiteout."));
        var hours = model.TotalPlayed.TotalHours;
        foreach (var step in HourSteps)
        {
            list.Add(Counted("hours-" + step.ToString(CultureInfo.InvariantCulture), GroupPlay, $"{step} hours",
                $"Play {step} hours across all your games.", hours, step,
                hours >= step ? $"{JournalPage.Duration(model.TotalPlayed)} so far" : $"{JournalPage.Duration(model.TotalPlayed)} of {step}"));
        }

        return list;
    }

    /// <summary>"3 of 12 earned" for the section heading.</summary>
    public static string Summary(IReadOnlyList<LocalBadge> badges) =>
        string.Create(CultureInfo.InvariantCulture, $"{badges.Count(b => b.Earned)} of {badges.Count} earned");

    private static LocalBadge FromMilestone(IReadOnlyList<JournalGameInput> inputs, TimeSpan offset, string id, string group, string title, string meaning)
    {
        (DateTimeOffset? At, string Game)? first = null;
        foreach (var input in inputs)
        {
            if (input.Milestones?.Unlocked.FirstOrDefault(u => u.Id == id) is not { } unlock)
            {
                continue;
            }

            DateTimeOffset? at = DateTimeOffset.TryParse(unlock.UnlockedAt, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var parsed) ? parsed : null;
            if (first is null || (at is { } a && (first.Value.At is not { } f || a < f)))
            {
                first = (at, input.Title);
            }
        }

        if (first is null)
        {
            return new LocalBadge(id, group, title, meaning, false, "Not yet", 0);
        }

        var when = first.Value.At is { } t ? t.ToOffset(offset).ToString("d MMM yyyy", CultureInfo.InvariantCulture) + " · " : "";
        return new LocalBadge(id, group, title, meaning, true, when + first.Value.Game, 1);
    }

    private static LocalBadge Champions(IReadOnlyList<JournalGameInput> inputs)
    {
        var games = inputs.Count(i => i.Milestones?.Unlocked.Any(u => u.Id == MilestoneIds.EliteFour) == true);
        var detail = games >= ChampionGames
            ? string.Create(CultureInfo.InvariantCulture, $"{games} games")
            : string.Create(CultureInfo.InvariantCulture, $"{games} of {ChampionGames} games");
        return new LocalBadge("champions", GroupJourney, "Three champions", $"Enter the Hall of Fame in {ChampionGames} different games.",
            games >= ChampionGames, detail, Math.Min(1, games / (double)ChampionGames));
    }

    private static LocalBadge Counted(string id, string group, string title, string meaning, double value, double target, string detail) =>
        new(id, group, title, meaning, value >= target, detail, Math.Clamp(value / target, 0, 1));
}
