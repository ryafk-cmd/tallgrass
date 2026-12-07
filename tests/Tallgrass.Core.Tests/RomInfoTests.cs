using System.Text;
using Tallgrass.Core;
using Xunit;

namespace Tallgrass.Core.Tests;

public class RomInfoTests
{
    [Fact]
    public void GbHeader()
    {
        var info = RomInfo.Identify(Gb("POKEMON RED", 0x00), "red.gb");
        Assert.Equal(GameSystem.GameBoy, info.System);
        Assert.Equal("POKEMON RED", info.Title);
    }

    [Fact]
    public void GbcHeaderCgbOnly()
    {
        var info = RomInfo.Identify(Gb("POKEMON_SLV", 0xC0), "x.gbc");
        Assert.Equal(GameSystem.GameBoyColor, info.System);
        Assert.Equal("POKEMON_SLV", info.Title);
    }

    [Fact]
    public void GbcDualModeByExtension()
    {
        var info = RomInfo.Identify(Gb("POKEMON_YEL", 0x80), "y.gbc");
        Assert.Equal(GameSystem.GameBoyColor, info.System);
        Assert.Equal("POKEMON_YEL", info.Title);
    }

    [Fact]
    public void GbcDualModeIgnoresExtension()
    {
        // A GB-compatible GBC cart (CGB flag 0x80, e.g. real Gold/Silver) is GameBoyColor from the header
        // alone — a ".gb"-named dump of the same cart must classify identically (R1 review finding).
        var info = RomInfo.Identify(Gb("POKEMON_GLD", 0x80), "gold.gb");
        Assert.Equal(GameSystem.GameBoyColor, info.System);
        Assert.Equal("POKEMON_GLD", info.Title);
    }

    [Fact]
    public void GbaHeader()
    {
        var h = new byte[0x200];
        Encoding.ASCII.GetBytes("POKEMON EMER").CopyTo(h, 0xA0);
        Encoding.ASCII.GetBytes("BPEE").CopyTo(h, 0xAC);
        h[0xB2] = 0x96;
        var info = RomInfo.Identify(h, "e.gba");
        Assert.Equal("BPEE", info.GameCode);
        Assert.Equal(GameSystem.GameBoyAdvance, info.System);
        Assert.Equal("POKEMON EMER", info.Title);
    }

    [Fact]
    public void NdsHeader()
    {
        var h = new byte[0x200];
        Encoding.ASCII.GetBytes("POKEMON D").CopyTo(h, 0);
        Encoding.ASCII.GetBytes("ADAE").CopyTo(h, 0x0C);
        h[0x15C] = 0x56;
        h[0x15D] = 0xCF;
        var info = RomInfo.Identify(h, "d.nds");
        Assert.Equal(GameSystem.NintendoDS, info.System);
        Assert.Equal("POKEMON D", info.Title);
    }

    [Fact]
    public void ThreeDsNcsd()
    {
        var h = new byte[0x200];
        Encoding.ASCII.GetBytes("NCSD").CopyTo(h, 0x100);
        var info = RomInfo.Identify(h, "s.3ds");
        Assert.Equal(GameSystem.Nintendo3DS, info.System);
        Assert.Equal("", info.Title);
    }

    [Fact]
    public void GarbageIsUnknown()
    {
        var info = RomInfo.Identify(new byte[0x200], "x.bin");
        Assert.Equal(GameSystem.Unknown, info.System);
    }

    [Fact]
    public void ShortInputIsUnknown()
    {
        var info = RomInfo.Identify(new byte[4], "x.gb");
        Assert.Equal(GameSystem.Unknown, info.System);
    }

    [Theory]
    [InlineData(GameSystem.GameBoy, "Game Boy")]
    [InlineData(GameSystem.GameBoyColor, "Game Boy Color")]
    [InlineData(GameSystem.GameBoyAdvance, "Game Boy Advance")]
    [InlineData(GameSystem.NintendoDS, "Nintendo DS")]
    [InlineData(GameSystem.Nintendo3DS, "Nintendo 3DS")]
    public void DisplayNameReadsAsARealProductName(GameSystem system, string expected)
    {
        // Task V1-15 finding 4: shelf headings used to read "GameBoy", "GameBoyColor", "GameBoyAdvance" (the
        // bare enum name). The folder name on disk (GameSystem.ToString()) is untouched - only display text.
        Assert.Equal(expected, system.DisplayName());
    }

    private static byte[] Gb(string title, byte cgb)
    {
        var h = new byte[0x200];
        new byte[] { 0xCE, 0xED, 0x66, 0x66 }.CopyTo(h, 0x104);
        Encoding.ASCII.GetBytes(title).CopyTo(h, 0x134);
        h[0x143] = cgb;
        return h;
    }
}
