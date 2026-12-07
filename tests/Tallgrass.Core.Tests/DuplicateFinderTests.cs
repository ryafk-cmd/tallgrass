using PKHeX.Core;
using Tallgrass.Core;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V144-2: the Vault duplicate finder groups copies of one Pokemon (species, OT, trainer ID, IVs) across saves and the
/// Vault; a near miss (one IV off, another trainer) stays apart; unreadable files are skipped, never guessed.</summary>
public sealed class DuplicateFinderTests
{
    private static readonly int[] Ivs = [31, 20, 15, 10, 5, 0];

    [Fact]
    public void ACopyInASaveAndTheVaultIsOneGroup()
    {
        var pool = new[]
        {
            Mon("POKEMON EMER|Box 1, slot 3", 4, "MAY", 12345, Ivs, vault: false),
            Mon("vault|Charmander Lv5.pk3", 4, "MAY", 12345, Ivs, vault: true),
            Mon("POKEMON EMER|Party, slot 1", 25, "MAY", 12345, Ivs, vault: false),
        };

        var report = Find(pool);

        var group = Assert.Single(report.Groups);
        Assert.Equal("Charmander", group.Name);
        Assert.Equal(["POKEMON EMER|Box 1, slot 3", "vault|Charmander Lv5.pk3"], group.Copies.Select(c => c.Key));
        Assert.Equal("OT MAY, ID 12345, IVs 31/20/15/10/5/0", group.Identity);
        Assert.Equal(3, report.Compared);
        Assert.Equal(1, report.Extra);
        Assert.Equal(0, report.Skipped);
    }

    [Fact]
    public void ANearMissWithOneIvDifferentIsNotADuplicate()
    {
        int[] oneOff = [31, 20, 15, 10, 5, 1];
        var pool = new[]
        {
            Mon("a", 4, "MAY", 12345, Ivs),
            Mon("b", 4, "MAY", 12345, oneOff),
            Mon("c", 4, "MAY", 54321, Ivs),
            Mon("d", 4, "BRENDAN", 12345, Ivs),
            Mon("e", 5, "MAY", 12345, Ivs),
        };

        var report = Find(pool);

        Assert.Empty(report.Groups);
        Assert.Equal(0, report.Extra);
        Assert.Equal(5, report.Compared);
    }

    [Fact]
    public void TheSamePokemonInTwoSavesIsFoundAndGroupsAreInSpeciesOrder()
    {
        var pool = new[]
        {
            Mon("POKEMON RED|Box 2, slot 1", 25, "ASH", 111, [15, 10, 8, 12, 12, 9], gen1: true),
            Mon("POKEMON RED (copy)|Box 2, slot 1", 25, "ASH", 111, [15, 10, 8, 12, 12, 9], gen1: true),
            Mon("x", 1, "MAY", 7, Ivs),
            Mon("y", 1, "MAY", 7, Ivs),
            Mon("z", 1, "MAY", 7, Ivs),
        };

        var report = Find(pool);

        Assert.Equal([1, 25], report.Groups.Select(g => g.Species));
        Assert.Equal(3, report.Groups[0].Copies.Count);
        Assert.Equal(["POKEMON RED|Box 2, slot 1", "POKEMON RED (copy)|Box 2, slot 1"], report.Groups[1].Copies.Select(c => c.Key));
        Assert.Equal("OT ASH, ID 00111, IVs 2/10/8/12/12/9", report.Groups[1].Identity); // Gen 1: HP comes from the other DVs, Special is one DV
        Assert.Equal(3, report.Extra);
    }

    [Fact]
    public void UnreadablePokemonAreSkipped()
    {
        var mon = new TeamPoolMon("x", new DexHolding(25, false, true, "Vault", 5));

        var report = DuplicateFinder.Find([mon, mon], _ => null);

        Assert.Empty(report.Groups);
        Assert.Equal(0, report.Compared);
        Assert.Equal(2, report.Skipped);
    }

    private static DuplicateReport Find((TeamPoolMon Mon, PKM Pk)[] pool) =>
        DuplicateFinder.Find(pool.Select(p => p.Mon), m => pool.Single(p => p.Mon == m).Pk);

    private static (TeamPoolMon Mon, PKM Pk) Mon(string key, int species, string ot, int tid, int[] ivs, bool vault = false, bool gen1 = false)
    {
        var mon = new TeamPoolMon(key, new DexHolding(species, false, true, vault ? "Vault" : "Test", 5, Ot: ot,
            VaultFile: vault ? key["vault|".Length..] : null));
        PKM pk = gen1 ? new PK1() : new PK3();
        pk.Species = (ushort)species;
        pk.OriginalTrainerName = ot;
        pk.TID16 = (ushort)tid;
        pk.IV_HP = ivs[0];
        pk.IV_ATK = ivs[1];
        pk.IV_DEF = ivs[2];
        pk.IV_SPA = ivs[3];
        pk.IV_SPD = ivs[4];
        pk.IV_SPE = ivs[5];
        return (mon, pk);
    }
}
