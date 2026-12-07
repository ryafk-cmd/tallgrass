using PKHeX.Core;
using Xunit;

namespace Tallgrass.Core.Tests;

public class GamePartyTests
{
    [Fact]
    public void Gen1CharmanderIsFireWithMovesAndNoNatureOrAbility()
    {
        var pk = new PK1 { Species = 4, Stat_Level = 12, Stat_HPCurrent = 20, Stat_HPMax = 40 };
        pk.Move1 = 52; // Ember
        pk.Move1_PP = 22;
        pk.Move2 = 10; // Scratch
        pk.Move2_PP = 35;
        var mon = GameParty.From(pk);
        Assert.Equal("Charmander", mon.Species);
        Assert.Equal("Charmander", mon.Nickname); // LF3 F3: never named, so the catalogue name, not the save's "CHARMANDER"
        Assert.Equal(12, mon.Level);
        Assert.Equal(["Fire"], mon.Types);
        Assert.Null(mon.Nature);
        Assert.Null(mon.Ability);
        Assert.Equal(["Ember", "Scratch"], mon.Moves.Select(m => m.Name));
        Assert.Equal(["Fire", "Normal"], mon.Moves.Select(m => m.Type));
        Assert.Equal((22, 25), (mon.Moves[0].Pp, mon.Moves[0].PpMax));
        Assert.Equal("amber", mon.HpBand);
    }

    [Fact]
    public void Gen3SwampertHasTwoTypesNatureAndAbility()
    {
        var pk = new PK3 { Species = 260, Language = 2, Stat_Level = 47, Stat_HPCurrent = 168, Stat_HPMax = 168, PID = 3 };
        pk.Move1 = 57; // Surf
        pk.Move1_PP = 10;
        pk.Move1_PPUps = 0;
        var mon = GameParty.From(pk);
        Assert.Equal(["Water", "Ground"], mon.Types);
        Assert.Equal("Adamant", mon.Nature);
        Assert.NotNull(mon.Ability);
        Assert.Equal("Water", mon.Moves.Single().Type);
        Assert.Equal(15, mon.Moves.Single().PpMax);
        Assert.Equal("green", mon.HpBand);
        Assert.Equal("Swampert · Lv 47", mon.SpeciesLine);
    }

    /// <summary>V200-19 LF3 F3 (look rule 10): a Gen 4 save keeps an unnamed Pokémon's name in capitals ("TURTWIG"); the party shows the
    /// catalogue name, and a real nickname as the player typed it.</summary>
    [Fact]
    public void AnUnnamedGen4PokemonShowsItsCatalogueNameAndANicknameStaysAsTyped()
    {
        var plain = new PK4 { Species = 387, Language = 2, Stat_Level = 15, Stat_HPMax = 40, IsNicknamed = false, Nickname = "TURTWIG" };
        Assert.Equal("Turtwig", GameParty.From(plain).Nickname);
        var named = new PK4 { Species = 387, Language = 2, Stat_Level = 15, Stat_HPMax = 40, IsNicknamed = true, Nickname = "LEAFY" };
        Assert.Equal("LEAFY", GameParty.From(named).Nickname);
    }

    [Theory]
    [InlineData(100, 100, "green")]
    [InlineData(51, 100, "green")]
    [InlineData(50, 100, "amber")]
    [InlineData(21, 100, "amber")]
    [InlineData(20, 100, "red")]
    [InlineData(0, 100, "red")]
    public void HpBandFollowsTheBoardThresholds(int hp, int max, string band) =>
        Assert.Equal(band, new PartyMember("A", "B", 1, ["Normal"], hp, max, null, null, [], false).HpBand);

    [Fact]
    public void NoSaveGivesNoParty()
    {
        var folder = Path.Combine(Path.GetTempPath(), "tg-party-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            Assert.Empty(GameParty.FromGame(GameSystem.GameBoy, Path.Combine(folder, "red.gb")));
            Assert.Empty(GameParty.FromGame(GameSystem.Nintendo3DS, Path.Combine(folder, "x.3ds")));
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }
}
