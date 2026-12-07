using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V147-6: the Vault list names the game a Pokemon came from by its title, not the stored file stem.</summary>
public class VaultFromGameTitleTests
{
    private static LibraryEntry Game(string title, string file) =>
        new(GameSystem.GameBoy, title, "", "USA/Europe", 1, Path.Combine("GameBoy", file), "sha", DateTimeOffset.UtcNow, file);

    [Fact]
    public void LibraryEntryTitleWins()
    {
        var games = new[] { Game("Pokémon Blue Version", "blue.gb"), Game("Pokémon Red Version", "POKEMON_RED.gb") };
        Assert.Equal("Pokémon Red Version", VaultService.FromGameTitle("POKEMON_RED", games));
    }

    [Fact]
    public void GameNoLongerInTheLibraryFallsBackToTheCatalogueHeaderTitle()
    {
        Assert.Equal("Pokémon Red Version", VaultService.FromGameTitle("POKEMON_RED", []));
    }

    [Fact]
    public void UnknownStemIsTidiedAndEmptyStaysEmpty()
    {
        Assert.Equal("Pokémon Dreamstone Mysteries", VaultService.FromGameTitle("Pokemon.Dreamstone.Mysteries", []));
        Assert.Equal("", VaultService.FromGameTitle("", []));
    }
}
