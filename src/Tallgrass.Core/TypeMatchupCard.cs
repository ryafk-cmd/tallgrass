namespace Tallgrass.Core;

/// <summary>Task V152-1: what the reference card shows for how other types hit one species. Each list holds type names, strongest group first
/// within <see cref="Weak"/> (4x before 2x) and weakest first within <see cref="Resists"/> (1/4 before 1/2); neutral hits are left out.</summary>
public sealed record TypeMatchupCard(
    int Generation,
    IReadOnlyList<TypeMatchup> Weak,
    IReadOnlyList<TypeMatchup> Resists,
    IReadOnlyList<TypeMatchup> Immune);

/// <summary>Task V152-1 (plans/V152-1.md): the types that hit a species super-effectively and the ones it resists or is immune to, from the type chart
/// of its own generation (<see cref="TypeChart"/>: no Dark or Steel in Gen 1, no Fairy before Gen 6). Types come from PKHeX's table of that generation.
/// Offline, pure arithmetic.</summary>
public static class TypeMatchups
{
    /// <summary>The card for a species number, or null when the generation does not have it.</summary>
    public static TypeMatchupCard? Card(int generation, int species)
    {
        if (PokemonReference.Types(generation, species) is not { } types)
        {
            return null;
        }

        var matchups = TypeChart.Matchups(TypeChart.EraFor(generation), types.Type1, types.Type2);
        return new TypeMatchupCard(
            generation,
            [.. matchups.Where(x => x.Multiplier > 1)],
            [.. matchups.Where(x => x.Multiplier is > 0 and < 1).OrderBy(x => x.Multiplier).ThenBy(x => x.Type)],
            [.. matchups.Where(x => x.Multiplier == 0)]);
    }
}
