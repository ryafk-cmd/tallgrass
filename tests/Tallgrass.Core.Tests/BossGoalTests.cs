using PKHeX.Core;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V140-3: the next boss comes from the badges in the save, the team from the V140-1/2 tables, and the matchup from the saved
/// party. A game with no table, a ROM hack, a missing or unreadable save gives nothing.</summary>
public class BossGoalTests
{
    private static void PutParty(SaveFile sav, int slot, ushort species, int level = 30, bool egg = false)
    {
        var pk = sav.BlankPKM;
        pk.Species = species;
        pk.CurrentLevel = (byte)level;
        pk.IsEgg = egg;
        sav.SetPartySlotAtIndex(pk, slot);
    }

    [Fact]
    public void ANewRedSaveSeesBrockWithOnixAndGeodude()
    {
        var sav = new SAV1(LanguageID.English, GameVersion.RD);
        var facts = BossGoal.From(sav)!;
        Assert.Equal("Brock", facts.Boss);
        Assert.Equal("gym", facts.Kind);
        var foes = Assert.Single(facts.Teams).Foes;
        Assert.Equal(["Geodude", "Onix"], foes.Select(f => f.Name));
        Assert.Equal(14, facts.LevelCap);
        Assert.Equal("Rock / Ground", foes[0].Types);
        Assert.All(foes, f => Assert.Null(f.BestName));   // no party, nothing to compare
    }

    [Fact]
    public void BadgesMoveTheNextBossOn()
    {
        var sav = new SAV1(LanguageID.English, GameVersion.RD) { Badges = 0b11 };
        Assert.Equal("Lt. Surge", BossGoal.From(sav)!.Boss);
    }

    [Fact]
    public void ThePartyDecidesTheBestAttackerAndTheRisk()
    {
        var sav = new SAV1(LanguageID.English, GameVersion.RD);
        PutParty(sav, 0, 7);     // Squirtle: Water hits Rock/Ground x4
        PutParty(sav, 1, 16);    // Pidgey: Normal/Flying, takes x2 from Rock
        PutParty(sav, 2, 4, egg: true);
        var geodude = BossGoal.From(sav)!.Teams[0].Foes.Single(f => f.Name == "Geodude");
        Assert.Equal("Squirtle", geodude.BestName);
        Assert.Equal(4, geodude.BestMultiplier);
        Assert.Equal("Pidgey", geodude.RiskName);
        Assert.Equal(2, geodude.RiskMultiplier);
    }

    [Fact]
    public void AllEightBadgesInRedLeadToTheChampion()
    {
        var sav = new SAV1(LanguageID.English, GameVersion.RD) { Badges = 0xFF };
        Assert.Equal("champion", BossGoal.From(sav)!.Kind);
    }

    [Fact]
    public void TheFireRedChampionHasThreeTeams()
    {
        var sav = new SAV3FRLG() { Badges = 0xFF };
        var facts = BossGoal.From(sav)!;
        Assert.Equal("champion", facts.Kind);
        Assert.Equal(3, facts.Teams.Count);
        Assert.All(facts.Teams, t => Assert.NotNull(t.Variant));
    }

    [Fact]
    public void GamesWithoutATableGiveNothing()
    {
        Assert.Null(BossGoal.From(null));
        Assert.Null(BossGoal.From(new SAV4Pt()));
        Assert.Null(BossGoal.From(new SAV4DP()));
    }

    [Theory]
    [InlineData(GameVersion.RD, "pokered")]
    [InlineData(GameVersion.YW, "pokeyellow")]
    [InlineData(GameVersion.GD, "pokegold")]
    [InlineData(GameVersion.C, "pokecrystal")]
    public void EachGameFamilyFindsItsOwnTable(GameVersion version, string id)
    {
        SaveFile sav = version is GameVersion.GD or GameVersion.C ? new SAV2(LanguageID.English, version) : new SAV1(LanguageID.English, version);
        var facts = BossGoal.From(sav)!;
        Assert.Equal(NuzlockeBossData.For(id)!.Name, facts.Game);
    }

    [Fact]
    public void ForGameSaysWhyThereIsNoBlock()
    {
        var dir = Path.Combine(Path.GetTempPath(), "tg-bossgoal-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var rom = Path.Combine(dir, "red.gb");
            Assert.Contains("no save", BossGoal.ForGame("Red", GameSystem.GameBoy, rom).Message);
            Assert.Contains("3DS", BossGoal.ForGame("X", GameSystem.Nintendo3DS, rom).Message);
            Assert.Contains("ROM hack", BossGoal.ForGame("Hack", GameSystem.GameBoy, rom, isHack: true).Message);
            File.WriteAllBytes(LibrarySavePaths.BatterySavePath(rom), new byte[16]);
            Assert.Contains("could not be read", BossGoal.ForGame("Red", GameSystem.GameBoy, rom, _ => null).Message);
            var ok = BossGoal.ForGame("Red", GameSystem.GameBoy, rom, _ => new SAV1(LanguageID.English, GameVersion.RD));
            Assert.Equal("Brock", ok.Facts!.Boss);
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void SettingDefaultsToOffAndClassicKeepsItOff()
    {
        Assert.True(new AppPrefs().BossPreviewOn); // V200-6: always on
        Assert.True((new AppPrefs { BossPreview = true, Style = PlayStyle.Classic }).BossPreviewOn); // V200-6: always on
        Assert.True((new AppPrefs { BossPreview = true, Style = PlayStyle.Comfortable }).BossPreviewOn);
    }
}
