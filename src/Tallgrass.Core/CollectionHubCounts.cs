using System.Globalization;

namespace Tallgrass.Core;

/// <summary>Task V115-13a: the one-line count under each Collection hub card ("3 Pokemon kept", "12 h played"). Pure text rules, so the hub
/// shows the same words in every state; a null line means the card shows its description only (nothing true to say yet).</summary>
public static class CollectionHubCounts
{
    public static string VaultLine(int kept) =>
        kept <= 0 ? "Empty: deposit your first Pokémon" : $"{kept.ToString(CultureInfo.InvariantCulture)} Pokémon kept";

    public static string TeamsLine(int teams) =>
        teams <= 0 ? "No teams saved yet" : $"{teams.ToString(CultureInfo.InvariantCulture)} {(teams == 1 ? "team" : "teams")} saved";

    public static string? JournalLine(TimeSpan played, int sessions)
    {
        if (played <= TimeSpan.Zero && sessions <= 0)
        {
            return null;
        }

        var hours = (int)Math.Floor(played.TotalHours);
        var time = hours >= 1 ? $"{hours.ToString(CultureInfo.InvariantCulture)} h" : $"{Math.Max(1, (int)played.TotalMinutes).ToString(CultureInfo.InvariantCulture)} min";
        if (sessions <= 0)
        {
            return $"{time} played, sessions not recorded yet";
        }

        return $"{time} played in {sessions.ToString(CultureInfo.InvariantCulture)} {(sessions == 1 ? "session" : "sessions")}";
    }

    public static string? LivingDexLine(int species) =>
        species <= 0 ? null : $"{species.ToString(CultureInfo.InvariantCulture)} species caught";

    /// <summary>LF2-6: the small Living Dex status on Home ("142 / 649 owned"); null until the dex has been read or when nothing is counted yet.</summary>
    public static string? OwnedLine(int owned, int total) =>
        total <= 0 || owned < 0 ? null : $"{owned.ToString(CultureInfo.InvariantCulture)} / {total.ToString(CultureInfo.InvariantCulture)} owned";

    public static string? TrainerCardLine(int games) =>
        games <= 0 ? null : $"{games.ToString(CultureInfo.InvariantCulture)} {(games == 1 ? "game" : "games")} with a save";

    /// <summary>Distinct species held anywhere or flagged caught by any save.</summary>
    public static int DistinctSpecies(LivingDexInput input)
    {
        var all = new HashSet<int>();
        foreach (var held in input.Holdings)
        {
            all.Add(held.Species);
        }

        foreach (var caught in input.Caught)
        {
            all.UnionWith(caught.Species);
        }

        return all.Count;
    }
}
