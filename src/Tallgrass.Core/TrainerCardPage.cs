using System.Globalization;

namespace Tallgrass.Core;

/// <summary>One game's page text: the card lines, then the Hall of Fame wall lines. <see cref="Empty"/> is set instead when the game has no readable save.</summary>
public sealed record TrainerCardPageModel(string GameTitle, IReadOnlyList<string> CardLines, IReadOnlyList<string> WallLines, string? Empty);

/// <summary>Task V111-3: the words of the Trainer card and Hall of Fame page, built from a <see cref="GameTrainerCard"/> so the page (and
/// its tests) never format a number or pick a status wording themselves. Nothing here reads or writes a save.</summary>
public static class TrainerCardPage
{
    public const string NoReader = "no Hall of Fame reader for this game yet";
    public const string ClearedNoTeam = "cleared, team not stored";

    /// <summary>The picker label of a game: its title, with a note when there is no card to show.</summary>
    public static string GameLabel(GameTrainerCard game) => game.Card is null ? game.Entry.Title + " (no save yet)" : game.Entry.Title;

    /// <summary>The page text of one game. <paramref name="firstSeen"/> is <see cref="TrainerCardReader.FirstSeenDate"/> for that game;
    /// it is only used where the save itself holds no date for a Hall of Fame team.</summary>
    public static TrainerCardPageModel Build(GameTrainerCard game, DateTimeOffset? firstSeen)
    {
        if (game.Card is not { } card)
        {
            return new TrainerCardPageModel(game.Entry.Title, [], [],
                "There is no readable save for this game yet. Play it once and save in the game, then come back.");
        }

        return new TrainerCardPageModel(game.Entry.Title, CardLines(card), WallLines(card.HallOfFame, firstSeen), null);
    }

    public static IReadOnlyList<string> CardLines(TrainerCard card)
    {
        var lines = new List<string>
        {
            "Trainer: " + (string.IsNullOrWhiteSpace(card.TrainerName) ? "(no name yet)" : card.TrainerName),
            "Trainer ID: " + card.TrainerId.ToString(CultureInfo.InvariantCulture)
                + (card.SecretId is { } sid ? "   Secret ID: " + sid.ToString(CultureInfo.InvariantCulture) : ""),
            "Money: " + card.Money.ToString("N0", CultureInfo.InvariantCulture),
            "Play time: " + (int)card.PlayTime.TotalHours + " h " + card.PlayTime.Minutes.ToString("D2", CultureInfo.InvariantCulture) + " min",
        };
        if (card.BadgeCount is { } badges && card.BadgeMax is { } max)
        {
            lines.Add($"Badges: {badges} of {max}");
        }

        lines.Add($"Pokédex: {card.DexCaught} caught, {card.DexSeen} seen");
        if (!card.ChecksumValid)
        {
            lines.Add("Warning: this save's checksum does not match, so the game itself may refuse it.");
        }

        return lines;
    }

    public static IReadOnlyList<string> WallLines(HallOfFameInfo info, DateTimeOffset? firstSeen)
    {
        if (info.Entered is null)
        {
            return ["Hall of Fame: " + NoReader];
        }

        if (info.Entered == false)
        {
            return ["Hall of Fame: not entered yet"];
        }

        if (!info.TeamsReadable || info.Teams.Count == 0)
        {
            return ["Hall of Fame: " + ClearedNoTeam];
        }

        var lines = new List<string> { $"Hall of Fame: {info.Teams.Count} {(info.Teams.Count == 1 ? "entry" : "entries")}, newest first" };
        if (info.Teams.Any(t => t.Date is null))
        {
            lines.Add(firstSeen is { } seen
                ? "Date: first seen by Tallgrass on " + seen.ToLocalTime().ToString("d MMM yyyy", CultureInfo.InvariantCulture) + " (the save stores no date)"
                : "Date: not stored in this save, and Tallgrass has not seen it yet");
        }

        var names = PKHeX.Core.GameInfo.GetStrings("en").specieslist;
        foreach (var team in info.Teams.OrderByDescending(t => t.Number))
        {
            var date = team.Date is { } d ? " - " + d.ToString("d MMM yyyy", CultureInfo.InvariantCulture) : "";
            lines.Add($"Entry {team.Number}{date}: " + string.Join(", ", team.Mons.Select(m => MonText(m, names))));
        }

        return lines;
    }

    private static string MonText(HallOfFameMon mon, string[] names)
    {
        var species = mon.Species < names.Length ? names[mon.Species] : "#" + mon.Species;
        var nick = !string.IsNullOrWhiteSpace(mon.Nickname) && !string.Equals(mon.Nickname, species, StringComparison.OrdinalIgnoreCase)
            ? $"{mon.Nickname} ({species})"
            : species;
        return $"{nick} Lv{mon.Level}" + (mon.Shiny ? " (shiny)" : "");
    }
}
