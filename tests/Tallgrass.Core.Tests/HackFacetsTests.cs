using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V12-4: hack facets (base game, difficulty, region, Pokémon generation, QoL, state, translation) from the catalogue's
/// tags, and filtering by them. What the catalogue does not say is "unknown".</summary>
public class HackFacetsTests
{
    private static LibraryEntry Entry(string title, string sha, bool hack = false, string? baseSha = null, string? id = null) =>
        new(GameSystem.GameBoyAdvance, title, "", "USA", 3, "x.gba", sha, DateTimeOffset.UtcNow, "x.gba", hack, baseSha, id);

    private static readonly HackCatalogue Catalogue = HackCatalogue.Parse("""
        [
          { "id": "unb", "name": "Pokemon Unbound", "patchFormat": "ups", "patchSha1": "0000000000000000000000000000000000000001",
            "tags": ["difficulty modes", "Gen 8 Pokémon", "Gen 9 Pokémon", "Mega Evolution"],
            "baseGame": { "name": "Pokemon - FireRed Version (USA)", "crc32": "DD88761C", "sha1": "" } },
          { "id": "leg", "name": "Pokemon Emerald Legacy", "patchFormat": "ips", "patchSha1": "0000000000000000000000000000000000000002",
            "tags": ["QoL", "complete", "fan translation", "new region"],
            "baseGame": { "name": "Pokemon - Emerald Version (USA, Europe)", "crc32": "1F1C08FB", "sha1": "" } },
          { "id": "bare", "name": "Pokémon Bare", "patchFormat": "ips", "patchSha1": "0000000000000000000000000000000000000003",
            "baseGame": { "name": "Pokemon - FireRed Version (USA)", "crc32": "DD88761C", "sha1": "" } }
        ]
        """);

    private static readonly LibraryEntry FireRed = Entry("Pokémon FireRed Version", "F1");
    private static readonly LibraryEntry Emerald = Entry("Pokémon Emerald Version", "E1");
    private static readonly LibraryEntry Unbound = Entry("Pokémon Unbound 2.1", "U1", true, "F1", "unb");
    private static readonly LibraryEntry Legacy = Entry("Pokémon Emerald Legacy 1.1", "L1", true, "E1", "leg");
    private static readonly LibraryEntry Bare = Entry("Pokémon Bare", "B1", true, "F1", "bare");
    private static readonly LibraryEntry Mystery = Entry("Some Hack", "M1", true); // not in the catalogue, base unknown
    private static readonly List<LibraryEntry> Manifest = [FireRed, Emerald, Unbound, Legacy, Bare, Mystery];

    private static IReadOnlyList<HackFacetValue> Facets(LibraryEntry e) => HackFacets.For(e, Manifest, Catalogue);

    private static List<string> Labels(LibraryEntry e) => Facets(e).Select(v => v.Label).ToList();

    [Fact]
    public void OfficialGamesHaveNoHackFacets()
    {
        Assert.Empty(Facets(FireRed));
    }

    [Fact]
    public void TagsBecomeFacetValues()
    {
        Assert.Equal(
            ["Base: Pokémon FireRed", "Difficulty: Difficulty modes", "Region: unknown", "Pokémon: Gen 8 Pokémon", "Pokémon: Gen 9 Pokémon",
             "QoL: unknown", "State: unknown", "Translation: unknown"],
            Labels(Unbound));
        Assert.Equal(
            ["Base: Pokémon Emerald", "Difficulty: unknown", "Region: New region", "Pokémon: unknown", "QoL: Quality of life", "State: Complete",
             "Translation: Fan translation"],
            Labels(Legacy));
    }

    [Fact]
    public void AHackTheCatalogueSaysNothingAboutIsUnknownOnEveryFacetButItsBase()
    {
        Assert.All(Facets(Bare).Where(v => v.Key != HackFacetKey.BaseGame), v => Assert.True(v.IsUnknown));
        Assert.Equal("Base: unknown", Labels(Mystery)[0]);
    }

    [Fact]
    public void OfferedChipsAreOnlyValuesTheLibraryHasAndSkipFacetsWithNothingKnown()
    {
        var offered = HackFacets.Offered(new[] { Unbound, Legacy, Bare }.Select(Facets)).Select(v => v.Label).ToList();

        Assert.Equal(
            ["Base: Pokémon Emerald", "Base: Pokémon FireRed", "Difficulty: Difficulty modes", "Difficulty: unknown", "Region: New region", "Region: unknown",
             "Pokémon: Gen 8 Pokémon", "Pokémon: Gen 9 Pokémon", "Pokémon: unknown", "QoL: Quality of life", "QoL: unknown", "State: Complete", "State: unknown",
             "Translation: Fan translation", "Translation: unknown"],
            offered);

        // Only Bare: every facet but its base is unknown, and there is one base, so nothing is offered.
        Assert.Empty(HackFacets.Offered([Facets(Bare)]));
    }

    private static List<string> Filtered(LibraryFilter filter) =>
        Manifest.Where(e => filter.Matches(e, _ => false, Facets)).Select(e => e.Title).ToList();

    [Fact]
    public void ChoicesOfOneFacetAreOrAndDifferentFacetsAreAnd()
    {
        var qol = new HackFacetValue(HackFacetKey.QualityOfLife, "Quality of life");
        var modes = new HackFacetValue(HackFacetKey.Difficulty, "Difficulty modes");
        var fireRed = new HackFacetValue(HackFacetKey.BaseGame, "Pokémon FireRed");

        Assert.Equal(["Pokémon Emerald Legacy 1.1"], Filtered(LibraryFilter.None.ToggleHackChoice(qol)));
        var emerald = new HackFacetValue(HackFacetKey.BaseGame, "Pokémon Emerald");
        Assert.Equal(["Pokémon Unbound 2.1", "Pokémon Emerald Legacy 1.1", "Pokémon Bare"], Filtered(LibraryFilter.None.ToggleHackChoice(fireRed).ToggleHackChoice(emerald)));
        Assert.Equal(["Pokémon Emerald Legacy 1.1"], Filtered(LibraryFilter.None.ToggleHackChoice(qol).ToggleHackChoice(fireRed).ToggleHackChoice(emerald)));
        Assert.Empty(Filtered(LibraryFilter.None.ToggleHackChoice(qol).ToggleHackChoice(modes)));
    }

    [Fact]
    public void UnknownIsAValueYouCanFilterOn()
    {
        var unknownRegion = new HackFacetValue(HackFacetKey.Region, HackFacets.Unknown);

        Assert.Equal(["Pokémon Unbound 2.1", "Pokémon Bare", "Some Hack"], Filtered(LibraryFilter.None.ToggleHackChoice(unknownRegion)));
    }

    [Fact]
    public void ChoosingAFacetTogglesOffAgainAndCountsAsAFilter()
    {
        var complete = new HackFacetValue(HackFacetKey.Completeness, "Complete");
        var on = LibraryFilter.None.ToggleHackChoice(complete);

        Assert.False(on.IsEmpty);
        Assert.True(on.ToggleHackChoice(complete).IsEmpty);
    }

    [Fact]
    public void UserHacksJsonTagsAreReadToo()
    {
        Assert.Equal(["difficulty modes", "Gen 8 Pokémon", "Gen 9 Pokémon", "Mega Evolution"], Catalogue.FindById("unb")!.TagList);
        Assert.Empty(Catalogue.FindById("bare")!.TagList);
    }

    [Fact]
    public void BuiltInCatalogueCarriesTheRealTags()
    {
        var real = HackCatalogue.ForLibrary(Path.Combine(Path.GetTempPath(), "tallgrass-no-such-library"));

        Assert.Contains("QoL", real.FindById("emerald-legacy")!.TagList);
        Assert.Contains("Gen 8 Pokemon", real.FindById("unbound")!.TagList);
    }

    [Fact]
    public void FifteenRealHacksOfferTheChipsTheirTagsSupport()
    {
        var real = HackCatalogue.ForLibrary(Path.Combine(Path.GetTempPath(), "tallgrass-no-such-library"));
        var hacks = real.Records.Select(r => Entry(r.DisplayTitle, "H" + r.Id, true, null, r.Id)).ToList();

        var offered = HackFacets.Offered(hacks.Select(h => HackFacets.For(h, hacks, real))).Select(v => v.Label).ToList();

        Assert.Contains("QoL: Quality of life", offered);
        Assert.Contains("QoL: unknown", offered);
        Assert.Contains("State: Complete", offered);
        Assert.Contains("Difficulty: Difficulty modes", offered);
        Assert.Contains("Pokémon: Gen 8 Pokémon", offered);
    }
}