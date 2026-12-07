using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V153-3: the breeding facts on the reference card (plans/V153-3.md). The expected values are the known games' data (Bulbapedia
/// "Gender ratio", "Egg Group" and "Egg cycle" pages), not read back from PKHeX.</summary>
public class BreedingFactsTests
{
    private const int Bulbasaur = 1, Pikachu = 25, Clefairy = 35, Magnemite = 81, Chansey = 113, Tauros = 128, Ditto = 132, Mewtwo = 150, Miltank = 241, Mudkip = 258;

    private static string Show(BreedingFactsCard card) =>
        $"{card.Gender} | {string.Join("/", card.EggGroups)} | {(card.Cycles is { } c ? c.ToString(System.Globalization.CultureInfo.InvariantCulture) : "none")}";

    [Theory]
    [InlineData(3, Bulbasaur, "87.5% male, 12.5% female | Monster/Grass | 20")]
    [InlineData(2, Bulbasaur, "87.5% male, 12.5% female | Monster/Grass | 20")]
    [InlineData(7, Pikachu, "50% male, 50% female | Field/Fairy | 10")]
    [InlineData(3, Clefairy, "25% male, 75% female | Fairy | 10")]
    [InlineData(3, Tauros, "Always male | Field | 20")]
    [InlineData(4, Miltank, "Always female | Field | 20")]
    [InlineData(3, Chansey, "Always female | Fairy | 40")]
    [InlineData(3, Magnemite, "Genderless | Mineral | 20")]
    [InlineData(5, Ditto, "Genderless | Ditto | 20")]
    [InlineData(3, Mudkip, "87.5% male, 12.5% female | Monster/Water 1 | 20")]
    public void TheFactsMatchTheKnownTables(int generation, int species, string expected)
    {
        Assert.Equal(expected, Show(BreedingFacts.Card(generation, species)!));
    }

    [Theory]
    [InlineData(3, Mewtwo)]
    [InlineData(7, Mewtwo)]
    public void AnUndiscoveredSpeciesHasNoCyclesOrSteps(int generation, int species)
    {
        var card = BreedingFacts.Card(generation, species)!;

        Assert.Equal(["Undiscovered"], card.EggGroups);
        Assert.Null(card.Cycles);
        Assert.Equal(0, card.MaxSteps);
    }

    [Theory]
    [InlineData(3, 175, 10)]
    [InlineData(4, 172, 10)]
    [InlineData(4, 173, 10)]
    [InlineData(4, 440, 40)]
    [InlineData(3, 174, 10)]
    public void ABabySpeciesCannotBreedButHasEggCycles(int generation, int species, int cycles)
    {
        var card = BreedingFacts.Card(generation, species)!;

        Assert.Equal(["Undiscovered"], card.EggGroups);
        Assert.Equal(cycles, card.Cycles);
        Assert.True(card.MaxSteps > 0);
    }

    [Fact]
    public void TheStepsRangeComesFromEggHelper()
    {
        var gen3 = BreedingFacts.Card(3, Pikachu)!;
        var gen4 = BreedingFacts.Card(4, Pikachu)!;

        Assert.Equal((10 * 256 + 1, 11 * 256), (gen3.MinSteps, gen3.MaxSteps));
        Assert.Equal((10 * 255 + 1, 11 * 255), (gen4.MinSteps, gen4.MaxSteps));
    }

    [Fact]
    public void GenerationOneHasNoBreedingSoNoCard()
    {
        Assert.Null(BreedingFacts.Card(1, Pikachu));
    }

    [Fact]
    public void EveryBreedableSpeciesHasAGroupAndEveryHatchableOneHasCycles()
    {
        for (var generation = 2; generation <= 7; generation++)
        {
            for (var species = 1; species <= PokemonReference.MaxSpecies(generation); species++)
            {
                var card = BreedingFacts.Card(generation, species);
                Assert.NotNull(card);
                Assert.NotEmpty(card.EggGroups);
                var undiscovered = card.EggGroups.Contains("Undiscovered");
                if (!undiscovered)
                {
                    Assert.True(card.Cycles is > 0);
                }
                Assert.Equal(card.EggGroups.Count, card.EggGroups.Distinct().Count());
            }
        }
    }

    [Fact]
    public void ASpeciesTheGenerationDoesNotHaveHasNoCard()
    {
        Assert.Null(BreedingFacts.Card(3, 387));
        Assert.Null(BreedingFacts.Card(7, 0));
        Assert.Null(BreedingFacts.Card(8, 1));
    }

    [Fact]
    public void TheCatalogueListsBreedingAsAComfortOnTheGamePage()
    {
        var feature = FeatureCatalogue.Find("reference-breeding");

        Assert.NotNull(feature);
        Assert.Equal(FeatureHome.GamePage, feature.Home);
        Assert.Equal(FeatureKind.Comfort, feature.Kind);
    }
}
