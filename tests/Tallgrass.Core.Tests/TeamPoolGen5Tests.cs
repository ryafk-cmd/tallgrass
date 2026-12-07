using PKHeX.Core;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>V166-RL: a Gen 5 party record (220 bytes) is the size of a BK4 file; the pool must still read it back as a PK5 (the calculator took it for species 33537 and said "unsupported").</summary>
public class TeamPoolGen5Tests
{
    [Fact]
    public void AGen5PartyPokemonReadsBackAsAPk5AndFeedsTheCalculator()
    {
        var pk = new PK5 { Species = 612, CurrentLevel = 40, Move1 = 20 }; // Haxorus
        var holding = new DexHolding(612, false, true, "POKEMON BLACK", 40, Spot: "Party slot 1", Data: CollectionExport.PartyBytes(pk), Extension: pk.Extension);

        var back = TeamPool.Pokemon("", new TeamPoolMon(TeamPoolMon.KeyOf(holding), holding));

        Assert.IsType<PK5>(back);
        Assert.Equal(612, back!.Species);
        var side = DamageCalc.FromPokemon(back);
        Assert.NotNull(side);
        Assert.Equal(5, side!.Generation);
    }
}
