using PKHeX.Core;
using Tallgrass.Core;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V145-2: the friendship tracker reads each Pokemon's friendship (the handler's after a trade in Gen 6 and 7), marks a
/// friendship evolution ready at 220, lists 255s apart, and leaves out Gen 1 Pokemon and eggs, which have no friendship.</summary>
public sealed class FriendshipFinderTests
{
    [Fact]
    public void AFriendshipEvolutionIsReadyAt220AndGrowingBelow()
    {
        var pool = new[] { Mon("ready", new PK3(), 133, 20, 220), Mon("close", new PK3(), 133, 20, 219), Mon("far", new PK3(), 42, 25, 70) };

        var report = Find(pool);

        var ready = Assert.Single(report.Ready);
        Assert.Equal("ready", ready.Mon.Key);
        Assert.Equal(["Espeon with high friendship in the day", "Umbreon with high friendship at night"], ready.Evolutions.Select(s => s.Text));
        Assert.All(ready.Evolutions, s => Assert.True(s.Ready));
        Assert.Equal(["close", "far"], report.Growing.Select(e => e.Mon.Key)); // closest first
        Assert.Equal(1, report.Growing[0].ToEvolve);
        Assert.Equal("Crobat with high friendship", Assert.Single(report.Growing[1].Evolutions).Text);
        Assert.False(report.Growing[1].Ready);
        Assert.Equal(3, report.Compared);
    }

    [Fact]
    public void MaximumFriendshipIsListedApartAndEveryoneElseHighestFirst()
    {
        var pool = new[]
        {
            Mon("max", new PK4(), 6, 50, 255), Mon("low", new PK4(), 16, 5, 70), Mon("mid", new PK4(), 9, 40, 150),
            Mon("golbat", new PK4(), 42, 30, 255),
        };

        var report = Find(pool);

        Assert.Equal("max", Assert.Single(report.AtMax).Mon.Key);
        Assert.True(report.AtMax[0].AtMax);
        Assert.Equal("golbat", Assert.Single(report.Ready).Mon.Key); // at 255 but it evolves: ready, not "at maximum"
        Assert.Equal(["mid", "low"], report.Others.Select(e => e.Mon.Key));
        Assert.Equal([150, 70], report.Others.Select(e => e.Friendship));
        Assert.Empty(report.Growing);
    }

    [Fact]
    public void GenTwoReadsItsFriendshipByte()
    {
        var pichu = Mon("pichu", new PK2(), 172, 10, 230);

        var report = Find([pichu]);

        var entry = Assert.Single(report.Ready);
        Assert.Equal(230, entry.Friendship);
        Assert.Equal("Pikachu with high friendship", Assert.Single(entry.Evolutions).Text);
    }

    [Fact]
    public void AfterATradeTheHandlersFriendshipCountsAndTheFormDecides()
    {
        var riolu = new PK7 { OriginalTrainerFriendship = 100, HandlingTrainerFriendship = 230, CurrentHandler = 1 };
        var kantoMeowth = Mon("kanto", new PK7(), 52, 20, 230);
        var alolaMeowth = Mon("alola", new PK7(), 52, 20, 230, form: 1);

        var report = Find([Mon("riolu", riolu, 447, 20, null), kantoMeowth, alolaMeowth]);

        Assert.Equal(["alola", "riolu"], report.Ready.Select(e => e.Mon.Key).Order());
        var lucario = report.Ready.Single(e => e.Mon.Key == "riolu");
        Assert.Equal(230, lucario.Friendship);
        Assert.Equal("Lucario with high friendship in the day", Assert.Single(lucario.Evolutions).Text);
        Assert.Equal("kanto", Assert.Single(report.Others).Mon.Key); // Kanto Meowth evolves by level, not friendship
    }

    [Fact]
    public void GenOnePokemonAndEggsHaveNoFriendshipAndUnreadableFilesAreSkipped()
    {
        var egg = new PK3 { IsEgg = true };
        var pool = new[] { Mon("gen1", new PK1(), 25, 20, null), Mon("egg", egg, 133, 5, 10), Mon("ok", new PK3(), 25, 20, 70) };
        var unreadable = new TeamPoolMon("x", new DexHolding(4, false, true, "Vault", 20));

        var report = FriendshipFinder.Find([.. pool.Select(p => p.Mon), unreadable], m => pool.SingleOrDefault(p => p.Mon == m).Pk);

        Assert.Equal(1, report.Compared);
        Assert.Equal(2, report.NoFriendship);
        Assert.Equal(1, report.Skipped);
        Assert.Equal("ok", Assert.Single(report.Others).Mon.Key);
    }

    [Fact]
    public void GenTwoFriendshipEvolutionsAreNotLevelEvolutionsOnReadyToEvolve()
    {
        // PKHeX's Gen 2 table stores them as a level-up at level 0; Ready to evolve called a Gen 2 Golbat "ready" before V145-2.
        var golbat = Mon("golbat", new PK2(), 42, 30, 70);
        var eevee = Mon("eevee", new PK2(), 133, 20, 70);

        var report = EvolveFinder.Find([golbat.Mon, eevee.Mon], m => m == golbat.Mon ? golbat.Pk : eevee.Pk);

        Assert.Empty(report.Ready);
        var steps = report.Waiting.SelectMany(c => c.Steps).Where(s => s.Kind == EvolveKind.Friendship).Select(s => s.Text);
        Assert.Equal(["Crobat with high friendship", "Espeon with high friendship in the day", "Umbreon with high friendship at night"], steps.Order());
    }

    private static FriendshipReport Find((TeamPoolMon Mon, PKM Pk)[] pool) =>
        FriendshipFinder.Find(pool.Select(p => p.Mon), m => pool.Single(p => p.Mon == m).Pk);

    private static (TeamPoolMon Mon, PKM Pk) Mon(string key, PKM pk, int species, int level, int? friendship, byte form = 0)
    {
        pk.Species = (ushort)species;
        pk.Form = form;
        pk.CurrentLevel = (byte)level;
        if (friendship is { } f)
        {
            pk.CurrentFriendship = (byte)f;
        }

        return (new TeamPoolMon(key, new DexHolding(species, false, true, "Test", level)), pk);
    }
}
