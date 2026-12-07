using System.Globalization;

namespace Tallgrass.Core;

/// <summary>One Pokemon on the team picture: the name shown (nickname, or the species when it has none), species, level, its types
/// and up to four move names. SpeciesId 0 means no sprite is looked up.</summary>
public sealed record TeamPictureMember(int SpeciesId, string Name, string Species, int Level, bool Shiny, IReadOnlyList<string> Types, IReadOnlyList<string> Moves)
{
    /// <summary>"Pikachu · Lv 25", or the species alone when the level is unknown.</summary>
    public string SpeciesLine => Level > 0 ? $"{Species} · Lv {Level}" : Species;

    /// <summary>True when the name repeats the species (no nickname; Gen 1-2 store "PIKACHU"), so the picture shows it once.</summary>
    public bool NameIsSpecies => string.Equals(Name, Species, StringComparison.OrdinalIgnoreCase);
}

/// <summary>What the team picture draws: a title (the team's name or the game), a line under it and up to six members.</summary>
public sealed record TeamPictureModel(string Title, string Subtitle, IReadOnlyList<TeamPictureMember> Members, DateTimeOffset Made)
{
    public string Footer => "Made with Tallgrass · " + Made.ToString("d MMM yyyy", CultureInfo.InvariantCulture);
}

/// <summary>Task V150-4: the Team builder's team or a game's party as a picture the player saves on this PC (the App draws it with
/// TeamCardRenderer). Reads only; nothing is uploaded and no save is changed.</summary>
public static class TeamPicture
{
    public const int Max = 6;

    public const string DefaultTeamTitle = "My team";

    public static TeamPictureMember From(PartyMember mon) =>
        new(mon.SpeciesId, mon.Nickname.Length == 0 ? mon.Species : mon.Nickname, mon.Species, mon.Level, mon.Shiny, mon.Types, [.. mon.Moves.Select(m => m.Name)]);

    /// <summary>A game's party from its newest save (see <see cref="GameParty.FromGame"/>).</summary>
    public static TeamPictureModel ForGame(string gameTitle, IReadOnlyList<PartyMember> party, DateTimeOffset now) =>
        new(gameTitle, "Party in the newest save", [.. party.Take(Max).Select(From)], now);

    /// <summary>The Team builder's team. Each member is read again through PKHeX for its moves and nickname; one whose file is gone
    /// keeps its species, level and shiny flag from the pool and shows no moves.</summary>
    public static TeamPictureModel ForTeam(string libraryRoot, string? teamName, IReadOnlyList<TeamPoolMon> team, DateTimeOffset now)
    {
        var members = new List<TeamPictureMember>();
        foreach (var mon in team.Take(Max))
        {
            members.Add(TeamPool.Pokemon(libraryRoot, mon) is { } pk
                ? From(GameParty.From(pk))
                : new TeamPictureMember(mon.Species, mon.Name, mon.Name, mon.Holding.Level, mon.Holding.Shiny, [], []));
        }

        var title = string.IsNullOrWhiteSpace(teamName) ? DefaultTeamTitle : teamName.Trim();
        return new TeamPictureModel(title, Sources(team.Take(Max).Select(m => m.Holding.Where)), members, now);
    }

    /// <summary>"From Pokémon Emerald and the Vault": the games the members come from, the first three by name.</summary>
    internal static string Sources(IEnumerable<string> where)
    {
        var names = where.Where(w => w.Length > 0).Select(w => w == "Vault" ? "the Vault" : w).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (names.Count == 0)
        {
            return "From your saves and the Vault";
        }

        var shown = names.Take(3).ToList();
        var more = names.Count - shown.Count;
        var list = more > 0 ? string.Join(", ", shown) + $" and {more} more"
            : shown.Count == 1 ? shown[0]
            : string.Join(", ", shown[..^1]) + " and " + shown[^1];
        return "From " + list;
    }

    /// <summary>"Team - Rain team - 2026-10-17.png": no characters Windows refuses in a file name.</summary>
    public static string FileName(string title, DateTimeOffset now)
    {
        var clean = new string([.. title.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? ' ' : c)]);
        clean = string.Join(' ', clean.Split(' ', StringSplitOptions.RemoveEmptyEntries));
        return $"Team - {(clean.Length == 0 ? "team" : clean)} - {now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}.png";
    }
}
