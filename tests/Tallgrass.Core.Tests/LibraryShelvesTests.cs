using Xunit;

namespace Tallgrass.Core.Tests;

public class LibraryShelvesTests
{
    private static LibraryEntry Entry(GameSystem system, string title, string region = "USA") =>
        new(system, title, "", region, 0, $"{system}/{title}.gb", "hash", DateTimeOffset.UtcNow, title + ".gb");

    [Fact]
    public void GroupsBySystem()
    {
        var entries = new[]
        {
            Entry(GameSystem.GameBoyAdvance, "Pokémon Emerald Version"),
            Entry(GameSystem.GameBoy, "Pokémon Red Version"),
            Entry(GameSystem.GameBoyColor, "Pokémon Gold Version"),
        };

        var shelves = LibraryShelves.Group(entries);

        Assert.Equal(3, shelves.Count);
        Assert.All(shelves, s => Assert.Single(s.Games));
    }

    [Fact]
    public void ShelvesAreOrderedByGameSystemProgression()
    {
        var entries = new[]
        {
            Entry(GameSystem.GameBoyAdvance, "Pokémon Emerald Version"),
            Entry(GameSystem.GameBoy, "Pokémon Red Version"),
            Entry(GameSystem.GameBoyColor, "Pokémon Gold Version"),
        };

        var shelves = LibraryShelves.Group(entries);

        Assert.Equal([GameSystem.GameBoy, GameSystem.GameBoyColor, GameSystem.GameBoyAdvance], shelves.Select(s => s.System));
    }

    [Fact]
    public void GamesWithinAShelfAreSortedByTitleThenRegion()
    {
        var entries = new[]
        {
            Entry(GameSystem.GameBoy, "Pokémon Yellow Version"),
            Entry(GameSystem.GameBoy, "Pokémon Blue Version", "Europe"),
            Entry(GameSystem.GameBoy, "Pokémon Blue Version", "USA"),
        };

        var shelves = LibraryShelves.Group(entries);

        var titles = shelves.Single().Games.Select(g => (g.Title, g.Region)).ToList();
        Assert.Equal(
            [("Pokémon Blue Version", "Europe"), ("Pokémon Blue Version", "USA"), ("Pokémon Yellow Version", "USA")],
            titles);
    }

    [Fact]
    public void EmptyLibraryProducesNoShelves()
    {
        Assert.Empty(LibraryShelves.Group([]));
    }

    [Fact]
    public void NoEmptyShelvesForSystemsWithNothingImported()
    {
        var entries = new[] { Entry(GameSystem.GameBoy, "Pokémon Red Version") };
        var shelves = LibraryShelves.Group(entries);

        Assert.DoesNotContain(shelves, s => s.System != GameSystem.GameBoy);
    }
}
