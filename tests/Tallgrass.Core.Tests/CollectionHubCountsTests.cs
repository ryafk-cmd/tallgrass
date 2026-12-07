using Tallgrass.Core;
using Xunit;

namespace Tallgrass.Core.Tests;

public class CollectionHubCountsTests
{
    [Theory]
    [InlineData(0, "Empty: deposit your first Pokémon")]
    [InlineData(1, "1 Pokémon kept")]
    [InlineData(12, "12 Pokémon kept")]
    public void VaultLineNamesTheCountOrTheFirstStep(int kept, string expected) =>
        Assert.Equal(expected, CollectionHubCounts.VaultLine(kept));

    [Theory]
    [InlineData(0, "No teams saved yet")]
    [InlineData(1, "1 team saved")]
    [InlineData(3, "3 teams saved")]
    public void TeamsLineIsPlural(int teams, string expected) =>
        Assert.Equal(expected, CollectionHubCounts.TeamsLine(teams));

    [Fact]
    public void JournalLineIsNullWhenNothingWasPlayedAndNamesHoursOrMinutes()
    {
        Assert.Null(CollectionHubCounts.JournalLine(TimeSpan.Zero, 0));
        Assert.Equal("12 h played in 5 sessions", CollectionHubCounts.JournalLine(TimeSpan.FromHours(12.4), 5));
        Assert.Equal("20 min played in 1 session", CollectionHubCounts.JournalLine(TimeSpan.FromMinutes(20), 1));
        Assert.Equal("4 min played, sessions not recorded yet", CollectionHubCounts.JournalLine(TimeSpan.FromMinutes(4), 0));
    }

    [Fact]
    public void LivingDexAndTrainerLinesAreNullAtZero()
    {
        Assert.Null(CollectionHubCounts.LivingDexLine(0));
        Assert.Equal("1 species caught", CollectionHubCounts.LivingDexLine(1));
        Assert.Null(CollectionHubCounts.TrainerCardLine(0));
        Assert.Equal("2 games with a save", CollectionHubCounts.TrainerCardLine(2));
    }

    [Fact]
    public void OwnedLineReadsOwnedOverTotalAndIsNullWhenNothingIsCounted()
    {
        Assert.Equal("142 / 649 owned", CollectionHubCounts.OwnedLine(142, 649));
        Assert.Equal("0 / 649 owned", CollectionHubCounts.OwnedLine(0, 649));
        Assert.Null(CollectionHubCounts.OwnedLine(5, 0));
        Assert.Null(CollectionHubCounts.OwnedLine(-1, 649));
    }

    [Fact]
    public void DistinctSpeciesUnionsHoldingsAndCaughtFlags()
    {
        var input = new LivingDexInput(
            [new DexHolding(25, false, true, "RED"), new DexHolding(25, true, true, "Vault")],
            [new DexCaught("RED", new HashSet<int> { 25, 4, 7 })]);
        Assert.Equal(3, CollectionHubCounts.DistinctSpecies(input));
    }
}
