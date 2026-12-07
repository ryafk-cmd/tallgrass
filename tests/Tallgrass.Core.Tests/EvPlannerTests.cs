using PKHeX.Core;
using Tallgrass.Core;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V147-2: the EV planner reads what each species gives per generation (3 to 7), how many EVs a Pokemon has left
/// (252 per stat, 510 in all), where to train a stat (wild spots where a route table exists, otherwise example species) and tips.</summary>
public sealed class EvPlannerTests
{
    [Theory]
    [InlineData(3, 263, EvStat.Speed)] // Zigzagoon
    [InlineData(4, 399, EvStat.Hp)] // Bidoof
    [InlineData(5, 504, EvStat.Attack)] // Patrat
    [InlineData(6, 661, EvStat.Speed)] // Fletchling
    [InlineData(7, 734, EvStat.Attack)] // Yungoos
    public void YieldReadsEachGenerationsTable(int generation, int species, EvStat stat)
    {
        var y = EvPlanner.Yield(generation, species);

        Assert.NotNull(y);
        Assert.Equal(1, y[stat]);
        Assert.Equal(1, y.Total);
    }

    [Theory]
    [InlineData(2, 19)]
    [InlineData(8, 19)]
    [InlineData(3, 0)]
    [InlineData(3, 400)] // Bibarel is not in the Gen 3 table
    public void YieldIsNullOutsideTheGenerationOrItsSpecies(int generation, int species) =>
        Assert.Null(EvPlanner.Yield(generation, species));

    [Fact]
    public void LeftIsCappedAt252PerStatAnd510InAll()
    {
        var fresh = Ev(new EvSet(0, 0, 0, 0, 0, 0));
        Assert.Equal(252, fresh.Left(EvStat.Speed));
        Assert.Equal(510, fresh.LeftTotal);
        Assert.False(fresh.Full);

        var half = Ev(new EvSet(0, 252, 0, 0, 0, 120));
        Assert.Equal(132, half.Left(EvStat.Speed));
        Assert.Equal(0, half.Left(EvStat.Attack));
        Assert.Equal(138, half.LeftTotal);
        Assert.Equal(138, half.Left(EvStat.Hp)); // the 510 total caps it below 252

        var full = Ev(new EvSet(6, 252, 0, 0, 0, 252));
        Assert.True(full.Full);
        Assert.All(EvPlanner.Stats, s => Assert.Equal(0, full.Left(s)));
    }

    [Fact]
    public void LoadSkipsEggsCountsGenOneAndTwoAsStatExpAndUnreadableAsSkipped()
    {
        var zig = Pk(new PK3(), 263, 20);
        zig.EV_SPE = 40;
        zig.EV_HP = 4;
        var egg = Pk(new PK3(), 263, 5);
        egg.IsEgg = true;
        var red = Pk(new PK1(), 25, 30);
        var bidoof = Pk(new PK4(), 399, 10);
        var pool = new (TeamPoolMon Mon, PKM? Pk)[]
        {
            (Mon("zig"), zig), (Mon("egg"), egg), (Mon("gen1"), red), (Mon("bad"), null), (Mon("bidoof"), bidoof),
            (new TeamPoolMon("empty", new DexHolding(0, false, true, "Test")), null),
        };

        var result = EvPlanner.Load(pool.Select(p => p.Mon), m => pool.Single(p => p.Mon == m).Pk, (_, pk) => pk.Format == 3 ? GameVersion.E : GameVersion.HG);

        Assert.Equal(["bidoof", "zig"], result.Mons.Select(m => m.Mon.Key)); // by name: Bidoof, Zigzagoon
        Assert.Equal(1, result.StatExp);
        Assert.Equal(1, result.Skipped);
        var z = result.Mons[1];
        Assert.Equal(3, z.Generation);
        Assert.Equal(20, z.Level);
        Assert.Equal(GameVersion.E, z.Version);
        Assert.Equal(40, z.Evs[EvStat.Speed]);
        Assert.Equal(44, z.Evs.Total);
        Assert.Equal(466, z.LeftTotal);
        Assert.Equal(GameVersion.HG, result.Mons[0].Version);
    }

    [Fact]
    public void PlacesInEmeraldListWildZigzagoonForSpeed()
    {
        var places = EvPlanner.Places(EvStat.Speed, 3, GameVersion.E, max: 200);

        Assert.True(places.HasTable);
        Assert.Empty(places.Examples);
        var zig = Assert.Single(places.Spots, s => s.Species == 263);
        Assert.Equal("Zigzagoon", zig.Name);
        Assert.Equal(1, zig.Yield);
        Assert.False(string.IsNullOrEmpty(zig.Spot.Map));
        Assert.All(places.Spots, s => Assert.True(s.Yield > 0));
        Assert.Equal(places.Spots.Select(s => s.Yield).OrderByDescending(y => y), places.Spots.Select(s => s.Yield)); // most EVs first
        Assert.Equal(places.Spots.Count, places.Spots.Select(s => s.Species).Distinct().Count()); // one best spot per species
        Assert.InRange(EvPlanner.Places(EvStat.Speed, 3, GameVersion.E).Spots.Count, 1, 8);
    }

    [Fact]
    public void PlacesUseTheRouteTableOnlyForTheGamesOwnGeneration()
    {
        var places = EvPlanner.Places(EvStat.Speed, 4, GameVersion.E); // a .pk4 whose origin game is Emerald

        Assert.False(places.HasTable);
        Assert.Empty(places.Spots);
        Assert.All(places.Examples, e => Assert.InRange(e.Species, 387, 493));
    }

    [Fact]
    public void PlacesWithoutARouteTableGiveFirstStageExamplesOfThatGeneration()
    {
        var places = EvPlanner.Places(EvStat.Hp, 4, GameVersion.HG);

        Assert.False(places.HasTable);
        Assert.Empty(places.Spots);
        Assert.InRange(places.Examples.Count, 1, 8);
        Assert.All(places.Examples, e => Assert.InRange(e.Species, 387, 493));
        Assert.All(places.Examples, e => Assert.True(e.Yield > 0 && EvPlanner.Yield(4, e.Species)![EvStat.Hp] == e.Yield));
        Assert.DoesNotContain(places.Examples, e => e.Species == 400); // Bibarel evolves from Bidoof
        Assert.DoesNotContain(places.Examples, e => e.Species == 463); // Lickilicky evolves from Lickitung (Gen 1)
        Assert.DoesNotContain(places.Examples, e => e.Species == 492); // Shaymin is mythical, not a Pokemon to grind
        Assert.Equal(places.Examples.Select(e => e.Yield).OrderByDescending(y => y), places.Examples.Select(e => e.Yield));
        Assert.Empty(EvPlanner.Places(EvStat.Hp, 4, null).Spots);
    }

    [Theory]
    [InlineData(3, "Macho Brace")]
    [InlineData(4, "adds 4 Speed")]
    [InlineData(6, "adds 4 Speed")]
    [InlineData(7, "adds 8 Speed")]
    public void TipsNameTheItemForTheGeneration(int generation, string text)
    {
        var tips = EvPlanner.Tips(EvStat.Speed, generation);

        Assert.Equal(3, tips.Count);
        Assert.Contains("Carbos", tips[0]);
        Assert.Contains(text, tips[1]);
    }

    private static EvMon Ev(EvSet evs) => new(Mon("x"), 3, 50, GameVersion.E, evs);

    private static TeamPoolMon Mon(string key) => new(key, new DexHolding(key == "zig" || key == "egg" ? 263 : key == "bidoof" ? 399 : 25, false, true, "Test", 0, Spot: key));

    private static PKM Pk(PKM pk, int species, int level)
    {
        pk.Species = (ushort)species;
        pk.CurrentLevel = (byte)level;
        return pk;
    }
}
