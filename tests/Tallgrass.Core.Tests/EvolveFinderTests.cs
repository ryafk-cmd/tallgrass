using PKHeX.Core;
using Tallgrass.Core;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V144-3: the ready-to-evolve matcher lists Pokemon that reached their evolution level; stone, trade and friendship
/// evolutions are "waiting" with what they need, never ready; the branch follows form, gender and Wurmple's personality value.</summary>
public sealed class EvolveFinderTests
{
    [Fact]
    public void ALevelEvolutionIsReadyAtItsLevelAndNotBelow()
    {
        var pool = new[] { Mon("a", new PK3(), 4, 16), Mon("b", new PK3(), 4, 15), Mon("c", new PK3(), 6, 80) };

        var report = Find(pool);

        var candidate = Assert.Single(report.Ready);
        Assert.Equal("a", candidate.Mon.Key);
        Assert.Equal(16, candidate.Level);
        Assert.Equal("Charmeleon at level 16", Assert.Single(candidate.Steps).Text);
        Assert.Empty(report.Waiting); // Charmander 15 is not there yet; Charizard does not evolve
        Assert.Equal(3, report.Compared);
    }

    [Fact]
    public void TheFormDecidesTheEvolution()
    {
        var kanto = Mon("kanto", new PK7(), 52, 30);
        var alola = Mon("alola", new PK7(), 52, 30, form: 1);

        var report = Find([kanto, alola]);

        Assert.Equal("Persian at level 28", Assert.Single(Assert.Single(report.Ready).Steps).Text);
        var waiting = Assert.Single(report.Waiting);
        Assert.Equal("alola", waiting.Mon.Key);
        var step = Assert.Single(waiting.Steps);
        Assert.Equal(EvolveKind.Friendship, step.Kind);
        Assert.False(step.Ready);
        Assert.Equal("Persian with high friendship", step.Text);
    }

    [Fact]
    public void ASpeciesWithTwoBranchesListsTheReadyOneFirstAndTheItemOneAsNeeded()
    {
        var male = Mon("male", new PK4(), 281, 31, gender: 0);
        var female = Mon("female", new PK4(), 281, 31, gender: 1);
        var young = Mon("young", new PK4(), 281, 25, gender: 0);

        var report = Find([male, female, young]);

        Assert.Equal(["female", "male"], report.Ready.Select(c => c.Mon.Key).Order());
        var maleSteps = report.Ready.Single(c => c.Mon.Key == "male").Steps;
        Assert.Equal(["Gardevoir at level 30", "Gallade with Dawn Stone"], maleSteps.Select(s => s.Text));
        Assert.Equal([true, false], maleSteps.Select(s => s.Ready));
        Assert.Equal(EvolveKind.Item, maleSteps[1].Kind);
        Assert.Equal(["Gardevoir at level 30"], report.Ready.Single(c => c.Mon.Key == "female").Steps.Select(s => s.Text)); // no Gallade
        var waiting = Assert.Single(report.Waiting); // below 30, but a Dawn Stone would do it
        Assert.Equal("young", waiting.Mon.Key);
        Assert.Equal("Gallade with Dawn Stone", Assert.Single(waiting.Steps).Text);
    }

    [Fact]
    public void StoneAndTradeEvolutionsWaitAndAreNeverReady()
    {
        var pikachu = Mon("pikachu", new PK1(), 25, 50);
        var slowpoke = Mon("slowpoke", new PK2(), 79, 20);

        var report = Find([pikachu, slowpoke]);

        Assert.Empty(report.Ready);
        Assert.Equal(["pikachu", "slowpoke"], report.Waiting.Select(c => c.Mon.Key));
        var stone = Assert.Single(report.Waiting[0].Steps);
        Assert.Equal((EvolveKind.Item, "Raichu with Thunder Stone"), (stone.Kind, stone.Text));
        var trade = Assert.Single(report.Waiting[1].Steps); // Slowbro at 37 is not reached
        Assert.Equal(EvolveKind.Trade, trade.Kind);
        Assert.Equal("Slowking", trade.Name);
    }

    [Fact]
    public void WurmpleTakesTheBranchItsPersonalityValuePicks()
    {
        var silcoon = Mon("s", new PK3 { PID = 0x0000_1234 }, 265, 9);
        var cascoon = Mon("c", new PK3 { PID = 0x0009_1234 }, 265, 9);

        var report = Find([silcoon, cascoon]);

        Assert.Equal("Silcoon at level 7", Assert.Single(report.Ready.Single(c => c.Mon.Key == "s").Steps).Text);
        Assert.Equal("Cascoon at level 7", Assert.Single(report.Ready.Single(c => c.Mon.Key == "c").Steps).Text);
    }

    [Fact]
    public void UnreadablePokemonAreSkipped()
    {
        var mon = new TeamPoolMon("x", new DexHolding(4, false, true, "Vault", 20));

        var report = EvolveFinder.Find([mon, mon], _ => null);

        Assert.Empty(report.Ready);
        Assert.Equal(0, report.Compared);
        Assert.Equal(2, report.Skipped);
    }

    private static EvolveReport Find((TeamPoolMon Mon, PKM Pk)[] pool) =>
        EvolveFinder.Find(pool.Select(p => p.Mon), m => pool.Single(p => p.Mon == m).Pk);

    private static (TeamPoolMon Mon, PKM Pk) Mon(string key, PKM pk, int species, int level, byte form = 0, byte gender = 0)
    {
        pk.Species = (ushort)species;
        pk.Form = form;
        pk.Gender = gender;
        pk.CurrentLevel = (byte)level;
        return (new TeamPoolMon(key, new DexHolding(species, false, true, "Test", level)), pk);
    }
}
