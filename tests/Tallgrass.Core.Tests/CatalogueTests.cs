using Xunit;

namespace Tallgrass.Core.Tests;

public class CatalogueTests
{
    [Fact]
    public void MatchesGbaByGameCode()
    {
        var info = new RomInfo(GameSystem.GameBoyAdvance, "POKEMON EMER", "BPEE", "e.gba");
        var entry = Catalogue.Match(info);
        Assert.NotNull(entry);
        Assert.Equal("Pokémon Emerald Version", entry!.Title);
        Assert.Equal("USA", entry.Region);
        Assert.Equal(3, entry.Generation);
    }

    [Fact]
    public void MatchesGbcByTitleCaseInsensitive()
    {
        var info = new RomInfo(GameSystem.GameBoyColor, "pokemon_gld", "", "g.gbc");
        var entry = Catalogue.Match(info);
        Assert.NotNull(entry);
        Assert.Equal("Pokémon Gold Version", entry!.Title);
        Assert.Equal(2, entry.Generation);
    }

    [Fact]
    public void MatchesGbByTitle()
    {
        var info = new RomInfo(GameSystem.GameBoy, "POKEMON RED", "", "r.gb");
        var entry = Catalogue.Match(info);
        Assert.NotNull(entry);
        Assert.Equal("Pokémon Red Version", entry!.Title);
        Assert.Equal(1, entry.Generation);
    }

    [Fact]
    public void DoesNotMatchWrongSystem()
    {
        // Same title string, but a GBA header can never carry it (GBA doesn't set System=GameBoy).
        var info = new RomInfo(GameSystem.GameBoyAdvance, "POKEMON RED", "", "r.gba");
        Assert.Null(Catalogue.Match(info));
    }

    [Fact]
    public void ReturnsNullForUnknownGame()
    {
        var info = new RomInfo(GameSystem.GameBoy, "SOME OTHER GAME", "", "x.gb");
        Assert.Null(Catalogue.Match(info));
    }

    [Fact]
    public void EntriesCoverGen1To7Only()
    {
        Assert.All(Catalogue.Entries, e => Assert.InRange(e.Generation, 1, 7));
    }

    [Fact]
    public void MatchesGen4NdsByGameCodeForBothUsaAndEuropeCarts()
    {
        var usa = new RomInfo(GameSystem.NintendoDS, "POKEMON D", "ADAE", "d.nds");
        var usaEntry = Catalogue.Match(usa);
        Assert.NotNull(usaEntry);
        Assert.Equal("Pokémon Diamond Version", usaEntry!.Title);
        Assert.Equal("USA", usaEntry.Region);
        Assert.Equal(4, usaEntry.Generation);

        var europe = new RomInfo(GameSystem.NintendoDS, "POKEMON D", "adap", "d.nds"); // lower-case: matching is case-insensitive
        var europeEntry = Catalogue.Match(europe);
        Assert.NotNull(europeEntry);
        Assert.Equal("Pokémon Diamond Version", europeEntry!.Title);
        Assert.Equal("Europe", europeEntry.Region);
    }

    [Theory]
    [InlineData("CPUE", "Pokémon Platinum Version")]
    [InlineData("IPKE", "Pokémon HeartGold Version")]
    [InlineData("IPGE", "Pokémon SoulSilver Version")]
    public void MatchesEveryGen4GameCode(string gameCode, string expectedTitle)
    {
        var info = new RomInfo(GameSystem.NintendoDS, "", gameCode, "x.nds");
        var entry = Catalogue.Match(info);
        Assert.NotNull(entry);
        Assert.Equal(expectedTitle, entry!.Title);
        Assert.Equal(4, entry.Generation);
    }

    [Theory]
    [InlineData("IRBO", "Pokémon Black Version")]
    [InlineData("IRAO", "Pokémon White Version")]
    [InlineData("IREO", "Pokémon Black Version 2")]
    [InlineData("IRDO", "Pokémon White Version 2")]
    public void MatchesEveryGen5GameCodeAsOneUsaEuropeEntry(string gameCode, string expectedTitle)
    {
        var info = new RomInfo(GameSystem.NintendoDS, "", gameCode, "x.nds");
        var entry = Catalogue.Match(info);
        Assert.NotNull(entry);
        Assert.Equal(expectedTitle, entry!.Title);
        Assert.Equal("USA/Europe", entry.Region);
        Assert.Equal(5, entry.Generation);
    }
}
