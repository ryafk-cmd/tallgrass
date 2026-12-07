namespace Tallgrass.Core;

/// <summary>
/// Task V14-4a: when a Pokémon is shiny and how likely that is. Gen 1-2 by DVs (Gen 1 has no shiny colours of its own;
/// the same DVs are shiny once the Pokémon is in Gen 2), Gen 3 by PID xor TID xor SID. Pure functions, no game access.
/// </summary>
public static class ShinyRules
{
    /// <summary>Gen 1-2: DVs are Attack, Defense, Speed, Special (4 bits each), packed as two bytes
    /// (Attack/Defense, then Speed/Special). Shiny when Defense, Speed and Special are all 10 and Attack is 2, 3, 6, 7, 10, 11, 14 or 15.</summary>
    public static bool IsShinyDvs(byte attackDefense, byte speedSpecial)
    {
        var attack = attackDefense >> 4;
        var defense = attackDefense & 0xF;
        var speed = speedSpecial >> 4;
        var special = speedSpecial & 0xF;
        return defense == 10 && speed == 10 && special == 10 && (attack & 2) != 0;
    }

    /// <summary>Gen 3 (and 4): shiny when (TID xor SID xor PID high half xor PID low half) is below 8.</summary>
    public static bool IsShinyPid(uint pid, ushort trainerId, ushort secretId) =>
        ((trainerId ^ secretId ^ (pid >> 16) ^ (pid & 0xFFFF)) & 0xFFFF) < 8;

    /// <summary>The chance of a shiny on one wild encounter: 1 in this many (8192 for Gen 1-5; Gen 2 breeding,
    /// Masuda and the Shiny Charm are not modelled).</summary>
    public static int OddsDenominator(int generation) => generation <= 5 ? 8192 : 4096;

    public static string OddsLabel(int generation) => "1/" + OddsDenominator(generation);

    /// <summary>The chance of at least one shiny in <paramref name="encounters"/> tries, 0 to 1.</summary>
    public static double ChanceSoFar(int generation, long encounters) =>
        encounters <= 0 ? 0 : 1 - Math.Pow(1 - (1.0 / OddsDenominator(generation)), encounters);
}
