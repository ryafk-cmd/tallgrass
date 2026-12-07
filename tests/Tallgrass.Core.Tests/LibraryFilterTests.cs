using Tallgrass.Core;
using Xunit;

namespace Tallgrass.Core.Tests;

public class LibraryFilterTests
{
    private static LibraryEntry E(string title, GameSystem system, string region, int gen, bool hack = false) =>
        new(system, title, "XXXX", region, gen, title + ".rom", title, DateTimeOffset.UnixEpoch, title, hack);

    private static readonly LibraryEntry Red = E("Pokémon Red Version", GameSystem.GameBoy, "USA", 1);
    private static readonly LibraryEntry Gold = E("Pokémon Gold Version", GameSystem.GameBoyColor, "USA", 2);
    private static readonly LibraryEntry GoldEu = E("Pokémon Gold Version", GameSystem.GameBoyColor, "Europe", 2);
    private static readonly LibraryEntry Emerald = E("Pokémon Emerald Version", GameSystem.GameBoyAdvance, "USA", 3);
    private static readonly LibraryEntry Platinum = E("Pokémon Platinum Version", GameSystem.NintendoDS, "USA", 4);
    private static readonly LibraryEntry Ambrosia = E("Pokémon Ambrosia", GameSystem.GameBoyColor, "", 0, hack: true);
    private static readonly LibraryEntry[] All = [Red, Gold, GoldEu, Emerald, Platinum, Ambrosia];

    private static List<LibraryEntry> Run(LibraryFilter f, Func<LibraryEntry, bool>? hasSave = null) =>
        All.Where(e => f.Matches(e, hasSave ?? (_ => false))).ToList();

    [Fact]
    public void NoFilterMatchesEverythingAndIsEmpty()
    {
        Assert.True(LibraryFilter.None.IsEmpty);
        Assert.Equal(All.Length, Run(LibraryFilter.None).Count);
    }

    [Fact]
    public void TwoSystemsInOneFacetAreOr()
    {
        var f = LibraryFilter.None.ToggleSystem(GameSystem.GameBoy).ToggleSystem(GameSystem.NintendoDS);
        Assert.Equal([Red, Platinum], Run(f));
    }

    [Fact]
    public void DifferentFacetsAreAnd()
    {
        var f = LibraryFilter.None.ToggleSystem(GameSystem.GameBoyColor).ToggleRegion("europe");
        Assert.Equal([GoldEu], Run(f));
    }

    [Fact]
    public void GenerationChipMatchesTheGeneration()
    {
        Assert.Equal([Platinum], Run(LibraryFilter.None.ToggleGeneration(4)));
        Assert.Equal([Gold, GoldEu], Run(LibraryFilter.None.ToggleGeneration(2)));
    }

    [Fact]
    public void OfficialAndHackChipsToggleAndExcludeEachOther()
    {
        var hacks = LibraryFilter.None.WithHack(HackFacet.HacksOnly);
        Assert.Equal([Ambrosia], Run(hacks));
        Assert.Equal(5, Run(LibraryFilter.None.WithHack(HackFacet.OfficialOnly)).Count);
        Assert.True(hacks.WithHack(HackFacet.HacksOnly).IsEmpty);
    }

    [Fact]
    public void HasSaveChipUsesTheSuppliedSaveCheck()
    {
        var f = LibraryFilter.None.ToggleHasSave();
        Assert.Equal([Emerald], Run(f, e => e == Emerald));
        Assert.Empty(Run(f));
    }

    [Fact]
    public void SearchNeedsEveryWordAndMatchesRegionSystemAndGeneration()
    {
        Assert.Equal([Gold, GoldEu], Run(LibraryFilter.None.WithSearch("gold")));
        Assert.Equal([GoldEu], Run(LibraryFilter.None.WithSearch("GOLD  europe")));
        Assert.Equal([Platinum], Run(LibraryFilter.None.WithSearch("ds platinum")));
        Assert.Equal([Platinum], Run(LibraryFilter.None.WithSearch("gen 4")));
        Assert.Equal([Platinum], Run(LibraryFilter.None.WithSearch("gen4")));
        Assert.Equal([Ambrosia], Run(LibraryFilter.None.WithSearch("rom hack")));
        Assert.Empty(Run(LibraryFilter.None.WithSearch("nonsense")));
    }

    [Fact]
    public void BlankSearchIsEmptyAndTogglesRoundTrip()
    {
        Assert.True(LibraryFilter.None.WithSearch("   ").IsEmpty);
        var on = LibraryFilter.None.ToggleSystem(GameSystem.GameBoy);
        Assert.False(on.IsEmpty);
        Assert.True(on.ToggleSystem(GameSystem.GameBoy).IsEmpty);
        Assert.True(LibraryFilter.None.IsEmpty, "the shared None instance must not be mutated");
    }

    [Fact]
    public void ApplyKeepsShelfOrderAndDropsEmptyShelves()
    {
        var shelves = LibraryShelves.Group(All);
        var kept = LibraryFilter.None.ToggleGeneration(2).Apply(shelves, _ => false);
        var shelf = Assert.Single(kept);
        Assert.Equal(GameSystem.GameBoyColor, shelf.System);
        Assert.Equal([GoldEu, Gold], shelf.Games); // shelves sort by title, then region
        Assert.Equal(shelves.Count, LibraryFilter.None.Apply(shelves, _ => false).Count);
    }

    [Fact]
    public void FacetsOfferOnlyValuesThatExist()
    {
        var facets = LibraryFacets.From([Red, Gold, Platinum]);
        Assert.Equal([GameSystem.GameBoy, GameSystem.GameBoyColor, GameSystem.NintendoDS], facets.Systems);
        Assert.Equal([1, 2, 4], facets.Generations);
        Assert.Equal(["USA"], facets.Regions);
        Assert.False(facets.HasHacks);
        Assert.True(LibraryFacets.From(All).HasHacks);
    }
}
