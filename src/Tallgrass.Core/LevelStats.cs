namespace Tallgrass.Core;

/// <summary>The lowest and highest value one stat can have at one level.</summary>
public sealed record StatRange(int Low, int High);

/// <summary>One row of the level table: a stat's label and its range at Lv 50 and Lv 100.</summary>
public sealed record LevelStatRow(string Label, StatRange Level50, StatRange Level100);

/// <summary>Task V152-3: what the reference card shows for a species' stats at the two common battle levels. <see cref="UsesDvs"/> is true for
/// Generations 1 and 2 (DVs and stat experience, no natures); <see cref="Rows"/> follows the card's stat order.</summary>
public sealed record LevelStatsCard(int Generation, bool UsesDvs, IReadOnlyList<LevelStatRow> Rows);

/// <summary>Task V152-3 (plans/V152-3.md): the lowest and highest stat a species can reach at Lv 50 and Lv 100 from its base stats.
/// Lowest is 0 EV (stat experience) and 0 IV (DV) with a hindering nature; highest is 252 EV (full stat experience) and 31 IV (DV 15) with a
/// helping nature. HP has no nature. Offline, pure arithmetic.</summary>
public static class LevelStats
{
    public const int LowLevel = 50;
    public const int HighLevel = 100;

    private const int Shedinja = 292;

    /// <summary>Generations 1 to 7 all have a formula; each is checked against PKHeX's own stat calculation in the tests.</summary>
    public static bool Verified(int generation) => generation is >= PokemonReference.FirstGeneration and <= PokemonReference.LastGeneration;

    /// <summary>The card for a species number, or null when the generation is not verified or does not have the species.</summary>
    public static LevelStatsCard? Card(int generation, int species)
    {
        if (!Verified(generation) || PokemonReference.Card(generation, species, false) is not { } card)
        {
            return null;
        }

        var rows = new List<LevelStatRow>();
        for (var i = 0; i < card.Stats.Count; i++)
        {
            var hp = i == 0;
            var baseValue = card.Stats[i].Value;
            rows.Add(new LevelStatRow(card.Stats[i].Label, Range(generation, species, baseValue, hp, LowLevel), Range(generation, species, baseValue, hp, HighLevel)));
        }

        return new LevelStatsCard(generation, generation <= 2, rows);
    }

    /// <summary>The range of one stat. Generations 1 and 2: floor(((Base + DV) x 2 + floor(min(255, ceil(sqrt(StatExp))) / 4)) x Level / 100) + 5,
    /// with + Level + 10 instead of + 5 for HP; DV 0 and no stat experience to DV 15 and 65535. Generations 3 to 7: floor((2 x Base + IV + floor(EV / 4))
    /// x Level / 100) + 5, with + Level + 10 for HP, times 0.9 or 1.1 (rounded down) for a nature; IV 0 and EV 0 to IV 31 and EV 252. Shedinja's HP is always 1.</summary>
    internal static StatRange Range(int generation, int species, int baseValue, bool hp, int level)
    {
        if (generation <= 2)
        {
            return new StatRange(Classic(baseValue, 0, 0, hp, level), Classic(baseValue, 15, 65535, hp, level));
        }

        if (hp && species == Shedinja)
        {
            return new StatRange(1, 1);
        }

        var low = Modern(baseValue, 0, 0, hp, level);
        var high = Modern(baseValue, 31, 252, hp, level);
        return hp ? new StatRange(low, high) : new StatRange(low * 9 / 10, high * 11 / 10);
    }

    private static int Classic(int baseValue, int dv, int statExp, bool hp, int level)
    {
        var root = (int)Math.Min(255, Math.Ceiling(Math.Sqrt(statExp)));
        return (((baseValue + dv) * 2 + root / 4) * level / 100) + (hp ? level + 10 : 5);
    }

    private static int Modern(int baseValue, int iv, int ev, bool hp, int level) =>
        ((2 * baseValue + iv + ev / 4) * level / 100) + (hp ? level + 10 : 5);
}
