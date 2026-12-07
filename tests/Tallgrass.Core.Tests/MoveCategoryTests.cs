using PKHeX.Core;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V166-RL (1.66 review minor 4): MoveCategory has its own pins: the category counts of plans/V166-1.md, the one Gen 6 to 7 change,
/// Z-moves left out, and ids outside a generation. Minor 1: a Pokémon's form picks its own types and stats.</summary>
public class MoveCategoryTests
{
    private static (int Physical, int Special, int Status, int None) Count(int generation)
    {
        var kinds = Enumerable.Range(1, MoveCategory.MaxMove(generation)).Select(id => MoveCategory.Of(generation, id)).ToList();
        return (kinds.Count(k => k == MoveKind.Physical), kinds.Count(k => k == MoveKind.Special), kinds.Count(k => k == MoveKind.Status), kinds.Count(k => k == MoveKind.None));
    }

    [Fact]
    public void Gen4HasTheCategoryCountsOfThePlan()
    {
        Assert.Equal((191, 106, 170, 0), Count(4));
    }

    [Fact]
    public void Gen7HasTheCategoryCountsOfThePlanAndLeavesTheSeventeenSignatureZMovesOut()
    {
        var (physical, special, status, none) = Count(7);
        Assert.Equal((263, 173, 239), (physical, special, status));
        Assert.True(none >= 17, $"{none} moves with no kind");
    }

    [Fact]
    public void WaterShurikenIsPhysicalToGen6AndSpecialInGen7()
    {
        Assert.Equal(MoveKind.Physical, MoveCategory.Of(6, 594));
        Assert.Equal(MoveKind.Special, MoveCategory.Of(7, 594));
    }

    [Theory]
    [InlineData(1, 5)]
    [InlineData(3, 5)]
    [InlineData(8, 5)]
    [InlineData(4, 0)]
    [InlineData(4, 468)]
    [InlineData(7, 729)]
    public void AnythingOutsideGens4To7AndTheirMoveIdsHasNoKind(int generation, int moveId)
    {
        Assert.Equal(MoveKind.None, MoveCategory.Of(generation, moveId));
    }

    [Theory]
    [InlineData(4, 89, MoveKind.Physical)]   // Earthquake
    [InlineData(4, 53, MoveKind.Special)]    // Flamethrower
    [InlineData(4, 14, MoveKind.Status)]     // Swords Dance
    [InlineData(4, 8, MoveKind.Physical)]    // Ice Punch: a punch of a Special type in Gen 3, physical from Gen 4
    [InlineData(4, 57, MoveKind.Special)]    // Surf
    public void ASampleOfMovesSitsInTheRightCategory(int generation, int moveId, MoveKind expected)
    {
        Assert.Equal(expected, MoveCategory.Of(generation, moveId));
    }

    [Fact]
    public void AFormReadsItsOwnTypesAndStats()
    {
        // Giratina: Origin Forme swaps Attack/Defence and Sp. Atk/Sp. Def with Altered (Gen 4).
        var altered = DamageCalc.FromPokemon(new PK4 { Species = 487, Form = 0, CurrentLevel = 50 });
        var origin = DamageCalc.FromPokemon(new PK4 { Species = 487, Form = 1, CurrentLevel = 50 });
        Assert.NotNull(altered);
        Assert.NotNull(origin);
        Assert.True(origin.Stats.Atk > altered.Stats.Atk);
        Assert.True(origin.Stats.Def < altered.Stats.Def);

        // Alolan Raichu is Electric/Psychic, Kanto Raichu is Electric.
        var kanto = DamageCalc.FromPokemon(new PK7 { Species = 26, Form = 0, CurrentLevel = 50 });
        var alola = DamageCalc.FromPokemon(new PK7 { Species = 26, Form = 1, CurrentLevel = 50 });
        Assert.NotNull(kanto);
        Assert.NotNull(alola);
        Assert.Equal("Electric", kanto.Types);
        Assert.Equal("Electric/Psychic", alola.Types);
    }
}
