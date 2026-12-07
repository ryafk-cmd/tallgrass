using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task D1-1: NdsHeaderInfo.Parse against the owner's real "Pokemon - Platinum Version (USA).zip"
/// dump (test-games/), captured once directly on the Windows machine that has it - the hex below is the
/// dump's actual first 0x160 header bytes (title through the logo CRC RomInfo.Identify checks), so this test
/// exercises the real values production code ships against without needing test-games at test time (gitignored,
/// unavailable in the cloud sandbox - same convention as KnownDumpsTests). Every field parsed correctly first
/// try; no production code changes were needed.</summary>
public class NdsHeaderRealDumpTests
{
    internal const string RealPlatinumHeaderHex =
        "504F4B454D4F4E20504C000043505545303100000A0000000000000000000000004000000008000200000002" +
        "F8231000009840000000380200003802FC77020000104300B41B0000002C4300700E000000661000400F0000" +
        "000000000000000057664100F8081808003C4300B8F87E0DAC0A00028801380200000000000000003C303C06" +
        "00400000A04B0000000000000000000000000000000000000000000000000000000000000000000000000000" +
        "0000000000000000000000000000000024FFAE51699AA2213D84820A84E409AD11248B98C0817F21A352BE19" +
        "9309CE2010464A4AF82731EC58C7E83382E3CEBF85F4DF94CE4B09C194568AC01372A7FC9F844D73A3CA9A61" +
        "5897A327FC039876231DC7610304AE56BF38840040A70EFDFF52FE036F9530F197FBC08560D68025A963BE03" +
        "014E38E2F9A234FFBB3E0344780090CB88113A9465C07C6387F03CAFD625E48B380AAC7221D4F80756CF5ECE";

    [Fact]
    public void ParsesTheRealPlatinumUsaHeader()
    {
        var header = Convert.FromHexString(RealPlatinumHeaderHex);

        var info = NdsHeaderInfo.Parse(header);

        Assert.Equal("POKEMON PL", info.Title);
        Assert.Equal("CPUE", info.GameCode);
        Assert.Equal("01", info.MakerCode);
        Assert.Equal(NdsUnitCode.Nds, info.UnitCode);
        Assert.Equal(NdsRegion.Normal, info.Region);
        Assert.Equal(0x433C00u, info.IconBannerOffset);
    }

    [Fact]
    public void RomInfoIdentifiesTheRealPlatinumUsaHeaderAsNintendoDS()
    {
        var header = Convert.FromHexString(RealPlatinumHeaderHex);

        var info = RomInfo.Identify(header, "Pokemon - Platinum Version (USA).nds");

        Assert.Equal(GameSystem.NintendoDS, info.System);
        Assert.Equal("POKEMON PL", info.Title);
        Assert.Equal("CPUE", info.GameCode);
    }
}
