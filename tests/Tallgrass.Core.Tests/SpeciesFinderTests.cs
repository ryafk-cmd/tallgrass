using PKHeX.Core;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V141-3: "Where do I find it?" over the route helper's wild tables: version filter, map names, ancestors, games with no table, typed names.</summary>
public class SpeciesFinderTests
{
    private static readonly DexPlannerGame Red = new("POKEMON RED", GameVersion.RD);
    private static readonly DexPlannerGame Blue = new("POKEMON BLUE", GameVersion.GN);
    private static readonly DexPlannerGame Crystal = new("PM_CRYSTAL", GameVersion.C);
    private static readonly DexPlannerGame Diamond = new("POKEMON D", GameVersion.D);

    [Fact]
    public void SiblingVersionSlotsAreLeftOut()
    {
        var red = SpeciesFinder.Find(13, [Red]);
        var forest = Assert.Single(red.Games).Spots.Single(s => s.Map == "Viridian Forest");
        Assert.Equal(("grass", 3, 5), (forest.Kind, forest.MinLevel, forest.MaxLevel));
        Assert.Equal(44.9, forest.Percent, 1);

        var blue = SpeciesFinder.Find(13, [Blue]);
        var blueForest = Assert.Single(blue.Games).Spots.Single(s => s.Map == "Viridian Forest");
        Assert.Equal(5.1, blueForest.Percent, 1);

        Assert.NotEmpty(SpeciesFinder.Find(23, [Red]).Games); // Ekans: Red only
        Assert.Empty(SpeciesFinder.Find(23, [Blue]).Games);
    }

    [Fact]
    public void TimesWithTheSameLevelsAndChanceShareOneRow()
    {
        var crystal = Assert.Single(SpeciesFinder.Find(19, [Crystal]).Games); // Rattata
        Assert.Equal(crystal.Spots.Count, crystal.Spots.Select(s => (s.Map, s.Kind, s.MinLevel, s.MaxLevel, s.Percent)).Distinct().Count());
        Assert.Contains(crystal.Spots, s => s.Map == "Sprout Tower 2F" && s.Time == "morning, day");
        Assert.DoesNotContain(crystal.Spots, s => s.Time == "morning, day, night");
    }

    [Fact]
    public void EveryGameListsNamedPlacesOnceEach()
    {
        var result = SpeciesFinder.Find(16, [Red, Crystal]); // Pidgey
        Assert.Equal(["POKEMON RED", "PM_CRYSTAL"], result.Games.Select(g => g.Title));
        foreach (var game in result.Games)
        {
            Assert.NotEmpty(game.Spots);
            Assert.DoesNotContain(game.Spots, s => s.Map.StartsWith("Map ", StringComparison.Ordinal));
            Assert.Equal(game.Spots.Count, game.Spots.Select(s => (s.Map, s.Kind, s.Time)).Distinct().Count());
            Assert.Equal(game.Spots.OrderByDescending(s => s.Percent).Select(s => s.Percent), game.Spots.Select(s => s.Percent));
        }

        Assert.Contains(result.Games[0].Spots, s => s.Map == "Route 1");
        Assert.Equal(0, result.Ancestor);
    }

    [Fact]
    public void NotWildFallsBackToWhatItEvolvesFrom()
    {
        var starmie = SpeciesFinder.Find(121, [Red]);
        Assert.Equal(120, starmie.Ancestor);
        Assert.Equal("Staryu", starmie.AncestorName);
        Assert.Contains(Assert.Single(starmie.Games).Spots, s => s.Map.StartsWith("Seafoam Islands", StringComparison.Ordinal));

        var raichu = SpeciesFinder.Find(26, [Red]); // wild itself in Red's Cerulean Cave (the Power Plant slot is Blue's): no ancestor
        Assert.Equal(0, raichu.Ancestor);
        Assert.All(Assert.Single(raichu.Games).Spots, s => Assert.StartsWith("Cerulean Cave", s.Map, StringComparison.Ordinal));

        var mew = SpeciesFinder.Find(151, [Red]);
        Assert.Empty(mew.Games);
        Assert.Equal(0, mew.Ancestor);
    }

    [Fact]
    public void GamesWithNoTableAreCountedAndHeldInPassesThrough()
    {
        var result = SpeciesFinder.Find(25, [Red, Diamond], ["POKEMON RED", "Vault"]);
        Assert.Equal(1, result.NoTable);
        Assert.Single(result.Games);
        Assert.Equal(["POKEMON RED", "Vault"], result.HeldIn);
        Assert.Equal("Pikachu", result.Name);
        Assert.False(SpeciesFinder.HasTable(GameVersion.D));
        Assert.True(SpeciesFinder.HasTable(GameVersion.LG));
    }

    [Theory]
    [InlineData("pikachu", 25)]
    [InlineData(" Pikachu ", 25)]
    [InlineData("25", 25)]
    [InlineData("#025", 25)]
    [InlineData("Mr. Mime", 122)]
    [InlineData("nidoran f", 29)]
    [InlineData("nidoran m", 32)]
    [InlineData("Farfetch'd", 83)]
    [InlineData("0", 0)]
    [InlineData("650", 0)]
    [InlineData("", 0)]
    [InlineData("pikach", 0)]
    public void TypedNamesResolve(string text, int species) => Assert.Equal(species, SpeciesFinder.Resolve(text));

    [Fact]
    public void SuggestionsMatchTheStartOfTheName()
    {
        Assert.Equal([25], SpeciesFinder.Suggest("pika"));
        Assert.Equal([29, 30, 31, 32, 33, 34], SpeciesFinder.Suggest("nido"));
        Assert.Equal(2, SpeciesFinder.Suggest("char", 2).Count);
        Assert.Empty(SpeciesFinder.Suggest("  "));
    }

    [Fact]
    public void LinesReadPlainly()
    {
        Assert.Equal("Viridian Forest - walking, L3-5, 45%",SpeciesFinder.Line(new SpeciesSpot("Viridian Forest", "grass", 3, 5, 44.9, null)));
        Assert.Equal("Route 30 - super rod, L10, <1%, morning", SpeciesFinder.Line(new SpeciesSpot("Route 30", "super", 10, 10, 0.4, "morning")));
    }
}
