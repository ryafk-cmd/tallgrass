using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V140-1: boss team previews (Gen 1 data) and the type matchup against the player's party.</summary>
public class BossTeamPreviewTests
{
    private static LivePartyMon Mon(int species, string name, bool egg = false) =>
        new(species, name, 20, 30, 30, [33], ["Tackle"], Egg: egg);

    private static BossPreview Preview(string id, string boss) =>
        BossTeamData.Preview(id, boss) ?? throw new InvalidOperationException($"no preview for {boss} in {id}");

    [Fact]
    public void BrockInRedHasGeodudeAndOnixWithTheirTypes()
    {
        var p = Preview("pokered", "Brock");
        var team = Assert.Single(p.Teams);
        Assert.Null(team.Variant);
        Assert.Equal([("Geodude", 12), ("Onix", 14)], team.Party.Select(m => (m.Name, m.Level)));
        Assert.All(team.Party, m => Assert.Equal(["Ground", "Rock"], new[] { TypeChart.Name(m.Type1), TypeChart.Name(m.Type2) }.Order(StringComparer.Ordinal)));
    }

    [Fact]
    public void YellowBrockHasLowerLevelsThanRed()
    {
        var team = Assert.Single(Preview("pokeyellow", "Brock").Teams);
        Assert.Equal([10, 12], team.Party.Select(m => m.Level));
    }

    [Fact]
    public void LanceHasFiveDragonTypes()
    {
        var team = Assert.Single(Preview("pokered", "Lance").Teams);
        Assert.Equal(["Gyarados", "Dragonair", "Dragonair", "Aerodactyl", "Dragonite"], team.Party.Select(m => m.Name));
        Assert.Equal([58, 56, 56, 60, 62], team.Party.Select(m => m.Level));
        Assert.Equal("Water", TypeChart.Name(team.Party[0].Type1));
        Assert.Equal("Dragon", TypeChart.Name(team.Party[1].Type1));
    }

    [Fact]
    public void TheRivalHasThreeTeamsNamedByTheirLastPokemon()
    {
        var p = Preview("pokered", "Rival");
        Assert.Equal(["Blastoise", "Venusaur", "Charizard"], p.Teams.Select(t => t.Variant));
        Assert.All(p.Teams, t => Assert.Equal(6, t.Party.Count));
        Assert.Equal(["Jolteon", "Flareon", "Vaporeon"], Preview("pokeyellow", "Rival").Teams.Select(t => t.Variant));
    }

    [Fact]
    public void GiovanniUsesTheViridianGymTeam()
    {
        var red = Assert.Single(Preview("pokered", "Giovanni").Teams);
        Assert.Equal(["Rhyhorn", "Dugtrio", "Nidoqueen", "Nidoking", "Rhydon"], red.Party.Select(m => m.Name));
        Assert.Equal(50, red.Party.Max(m => m.Level));
        var yellow = Assert.Single(Preview("pokeyellow", "Giovanni").Teams);
        Assert.Equal(55, yellow.Party.Max(m => m.Level));
    }

    [Theory]
    [InlineData("pokegold")]
    [InlineData("pokecrystal")]
    public void FalknerInGoldAndCrystalHasPidgeyAndPidgeotto(string id)
    {
        var team = Assert.Single(Preview(id, "Falkner").Teams);
        Assert.Equal([("Pidgey", 7), ("Pidgeotto", 9)], team.Party.Select(m => (m.Name, m.Level)));
        Assert.Equal("Flying", TypeChart.Name(team.Party[0].Type2));
    }

    [Fact]
    public void RedIsTheLastStopInJohtoGames()
    {
        var team = Assert.Single(Preview("pokecrystal", "Red").Teams);
        Assert.Equal(["Pikachu", "Espeon", "Snorlax", "Venusaur", "Charizard", "Blastoise"], team.Party.Select(m => m.Name));
        Assert.Equal(81, team.Party[0].Level);
    }

    [Fact]
    public void EmeraldRoxanneAndWallaceAreTheFirstFightsNotRematches()
    {
        var roxanne = Assert.Single(Preview("pokeemerald", "Roxanne").Teams);
        Assert.Equal(["Geodude", "Geodude", "Nosepass"], roxanne.Party.Select(m => m.Name));
        Assert.Equal(15, roxanne.Party.Max(m => m.Level));
        Assert.Equal("Milotic", Assert.Single(Preview("pokeemerald", "Wallace").Teams).Party[^1].Name);
    }

    [Fact]
    public void RubyHasStevenAsChampionAndWallaceAsEighthGym()
    {
        Assert.Equal(6, Assert.Single(Preview("pokeruby", "Steven").Teams).Party.Count);
        Assert.Equal(43, Assert.Single(Preview("pokeruby", "Wallace").Teams).Party.Max(m => m.Level));
        Assert.Null(BossTeamData.Preview("pokeruby", "Juan"));
    }

    [Fact]
    public void FireRedChampionHasThreeStarterBranches()
    {
        var p = Preview("pokefirered", "Champion");
        Assert.Equal(["Blastoise", "Venusaur", "Charizard"], p.Teams.Select(t => t.Variant));
        Assert.All(p.Teams, t => Assert.Equal(63, t.Party.Max(m => m.Level)));
    }

    [Fact]
    public void AnUnknownBossAndAGameWithNoTableReturnNothing()
    {
        Assert.Null(BossTeamData.Preview("pokered", "Nobody"));
        Assert.Null(BossTeamData.Preview("pokediamond", "Brock"));
        Assert.Null(BossTeamData.Preview("nonsense", "Brock"));
        Assert.Null(BossTeamData.For("pokediamond"));
    }

    [Fact]
    public void BossNamesAreMatchedWithoutCase()
    {
        Assert.NotNull(BossTeamData.Preview("POKERED", "lt. surge"));
    }

    [Theory]
    [InlineData("pokered")]
    [InlineData("pokeyellow")]
    [InlineData("pokegold")]
    [InlineData("pokecrystal")]
    [InlineData("pokeruby")]
    [InlineData("pokeemerald")]
    [InlineData("pokefirered")]
    public void EveryBossOfTheNuzlockeListHasATeamWhoseTopLevelIsTheCap(string id)
    {
        var data = BossTeamData.For(id)!;
        var maxSpecies = data.Generation switch { 1 => 151, 2 => 251, _ => 386 };
        Assert.False(string.IsNullOrWhiteSpace(data.Source));
        foreach (var boss in NuzlockeBossData.For(id)!.Bosses)
        {
            var preview = data.Preview(boss.Name);
            Assert.True(preview is not null, $"{id}: no team for {boss.Name}");
            var top = preview!.Teams.Max(t => t.Party.Max(m => m.Level));
            Assert.Equal(boss.Level, top);
            Assert.All(preview.Teams.SelectMany(t => t.Party), m => Assert.InRange(m.Species, 1, maxSpecies));
            Assert.All(preview.Teams.SelectMany(t => t.Party), m => Assert.False(string.IsNullOrWhiteSpace(m.Name)));
        }
    }

    [Fact]
    public void MatchupAgainstAFixturePartyCountsTypesBothWays()
    {
        var data = BossTeamData.For("pokered")!;
        var team = data.Preview("Brock")!.Teams[0];
        var rows = data.Matchup(team, [Mon(7, "Squirtle"), Mon(25, "Pikachu"), Mon(1, "Egg", egg: true)]);
        Assert.Equal(2, rows.Count);
        // Water hits Rock/Ground 4x; Pikachu's Electric hits Ground for nothing but Ground hits Electric 2x
        Assert.All(rows, r => Assert.Equal(["Squirtle", "Pikachu"], r.Party.Select(p => p.Name)));
        var geodude = rows[0];
        Assert.Equal(4, geodude.Party[0].Offence);
        Assert.Equal(0, geodude.Party[1].Offence);
        Assert.Equal(2, geodude.Party[1].Defence);
    }

    [Fact]
    public void MatchupWithAnEmptyPartyHasNoPartyRows()
    {
        var data = BossTeamData.For("pokered")!;
        var rows = data.Matchup(data.Preview("Misty")!.Teams[0], []);
        Assert.Equal(2, rows.Count);
        Assert.All(rows, r => Assert.Empty(r.Party));
    }
}
