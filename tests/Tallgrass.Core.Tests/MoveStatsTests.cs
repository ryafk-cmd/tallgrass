using PKHeX.Core;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V164-2: move power and accuracy per generation from the games' own tables (plans/V164-1.md "Verification method").</summary>
public class MoveStatsTests
{
    // 20 moves per generation where the game table and pokeemerald-expansion agree: "id:power/accuracy", "-" = none.
    // Covers damaging, status, never-miss, two-hit, fixed-damage, variable-power and generation-changed moves
    // (Thunderbolt 95 -> 90 in Gen 6, Crabhammer accuracy 85 -> 90 in Gen 5, Dig 100 -> 60 in Gen 2 -> 80 in Gen 4).
    [Theory]
    [InlineData(1, "1:40/100 17:35/100 24:30/100 38:100/100 41:25/100 44:60/100 45:-/100 49:-/90 59:120/90 63:150/90 67:50/90 69:-/100 85:95/100 87:120/70 91:100/100 92:-/85 120:130/100 129:60/- 152:90/85 153:170/100")]
    [InlineData(2, "1:40/100 17:60/100 24:30/100 38:120/100 44:60/100 47:-/55 59:120/70 67:50/90 85:95/100 91:60/100 129:60/- 152:90/85 153:250/100 155:50/90 175:-/100 200:90/100 202:60/100 216:-/100 247:80/100 92:-/85")]
    [InlineData(3, "1:40/100 19:70/95 24:30/100 41:25/100 47:-/55 53:95/100 63:150/90 67:-/100 69:-/100 85:95/100 91:60/100 152:90/85 153:250/100 155:50/90 175:-/100 200:90/100 261:-/75 283:-/100 332:60/- 92:-/85")]
    [InlineData(4, "1:40/100 19:90/95 24:30/100 47:-/55 53:95/100 56:120/80 63:150/90 69:-/100 85:95/100 91:80/100 129:60/- 152:90/85 200:120/100 202:60/100 247:80/100 261:-/75 332:60/- 411:120/70 92:-/85 126:120/85")]
    [InlineData(5, "1:40/100 17:60/100 24:30/100 47:-/55 53:95/100 58:95/100 63:150/90 69:-/100 85:95/100 87:120/70 91:80/100 129:60/- 152:90/90 202:75/100 247:80/100 261:-/75 332:60/- 411:120/70 92:-/90 126:120/85")]
    [InlineData(6, "1:40/100 17:60/100 47:-/55 53:90/100 56:110/80 57:90/100 58:90/100 59:110/70 63:150/90 69:-/100 85:90/100 87:110/70 129:60/- 152:100/90 202:75/100 261:-/85 411:120/70 585:95/100 92:-/90 126:110/85")]
    [InlineData(7, "1:40/100 15:50/95 47:-/55 53:90/100 56:110/80 63:150/90 69:-/100 71:20/100 85:90/100 94:90/100 129:60/- 152:100/90 200:120/100 247:80/100 332:60/- 411:120/70 585:95/100 662:80/100 663:85/100 717:-/90")]
    public void SpotCheckMovesMatchBothSources(int generation, string pins)
    {
        foreach (var pin in pins.Split(' '))
        {
            var id = int.Parse(pin[..pin.IndexOf(':')], System.Globalization.CultureInfo.InvariantCulture);
            var stat = MoveStats.Get(generation, id);
            Assert.NotNull(stat);
            Assert.Equal(pin, $"{id}:{Show(stat.Power)}/{Show(stat.Accuracy)}");
        }
    }

    // Where the game table and expansion disagree, the game wins (plans/V164-1.md "Sources per generation").
    [Theory]
    [InlineData(4, 193, null)] // Foresight: the game never rolls, expansion says 100
    [InlineData(6, 576, null)] // Topsy-Turvy: the same
    [InlineData(7, 576, null)]
    [InlineData(2, 135, 100)] // Soft-Boiled: Crystal rolls 100, expansion says never
    [InlineData(3, 233, 100)] // Vital Throw: Emerald stores 100
    [InlineData(3, 267, 95)] // Nature Power: Emerald 95 (FireRed none, below)
    public void TheGameTableWinsWhereTheSourcesDisagree(int generation, int moveId, int? accuracy)
    {
        Assert.Equal(accuracy, MoveStats.Get(generation, moveId)!.Accuracy);
    }

    [Fact]
    public void EveryMoveTheGenerationHasCarriesARow()
    {
        var contexts = new[] { EntityContext.Gen1, EntityContext.Gen2, EntityContext.Gen3, EntityContext.Gen4, EntityContext.Gen5, EntityContext.Gen6, EntityContext.Gen7 };
        for (var generation = 1; generation <= 7; generation++)
        {
            var pp = MoveInfo.GetPPTable(contexts[generation - 1]).ToArray();
            var missing = Enumerable.Range(1, pp.Length - 1).Where(id => pp[id] > 0 && MoveStats.Get(generation, id) is null).ToList();
            Assert.True(missing.Count == 0, $"Gen {generation} has no row for moves {string.Join(", ", missing)}");
        }
    }

    [Fact]
    public void EarlierGamesThatDifferAreListedAsSplitsWithTheSamePower()
    {
        const int Hypnosis = 95;
        const int NaturePower = 267;

        Assert.Equal([("D/P", new MoveStats.Stat(null, 70))], MoveStats.Splits(4, Hypnosis));
        Assert.Equal([("FR/LG", new MoveStats.Stat(null, null))], MoveStats.Splits(3, NaturePower));
        Assert.Empty(MoveStats.Splits(4, 85));
        Assert.Empty(MoveStats.Splits(5, Hypnosis));
        for (var generation = 1; generation <= 7; generation++)
        {
            for (var id = 1; id <= 728; id++)
            {
                foreach (var (_, split) in MoveStats.Splits(generation, id))
                {
                    Assert.Equal(MoveStats.Get(generation, id)!.Power, split.Power); // the facts line only notes accuracy splits
                }
            }
        }
    }

    [Fact]
    public void NoRowOutsideGensOneToSevenOrPastTheirLastMove()
    {
        Assert.Null(MoveStats.Get(0, 1));
        Assert.Null(MoveStats.Get(8, 1));
        Assert.Null(MoveStats.Get(1, 166));
        Assert.NotNull(MoveStats.Get(7, 728));
        Assert.Null(MoveStats.Get(7, 729));
    }

    // V164-1 found the battle helper's Gen 1 table wrong for four moves; the Learns list showed them until V164-2.
    [Theory]
    [InlineData(17, 35)]
    [InlineData(38, 100)]
    [InlineData(44, 60)]
    [InlineData(91, 100)]
    [InlineData(120, 130)]
    [InlineData(153, 170)]
    public void BattleMovesGen1PowerMatchesRed(int moveId, int power)
    {
        Assert.Equal(power, BattleMoves.Power(moveId, 1));
        Assert.Equal(power, MoveStats.Get(1, moveId)!.Power);
    }

    // V164-RL (review minor 9): the battle helper's table (BattleMoves, Gen 2-3 power) and the reference table (MoveStats) are two sources.
    // They agree on every move except the ones the helper sizes differently on purpose: two-hit moves hold their total (Double Kick,
    // Twineedle, Bonemerang: twice the per-hit power the reference shows) and moves whose power depends on something it does not read
    // are 0 (Low Kick in Gen 2, Triple Kick, Beat Up, Spit Up).
    [Fact]
    public void TheBattleHelperPowerAgreesWithTheReferencePowerForGens2And3()
    {
        var diffs = new List<string>();
        foreach (var generation in new[] { 2, 3 })
        {
            for (var id = 1; id <= (generation == 2 ? 251 : BattleMoves.MaxMove); id++)
            {
                var helper = BattleMoves.Power(id, generation);
                var reference = MoveStats.Get(generation, id)?.Power ?? 0;
                if (helper != reference)
                {
                    diffs.Add($"g{generation} {id}: helper {helper} ref {reference}");
                }
            }
        }

        Assert.Equal(
            ["g2 24: helper 60 ref 30", "g2 41: helper 50 ref 25", "g2 67: helper 0 ref 50", "g2 155: helper 100 ref 50", "g2 167: helper 0 ref 10", "g2 251: helper 0 ref 10",
             "g3 24: helper 60 ref 30", "g3 41: helper 50 ref 25", "g3 155: helper 100 ref 50", "g3 167: helper 0 ref 10", "g3 251: helper 0 ref 10", "g3 255: helper 0 ref 100"],
            diffs);
    }

    private static string Show(int? value) => value?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "-";
}
