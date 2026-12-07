using PKHeX.Core;
using Tallgrass.Core;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V145-5: ribbons held and still to earn, from PKHeX's legal ribbon set and the authored how-text table.</summary>
public class RibbonChecklistTests
{
    /// <summary>A legal wild or gift Pokemon of <paramref name="species"/> from <paramref name="version"/>, made by PKHeX itself.</summary>
    private static PKM Legal(ushort species, GameVersion version, Type type)
    {
        var trainer = new SimpleTrainerInfo(version) { OT = "MAY", Language = 2 };
        var blank = EntityBlank.GetBlank(type);
        blank.Species = species;
        var encounter = EncounterMovesetGenerator.GenerateEncounters(blank, trainer, ReadOnlyMemory<ushort>.Empty, version).First();
        return encounter.ConvertToPKM(trainer);
    }

    private static PKM EmeraldTreecko() => Legal(252, GameVersion.E, typeof(PK3));

    private static RibbonCheck Row(RibbonChecklist list, string name) => Assert.Single(list.Ribbons, r => r.Name == name);

    [Fact]
    public void Gen1And2HaveNoChecklist()
    {
        Assert.Null(RibbonChecklists.For(new PK1 { Species = 25 }));
        Assert.Null(RibbonChecklists.For(new PK2 { Species = 25 }));
    }

    [Fact]
    public void FreshEmeraldPokemonCanEarnEveryGen3Ribbon()
    {
        var list = RibbonChecklists.For(EmeraldTreecko())!;

        Assert.Equal("Treecko", list.PokemonName);
        Assert.Equal(0, list.HeldCount);
        Assert.Equal(0, list.Missed);
        Assert.All(list.Ribbons, r => Assert.Equal(RibbonStatus.CanEarn, r.Status));
        Assert.All(list.Ribbons, r => Assert.False(string.IsNullOrWhiteSpace(r.How), r.Name));
        Assert.Equal(4, Row(list, "RibbonCountG3Cool").Max);
        Assert.Contains("Slateport", Row(list, "RibbonEffort").How, StringComparison.Ordinal);
        Assert.Equal("RibbonChampionG3", list.Ribbons[0].Name);
        Assert.Equal("More ribbons open in Gen 4 after Pal Park.", list.LaterNote);
    }

    [Fact]
    public void CountedContestRibbonPartWayIsInProgressAndHeldRibbonsSortLast()
    {
        var pk = (PK3)EmeraldTreecko();
        pk.RibbonCountG3Cool = 2;
        pk.RibbonChampionG3 = true;

        var list = RibbonChecklists.For(pk)!;

        var cool = Row(list, "RibbonCountG3Cool");
        Assert.Equal(RibbonStatus.InProgress, cool.Status);
        Assert.Equal((2, 4), (cool.Value, cool.Max));
        Assert.Equal("Cool Contest (Gen 3)", cool.Label);
        Assert.Equal(RibbonStatus.Held, Row(list, "RibbonChampionG3").Status);
        Assert.Equal(1, list.HeldCount);
        Assert.Equal(RibbonStatus.Held, list.Ribbons[^1].Status);
        Assert.Contains(cool, list.ToEarn);
    }

    [Fact]
    public void ReadingTheChecklistNeverChangesThePokemon()
    {
        var pk = EmeraldTreecko();
        var before = pk.Data.ToArray();

        _ = RibbonChecklists.For(pk);

        Assert.Equal(before, pk.Data.ToArray());
    }

    [Fact]
    public void EmeraldPokemonMovedToGen4MissesGen3RibbonsButKeepsWhatItHolds()
    {
        var e = (PK3)EmeraldTreecko();
        e.RibbonChampionG3 = true;
        var pk4 = EntityConverter.ConvertToType(e, typeof(PK4), out var result)!;
        Assert.Equal(EntityConverterResult.Success, result);

        var list = RibbonChecklists.For(pk4)!;

        Assert.Equal(RibbonStatus.Held, Row(list, "RibbonChampionG3").Status);
        Assert.DoesNotContain(list.Ribbons, r => r.Name.StartsWith("RibbonG3", StringComparison.Ordinal));
        Assert.DoesNotContain(list.Ribbons, r => r.Name is "RibbonWinning" or "RibbonVictory" or "RibbonEarth" or "RibbonArtist");
        Assert.True(list.Missed >= 20, $"missed {list.Missed}");
        var effort = Row(list, "RibbonEffort");
        Assert.Equal(RibbonStatus.CanEarn, effort.Status);
        Assert.Contains("Sunyshore", effort.How, StringComparison.Ordinal);
        Assert.Equal(RibbonStatus.CanEarn, Row(list, "RibbonChampionSinnoh").Status);
        Assert.All(list.ToEarn, r => Assert.False(string.IsNullOrWhiteSpace(r.How), r.Name));
        Assert.Equal("More ribbons open in Gen 6, through Gen 5 and Poke Transporter.", list.LaterNote);
    }

    [Fact]
    public void BlackPokemonHasNothingToEarnInGen5()
    {
        var list = RibbonChecklists.For(Legal(495, GameVersion.B, typeof(PK5)))!;

        Assert.Empty(list.Ribbons);
        Assert.Equal(0, list.Missed);
        Assert.StartsWith("Gen 5 games award no ribbons", list.LaterNote, StringComparison.Ordinal);
    }

    [Fact]
    public void SunPokemonListsTheAlolaRibbons()
    {
        var list = RibbonChecklists.For(Legal(722, GameVersion.SN, typeof(PK7)))!;

        var names = list.ToEarn.Select(r => r.Name).ToList();
        Assert.Equal(5, names.Count);
        Assert.Contains("RibbonChampionAlola", names);
        Assert.Contains("RibbonBattleTreeMaster", names);
        Assert.Contains("RibbonEffort", names);
        Assert.All(list.ToEarn, r => Assert.Equal(RibbonStatus.CanEarn, r.Status));
        Assert.All(list.ToEarn, r => Assert.False(string.IsNullOrWhiteSpace(r.How), r.Name));
        Assert.Null(list.LaterNote);
    }

    [Fact]
    public void EveryTableIdIsARealRibbonAndListedOnce()
    {
        var real = new PKM[] { new PK3(), new CK3(), new XK3(), new PK4(), new BK4(), new PK5(), new PK6(), new PK7() }
            .SelectMany(RibbonInfo.GetRibbonInfo).Select(r => r.Name).ToHashSet(StringComparer.Ordinal);
        var names = RibbonHow.Names.ToList();

        Assert.All(names, n => Assert.Contains(n, real));
        Assert.Equal(names.Count, names.Distinct(StringComparer.Ordinal).Count());
        Assert.Equal(real.Order(StringComparer.Ordinal), names.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void EveryRibbonHasAKindAndContestsGoByCategory()
    {
        var kinds = RibbonHow.Names.GroupBy(RibbonHow.Kind).ToDictionary(g => g.Key, g => g.ToHashSet(StringComparer.Ordinal));

        Assert.Equal(Enum.GetValues<RibbonKind>().Order(), kinds.Keys.Order());
        foreach (var (c, kind) in new[] { ("Cool", RibbonKind.Cool), ("Beauty", RibbonKind.Beauty), ("Cute", RibbonKind.Cute), ("Smart", RibbonKind.Smart), ("Tough", RibbonKind.Tough) })
        {
            Assert.Contains("RibbonCountG3" + c, kinds[kind]);
            Assert.Contains("RibbonG3" + c + "Master", kinds[kind]);
            Assert.Contains("RibbonG4" + c + "Ultra", kinds[kind]);
            Assert.Equal(1 + 4 + 4 + 1, kinds[kind].Count); // Gen 3 count, Gen 3 ranks, Gen 4 ranks, ORAS master
        }

        Assert.Contains("RibbonMasterCleverness", kinds[RibbonKind.Smart]);
        Assert.Equal(6, kinds[RibbonKind.League].Count);
        Assert.Contains("RibbonAbilityWorld", kinds[RibbonKind.Battle]);
        Assert.Contains("RibbonBattlerExpert", kinds[RibbonKind.Battle]);
        Assert.Contains("RibbonGorgeousRoyal", kinds[RibbonKind.Memento]);
        Assert.Contains("RibbonChampionWorld", kinds[RibbonKind.Event]);
        Assert.Contains("RibbonNational", kinds[RibbonKind.Event]);
        Assert.Equal(RibbonKind.Event, RibbonHow.Kind("RibbonSomethingNew"));
    }

    [Fact]
    public void Gen5AndEventRibbonsHaveNoHowLine()
    {
        Assert.All(RibbonHow.Names, n => Assert.Equal("", RibbonHow.For(n, 5)));
        Assert.Equal("", RibbonHow.For("RibbonPremier", 4));
        Assert.Equal("", RibbonHow.For("RibbonAbilityWorld", 4));
        Assert.Equal("", RibbonHow.For("RibbonCountMemoryContest", 6));
        Assert.Contains("Mauville", RibbonHow.For("RibbonRoyal", 6), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(typeof(PK3))]
    [InlineData(typeof(PK4))]
    [InlineData(typeof(PK6))]
    [InlineData(typeof(PK7))]
    public void LabelsAreUniqueWithinAFormat(Type type)
    {
        var labels = RibbonInfo.GetRibbonInfo(EntityBlank.GetBlank(type)).Select(r => RibbonHow.Label(r.Name)).ToList();

        Assert.Equal(labels.Count, labels.Distinct(StringComparer.Ordinal).Count());
        Assert.DoesNotContain(labels, l => System.Text.RegularExpressions.Regex.IsMatch(l, @"Gen\d")); // V145-5: "(Gen 3)", never "(Gen3)"
    }
}
