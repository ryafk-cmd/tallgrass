using PKHeX.Core;
using Xunit;

namespace Tallgrass.Core.Tests;

public class TeamPictureTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 17, 9, 0, 0, TimeSpan.FromHours(11));

    private static PartyMember Party(string nick, string species, int id, int level, params string[] moves) =>
        new(nick, species, level, ["Water"], 10, 10, null, null, [.. moves.Select(m => new PartyMove(m, "Water", 1, 1))], false, id);

    [Fact]
    public void PartyMemberCarriesTheSpeciesNumber()
    {
        var pk = new PK3 { Species = 260, Language = 2, Stat_Level = 47 };
        Assert.Equal(260, GameParty.From(pk).SpeciesId);
    }

    [Fact]
    public void GamePartyBecomesAPictureOfAtMostSix()
    {
        var party = Enumerable.Range(1, 7).Select(i => Party("Mon" + i, "Swampert", 260, 40 + i, "Surf", "Earthquake")).ToList();
        var model = TeamPicture.ForGame("Pokémon Emerald", party, Now);
        Assert.Equal("Pokémon Emerald", model.Title);
        Assert.Equal("Party in the newest save", model.Subtitle);
        Assert.Equal(TeamPicture.Max, model.Members.Count);
        Assert.Equal(["Surf", "Earthquake"], model.Members[0].Moves);
        Assert.Equal("Swampert · Lv 41", model.Members[0].SpeciesLine);
        Assert.Equal(260, model.Members[0].SpeciesId);
        Assert.Equal("Made with Tallgrass · 17 Oct 2026", model.Footer);
    }

    [Theory]
    [InlineData("PIKACHU", "Pikachu", true)]
    [InlineData("Sparky", "Pikachu", false)]
    public void ANameThatRepeatsTheSpeciesIsShownOnce(string nick, string species, bool same)
    {
        Assert.Equal(same, TeamPicture.From(Party(nick, species, 25, 5)).NameIsSpecies);
    }

    [Fact]
    public void TeamReadsMovesAndKeepsAnUnreadableMember()
    {
        var pk = new PK3 { Species = 252, Language = 2, Stat_Level = 15, CurrentLevel = 15 };
        pk.Move1 = 1; // Pound
        pk.Move2 = 71; // Absorb
        var readable = new TeamPoolMon("a", new DexHolding(252, false, true, "Pokémon Emerald", 15, Data: pk.Data.ToArray(), Extension: "pk3"));
        var gone = new TeamPoolMon("b", new DexHolding(6, true, true, "Vault", 50, VaultFile: "missing.pk3", Extension: "pk3"));
        var root = Path.Combine(Path.GetTempPath(), "tg-teampicture-" + Guid.NewGuid().ToString("N"));
        var model = TeamPicture.ForTeam(root, "  Rain team ", [readable, gone], Now);
        Assert.Equal("Rain team", model.Title);
        Assert.Equal("From Pokémon Emerald and the Vault", model.Subtitle);
        Assert.Equal(["Pound", "Absorb"], model.Members[0].Moves);
        Assert.Equal("Treecko", model.Members[0].Species);
        Assert.Equal(("Charizard", 50, true), (model.Members[1].Species, model.Members[1].Level, model.Members[1].Shiny));
        Assert.Empty(model.Members[1].Moves);
    }

    [Fact]
    public void AnUnnamedTeamIsMyTeam()
    {
        Assert.Equal(TeamPicture.DefaultTeamTitle, TeamPicture.ForTeam(Path.GetTempPath(), " ", [], Now).Title);
    }

    [Fact]
    public void SourcesNameThreeGamesThenCount()
    {
        Assert.Equal("From your saves and the Vault", TeamPicture.Sources([]));
        Assert.Equal("From Red", TeamPicture.Sources(["Red", "red"]));
        Assert.Equal("From Red, Blue and Gold", TeamPicture.Sources(["Red", "Blue", "Gold"]));
        Assert.Equal("From Red, Blue, Gold and 1 more", TeamPicture.Sources(["Red", "Blue", "Gold", "Silver"]));
    }

    [Fact]
    public void FileNameDropsCharactersWindowsRefuses()
    {
        Assert.Equal("Team - Rain team 2 - 2026-10-17.png", TeamPicture.FileName("Rain: team/2", Now));
        Assert.Equal("Team - team - 2026-10-17.png", TeamPicture.FileName("??", Now));
    }
}
