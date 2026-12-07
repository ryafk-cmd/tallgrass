using PKHeX.Core;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>V167-RL: Gen 6 and 7 party records read back from the pool as the right format and feed the calculator with their own ability and item.</summary>
public class TeamPoolGen67Tests
{
    [Theory]
    [InlineData(6, "pk6")]
    [InlineData(7, "pk7")]
    public void AGen6Or7PartyPokemonReadsBackAndFeedsTheCalculator(int generation, string extension)
    {
        PKM pk = generation == 6
            ? new PK6 { Species = 445, CurrentLevel = 50, Ability = DamageCalc.HugePower, HeldItem = DamageCalc.LifeOrb, Move1 = 89 }
            : new PK7 { Species = 445, CurrentLevel = 50, Ability = DamageCalc.HugePower, HeldItem = DamageCalc.LifeOrb, Move1 = 89 };
        var holding = new DexHolding(445, false, true, "POKEMON GAME", 50, Spot: "Party slot 1", Data: CollectionExport.PartyBytes(pk), Extension: extension);

        var back = TeamPool.Pokemon("", new TeamPoolMon(TeamPoolMon.KeyOf(holding), holding));

        Assert.NotNull(back);
        Assert.Equal(generation, back!.Format);
        var side = DamageCalc.FromPokemon(back);
        Assert.NotNull(side);
        Assert.Equal(generation, side!.Generation);
        Assert.Equal(DamageCalc.HugePower, side.Ability);
        Assert.Equal(DamageCalc.LifeOrb, side.Item);
        Assert.Equal("Ability Huge Power, holds Life Orb.", side.AbilityItemText);
        Assert.Equal("Ability Huge Power.", side.AbilityText);
    }
}
