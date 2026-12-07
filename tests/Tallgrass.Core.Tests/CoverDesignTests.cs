using Tallgrass.Core;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V200-10: the designed cover's type, badge and lettering.</summary>
public sealed class CoverDesignTests
{
    private static LibraryEntry Game(string title, int gen, bool hack = false) =>
        new(GameSystem.GameBoyAdvance, title, "BPEE", "USA", gen, "g.gba", "sha", DateTimeOffset.UtcNow, "g.gba", IsHack: hack);

    [Theory]
    [InlineData("Pokémon Red Version", "Fire")]
    [InlineData("Pokémon Emerald Version", "Dragon")]
    [InlineData("Pokémon Platinum Version", "Ghost")]
    [InlineData("Pokémon HeartGold Version", "Fire")]
    [InlineData("Some Hack", "Normal")]
    public void TypeComesFromTheGame(string title, string type) => Assert.Equal(type, CoverDesign.TypeFor(Game(title, 3)));

    [Fact]
    public void BadgeAndLettering()
    {
        Assert.Equal("GEN 3", CoverDesign.Badge(Game("Pokémon Emerald Version", 3)));
        Assert.Equal("", CoverDesign.Badge(Game("Pokémon Emerald Version", 0)));
        Assert.Equal(("POKÉMON", "Emerald"), CoverDesign.Lettering(Game("Pokémon Emerald Version", 3)));
        Assert.Equal(("ROM HACK", "Radical Red"), CoverDesign.Lettering(Game("Radical Red", 3, hack: true)));
        Assert.Equal(("", "Tetris"), CoverDesign.Lettering(Game("Tetris", 0)));
    }
}
