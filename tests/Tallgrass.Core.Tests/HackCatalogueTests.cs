using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V12-2: the catalogue of known hack patches and the base game each one needs.</summary>
public class HackCatalogueTests
{
    [Theory]
    [InlineData("Pokemon - Crystal Version (USA, Europe) (Rev 1)", "Pokémon Crystal (Rev 1)")]
    [InlineData("Pokemon - Crystal Version (USA)", "Pokémon Crystal")]
    [InlineData("Pokemon - FireRed Version (USA)", "Pokémon FireRed")]
    [InlineData("Pokemon - Yellow Version - Special Pikachu Edition (USA, Europe) (CGB+SGB Enhanced)", "Pokémon Yellow")]
    [InlineData("Pokémon Crystal Version (Rev 1)", "Pokémon Crystal (Rev 1)")]
    [InlineData("Pokémon Emerald Version", "Pokémon Emerald")]
    public void GameNamesAreShownWithoutRegionNoise(string name, string friendly)
    {
        Assert.Equal(friendly, HackCatalogue.FriendlyGameName(name));
    }

    [Fact]
    public void RevisionsOfOneGameShareAFamilyAndDifferentGamesDoNot()
    {
        Assert.Equal(HackCatalogue.GameFamily("Pokemon - Crystal Version (USA, Europe) (Rev 1)"), HackCatalogue.GameFamily("Pokémon Crystal Version"));
        Assert.NotEqual(HackCatalogue.GameFamily("Pokémon Gold Version"), HackCatalogue.GameFamily("Pokémon Crystal Version"));
        Assert.True(HackCatalogue.HasRevision("Pokémon Crystal Version (Rev 1)"));
        Assert.False(HackCatalogue.HasRevision("Pokémon Crystal Version"));
    }

    [Fact]
    public void BuiltInCatalogueKnowsTheFifteenRealHacksAndTheirBases()
    {
        var catalogue = HackCatalogue.ForLibrary(Path.Combine(Path.GetTempPath(), "tallgrass-no-such-library"));

        Assert.Equal(15, catalogue.Records.Count);
        Assert.Equal("Pokémon Crystal (Rev 1)", catalogue.NameForBaseCrc(0x3358E30A));
        Assert.Equal("Pokémon Emerald", catalogue.NameForBaseCrc(0x1F1C08FB));
        Assert.Equal("Pokémon FireRed", catalogue.NameForBaseCrc(0xDD88761C));
        Assert.Null(catalogue.NameForBaseCrc(0x12345678));
        var ambrosia = catalogue.Records.Single(r => r.Id == "ambrosia");
        Assert.Equal("ips", ambrosia.PatchFormat);
        Assert.Equal(0x3358E30Au, ambrosia.BaseGame.Crc);
    }

    [Fact]
    public void ParseSkipsRecordsThatCannotBeUsedAndFindsPatchesBySha1()
    {
        var patch = "PATCHxEOF"u8.ToArray();
        var sha1 = RomHashes.Sha1Hex(patch);
        var catalogue = HackCatalogue.Parse($$"""
            [
              { "id": "ok", "name": "Ok", "patchFormat": "ips", "patchSha1": "{{sha1}}", "baseGame": { "name": "Pokemon - Red Version", "crc32": "9F7FDD53", "sha1": "" } },
              { "id": "nobase", "name": "No base", "patchFormat": "ips", "patchSha1": "{{sha1}}" },
              { "id": "badcrc", "name": "Bad crc", "patchFormat": "ips", "patchSha1": "{{sha1}}", "baseGame": { "name": "x", "crc32": "zz" } },
              { "id": "nosha", "name": "No sha", "patchFormat": "ips", "baseGame": { "name": "x", "crc32": "00000001" } }
            ]
            """);

        Assert.Single(catalogue.Records);
        Assert.Equal("ok", catalogue.FindByPatch(patch)!.Id);
        Assert.Null(catalogue.FindByPatch("something else"u8));
    }

    [Fact]
    public void ABrokenHacksJsonInTheLibraryFallsBackToTheBuiltInList()
    {
        var dir = Directory.CreateTempSubdirectory("tallgrass-catalogue-").FullName;
        try
        {
            File.WriteAllText(Path.Combine(dir, "hacks.json"), "{ this is not json");

            Assert.Equal(15, HackCatalogue.ForLibrary(dir).Records.Count);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }
}
