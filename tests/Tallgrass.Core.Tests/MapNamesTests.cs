using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V14-7b: readable place names from the embedded per-game tables (pret's map lists), and the fall-back to the id text.</summary>
public class MapNamesTests
{
    [Theory]
    [InlineData("pokered", "0:0", "Pallet Town")]
    [InlineData("pokered", "0:12", "Route 1")]
    [InlineData("pokered", "0:37", "Red's House 1F")]
    [InlineData("pokeemerald", "1:0", "Littleroot Town - Brendan's House - 1F")]
    [InlineData("pokefirered", "1:78", "Pokemon League - Lance's Room")]
    [InlineData("pokered", "0:153", "Fuchsia Bill's Grandpa's House")]
    [InlineData("pokegold", "24:8", "Player's Neighbor's House")]
    [InlineData("pokegold", "24:11", "Day of Week Siblings' House")]
    [InlineData("pokegold", "26:10", "Mr Pokemon's House")]
    [InlineData("pokeyellow", "0:0", "Pallet Town")]
    [InlineData("pokecrystal", "3:1", "Sprout Tower 1F")]
    [InlineData("pokegold", "1:1", "Olivine Pokecenter 1F")]
    [InlineData("pokeemerald", "0:9", "Littleroot Town")]
    [InlineData("pokeemerald", "0:16", "Route 101")]
    [InlineData("pokeruby", "0:9", "Littleroot Town")]
    [InlineData("pokefirered", "3:0", "Pallet Town")]
    public void KnownMapsGetTheirNames(string game, string key, string expected)
    {
        Assert.Equal(expected, MapNames.For(game, key));
    }

    [Fact]
    public void EveryLiveMapGameHasATable()
    {
        foreach (var map in LiveMap.All.Where(m => m.Generation <= 3))
        {
            Assert.True(MapNames.Has(map.Id), $"no map-name table for {map.Id}");
        }
    }

    [Fact]
    public void UnknownGameOrMapFallsBackToIdText()
    {
        Assert.Null(MapNames.For("pokered", "0:250"));
        Assert.Null(MapNames.For("nosuchgame", "0:1"));
        Assert.Null(MapNames.For(null, "0:1"));
        Assert.Equal("Map 5", NuzlockePanelModel.RouteName("0:5", "nosuchgame"));
        Assert.Equal("Map 3.7", NuzlockePanelModel.RouteName("3:7", "pokered"));
        Assert.Equal("Map 16", MapNames.IdText("0:16"));
        Assert.Equal("start", NuzlockePanelModel.RouteName("start", "pokered"));
    }

    [Fact]
    public void NuzlockePanelRoutesUseNamesButKeepStoredKeys()
    {
        var state = new NuzlockeState { GameId = "g" };
        state.Routes.Add(new NuzlockeRoute { MapKey = "0:12", SpeciesName = "Rattata" });
        var named = NuzlockePanelModel.Lines(state, 30, null, "pokered").Select(l => l.Text).ToList();
        Assert.Contains(" Route 1: Rattata", named);
        Assert.Equal("0:12", state.Routes[0].MapKey);
        var plain = NuzlockePanelModel.Lines(state, 30).Select(l => l.Text).ToList();
        Assert.Contains(" Map 12: Rattata", plain);
    }

    [Theory]
    [InlineData("Littleroot Town - Mays House - 2F", "Littleroot Town - May's House - 2F")]
    [InlineData("Fast Ship Cabins Se Sse Captains Cabin", "Fast Ship Cabins Se Sse Captain's Cabin")]
    [InlineData("Seven Island - Tanoby Ruins - Viapois Chamber", "Seven Island - Tanoby Ruins - Viapois Chamber")]
    [InlineData("Shoal Cave - Low Tide Stairs Room", "Shoal Cave - Low Tide Stairs Room")]
    public void OwnerWordsGetApostrophesAndPluralsStay(string pret, string expected)
    {
        Assert.Equal(expected, MapNames.WithApostrophes(pret));
    }

    [Fact]
    public void NoMapNameKeepsAnOldSpelling()
    {
        var seen = 0;
        foreach (var map in LiveMap.All.Where(m => m.Generation <= 3 && MapNames.Has(m.Id)))
        {
            for (var group = 0; group < 90; group++)
            {
                for (var number = 0; number < 256; number++)
                {
                    if (MapNames.For(map.Id, group, number) is not { } name)
                    {
                        continue;
                    }

                    seen++;
                    var old = name.Split(' ').Where(MapNames.OwnerWords.Contains).ToList();
                    Assert.True(old.Count == 0, $"{map.Id} {group}:{number} \"{name}\" keeps {string.Join(", ", old)} without its apostrophe");
                }
            }
        }

        Assert.True(seen > 500, $"only {seen} map names were checked");
    }

    [Fact]
    public void PlaceNameShowsThePlaceOfTheSnapshot()
    {
        var snap = new LiveSnapshot("pokeemerald", [], 0, 4, 0, 0, 16);
        Assert.Equal("Route 101", MapNames.For(snap));
        Assert.Null(MapNames.For((LiveSnapshot?)null));
    }
}
