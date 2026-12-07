using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V152-1: weak to, resists and immune to on the reference card, checked against matchups worked by hand from each generation's type chart (plans/V152-1.md).</summary>
public class TypeMatchupsTests
{
    private const int Pidgey = 16, Clefairy = 35, Gyarados = 130, Skarmory = 227, Steelix = 208;
    private const int Fighting = 1, Ground = 4, Rock = 5, Bug = 6, Ghost = 7, Fire = 9, Water = 10, Electric = 12, Poison = 3, Grass = 11, Ice = 14, Dragon = 15;

    private static (int Type, double Multiplier)[] Pairs(IReadOnlyList<TypeMatchup> list) => [.. list.Select(x => (x.Type, x.Multiplier))];

    [Fact]
    public void ADualTypeStacksTheMultipliersSoWaterFlyingTakesFourTimesFromElectric()
    {
        var card = TypeMatchups.Card(3, Gyarados)!;

        Assert.Equal([(Electric, 4.0), (Rock, 2.0)], Pairs(card.Weak));
        Assert.Equal([(Ground, 0.0)], Pairs(card.Immune));
        Assert.Equal([Fighting, Bug, 8, Fire, Water], card.Resists.Select(x => x.Type));
    }

    [Fact]
    public void TheQuarterGroupComesBeforeTheHalfGroupAndImmunitiesStayApart()
    {
        var card = TypeMatchups.Card(3, Skarmory)!;

        Assert.Equal([(Fire, 2.0), (Electric, 2.0)], Pairs(card.Weak));
        Assert.Equal([Poison, Ground], card.Immune.Select(x => x.Type));
        Assert.Equal(0.25, card.Resists[0].Multiplier);
        Assert.Contains(card.Resists, x => x is { Type: Grass, Multiplier: 0.25 });
        Assert.DoesNotContain(card.Resists, x => x.Multiplier == 0);
    }

    [Fact]
    public void GenOneHasNoDarkOrSteelAndTheOldFlyingChart()
    {
        var card = TypeMatchups.Card(1, Pidgey)!;

        Assert.Equal([(Rock, 2.0), (Electric, 2.0), (Ice, 2.0)], Pairs(card.Weak));
        Assert.Equal([Ground, Ghost], card.Immune.Select(x => x.Type));
        Assert.DoesNotContain(card.Weak.Concat(card.Resists).Concat(card.Immune), x => x.Type is TypeChart.Steel or TypeChart.Dark or TypeChart.Fairy);
    }

    [Fact]
    public void FairyExistsOnlyFromGenerationSixSoClefairyIsNormalBeforeThat()
    {
        var gen5 = TypeMatchups.Card(5, Clefairy)!;
        var gen6 = TypeMatchups.Card(6, Clefairy)!;

        Assert.Equal([(Fighting, 2.0)], Pairs(gen5.Weak));
        Assert.Equal([Ghost], gen5.Immune.Select(x => x.Type));
        Assert.Equal([Poison, TypeChart.Steel], gen6.Weak.Select(x => x.Type));
        Assert.Equal([Dragon], gen6.Immune.Select(x => x.Type));
        Assert.DoesNotContain(gen5.Weak.Concat(gen5.Resists), x => x.Type == TypeChart.Fairy);
    }

    [Fact]
    public void SteelStoppedResistingGhostAndDarkInGenerationSix()
    {
        var gen5 = TypeMatchups.Card(5, Steelix)!;
        var gen6 = TypeMatchups.Card(6, Steelix)!;

        Assert.Contains(gen5.Resists, x => x.Type == Ghost);
        Assert.Contains(gen5.Resists, x => x.Type == TypeChart.Dark);
        Assert.DoesNotContain(gen6.Resists, x => x.Type is Ghost or TypeChart.Dark);
    }

    [Fact]
    public void ASpeciesTheGenerationDoesNotHaveGivesNoCard()
    {
        Assert.Null(TypeMatchups.Card(3, 0));
        Assert.Null(TypeMatchups.Card(1, 152));
        Assert.Null(TypeMatchups.Card(5, 650));
    }

    [Fact]
    public void TheCatalogueListsTheMatchupsAsAComfortOnTheGamePage()
    {
        var feature = FeatureCatalogue.Find("reference-matchups");

        Assert.NotNull(feature);
        Assert.Equal(FeatureHome.GamePage, feature.Home);
        Assert.Equal(FeatureKind.Comfort, feature.Kind);
    }
}
