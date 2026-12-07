namespace Tallgrass.Core;

/// <summary>Task V132-1: the three type charts the main games have used. Gen 1 has no Steel or Dark (and a few odd matchups), Gen 2-5 add them, Gen 6 on adds Fairy and stops Steel resisting Ghost and Dark.</summary>
public enum TypeChartEra
{
    Gen1,
    Gen2To5,
    Gen6Plus,
}

/// <summary>One cell of a defender's weakness list: an attacking type and how hard it hits (0, 0.25, 0.5, 2 or 4).</summary>
public sealed record TypeMatchup(int Type, double Multiplier);

/// <summary>
/// Task V132-1: the type chart for the running game's generation and the weaknesses of a Pokemon with one or two types. Pure numbers, no
/// game memory: the Player passes in only what the live reader showed (a wild foe, your Pokemon out now: the lead outside a battle). Types use the modern numbering of
/// <see cref="BattleHelper.TypeNames"/> (0 Normal ... 16 Dark) plus 17 Fairy; the Gen 1-5 matchups come from <see cref="BattleHelper"/>.
/// </summary>
public static class TypeChart
{
    public const int Steel = 8, Fire = 9, Dragon = 15, Dark = 16, Fairy = 17;

    private const int Fighting = 1, Poison = 3, Bug = 6, Ghost = 7;

    private static readonly string[] Names = [.. BattleHelper.TypeNames, "Fairy"];

    private static readonly string[] Short =
        ["Nor", "Fgt", "Fly", "Poi", "Gnd", "Roc", "Bug", "Gho", "Stl", "Fir", "Wat", "Grs", "Ele", "Psy", "Ice", "Dra", "Dar", "Fai"];

    public static TypeChartEra EraFor(int generation) => generation switch
    {
        <= 1 => TypeChartEra.Gen1,
        <= 5 => TypeChartEra.Gen2To5,
        _ => TypeChartEra.Gen6Plus,
    };

    /// <summary>
    /// The chart's generation for a game: the catalogue's own generation when the dump is known, otherwise a guess from the console
    /// (Game Boy 1, Game Boy Color 2, Game Boy Advance 3, DS 5, 3DS 7) so a hack still gets the closest chart.
    /// </summary>
    public static int GenerationFor(GameSystem system, int catalogueGeneration) => catalogueGeneration is >= 1 and <= 9
        ? catalogueGeneration
        : system switch
        {
            GameSystem.GameBoy => 1,
            GameSystem.GameBoyColor => 2,
            GameSystem.GameBoyAdvance => 3,
            GameSystem.NintendoDS => 5,
            GameSystem.Nintendo3DS => 7,
            _ => 3,
        };

    public static string EraLabel(TypeChartEra era) => era switch
    {
        TypeChartEra.Gen1 => "Gen 1",
        TypeChartEra.Gen2To5 => "Gen 2-5",
        _ => "Gen 6+",
    };

    /// <summary>The type numbers this era has, in chart order (Gen 1: 15, Gen 2-5: 17, Gen 6+: 18).</summary>
    public static IReadOnlyList<int> Types(TypeChartEra era) => era switch
    {
        TypeChartEra.Gen1 => [.. Enumerable.Range(0, 17).Where(t => t is not (Steel or Dark))],
        TypeChartEra.Gen2To5 => [.. Enumerable.Range(0, 17)],
        _ => [.. Enumerable.Range(0, 18)],
    };

    public static string Name(int type) => type is >= 0 and < 18 ? Names[type] : "?";

    /// <summary>Three-letter column and row heads for the chart.</summary>
    public static string ShortName(int type) => type is >= 0 and < 18 ? Short[type] : "?";

    /// <summary>How hard an attack of <paramref name="attack"/> hits a single <paramref name="defend"/> type in this era: 0, 0.5, 1 or 2.</summary>
    public static double Multiplier(TypeChartEra era, int attack, int defend)
    {
        var types = Types(era);
        if (!types.Contains(attack) || !types.Contains(defend))
        {
            return 1;
        }

        if (era != TypeChartEra.Gen6Plus)
        {
            return BattleHelper.Effectiveness(era == TypeChartEra.Gen1 ? 1 : 2, attack, defend, defend);
        }

        if (attack == Fairy)
        {
            return defend is Fighting or Dragon or Dark ? 2 : defend is Poison or Steel or Fire ? 0.5 : 1;
        }

        if (defend == Fairy)
        {
            return attack == Dragon ? 0 : attack is Poison or Steel ? 2 : attack is Fighting or Bug or Dark ? 0.5 : 1;
        }

        // Steel stopped resisting Ghost and Dark in Gen 6.
        return defend == Steel && attack is Ghost or Dark ? 1 : BattleHelper.Effectiveness(2, attack, defend, defend);
    }

    /// <summary>How hard each attacking type hits a Pokemon with these types (equal types count once), strongest first. Neutral hits are left out.</summary>
    public static IReadOnlyList<TypeMatchup> Matchups(TypeChartEra era, int type1, int type2)
    {
        var result = new List<TypeMatchup>();
        foreach (var attack in Types(era))
        {
            var m = Multiplier(era, attack, type1);
            if (type2 != type1)
            {
                m *= Multiplier(era, attack, type2);
            }

            if (m != 1)
            {
                result.Add(new TypeMatchup(attack, m));
            }
        }

        return [.. result.OrderByDescending(x => x.Multiplier).ThenBy(x => x.Type)];
    }

    /// <summary>"4x", "2x", "1/2", "1/4" or "0" for a multiplier.</summary>
    public static string MultiplierLabel(double multiplier) => multiplier switch
    {
        0 => "0",
        0.25 => "1/4",
        0.5 => "1/2",
        1 => "1x",
        _ => multiplier.ToString("0", System.Globalization.CultureInfo.InvariantCulture) + "x",
    };

    /// <summary>Lines such as "Weak to  Electric 2x, Ice 2x" for the card; an empty group is left out. Order: 4x, 2x, 1/2, 1/4, immune.</summary>
    public static IReadOnlyList<string> WeaknessLines(TypeChartEra era, int type1, int type2)
    {
        var matchups = Matchups(era, type1, type2);
        var lines = new List<string>();
        AddGroup(lines, "Weak to", matchups.Where(x => x.Multiplier > 1));
        AddGroup(lines, "Resists", matchups.Where(x => x.Multiplier is > 0 and < 1));
        AddGroup(lines, "Immune to", matchups.Where(x => x.Multiplier == 0));
        return lines;
    }

    private static void AddGroup(List<string> lines, string title, IEnumerable<TypeMatchup> group)
    {
        var text = string.Join(", ", group.Select(x => x.Multiplier is 0 ? Name(x.Type) : Name(x.Type) + " " + MultiplierLabel(x.Multiplier)));
        if (text.Length > 0)
        {
            lines.Add(title + ": " + text);
        }
    }

    /// <summary>"Normal" or "Normal / Flying".</summary>
    public static string TypesLabel(int type1, int type2) => type1 == type2 ? Name(type1) : Name(type1) + " / " + Name(type2);
}

/// <summary>Task V132-1: one Pokemon the card explains. Only filled from what the live reader showed.</summary>
public sealed record TypeChartSubject(string Role, string Name, int Level, int Type1, int Type2);

/// <summary>Task V132-1: builds the subjects from the live reader's data (a wild foe, the lead Pokemon). No foe seen means no foe line: nothing is guessed.</summary>
public static class TypeChartCard
{
    public static IReadOnlyList<TypeChartSubject> Subjects(int generation, LiveFoe? foe, LivePartyMon? lead)
    {
        var list = new List<TypeChartSubject>();
        if (foe is not null)
        {
            var (a, b) = BattleHelper.SpeciesTypes(generation, foe.Species);
            list.Add(new TypeChartSubject("Foe", foe.SpeciesName, foe.Level, a, b));
        }

        if (lead is not null)
        {
            var (a, b) = BattleHelper.SpeciesTypes(generation, lead.Species);
            list.Add(new TypeChartSubject("Your Pokémon", lead.SpeciesName, lead.Level, a, b));
        }

        return list;
    }

    /// <summary>The row shows for Comfort players only; Classic players never see it.</summary>
    public static bool ShowRow(AppPrefs prefs) => Extras.IsOn(prefs, "type-chart"); // V200-6: always on
}
