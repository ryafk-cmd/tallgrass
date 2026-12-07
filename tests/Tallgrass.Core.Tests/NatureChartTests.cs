using Xunit;

namespace Tallgrass.Core.Tests;

public class NatureChartTests
{
    private const int Pikachu = 25, Alakazam = 65, Machamp = 68, Slowbro = 80, Snorlax = 143;

    [Fact]
    public void TheChartHasTwentyFiveNaturesAndFiveNeutralOnes()
    {
        Assert.Equal(25, NatureChart.All.Count);
        Assert.Equal(["Hardy", "Docile", "Serious", "Bashful", "Quirky"], NatureChart.All.Where(n => n.IsNeutral).Select(n => n.Name));
        Assert.All(NatureChart.All.Where(n => n.IsNeutral), n => Assert.Null(n.Likes));
    }

    [Fact]
    public void EveryNonNeutralNatureHasItsOwnRaisedAndLoweredPair()
    {
        var pairs = NatureChart.All.Where(n => !n.IsNeutral).Select(n => (n.Raises, n.Lowers)).ToList();

        Assert.Equal(20, pairs.Count);
        Assert.Equal(20, pairs.Distinct().Count());
        Assert.All(pairs, p => Assert.NotEqual(p.Raises, p.Lowers));
    }

    [Theory]
    [InlineData("Adamant", "Attack", "Sp. Atk", "Spicy", "Dry")]
    [InlineData("Timid", "Speed", "Attack", "Sweet", "Spicy")]
    [InlineData("Modest", "Sp. Atk", "Attack", "Dry", "Spicy")]
    [InlineData("Bold", "Defense", "Attack", "Sour", "Spicy")]
    [InlineData("Calm", "Sp. Def", "Attack", "Bitter", "Spicy")]
    public void KnownNaturesRaiseAndLowerTheRightStats(string name, string raises, string lowers, string likes, string dislikes)
    {
        var nature = NatureChart.All.Single(n => n.Name == name);

        Assert.Equal((raises, lowers, likes, dislikes), (nature.Raises, nature.Lowers, nature.Likes, nature.Dislikes));
    }

    [Theory]
    [InlineData(3, Machamp, "Adamant", "Jolly")]
    [InlineData(3, Snorlax, "Adamant", "Brave")]
    [InlineData(3, Alakazam, "Modest", "Timid")]
    [InlineData(5, Slowbro, "Modest", "Quiet")]
    [InlineData(3, Pikachu, "Naive", "Hasty")]
    public void SuggestionsFollowTheAttackingStatAndSpeed(int generation, int species, string first, string second)
    {
        var card = NatureChart.Card(generation, species)!;

        Assert.Equal([first, second], card.Suggested.Select(n => n.Name));
        Assert.Equal(25, card.Chart.Count);
    }

    [Fact]
    public void DescribeNamesTheEffect()
    {
        Assert.Equal("Adamant (+Attack, -Sp. Atk)", NatureChart.Describe(NatureChart.All.Single(n => n.Name == "Adamant")));
        Assert.Equal("Hardy (neutral)", NatureChart.Describe(NatureChart.All[0]));
    }

    [Theory]
    [InlineData(1, Pikachu)]
    [InlineData(2, Pikachu)]
    [InlineData(3, 0)]
    [InlineData(3, 387)]
    public void GenerationsOneAndTwoAndMissingSpeciesHaveNoCard(int generation, int species) => Assert.Null(NatureChart.Card(generation, species));

    [Fact]
    public void TheCatalogueListsNaturesAsAComfortOnTheGamePage()
    {
        var feature = FeatureCatalogue.Find("reference-natures");

        Assert.NotNull(feature);
        Assert.Equal(FeatureHome.GamePage, feature.Home);
        Assert.Equal(FeatureKind.Comfort, feature.Kind);
    }
}
