using PKHeX.Core;
using Tallgrass.Core;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V142-2: Pokerus, Hidden Power and ribbon facts for the Vault filters, per generation.</summary>
public class VaultFactsTests
{
    private static PKM Make(int generation) => generation switch
    {
        1 => new PK1 { Species = 25 },
        2 => new PK2 { Species = 25 },
        3 => new PK3 { Species = 25 },
        4 => new PK4 { Species = 25 },
        5 => new PK5 { Species = 25 },
        6 => new PK6 { Species = 25 },
        _ => new PK7 { Species = 25 },
    };

    private static void GiveOneRibbon(PKM pk)
    {
        var name = RibbonInfo.GetRibbonInfo(pk).First(r => r.Type == RibbonValueType.Boolean).Name;
        pk.GetType().GetProperty(name)!.SetValue(pk, true);
    }

    [Fact]
    public void Gen1HasNoneOfTheThreeFields()
    {
        var f = VaultFacts.From(Make(1));
        Assert.Equal(VaultPokerus.NotInGame, f.Pokerus);
        Assert.Null(f.HiddenPowerType);
        Assert.Null(f.RibbonCount);
    }

    [Fact]
    public void Gen2HasPokerusAndHiddenPowerButNoRibbons()
    {
        var f = VaultFacts.From(Make(2));
        Assert.Equal(VaultPokerus.None, f.Pokerus);
        Assert.NotNull(f.HiddenPowerType);
        Assert.Null(f.RibbonCount);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(7)]
    public void PokerusStatesReadBack(int generation)
    {
        var pk = Make(generation);
        Assert.Equal(VaultPokerus.None, VaultFacts.From(pk).Pokerus);
        pk.PokerusStrain = 2;
        pk.PokerusDays = 3;
        Assert.Equal(VaultPokerus.Carrying, VaultFacts.From(pk).Pokerus);
        pk.PokerusDays = 0;
        Assert.Equal(VaultPokerus.Cured, VaultFacts.From(pk).Pokerus);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(7)]
    public void HiddenPowerTypeFollowsTheStoredValues(int generation)
    {
        var pk = Make(generation);
        pk.HPType = 8; // PKHeX counts Fighting as 0, so 8 is Fire
        Assert.Equal("Fire", VaultFacts.From(pk).HiddenPowerType);
        pk.HPType = 15;
        Assert.Equal("Dark", VaultFacts.From(pk).HiddenPowerType);
    }

    [Theory]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(7)]
    public void RibbonCountMatchesTheRibbonsSet(int generation)
    {
        var pk = Make(generation);
        Assert.Equal(0, VaultFacts.From(pk).RibbonCount);
        GiveOneRibbon(pk);
        Assert.Equal(1, VaultFacts.From(pk).RibbonCount);
    }

    [Fact]
    public void FilterMatchesOnlyWhatItAsksAndNeverAGenerationThatLacksTheField()
    {
        var gen1 = VaultFacts.From(Make(1));
        var gen3 = Make(3);
        gen3.PokerusStrain = 1;
        gen3.PokerusDays = 0;
        var cured = VaultFacts.From(gen3);

        Assert.True(new VaultFilter().Matches(null));
        Assert.True(new VaultFilter().Matches(gen1));
        Assert.False(new VaultFilter(VaultPokerusFilter.None).Matches(gen1));
        Assert.False(new VaultFilter(HiddenPower: "Fire").Matches(gen1));
        Assert.False(new VaultFilter(MinRibbons: 1).Matches(gen1));
        Assert.True(new VaultFilter(VaultPokerusFilter.Cured).Matches(cured));
        Assert.False(new VaultFilter(VaultPokerusFilter.Carrying).Matches(cured));
        Assert.False(new VaultFilter(VaultPokerusFilter.Cured).Matches(null));
        Assert.True(new VaultFilter(MinRibbons: 0).Matches(cured));
    }

    [Fact]
    public void LacksFieldNamesTheGenerationsTheFilterHidesOnlyForMissingData()
    {
        var gen1 = VaultFacts.From(Make(1));
        var gen3 = VaultFacts.From(Make(3));

        Assert.False(new VaultFilter().LacksField(gen1));
        Assert.True(new VaultFilter(VaultPokerusFilter.None).LacksField(gen1));
        Assert.True(new VaultFilter(HiddenPower: "Fire").LacksField(gen1));
        Assert.True(new VaultFilter(MinRibbons: 1).LacksField(VaultFacts.From(Make(2))));
        Assert.False(new VaultFilter(VaultPokerusFilter.None).LacksField(gen3));
        Assert.False(new VaultFilter(VaultPokerusFilter.None).LacksField(null)); // unreadable file is a different reason
    }

    [Fact]
    public void FilterCombinesAllThreeWithAnd()
    {
        var pk = Make(4);
        pk.PokerusStrain = 3;
        pk.PokerusDays = 2;
        pk.HPType = 8;
        GiveOneRibbon(pk);
        var f = VaultFacts.From(pk);
        Assert.True(new VaultFilter(VaultPokerusFilter.Carrying, "fire", 1).Matches(f));
        Assert.False(new VaultFilter(VaultPokerusFilter.Carrying, "Water", 1).Matches(f));
        Assert.False(new VaultFilter(VaultPokerusFilter.Carrying, "Fire", 2).Matches(f));
    }
}
