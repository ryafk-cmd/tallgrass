using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V158-3: the wild held items on the reference card (plans/V158-3.md). Percentages follow knowledge/wild-held-items.md: 50% and 5% for
/// Generations 3 to 7, the same item in both slots = 100%, names only for Generation 2.</summary>
public class WildHeldItemsTests
{
    private const int Pikachu = 25, Chansey = 113, Blissey = 242, Mudkip = 258;

    [Theory]
    [InlineData(3, Pikachu, "Oran Berry (50%), Light Ball (5%)")]
    [InlineData(4, Pikachu, "Oran Berry (50%), Light Ball (5%)")]
    [InlineData(5, Pikachu, "Light Ball (5%)")]
    [InlineData(6, Pikachu, "Light Ball (5%)")]
    [InlineData(5, Blissey, "Lucky Egg (100%)")]
    [InlineData(6, Blissey, "Lucky Egg (100%)")]
    [InlineData(3, Mudkip, "Nothing")]
    public void TheCardShowsTheKnownSlotsWithTheirChances(int generation, int species, string expected)
    {
        Assert.Equal(expected, WildHeldItems.Show(WildHeldItems.Card(generation, species)!));
    }

    [Fact]
    public void GenerationSevenKeepsTheSlotsOfTheBlissey()
    {
        var card = WildHeldItems.Card(7, Blissey)!;

        Assert.Contains(card.Items, i => i.Name == "Lucky Egg" && i.Percent is 5 or 100);
    }

    [Fact]
    public void GenerationTwoShowsNamesOnly()
    {
        for (var species = 1; species <= 251; species++)
        {
            var card = WildHeldItems.Card(2, species)!;

            Assert.False(card.HasPercent);
            Assert.DoesNotContain("%", WildHeldItems.Show(card));
        }

        Assert.True(WildHeldItems.Card(2, Pikachu)!.Items.Count > 0);
    }

    [Theory]
    [InlineData(3, 386)]
    [InlineData(4, 493)]
    [InlineData(5, 649)]
    [InlineData(6, 721)]
    [InlineData(7, 807)]
    public void EverySpeciesOfGenerationsThreeToSevenHasOnlyKnownChances(int generation, int last)
    {
        var seen = new HashSet<int>();
        for (var species = 1; species <= last; species++)
        {
            var card = WildHeldItems.Card(generation, species)!;
            Assert.True(card.Items.Count <= 2);
            foreach (var item in card.Items)
            {
                Assert.False(string.IsNullOrWhiteSpace(item.Name));
                Assert.Contains(item.Percent, new int?[] { 50, 5, 100 });
                seen.Add(item.Percent!.Value);
            }
        }

        Assert.Contains(50, seen);
        Assert.Contains(5, seen);
    }

    [Fact]
    public void GenerationOneAndASpeciesTheGenerationDoesNotHaveHaveNoCard()
    {
        Assert.Null(WildHeldItems.Card(1, Pikachu));
        Assert.Null(WildHeldItems.Card(3, 387));
        Assert.Null(WildHeldItems.Card(7, 0));
        Assert.Null(WildHeldItems.Card(8, 1));
    }

    [Fact]
    public void TheCatalogueListsWildItemsAsAComfortOnTheGamePage()
    {
        var feature = FeatureCatalogue.Find("reference-wild-items");

        Assert.NotNull(feature);
        Assert.Equal(FeatureHome.GamePage, feature.Home);
        Assert.Equal(FeatureKind.Comfort, feature.Kind);
    }
}
