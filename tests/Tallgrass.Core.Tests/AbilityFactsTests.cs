using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V153-2: the abilities on the reference card (plans/V153-2.md). The expected names are the known games' abilities (Bulbapedia
/// "Ability" pages for each species), not read back from PKHeX.</summary>
public class AbilityFactsTests
{
    private const int Bulbasaur = 1, Pikachu = 25, Geodude = 74, Gengar = 94, Ditto = 132, Mudkip = 258;

    private static string Show(AbilityFactsCard card) => string.Join("; ", card.Rows.Select(r => $"{r.Slot}: {r.Name}"));

    [Theory]
    [InlineData(3, Geodude, "Ability 1: Rock Head; Ability 2: Sturdy")]
    [InlineData(5, Geodude, "Ability 1: Rock Head; Ability 2: Sturdy; Hidden ability: Sand Veil")]
    [InlineData(3, Pikachu, "Ability: Static")]
    [InlineData(4, Pikachu, "Ability: Static")]
    [InlineData(5, Pikachu, "Ability: Static; Hidden ability: Lightning Rod")]
    [InlineData(7, Mudkip, "Ability: Torrent; Hidden ability: Damp")]
    [InlineData(5, Ditto, "Ability: Limber; Hidden ability: Imposter")]
    [InlineData(5, Bulbasaur, "Ability: Overgrow; Hidden ability: Chlorophyll")]
    [InlineData(3, Gengar, "Ability: Levitate")]
    public void TheSlotsAndNamesMatchTheKnownTables(int generation, int species, string expected)
    {
        Assert.Equal(expected, Show(AbilityFacts.Card(generation, species)!));
    }

    [Fact]
    public void AHiddenAbilityEqualToAbilityOneStillGetsItsOwnRow()
    {
        var found = 0;
        for (var generation = 5; generation <= 7; generation++)
        {
            for (var species = 1; species <= PokemonReference.MaxSpecies(generation); species++)
            {
                if (PokemonReference.AbilityIds(generation, species) is { } ids && ids.Item3 != 0 && ids.Item3 == ids.Item1)
                {
                    found++;
                    Assert.Contains(AbilityFacts.Card(generation, species)!.Rows, r => r.Slot == "Hidden ability");
                }
            }
        }

        Assert.True(found > 0, "no species with a hidden ability equal to Ability 1 to test");
    }

    [Fact]
    public void GenerationsOneAndTwoHaveNoAbilitiesSoNoCard()
    {
        Assert.Null(AbilityFacts.Card(1, Pikachu));
        Assert.Null(AbilityFacts.Card(2, Pikachu));
    }

    [Fact]
    public void NoHiddenAbilityBeforeGenerationFiveAndNoDuplicateNames()
    {
        for (var generation = 3; generation <= 7; generation++)
        {
            for (var species = 1; species <= PokemonReference.MaxSpecies(generation); species++)
            {
                var card = AbilityFacts.Card(generation, species);
                Assert.NotNull(card);
                Assert.NotEmpty(card.Rows);
                Assert.Equal(card.Rows.Count(r => r.Slot != "Hidden ability"), card.Rows.Where(r => r.Slot != "Hidden ability").Select(r => r.Name).Distinct().Count());
                Assert.True(generation >= 5 || card.Rows.All(r => r.Slot != "Hidden ability"), $"Gen {generation} species {species}");
            }
        }
    }

    [Fact]
    public void ASpeciesTheGenerationDoesNotHaveHasNoCard()
    {
        Assert.Null(AbilityFacts.Card(3, 387));
        Assert.Null(AbilityFacts.Card(7, 0));
        Assert.Null(AbilityFacts.Card(8, 1));
    }

    [Fact]
    public void TheCatalogueListsAbilitiesAsAComfortOnTheGamePage()
    {
        var feature = FeatureCatalogue.Find("reference-abilities");

        Assert.NotNull(feature);
        Assert.Equal(FeatureHome.GamePage, feature.Home);
        Assert.Equal(FeatureKind.Comfort, feature.Kind);
    }
}
