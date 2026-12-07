using PKHeX.Core;

namespace Tallgrass.Core;

/// <summary>The six stats in the order the games list them.</summary>
public enum EvStat
{
    Hp,
    Attack,
    Defense,
    SpAttack,
    SpDefense,
    Speed,
}

/// <summary>Six EV numbers: a Pokemon's own EVs, or what beating one species gives.</summary>
public sealed record EvSet(int Hp, int Attack, int Defense, int SpAttack, int SpDefense, int Speed)
{
    public int this[EvStat stat] => stat switch
    {
        EvStat.Hp => Hp,
        EvStat.Attack => Attack,
        EvStat.Defense => Defense,
        EvStat.SpAttack => SpAttack,
        EvStat.SpDefense => SpDefense,
        _ => Speed,
    };

    public int Total => Hp + Attack + Defense + SpAttack + SpDefense + Speed;

    /// <summary>"2 Attack, 1 Speed", or "nothing".</summary>
    public string Text
    {
        get
        {
            var parts = EvPlanner.Stats.Where(s => this[s] > 0).Select(s => $"{this[s]} {EvPlanner.Name(s)}").ToList();
            return parts.Count == 0 ? "nothing" : string.Join(", ", parts);
        }
    }
}

/// <summary>One Gen 3 to 7 Pokemon's EVs and the game it is trained in (<see cref="Version"/> is null when that is not known).</summary>
public sealed record EvMon(TeamPoolMon Mon, int Generation, int Level, GameVersion? Version, EvSet Evs)
{
    /// <summary>EVs still free before the 510 total.</summary>
    public int LeftTotal => Math.Max(0, EvPlanner.MaxTotal - Evs.Total);

    /// <summary>EVs this stat can still take: up to 252, never past the free total.</summary>
    public int Left(EvStat stat) => Math.Max(0, Math.Min(EvPlanner.MaxStat - Evs[stat], LeftTotal));

    public bool Full => LeftTotal == 0;
}

/// <summary>The planner's Pokemon (Gen 3 to 7, eggs left out). <see cref="StatExp"/> counts Gen 1 and 2 Pokemon (stat experience, not
/// EVs); <see cref="Skipped"/> counts files that could not be read.</summary>
public sealed record EvPool(IReadOnlyList<EvMon> Mons, int StatExp, int Skipped);

/// <summary>One wild species that gives the stat, at its best spot in the game.</summary>
public sealed record EvSpot(int Species, string Name, int Yield, SpeciesSpot Spot);

/// <summary>Where to train one stat. With a wild table (<see cref="HasTable"/>, Gen 3 games) <see cref="Spots"/> lists the wild species that
/// give it, most EVs first, then the most common. Without one, <see cref="Examples"/> names first-stage species of the game's own generation
/// that give it.</summary>
public sealed record EvPlaces(EvStat Stat, bool HasTable, IReadOnlyList<EvSpot> Spots, IReadOnlyList<(int Species, string Name, int Yield)> Examples);

/// <summary>
/// Task V147-2: the EV planner. Reads each Gen 3 to 7 Pokemon's EVs from the saves and the Vault, says what is left to 510 in all and
/// 252 per stat, and which wild Pokemon give a missing stat. EV yields come from PKHeX's personal tables for the Pokemon's own generation
/// (Gen 3 Emerald, Gen 4 HeartGold/SoulSilver, Gen 5 Black 2/White 2, Gen 6 Omega Ruby/Alpha Sapphire, Gen 7 Ultra Sun/Ultra Moon); wild spots
/// from the route helper's tables (<see cref="SpeciesFinder.Wild"/>). Read only.
/// </summary>
public static class EvPlanner
{
    public const int MaxTotal = 510;

    /// <summary>The most a stat usefully takes (Gen 3 to 5 store up to 255, but every 4 EVs make one stat point).</summary>
    public const int MaxStat = 252;

    public const int FirstGeneration = 3;

    public const int LastGeneration = 7;

    public static readonly IReadOnlyList<EvStat> Stats = [EvStat.Hp, EvStat.Attack, EvStat.Defense, EvStat.SpAttack, EvStat.SpDefense, EvStat.Speed];

    public static string Name(EvStat stat) => stat switch
    {
        EvStat.Hp => "HP",
        EvStat.Attack => "Attack",
        EvStat.Defense => "Defense",
        EvStat.SpAttack => "Sp. Atk",
        EvStat.SpDefense => "Sp. Def",
        _ => "Speed",
    };

    private static IPersonalTable? Table(int generation) => generation switch
    {
        3 => PersonalTable.E,
        4 => PersonalTable.HGSS,
        5 => PersonalTable.B2W2,
        6 => PersonalTable.AO,
        7 => PersonalTable.USUM,
        _ => null,
    };

    /// <summary>What beating <paramref name="species"/> gives in <paramref name="generation"/> (3 to 7), or null outside that range or the
    /// generation's species.</summary>
    public static EvSet? Yield(int generation, int species, byte form = 0)
    {
        if (Table(generation) is not { } table || species < 1 || species > table.MaxSpeciesID)
        {
            return null;
        }

        return table.GetFormEntry((ushort)species, form) is IEffortValueYield y
            ? new EvSet(y.EV_HP, y.EV_ATK, y.EV_DEF, y.EV_SPA, y.EV_SPD, y.EV_SPE)
            : null;
    }

    /// <summary>Reads each Pokemon through <paramref name="read"/> (<see cref="TeamPool.Pokemon"/> in the app); <paramref name="game"/> names the
    /// game it is trained in (the app: the save's game, or the Vault file's own game). Listed by name, then place.</summary>
    public static EvPool Load(IEnumerable<TeamPoolMon> pool, Func<TeamPoolMon, PKM?> read, Func<TeamPoolMon, PKM, GameVersion?> game)
    {
        var mons = new List<EvMon>();
        var statExp = 0;
        var skipped = 0;
        foreach (var mon in pool.Where(m => m.Species > 0))
        {
            var pk = read(mon);
            if (pk is null || pk.Species == 0 || pk.Format is < PokemonReference.FirstGeneration or > PokemonReference.LastGeneration)
            {
                skipped++;
                continue;
            }

            if (pk.IsEgg)
            {
                continue;
            }

            if (pk.Format < FirstGeneration)
            {
                statExp++;
                continue;
            }

            if (pk.Format > LastGeneration)
            {
                skipped++;
                continue;
            }

            var evs = new EvSet(pk.EV_HP, pk.EV_ATK, pk.EV_DEF, pk.EV_SPA, pk.EV_SPD, pk.EV_SPE);
            mons.Add(new EvMon(mon, pk.Format, pk.CurrentLevel, game(mon, pk), evs));
        }

        return new EvPool([.. mons.OrderBy(m => m.Mon.Name, StringComparer.OrdinalIgnoreCase).ThenBy(m => m.Mon.Key, StringComparer.OrdinalIgnoreCase)],
            statExp, skipped);
    }

    /// <summary>Where to train <paramref name="stat"/> for a Pokemon of <paramref name="generation"/> trained in <paramref name="version"/>.</summary>
    public static EvPlaces Places(EvStat stat, int generation, GameVersion? version, int max = 8)
    {
        // Route tables exist for Gen 1-3 games only, and EVs start in Gen 3; a .pk4 whose origin game is Emerald is trained in a Gen 4 game now.
        var wild = version is { } v && generation == 3 ? SpeciesFinder.Wild(v) : [];
        if (wild.Count > 0)
        {
            var spots = wild
                .Select(w => (w.Species, w.Spot, Yield: Yield(generation, w.Species)?[stat] ?? 0))
                .Where(w => w.Yield > 0)
                .GroupBy(w => w.Species)
                .Select(g => g.OrderByDescending(w => w.Spot.Percent).ThenBy(w => w.Spot.MinLevel).ThenBy(w => w.Spot.Map, StringComparer.Ordinal).First())
                .OrderByDescending(w => w.Yield).ThenByDescending(w => w.Spot.Percent).ThenBy(w => w.Spot.MinLevel).ThenBy(w => w.Species)
                .Take(max)
                .Select(w => new EvSpot(w.Species, SpeciesFinder.NameOf(w.Species), w.Yield, w.Spot))
                .ToList();
            return new EvPlaces(stat, true, spots, []);
        }

        return new EvPlaces(stat, false, [], Examples(stat, generation, max));
    }

    /// <summary>First-stage species new in <paramref name="generation"/> that give the stat (legendaries left out), most EVs first.</summary>
    private static List<(int, string, int)> Examples(EvStat stat, int generation, int max)
    {
        var (first, last) = generation switch
        {
            3 => (252, 386),
            4 => (387, 493),
            5 => (494, 649),
            6 => (650, 721),
            7 => (722, 807),
            _ => (0, -1),
        };
        if (Table(generation) is not { } table || last < first)
        {
            return [];
        }

        var context = generation switch { 3 => EntityContext.Gen3, 4 => EntityContext.Gen4, 5 => EntityContext.Gen5, 6 => EntityContext.Gen6, _ => EntityContext.Gen7 };
        var tree = EvolutionTree.GetEvolutionTree(context);
        var evolved = new HashSet<int>();
        for (var s = 1; s <= last; s++) // from #1, so Lickilicky (from Lickitung, Gen 1) counts as evolved too
        {
            foreach (var m in tree.Forward.GetForward((ushort)s, 0).Span)
            {
                evolved.Add(m.Species);
            }
        }

        var list = new List<(int, string, int)>();
        for (var s = first; s <= last; s++)
        {
            var y = Yield(generation, s)?[stat] ?? 0;
            var once = SpeciesCategory.IsLegendary((ushort)s) || SpeciesCategory.IsSubLegendary((ushort)s) || SpeciesCategory.IsMythical((ushort)s);
            if (y > 0 && !evolved.Contains(s) && !once && table[s].CatchRate > 3)
            {
                list.Add((s, SpeciesName.GetSpeciesName((ushort)s, (int)LanguageID.English), y));
            }
        }

        return [.. list.OrderByDescending(e => e.Item3).ThenBy(e => e.Item1).Take(max)];
    }

    /// <summary>Plain tips for raising one stat in a generation: the vitamin (to 100), the power item (Gen 4+), Macho Brace and Pokerus.</summary>
    public static IReadOnlyList<string> Tips(EvStat stat, int generation)
    {
        var vitamin = stat switch
        {
            EvStat.Hp => "HP Up",
            EvStat.Attack => "Protein",
            EvStat.Defense => "Iron",
            EvStat.SpAttack => "Calcium",
            EvStat.SpDefense => "Zinc",
            _ => "Carbos",
        };
        var power = stat switch
        {
            EvStat.Hp => "Power Weight",
            EvStat.Attack => "Power Bracer",
            EvStat.Defense => "Power Belt",
            EvStat.SpAttack => "Power Lens",
            EvStat.SpDefense => "Power Band",
            _ => "Power Anklet",
        };
        return
        [
            $"{vitamin} adds 10 {Name(stat)} EVs, until the stat has 100.",
            generation >= 4
            ? $"Holding a {power} adds {(generation >= 7 ? 8 : 4)} {Name(stat)} EVs to every battle."
                : "Holding a Macho Brace doubles the EVs from every battle.",
            "Pokérus doubles the EVs from every battle.",
        ];
    }
}
