namespace Tallgrass.Core;

/// <summary>One egg in the party: its slot (1-6) and the egg cycles the game still holds for it.</summary>
public sealed record EggStatus(int Slot, int Cycles);

/// <summary>
/// Task V132-3: how many steps a party egg still needs, from the live reader. The cycle counter sits in the egg's friendship byte (Gen 2, 3
/// and 4 structs); an egg hatches one cycle after the counter reaches 0, and the game does not show how far into the current cycle you are,
/// so the answer is a range, never one number. Cycle length: 256 steps in Gen 2 and 3, 255 in Gen 4 (Bulbapedia, "Egg cycle"; not tested
/// against a real game here). Gen 1 has no eggs, and Gen 5 on has no live reader. Nothing about the species is shown: an egg stays a secret.
/// </summary>
public static class EggHelper
{
    /// <summary>Gen 2-4 are the generations whose party structs hold an egg counter.</summary>
    public static bool Supports(int generation) => generation is >= 2 and <= 4;

    /// <summary>Gen 5 on is Bulbapedia's figure for the reference card only (V153-3); no live reader exists there.</summary>
    public static int StepsPerCycle(int generation) => generation switch { 4 or 5 => 255, 6 or 7 => 257, _ => 256 };

    public static IReadOnlyList<EggStatus> Eggs(int generation, LiveSnapshot? snapshot)
    {
        if (!Supports(generation) || snapshot is null)
        {
            return [];
        }

        var list = new List<EggStatus>();
        for (var i = 0; i < snapshot.Party.Count; i++)
        {
            if (snapshot.Party[i].Egg)
            {
                list.Add(new EggStatus(i + 1, snapshot.Party[i].EggCycles));
            }
        }

        return list;
    }

    /// <summary>The fewest and most steps until it hatches: counter C needs between C x length + 1 and (C + 1) x length steps.</summary>
    public static (int Min, int Max) StepRange(int generation, int cycles)
    {
        var len = StepsPerCycle(generation);
        var c = Math.Max(0, cycles);
        return ((c * len) + 1, (c + 1) * len);
    }

    public static string Line(int generation, EggStatus egg)
    {
        var (min, max) = StepRange(generation, egg.Cycles);
        var cycles = egg.Cycles == 1 ? "1 cycle" : $"{egg.Cycles} cycles";
        return $"Slot {egg.Slot}: {min:N0} to {max:N0} steps ({cycles} left)";
    }

    /// <summary>The row shows for Comfort players only; Classic players never see it.</summary>
    public static bool ShowRow(AppPrefs prefs) => Extras.IsOn(prefs, "egg-steps"); // V200-6: always on
}
