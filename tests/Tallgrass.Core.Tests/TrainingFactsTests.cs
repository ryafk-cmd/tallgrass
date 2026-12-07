using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V153-1: growth rate, experience to Lv 50 and 100, and EVs given on the reference card (plans/V153-1.md). The experience totals are
/// the six curves worked by hand from their formulas (Bulbapedia "Experience"), not read back from PKHeX.</summary>
public class TrainingFactsTests
{
    private static readonly int[] Modern = [3, 4, 5, 6, 7];
    private const int Chansey = 113, Dratini = 147, Mewtwo = 150, Butterfree = 12, Nincada = 290, Gulpin = 316, Blissey = 242, Garchomp = 445, Zubat = 41;

    [Theory]
    [InlineData(3, Chansey, "Fast", 100_000, 800_000)]
    [InlineData(3, Dratini, "Slow", 156_250, 1_250_000)]
    [InlineData(3, Nincada, "Erratic", 125_000, 600_000)]
    [InlineData(3, Gulpin, "Fluctuating", 142_500, 1_640_000)]
    [InlineData(4, Garchomp, "Slow", 156_250, 1_250_000)]
    [InlineData(3, Zubat, "Medium Fast", 125_000, 1_000_000)]
    [InlineData(1, 1, "Medium Slow", 117_360, 1_059_860)]
    public void TheGrowthRateAndExperienceMatchTheKnownCurves(int generation, int species, string growth, int exp50, int exp100)
    {
        var card = TrainingFacts.Card(generation, species)!;

        Assert.Equal(growth, card.Growth);
        Assert.Equal(exp50, card.ExpToLevel50);
        Assert.Equal(exp100, card.ExpToLevel100);
    }

    [Fact]
    public void ChanseyGivesTwoHpAndBlisseyTwoThenThreeFromGenerationFour()
    {
        foreach (var generation in Modern)
        {
            Assert.Equal("2 HP", TrainingFacts.Card(generation, Chansey)!.Yield);
        }

        Assert.Equal("2 HP", TrainingFacts.Card(3, Blissey)!.Yield);
        foreach (var generation in Modern.Skip(1))
        {
            Assert.Equal("3 HP", TrainingFacts.Card(generation, Blissey)!.Yield);
        }
    }

    [Fact]
    public void ASpeciesCanGiveTwoStatsAtOnce()
    {
        Assert.Equal("2 Sp. Atk, 1 Sp. Def", TrainingFacts.Card(3, Butterfree)!.Yield);
        Assert.Equal("3 Sp. Atk", TrainingFacts.Card(3, Mewtwo)!.Yield);
        Assert.Equal("None", TrainingFacts.YieldText(new EvSet(0, 0, 0, 0, 0, 0)));
    }

    [Fact]
    public void GenerationsOneAndTwoSayStatExperienceInsteadOfEvs()
    {
        foreach (var generation in new[] { 1, 2 })
        {
            var card = TrainingFacts.Card(generation, Chansey)!;
            Assert.True(card.UsesStatExp);
            Assert.Contains("stat experience", card.Yield);
        }

        Assert.False(TrainingFacts.Card(3, Chansey)!.UsesStatExp);
    }

    [Fact]
    public void GenerationTwoMentionsThatSpecialIsOneStatExperience()
    {
        Assert.Contains("Special", TrainingFacts.Card(2, Chansey)!.Yield);
        Assert.DoesNotContain("Special", TrainingFacts.Card(1, Chansey)!.Yield);
    }

    // Base experience and base friendship (V154-1, plans/V154-1.md): values from Bulbapedia's per-species tables.
    [Theory]
    [InlineData(1, 25, 82, null)]
    [InlineData(1, Chansey, 255, null)]
    [InlineData(2, 25, 82, 70)]
    [InlineData(2, Chansey, 255, 70)] // Generation 2 starts every species at 70; Chansey's 140 is a Generation 3 value
    [InlineData(3, 25, 82, 70)]
    [InlineData(3, Chansey, 255, 140)]
    [InlineData(5, Chansey, 395, 140)]
    [InlineData(3, Mewtwo, 220, 0)]
    [InlineData(5, Mewtwo, 306, 0)]
    public void BaseExperienceAndFriendshipMatchTheKnownTables(int generation, int species, int baseExp, int? friendship)
    {
        var card = TrainingFacts.Card(generation, species)!;

        Assert.Equal(baseExp, card.BaseExp);
        Assert.Equal(friendship, card.BaseFriendship);
    }

    [Fact]
    public void BaseExperienceChangesBetweenGenerationsAndGenerationOneHasNoFriendship()
    {
        Assert.NotEqual(TrainingFacts.Card(4, 25)!.BaseExp, TrainingFacts.Card(7, 25)!.BaseExp);
        Assert.Null(TrainingFacts.Card(1, 25)!.BaseFriendship);
        Assert.NotNull(TrainingFacts.Card(2, 25)!.BaseFriendship);
    }

    [Fact]
    public void AMissingSpeciesGivesNoCard()
    {
        Assert.Null(TrainingFacts.Card(1, 152));
        Assert.Null(TrainingFacts.Card(3, 0));
        Assert.Null(TrainingFacts.Card(8, 1));
    }

    [Fact]
    public void TheCatalogueListsTrainingFactsAsAComfortOnTheGamePage()
    {
        var feature = FeatureCatalogue.Find("reference-training");

        Assert.NotNull(feature);
        Assert.Equal(FeatureHome.GamePage, feature.Home);
        Assert.Equal(FeatureKind.Comfort, feature.Kind);
    }
}
