using PKHeX.Core;

namespace Tallgrass.Core;

/// <summary>Task V153-1: what the reference card shows about training a species. <see cref="Yield"/> is the EVs it gives when defeated
/// (Generations 3 to 7) or, for Generations 1 and 2 (<see cref="UsesStatExp"/>), a sentence saying it gives its base stats as stat experience.</summary>
public sealed record TrainingFactsCard(int Generation, string Growth, int ExpToLevel50, int ExpToLevel100, string Yield, bool UsesStatExp,
    int BaseExp = 0, int? BaseFriendship = null);

/// <summary>Task V153-1 (plans/V153-1.md): growth rate, experience points to reach Lv 50 and Lv 100, and the EV yield of a species, from the
/// generation's own tables in PKHeX (growth group and EV yield) and its experience curves. Offline.</summary>
public static class TrainingFacts
{
    public const int LowLevel = 50;
    public const int HighLevel = 100;

    private static readonly string[] GrowthNames = ["Medium Fast", "Erratic", "Fluctuating", "Medium Slow", "Fast", "Slow"];

    /// <summary>V158-1: the name of a growth group id (0 to 5), or empty for any other number.</summary>
    public static string GrowthName(int group) => group >= 0 && group < GrowthNames.Length ? GrowthNames[group] : "";

    /// <summary>The card for a species number, or null when the generation does not have the species.</summary>
    public static TrainingFactsCard? Card(int generation, int species)
    {
        if (generation < PokemonReference.FirstGeneration || generation > PokemonReference.LastGeneration || species < 1 || species > PokemonReference.MaxSpecies(generation))
        {
            return null;
        }

        var growth = PokemonReference.GrowthGroup(generation, species);
        if (growth >= GrowthNames.Length)
        {
            return null;
        }

        var exp50 = (int)Experience.GetEXP(LowLevel, growth);
        var exp100 = (int)Experience.GetEXP(HighLevel, growth);
        var (baseExp, friendship) = PokemonReference.ExpAndFriendship(generation, species) ?? (0, 0);
        int? startFriendship = generation >= 2 ? friendship : null;
        if (generation <= 2)
        {
            var yield = generation == 1
                ? "Its base stats, as stat experience"
                : "Its base stats, as stat experience (Special is one stat experience, shared by Sp. Atk and Sp. Def)";
            return new TrainingFactsCard(generation, GrowthNames[growth], exp50, exp100, yield, true, baseExp, startFriendship);
        }

        return EvPlanner.Yield(generation, species) is { } evs
            ? new TrainingFactsCard(generation, GrowthNames[growth], exp50, exp100, YieldText(evs), false, baseExp, startFriendship)
            : null;
    }

    /// <summary>"2 HP" or "1 Sp. Atk, 1 Speed"; "None" when the species gives no EVs.</summary>
    internal static string YieldText(EvSet evs)
    {
        (string Label, int Value)[] parts =
            [("HP", evs.Hp), ("Attack", evs.Attack), ("Defense", evs.Defense), ("Sp. Atk", evs.SpAttack), ("Sp. Def", evs.SpDefense), ("Speed", evs.Speed)];
        var shown = parts.Where(p => p.Value > 0).Select(p => $"{p.Value} {p.Label}").ToList();
        return shown.Count == 0 ? "None" : string.Join(", ", shown);
    }
}
