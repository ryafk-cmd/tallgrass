using System.Globalization;
using System.Text;
using PKHeX.Core;

namespace Tallgrass.Core;

/// <summary>One place a species lives in one game: the map's name, grass/water/rock/old/good/super, the level range, the chance among
/// encounters of that kind, and (Gen 2 only) the time of day, null when it is there all day.</summary>
public sealed record SpeciesSpot(string Map, string Kind, int MinLevel, int MaxLevel, double Percent, string? Time);

/// <summary>Every wild spot of the species in one game of the library (never empty).</summary>
public sealed record SpeciesFinderGame(string Title, IReadOnlyList<SpeciesSpot> Spots);

/// <summary>
/// The answer for one species. <see cref="Games"/> lists the library games where it is wild. When none has it, <see cref="Ancestor"/> is the
/// first Pokemon it evolves from that is wild in one of them (0 when none) and <see cref="Games"/> are that one's spots. <see cref="HeldIn"/> is where
/// the player already holds it (the Living Dex row's own list); <see cref="NoTable"/> counts library games with no wild table (Gen 4 and 5).
/// </summary>
public sealed record SpeciesFinderResult(int Species, string Name, IReadOnlyList<SpeciesFinderGame> Games, int Ancestor, string AncestorName,
    IReadOnlyList<string> HeldIn, int NoTable);

/// <summary>
/// Task V141-3: "Where do I find it?" A reverse index over the route helper's seven wild tables (<see cref="RouteHelper"/>): for one species,
/// every map of every library game where it is wild. A slot only the sibling version has (Red/Blue, Gold/Silver, Ruby/Sapphire,
/// FireRed/LeafGreen) is left out. Pure and offline: no save is opened and nothing is written.
/// </summary>
public static class SpeciesFinder
{
    /// <summary>The last species the finder knows (Gen 5, the Living Dex's National range).</summary>
    public const int LastSpecies = 649;

    private static readonly Dictionary<GameVersion, (string Id, string? Tag)> Tables = new()
    {
        [GameVersion.RD] = ("pokered", "Red"), [GameVersion.GN] = ("pokered", "Blue"), [GameVersion.BU] = ("pokered", "Blue"), [GameVersion.RB] = ("pokered", null),
        [GameVersion.YW] = ("pokeyellow", null),
        [GameVersion.GD] = ("pokegold", "Gold"), [GameVersion.SI] = ("pokegold", "Silver"), [GameVersion.GS] = ("pokegold", null),
        [GameVersion.C] = ("pokecrystal", null),
        [GameVersion.R] = ("pokeruby", "Ruby"), [GameVersion.S] = ("pokeruby", "Sapphire"), [GameVersion.RS] = ("pokeruby", null),
        [GameVersion.E] = ("pokeemerald", null),
        [GameVersion.FR] = ("pokefirered", "FireRed"), [GameVersion.LG] = ("pokefirered", "LeafGreen"), [GameVersion.FRLG] = ("pokefirered", null),
    };

    private static readonly string[] KindOrder = ["grass", "water", "rock", "old", "good", "super"];

    private static readonly Lazy<string[]> Names = new(() => GameInfo.GetStrings("en").specieslist);

    private static readonly Lazy<Dictionary<int, int>> PreEvolution = new(() =>
    {
        var tree = EvolutionTree.GetEvolutionTree(EntityContext.Gen3);
        var map = new Dictionary<int, int>();
        for (var from = 1; from <= 386; from++)
        {
            foreach (var m in tree.Forward.GetForward((ushort)from, 0).Span)
            {
                if (m.Species is > 0 and <= 386)
                {
                    map.TryAdd(m.Species, from);
                }
            }
        }

        return map;
    });

    /// <summary>Whether a library game has a wild table.</summary>
    public static bool HasTable(GameVersion version) => Tables.TryGetValue(version, out var t) && RouteHelper.Has(t.Id);

    /// <summary>The species' English name ("Pikachu"), or "" for a number out of range.</summary>
    public static string NameOf(int species) => species is >= 1 and <= LastSpecies ? Names.Value[species] : "";

    /// <summary>The species a typed text names: "pikachu", "25", "#025", "Mr. Mime", "nidoran f". 0 when none.</summary>
    public static int Resolve(string? text)
    {
        var t = (text ?? "").Trim().TrimStart('#');
        if (int.TryParse(t, NumberStyles.None, CultureInfo.InvariantCulture, out var n))
        {
            return n is >= 1 and <= LastSpecies ? n : 0;
        }

        var key = Letters(t);
        if (key.Length == 0)
        {
            return 0;
        }

        var number = RouteHelper.SpeciesNumber(key);
        return number is >= 1 and <= LastSpecies ? number : 0;
    }

    /// <summary>Up to <paramref name="max"/> species whose name starts with the typed letters (case, spaces and symbols ignored), in dex order.</summary>
    public static IReadOnlyList<int> Suggest(string? text, int max = 8)
    {
        var key = Letters(text ?? "");
        if (key.Length == 0 || max <= 0)
        {
            return [];
        }

        var list = new List<int>();
        for (var i = 1; i <= LastSpecies && list.Count < max; i++)
        {
            if (Letters(Names.Value[i]).StartsWith(key, StringComparison.Ordinal))
            {
                list.Add(i);
            }
        }

        return list;
    }

    /// <summary>Where <paramref name="species"/> is wild in <paramref name="games"/> (the Dex planner's library games). <paramref name="heldIn"/> is
    /// passed through as the "you have it in" list.</summary>
    public static SpeciesFinderResult Find(int species, IReadOnlyList<DexPlannerGame> games, IReadOnlyList<string>? heldIn = null)
    {
        var name = NameOf(species);
        var noTable = games.Count(g => !HasTable(g.Version));
        var found = Spots(species, games);
        var ancestor = 0;
        for (var pre = species; found.Count == 0 && PreEvolution.Value.TryGetValue(pre, out var from); pre = from)
        {
            found = Spots(from, games);
            if (found.Count > 0)
            {
                ancestor = from;
            }
        }

        return new SpeciesFinderResult(species, name, found, ancestor, ancestor == 0 ? "" : NameOf(ancestor), heldIn ?? [], noTable);
    }

    /// <summary>Every wild slot of one game (sibling-version slots left out), each with its map's name; empty for a game with no table.
    /// V147-2: the EV planner looks for the species that give a stat here.</summary>
    public static IReadOnlyList<(int Species, SpeciesSpot Spot)> Wild(GameVersion version)
    {
        var all = new List<(int, SpeciesSpot)>();
        if (!Tables.TryGetValue(version, out var table) || !RouteHelper.Has(table.Id))
        {
            return all;
        }

        foreach (var key in RouteHelper.AreaKeys(table.Id))
        {
            var map = MapNames.For(table.Id, key) ?? MapNames.IdText(key);
            foreach (var e in RouteHelperPanelModel.Merge(RouteHelper.For(table.Id, key)!.Encounters))
            {
                if (e.Species is >= 1 and <= LastSpecies && (e.Version is null || table.Tag is null || e.Version == table.Tag))
                {
                    all.Add((e.Species, new SpeciesSpot(map, e.Kind, e.MinLevel, e.MaxLevel, e.Percent, e.Time)));
                }
            }
        }

        return all;
    }

    private static List<SpeciesFinderGame> Spots(int species, IReadOnlyList<DexPlannerGame> games)
    {
        var result = new List<SpeciesFinderGame>();
        if (species is < 1 or > LastSpecies)
        {
            return result;
        }

        foreach (var game in games)
        {
            if (!Tables.TryGetValue(game.Version, out var table) || !RouteHelper.Has(table.Id))
            {
                continue;
            }

            var spots = new List<SpeciesSpot>();
            foreach (var key in RouteHelper.AreaKeys(table.Id))
            {
                var area = RouteHelper.For(table.Id, key)!;
                var map = MapNames.For(table.Id, key) ?? MapNames.IdText(key);
                foreach (var e in RouteHelperPanelModel.Merge(area.Encounters))
                {
                    if (e.Species == species && (e.Version is null || table.Tag is null || e.Version == table.Tag))
                    {
                        spots.Add(new SpeciesSpot(map, e.Kind, e.MinLevel, e.MaxLevel, e.Percent, e.Time));
                    }
                }
            }

            if (spots.Count == 0)
            {
                continue;
            }

            // Floors and parts of one place share a name ("Mt. Moon"): one row per place, kind and time, the widest levels and the best chance.
            var rows = spots
                .GroupBy(s => (s.Map, s.Kind, s.Time))
                .Select(g => new SpeciesSpot(g.Key.Map, g.Key.Kind, g.Min(s => s.MinLevel), g.Max(s => s.MaxLevel), g.Max(s => s.Percent), g.Key.Time))
                // Gen 2 splits a place by time of day: the same levels and chance at several times is one row ("morning, day"), at all three no time.
                .GroupBy(s => (s.Map, s.Kind, s.MinLevel, s.MaxLevel, s.Percent))
                .Select(g => g.Skip(1).Any() ? g.First() with { Time = Times(g.Select(s => s.Time)) } : g.First())
                .OrderByDescending(s => s.Percent)
                .ThenBy(s => s.MinLevel)
                .ThenBy(s => Math.Max(0, Array.IndexOf(KindOrder, s.Kind)))
                .ThenBy(s => s.Map, StringComparer.Ordinal)
                .ToList();
            result.Add(new SpeciesFinderGame(game.Title, rows));
        }

        return result;
    }

    /// <summary>One spot as a line: "Viridian Forest - walking, L3-5, 15%" (", morning" for a Gen 2 time). The tables call cave floors
    /// "grass" too, so a land slot reads "walking".</summary>
    public static string Line(SpeciesSpot s)
    {
        var (how, levels, percent) = Parts(s);
        return $"{s.Map} - {how}, {levels}, {percent}" + (s.Time is null ? "" : ", " + s.Time);
    }

    /// <summary>The words of one spot for a table row: ("walking", "L3-5", "15%"); the Find page shows them in columns.</summary>
    public static (string How, string Levels, string Chance) Parts(SpeciesSpot s)
    {
        var kind = s.Kind switch { "grass" => "walking", "water" => "surfing", "rock" => "rock smash", "old" => "old rod", "good" => "good rod", "super" => "super rod", _ => s.Kind };
        var levels = s.MinLevel == s.MaxLevel ? $"L{s.MinLevel}" : $"L{s.MinLevel}-{s.MaxLevel}";
        var percent = s.Percent < 0.5 ? "<1%" : $"{Math.Round(s.Percent, MidpointRounding.AwayFromZero).ToString(CultureInfo.InvariantCulture)}%";
        return (kind, levels, percent);
    }

    private static readonly string[] TimeOrder = ["morning", "day", "night"];

    private static string? Times(IEnumerable<string?> times)
    {
        var list = times.ToList();
        if (list.Any(t => t is null) || TimeOrder.All(list.Contains))
        {
            return null;
        }

        return string.Join(", ", list.Distinct().OrderBy(t => Array.IndexOf(TimeOrder, t)));
    }

    private static string Letters(string text)
    {
        var sb = new StringBuilder(text.Length);
        foreach (var c in text)
        {
            if (char.IsAsciiLetter(c))
            {
                sb.Append(char.ToUpperInvariant(c));
            }
        }

        return sb.ToString();
    }
}
