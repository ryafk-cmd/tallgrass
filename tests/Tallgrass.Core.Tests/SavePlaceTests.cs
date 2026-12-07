using PKHeX.Core;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>LF2-5: the Game hero's "Last save" place comes from the save file at LiveCheck's real-checked offsets, named by MapNames.
/// The owner's only Gen 1-3 battery save (FireRed) is blank (all 0xFF, never saved in game), so these use PKHeX-built saves.</summary>
public class SavePlaceTests
{
    [Fact]
    public void Gen1SaveNamesItsCurrentMap()
    {
        var sav = new SAV1(LanguageID.English, GameVersion.RD);
        sav.Data[0x260A] = 51;
        Assert.Equal(("pokered", 0, 51), SavePlace.MapOf(sav));
        Assert.Equal("Viridian Forest", SavePlace.Read(sav));
        Assert.Equal("Viridian Forest", SaveSummaryReader.Read(sav)!.Place);
    }

    [Fact]
    public void Gen3SaveNamesSaveBlock1Location()
    {
        var sav = new SAV3E();
        sav.Large[4] = 0;
        sav.Large[5] = 1;
        Assert.Equal("Slateport City", SavePlace.Read(sav));
    }

    [Fact]
    public void JapaneseGen1AndUnknownMapsGiveNoPlace()
    {
        Assert.Null(SavePlace.Read(new SAV1(LanguageID.Japanese, GameVersion.RD)));
        var sav = new SAV1(LanguageID.English, GameVersion.RD);
        sav.Data[0x260A] = 0xFE;
        Assert.Null(SavePlace.Read(sav));
        Assert.Null(SavePlace.Read(null));
    }
}
