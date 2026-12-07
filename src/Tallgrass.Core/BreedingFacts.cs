using PKHeX.Core;

namespace Tallgrass.Core;

/// <summary>Task V153-3: what the reference card shows about breeding a species. <see cref="Gender"/> is a sentence ("Genderless", "Always female",
/// "87.5% male, 12.5% female"); <see cref="EggGroups"/> are the names, in table order; <see cref="Cycles"/> and the steps range are null for a
/// species that does not hatch from an egg (Undiscovered group, except the baby species, which hatch but cannot breed). Groups are listed by group number, because Generation 2 stores the pair the other way round.</summary>
public sealed record BreedingFactsCard(int Generation, string Gender, IReadOnlyList<string> EggGroups, int? Cycles, int MinSteps, int MaxSteps);

/// <summary>Task V153-3 (plans/V153-3.md): gender ratio, egg groups and egg cycles of a species from the generation's own personal table in PKHeX
/// (Generation 2 to 7), with the steps range from <see cref="EggHelper"/>. Offline. Generation 1 has no breeding.</summary>
public static class BreedingFacts
{
    private const int Ditto = 13;
    private const int Undiscovered = 15;

    /// <summary>The baby species of Generations 2 to 7: Pichu, Cleffa, Igglybuff, Togepi, Tyrogue, Smoochum, Elekid, Magby, Azurill, Wynaut, Budew,
    /// Chingling, Bonsly, Mime Jr., Happiny, Munchlax, Riolu, Mantyke.</summary>
    private static readonly HashSet<int> BabySpecies = [172, 173, 174, 175, 236, 238, 239, 240, 298, 360, 406, 433, 438, 439, 440, 446, 447, 458];

    private static readonly string[] GroupNames =
    [
        "", "Monster", "Water 1", "Bug", "Flying", "Field", "Fairy", "Grass", "Human-Like", "Water 3", "Mineral", "Amorphous", "Water 2", "Ditto", "Dragon", "Undiscovered",
    ];

    /// <summary>The name of an egg group number ("Field"), or empty for 0 or an id outside the list.</summary>
    internal static string GroupName(int id) => id > 0 && id < GroupNames.Length ? GroupNames[id] : "";

    /// <summary>The card for a species number, or null for Generation 1 or when the generation does not have the species.</summary>
    public static BreedingFactsCard? Card(int generation, int species)
    {
        if (PokemonReference.BreedingIds(generation, species) is not { } ids)
        {
            return null;
        }

        var groups = new List<string>();
        foreach (var id in new[] { ids.Group1, ids.Group2 }.Order())
        {
            if (id > 0 && id < GroupNames.Length && !groups.Contains(GroupNames[id]))
            {
                groups.Add(GroupNames[id]);
            }
        }

        // A baby species is in the Undiscovered group (it cannot breed) but it does hatch from an egg, so it keeps its cycles.
        var canHatch = (ids.Group1 != Undiscovered && ids.Group2 != Undiscovered) || BabySpecies.Contains(species);
        if (!canHatch)
        {
            return new BreedingFactsCard(generation, GenderText(ids.GenderByte), groups, null, 0, 0);
        }

        var (min, max) = EggHelper.StepRange(generation, ids.Cycles);
        return new BreedingFactsCard(generation, GenderText(ids.GenderByte), groups, ids.Cycles, min, max);
    }

    /// <summary>True when the species is in the Ditto group (it breeds with any other species except Undiscovered).</summary>
    public static bool IsDitto(int generation, int species) =>
        PokemonReference.BreedingIds(generation, species) is { } ids && (ids.Group1 == Ditto || ids.Group2 == Ditto);

    /// <summary>The personal table's gender byte: 0 always male, 254 always female, 255 genderless, otherwise the female share in 256ths,
    /// shown to the nearest eighth (31 = 12.5% female, 127 = 50%, 225 = 87.5%).</summary>
    internal static string GenderText(int genderByte)
    {
        switch (genderByte)
        {
            case 255:
                return "Genderless";
            case 0:
                return "Always male";
            case 254:
                return "Always female";
        }

        var femaleEighths = (int)Math.Round((genderByte + 1) / 256.0 * 8);
        var female = femaleEighths * 12.5;
        return $"{100 - female:0.#}% male, {female:0.#}% female";
    }
}
