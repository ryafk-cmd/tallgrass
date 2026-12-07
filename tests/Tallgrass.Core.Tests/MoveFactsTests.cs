using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V155-3: type, power and PP beside a move on the Pokemon reference card (plans/V155-3.md).</summary>
public class MoveFactsTests
{
    private const int Bite = 44;
    private const int Thunderbolt = 85;
    private const int Encore = 227;
    private const int Curse = 174;
    private const int Pikachu = 25;

    [Fact]
    public void BiteIsNormalWith60PowerInGen1AndDarkWith60InGen2()
    {
        // V164-2: Red's own table says 60 (the battle helper's 20 was wrong, plans/V164-1.md).
        Assert.Equal(new MoveFacts("Normal", 60, 25, "100"), MoveFacts.For(1, Bite));
        Assert.Equal(new MoveFacts("Dark", 60, 25, "100"), MoveFacts.For(2, Bite));
        Assert.Equal(new MoveFacts("Dark", 60, 25, "100"), MoveFacts.For(3, Bite));
    }

    [Fact]
    public void SelfDestructAndExplosionAre130And170InGen1AndTheLaterPowersAfter()
    {
        Assert.Equal(130, MoveFacts.For(1, 120)!.Power);
        Assert.Equal(170, MoveFacts.For(1, 153)!.Power);
        Assert.Equal(200, MoveFacts.For(2, 120)!.Power);
        Assert.Equal(250, MoveFacts.For(3, 153)!.Power);
    }

    [Fact]
    public void ThunderboltHasTypePowerAndPpInEveryGeneration()
    {
        Assert.Equal("Electric · Pow 95 · 15 PP", MoveFacts.For(1, Thunderbolt)!.Text);
        Assert.Equal("Electric · Pow 95 · 15 PP", MoveFacts.For(3, Thunderbolt)!.Text);
        Assert.Equal("Pow 95 · 15 PP", MoveFacts.For(3, Thunderbolt)!.Detail); // V156-3: the type is a chip, the rest is this line
        Assert.Equal("Pow 95 · 15 PP", MoveFacts.For(5, Thunderbolt)!.Detail); // V164-2: power for Gens 4-7 too
        Assert.Equal("Pow 90 · 15 PP", MoveFacts.For(6, Thunderbolt)!.Detail);
        Assert.Equal("Pow 90 · Acc 100 · 15 PP", MoveFacts.For(7, Thunderbolt)!.DetailWithAccuracy);
    }

    [Fact]
    public void AccuracyShowsADashForANeverMissMoveAndTheEarlierGamesThatDiffer()
    {
        const int Swift = 129;
        const int Hypnosis = 95;
        const int NaturePower = 267;
        Assert.Equal("Pow 60 · Acc — · 20 PP", MoveFacts.For(4, Swift)!.DetailWithAccuracy);
        Assert.Equal("Acc 60 (D/P 70) · 20 PP", MoveFacts.For(4, Hypnosis)!.DetailWithAccuracy);
        Assert.Equal("Acc 95 (FR/LG —) · 20 PP", MoveFacts.For(3, NaturePower)!.DetailWithAccuracy);
        Assert.Equal("20 PP", MoveFacts.For(4, Hypnosis)!.Detail); // without the toggle the line is as before
    }

    [Fact]
    public void AMoveThatDoesNotExistInTheGenerationHasNoFacts()
    {
        Assert.Null(MoveFacts.For(1, Encore));
        Assert.NotNull(MoveFacts.For(2, Encore));
        Assert.Null(MoveFacts.For(0, Bite));
        Assert.Null(MoveFacts.For(8, Bite));
        Assert.Null(MoveFacts.For(1, 0));
        Assert.Null(MoveFacts.For(1, 9999));
    }

    [Fact]
    public void CurseIsTheTypelessMoveUntilGenerationFiveWhenItBecomesGhost()
    {
        Assert.Equal("???", MoveFacts.For(2, Curse)!.Type);
        Assert.Equal("???", MoveFacts.For(4, Curse)!.Type);
        Assert.Equal("Ghost", MoveFacts.For(5, Curse)!.Type);
    }

    [Fact]
    public void AStatusMoveShowsNoPower()
    {
        const int Growl = 45;
        Assert.Equal("Normal · 40 PP", MoveFacts.For(3, Growl)!.Text);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    [InlineData(5)]
    [InlineData(7)]
    public void EveryLevelUpMoveOnTheCardCarriesFacts(int generation)
    {
        var card = PokemonReference.Card(generation, Pikachu, revealSpoilers: true)!;

        Assert.NotEmpty(card.Moves!);
        Assert.All(card.Moves!, m => Assert.NotNull(m.Facts));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    [InlineData(5)]
    [InlineData(7)]
    public void TeachableMachinesAndTutorsCarryFactsThatLineUpWithTheirMoves(int generation)
    {
        var set = TeachableMoves.For(generation, 1)!;

        Assert.NotEmpty(set.Machines);
        Assert.Equal(set.Machines.Count, set.MachineFacts!.Count);
        Assert.Equal(set.Tutors.Count, set.TutorFacts!.Count);
        for (var i = 0; i < set.Machines.Count; i++)
        {
            Assert.Equal(MoveFacts.For(generation, set.Machines[i].MoveId), set.MachineFacts[i]);
        }

        Assert.All(set.MachineFacts, f => Assert.NotNull(f));
    }

    [Fact]
    public void EmeraldTutorFactsFollowTheNameSortedTutorList()
    {
        var set = TeachableMoves.For(3, 1)!;
        var at = set.Tutors.ToList().IndexOf("Body Slam");

        Assert.True(at >= 0);
        Assert.Equal(MoveFacts.For(3, TeachableMoves.FindMove("Body Slam")), set.TutorFacts![at]);
    }

    [Fact]
    public void TheCatalogueListsMoveFactsAsAComfortOnTheGamePage()
    {
        var feature = FeatureCatalogue.Find("reference-move-facts");

        Assert.NotNull(feature);
        Assert.Equal(FeatureHome.GamePage, feature.Home);
        Assert.Equal(FeatureKind.Comfort, feature.Kind);
    }
}
