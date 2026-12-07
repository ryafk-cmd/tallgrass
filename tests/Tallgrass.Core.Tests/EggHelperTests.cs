using PKHeX.Core;
using Tallgrass.Core;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V132-3: egg cycles from the live party structs (Gen 2 through the species list, Gen 3 and 4 through the egg flag) and the
/// step ranges built from them. Fixtures are synthetic party structs; the real-game check is tools/win/v132-3-play-check.ps1.</summary>
public class EggHelperTests
{
    [Fact]
    public void Gen2EggIsMarkedInThePartySpeciesListAndKeepsItsCycles()
    {
        var map = LiveMap.All.Single(m => m.Id == "pokecrystal");
        var wram = new byte[0x2000];
        wram[0xDCD7 - 0xC000] = 2;
        wram[0xDCD8 - 0xC000] = 155;
        wram[0xDCD9 - 0xC000] = 0xFD;
        wram[0xDCDA - 0xC000] = 0xFF;
        var mon = new PK2 { Species = 155, CurrentLevel = 5 };
        mon.ResetPartyStats();
        mon.PartyBytes().CopyTo(wram, 0xDCDF - 0xC000);
        var egg = new PK2 { Species = 175, CurrentLevel = 5 };
        egg.ResetPartyStats();
        var raw = egg.PartyBytes();
        raw[0x1B] = 10; // friendship byte = egg cycles
        raw.CopyTo(wram, 0xDCDF - 0xC000 + 48);
        wram[0xD84E - 0xC000] = 0;
        wram[0xD857 - 0xC000] = 0;

        var snap = LiveGameReader.Read(new ByteArrayGameMemory(0xC000, wram), map)!;

        Assert.False(snap.Party[0].Egg);
        Assert.True(snap.Party[1].Egg);
        Assert.Equal(10, snap.Party[1].EggCycles);
        Assert.Equal([new EggStatus(2, 10)], EggHelper.Eggs(2, snap));
    }

    [Fact]
    public void Gen3EggReadsItsFlagAndCycles()
    {
        var pk = new PK3 { Species = 175, CurrentLevel = 5, IsEgg = true, OriginalTrainerFriendship = 20 };
        pk.ResetPartyStats();
        pk.RefreshChecksum();
        var mon = LiveGameReader.Decode(3, pk.PartyBytes(encrypted: true));
        Assert.True(mon.Egg);
        Assert.Equal(20, mon.EggCycles);
    }

    [Fact]
    public void Gen4EggReadsItsFlagAndCycles()
    {
        var pk = new PK4 { Species = 175, CurrentLevel = 1, IsEgg = true, OriginalTrainerFriendship = 120 };
        pk.ResetPartyStats();
        pk.RefreshChecksum();
        var mon = LiveGameReader.Decode(4, pk.PartyBytes(encrypted: true));
        Assert.True(mon.Egg);
        Assert.Equal(120, mon.EggCycles);
    }

    [Fact]
    public void AHatchedMonIsNotAnEggAndGen1HasNone()
    {
        var pk = new PK3 { Species = 175, CurrentLevel = 5, OriginalTrainerFriendship = 70 };
        pk.ResetPartyStats();
        pk.RefreshChecksum();
        var mon = LiveGameReader.Decode(3, pk.PartyBytes(encrypted: true));
        Assert.False(mon.Egg);
        Assert.Equal(0, mon.EggCycles);
        Assert.False(EggHelper.Supports(1));
        Assert.Empty(EggHelper.Eggs(1, new LiveSnapshot("pokered", [mon with { Egg = true, EggCycles = 5 }], 0, 0, 0, 0, 0)));
    }

    [Theory]
    [InlineData(2, 5, 1281, 1536)]
    [InlineData(3, 0, 1, 256)]
    [InlineData(4, 5, 1276, 1530)]
    [InlineData(4, 0, 1, 255)]
    public void StepRangeIsOneCycleWideAndGen4CyclesAre255Steps(int generation, int cycles, int min, int max)
    {
        Assert.Equal((min, max), EggHelper.StepRange(generation, cycles));
    }

    [Fact]
    public void LineNamesTheSlotAndNotTheSpecies()
    {
        Assert.Equal("Slot 3: 1,281 to 1,536 steps (5 cycles left)", EggHelper.Line(3, new EggStatus(3, 5)).Replace(' ', ' '));
        Assert.Contains("1 cycle left", EggHelper.Line(2, new EggStatus(1, 1)), StringComparison.Ordinal);
    }

    [Fact]
    public void AnEggIsNeverTheLead()
    {
        var egg = new LivePartyMon(175, "Togepi", 5, 11, 11, [], [], Egg: true, EggCycles: 3);
        var mon = new LivePartyMon(25, "Pikachu", 5, 11, 11, [], []);
        Assert.Same(mon, BattleHelper.Lead(new LiveSnapshot("pokeemerald", [egg, mon], 0, 0, 0, 0, 0)));
    }

    [Fact]
    public void FeatureIsComfortInThePauseMenuAndFoundBySearch()
    {
        var feature = FeatureCatalogue.All.Single(f => f.Id == "egg-steps");
        Assert.Equal(FeatureHome.PauseMenu, feature.Home);
        Assert.Equal(FeatureKind.Comfort, feature.Kind);
        Assert.Contains(SettingsIndex.Search("hatch"), s => s.Id == "egg-steps");
    }

    [Fact]
    public void RowShowsForComfortPlayersOnly()
    {
        Assert.True(EggHelper.ShowRow(new AppPrefs { ComfortFeatures = true }));
        Assert.True(EggHelper.ShowRow(new AppPrefs { ComfortFeatures = false })); // V200-6: always on, whatever the style
    }
}
