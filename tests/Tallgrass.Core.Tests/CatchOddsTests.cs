using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V151-3: the catch odds on the reference card, checked against cases worked by hand from the games' own formulas (plans/V151-3.md).</summary>
public class CatchOddsTests
{
    private const int Pidgey = 16;
    private const int Mewtwo = 150;

    [Fact]
    public void GenOneEasyPokemonAtFullHealthIsEightySixIn256()
    {
        var chance = CatchOdds.PerThrow(1, 255, CatchBall.Poke, 100, 100, CatchStatus.None);

        Assert.Equal(86 / 256.0, chance, 6);
    }

    [Fact]
    public void GenOneSleepAddsTheTwentyFiveFreeRolls()
    {
        var chance = CatchOdds.PerThrow(1, 255, CatchBall.Poke, 100, 100, CatchStatus.Asleep);

        Assert.Equal((25 + 231 * 86 / 256.0) / 256, chance, 6);
        Assert.Equal(0.4008, chance, 3);
    }

    [Fact]
    public void GenTwoMatchesTheByteMathAndSleepAddsTen()
    {
        Assert.Equal(86 / 256.0, CatchOdds.PerThrow(2, 255, CatchBall.Poke, 100, 100, CatchStatus.None), 6);
        Assert.Equal(96 / 256.0, CatchOdds.PerThrow(2, 255, CatchBall.Poke, 100, 100, CatchStatus.Asleep), 6);
    }

    [Fact]
    public void GenTwoIgnoresPoisonBurnAndParalysis()
    {
        var none = CatchOdds.PerThrow(2, 45, CatchBall.Great, 100, 50, CatchStatus.None);

        Assert.Equal(none, CatchOdds.PerThrow(2, 45, CatchBall.Great, 100, 50, CatchStatus.Other));
    }

    [Fact]
    public void GenThreeRateFortyFiveAtFullHealthIsTheFourCheckChain()
    {
        var chance = CatchOdds.PerThrow(3, 45, CatchBall.Poke, 100, 100, CatchStatus.None);

        Assert.Equal(Math.Pow(32767 / 65536.0, 4), chance, 9);
        Assert.Equal(chance, CatchOdds.PerThrow(4, 45, CatchBall.Poke, 100, 100, CatchStatus.None));
    }

    [Fact]
    public void GenThreeOddsOf255OrMoreAlwaysCatch()
    {
        Assert.Equal(1.0, CatchOdds.PerThrow(3, 255, CatchBall.Ultra, 100, 1, CatchStatus.None));
    }

    [Fact]
    public void ABetterBallOrAWeakerPokemonNeverLowersTheChance()
    {
        foreach (var generation in new[] { 1, 2, 3, 4 })
        {
            var poke = CatchOdds.PerThrow(generation, 45, CatchBall.Poke, 100, 1, CatchStatus.None);
            var ultra = CatchOdds.PerThrow(generation, 45, CatchBall.Ultra, 100, 1, CatchStatus.None);
            var full = CatchOdds.PerThrow(generation, 45, CatchBall.Poke, 100, 100, CatchStatus.None);

            Assert.True(ultra >= poke, "gen " + generation);
            Assert.True(poke >= full, "gen " + generation);
        }
    }

    [Fact]
    public void BadInputsAndUnverifiedGenerationsGiveNaN()
    {
        Assert.True(double.IsNaN(CatchOdds.PerThrow(5, 45, CatchBall.Poke, 100, 100, CatchStatus.None)));
        Assert.True(double.IsNaN(CatchOdds.PerThrow(3, 45, CatchBall.Poke, 100, 0, CatchStatus.None)));
        Assert.True(double.IsNaN(CatchOdds.PerThrow(3, 0, CatchBall.Poke, 100, 100, CatchStatus.None)));
        Assert.True(double.IsNaN(CatchOdds.PerThrow(3, 45, CatchBall.Poke, 100, 101, CatchStatus.None)));
    }

    [Fact]
    public void GenOneAtOneHpAsleepIsTheTwentyFiveFreeRollsPlusTheCatchRateRolls()
    {
        // Rate 45, 100 max HP, 1 HP: W is over 255 so the second roll always passes; Rand1 under 25 catches, 25-70 passes the rate check.
        Assert.Equal(71 / 256.0, CatchOdds.PerThrow(1, 45, CatchBall.Poke, 100, 1, CatchStatus.Asleep), 6);
    }

    [Fact]
    public void GenTwoAtOneHpAsleepFollowsTheByteMath()
    {
        // a 45, m3 300 -> 75, h2 2 -> 0 -> 1, q = 45 * 74 / 75 = 44, asleep +10 = 54, (54 + 1) / 256.
        Assert.Equal(55 / 256.0, CatchOdds.PerThrow(2, 45, CatchBall.Poke, 100, 1, CatchStatus.Asleep), 6);
    }

    [Fact]
    public void GenTwoOverThreeHundredFortyOneHpUsesTheQuarterByteMath()
    {
        // 400 HP at full health: m3 1200 -> 300 (low byte 44), h2 800 -> 200, (44 - 200) & 255 = 100, q = 45 * 100 / 44 = 102.
        Assert.Equal(103 / 256.0, CatchOdds.PerThrow(2, 45, CatchBall.Poke, 400, 400, CatchStatus.None), 6);
    }

    [Fact]
    public void GenThreeWithCatchRateThreeAtFullHealthIsUnderHalfAPercent()
    {
        // odds = 3 * 100 / 300 = 1; b = 1048560 / isqrt(isqrt(16711680)) = 1048560 / 63 = 16643; four checks.
        Assert.Equal(Math.Pow(16643 / 65536.0, 4), CatchOdds.PerThrow(3, 3, CatchBall.Poke, 100, 100, CatchStatus.None), 9);
    }

    [Fact]
    public void AnUnknownChanceReadsAsUnknownNotAsLessThanOnePercent()
    {
        Assert.Equal("unknown", CatchOdds.Percent(double.NaN));
    }

    [Fact]
    public void ThePercentTextNeverRoundsToACertaintyOrToZero()
    {
        Assert.Equal("100%", CatchOdds.Percent(1));
        Assert.Equal("99%", CatchOdds.Percent(0.996));
        Assert.Equal("34%", CatchOdds.Percent(86 / 256.0));
        Assert.Equal("less than 1%", CatchOdds.Percent(0.003));
        Assert.Equal("0%", CatchOdds.Percent(0));
    }

    [Fact]
    public void TheCardHasThreeBallRowsForAVerifiedGeneration()
    {
        var card = CatchOdds.Card(3, Pidgey);

        Assert.NotNull(card);
        Assert.Equal(255, card.CatchRate);
        Assert.NotNull(card.Rows);
        Assert.Equal(["Poké Ball", "Great Ball", "Ultra Ball"], card.Rows.Select(r => r.Ball));
        Assert.All(card.Rows, r => Assert.True(r.LowAsleep >= r.Low && r.Low >= r.Full));
    }

    [Fact]
    public void ALegendaryIsHardAtFullHealth()
    {
        var card = CatchOdds.Card(3, Mewtwo);

        Assert.NotNull(card);
        Assert.Equal(3, card.CatchRate);
        Assert.True(card.Rows![0].Full < 0.01);
    }

    [Fact]
    public void AnUnverifiedGenerationShowsOnlyTheCatchRate()
    {
        var card = CatchOdds.Card(5, Pidgey);

        Assert.NotNull(card);
        Assert.Equal(255, card.CatchRate);
        Assert.Null(card.Rows);
        Assert.False(CatchOdds.Verified(5));
    }

    [Fact]
    public void ASpeciesThatDoesNotExistInTheGenerationHasNoCard()
    {
        Assert.Null(CatchOdds.Card(1, Mewtwo + 5));
        Assert.Null(CatchOdds.Card(3, 0));
    }

    [Fact]
    public void TheCatalogueListsCatchOddsAsAComfortOnTheGamePage()
    {
        var feature = FeatureCatalogue.Find("reference-catch-odds");

        Assert.NotNull(feature);
        Assert.Equal(FeatureHome.GamePage, feature.Home);
        Assert.Equal(FeatureKind.Comfort, feature.Kind);
    }
}
