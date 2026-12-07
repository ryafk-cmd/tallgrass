using System.Buffers.Binary;
using System.Text;
using Xunit;

namespace Tallgrass.Core.Tests;

public class NdsHeaderTests
{
    private static byte[] BuildHeader(uint bannerOffset = 0x4000, byte unitCode = 0x00, byte region = 0x00)
    {
        var h = new byte[0x200];
        Encoding.ASCII.GetBytes("POKEMON D").CopyTo(h, 0x00);
        Encoding.ASCII.GetBytes("ADAE").CopyTo(h, 0x0C);
        Encoding.ASCII.GetBytes("01").CopyTo(h, 0x10);
        h[0x12] = unitCode;
        h[0x1D] = region;
        BinaryPrimitives.WriteUInt32LittleEndian(h.AsSpan(0x68), bannerOffset);
        return h;
    }

    [Fact]
    public void ParsesEveryField()
    {
        var info = NdsHeaderInfo.Parse(BuildHeader(bannerOffset: 0x5000, unitCode: 0x02, region: 0x40));

        Assert.Equal("POKEMON D", info.Title);
        Assert.Equal("ADAE", info.GameCode);
        Assert.Equal("01", info.MakerCode);
        Assert.Equal(NdsUnitCode.NdsAndDsi, info.UnitCode);
        Assert.Equal(NdsRegion.Korea, info.Region);
        Assert.Equal(0x5000u, info.IconBannerOffset);
    }

    [Fact]
    public void NormalRegionAndPlainNdsUnitCodeAreTheDefaultZeroValues()
    {
        var info = NdsHeaderInfo.Parse(BuildHeader());

        Assert.Equal(NdsUnitCode.Nds, info.UnitCode);
        Assert.Equal(NdsRegion.Normal, info.Region);
    }

    [Fact]
    public void ReturnsEmptyWhenTooShortToReachTheBannerOffset()
    {
        Assert.Equal(NdsHeaderInfo.Empty, NdsHeaderInfo.Parse(new byte[0x40]));
    }

    [Fact]
    public void RomInfoIdentifyUsesTheSameHeaderParseForTitleAndGameCode()
    {
        var header = BuildHeader();
        header[0x15C] = 0x56;
        header[0x15D] = 0xCF;

        var info = RomInfo.Identify(header, "d.nds");

        Assert.Equal(GameSystem.NintendoDS, info.System);
        Assert.Equal("POKEMON D", info.Title);
        Assert.Equal("ADAE", info.GameCode);
    }
}
