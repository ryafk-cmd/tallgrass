using System.Buffers.Binary;
using System.Text;
using Xunit;

namespace Tallgrass.Core.Tests;

public class NdsBannerTests
{
    private const int IconOffset = 0x20;
    private const int IconBytes = 0x200;
    private const int PaletteOffset = 0x220;
    private const int TitlesOffset = 0x240;
    private const int TitleEntryBytes = 128 * 2;
    private const int BannerLength = TitlesOffset + (6 * TitleEntryBytes); // 0x840

    /// <summary>Every icon pixel is palette index 1 (both nibbles of every tile byte set to 1), so the
    /// decoded bitmap is a flat block of palette[1]'s color — enough to prove the tile/palette decode
    /// without needing a real picture. Color is given as 5-bit (0-31) components, the palette's own native
    /// precision, so tests can assert the exact expanded 8-bit value without round-tripping through 8-bit
    /// quantization loss.</summary>
    private static byte[] BuildBanner((int R5, int G5, int B5) color1, string[]? titles = null)
    {
        var b = new byte[BannerLength];
        BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(0x00), 1); // version
        for (var i = 0; i < IconBytes; i++)
        {
            b[IconOffset + i] = 0x11;
        }

        var packed = (ushort)(color1.R5 | (color1.G5 << 5) | (color1.B5 << 10));
        BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(PaletteOffset + 2), packed); // index 1

        if (titles is not null)
        {
            for (var i = 0; i < titles.Length; i++)
            {
                Encoding.Unicode.GetBytes(titles[i]).CopyTo(b, TitlesOffset + (i * TitleEntryBytes));
            }
        }

        return b;
    }

    private static byte Expand5(int v5) => (byte)((v5 << 3) | (v5 >> 2));

    [Fact]
    public void DecodesAFlatIconToTheExactExpandedPaletteColor()
    {
        var banner = NdsBanner.Read(BuildBanner((31, 1, 3)));
        var expected = (Expand5(31), Expand5(1), Expand5(3));

        Assert.NotNull(banner);
        Assert.Equal(NdsBanner.IconWidth * NdsBanner.IconHeight * 3, banner!.IconRgb.Length);
        // Corner and center pixels alike, since every tile byte is the same value.
        AssertPixel(banner.IconRgb, 0, 0, expected);
        AssertPixel(banner.IconRgb, 31, 31, expected);
        AssertPixel(banner.IconRgb, 16, 16, expected);
    }

    private static void AssertPixel(byte[] rgb, int x, int y, (byte R, byte G, byte B) expected)
    {
        var o = ((y * NdsBanner.IconWidth) + x) * 3;
        Assert.Equal(expected.R, rgb[o]);
        Assert.Equal(expected.G, rgb[o + 1]);
        Assert.Equal(expected.B, rgb[o + 2]);
    }

    [Fact]
    public void ReadsAllSixLanguageTitlesInOrder()
    {
        var titles = new[] { "JP Title", "EN Title", "FR Title", "DE Title", "IT Title", "ES Title" };
        var banner = NdsBanner.Read(BuildBanner((0, 0, 0), titles));

        Assert.NotNull(banner);
        Assert.Equal(titles, banner!.Titles);
    }

    [Fact]
    public void PreferredTitlePicksEnglishFirst()
    {
        var banner = NdsBanner.Read(BuildBanner((0, 0, 0), ["日本語", "English Title", "", "", "", ""]))!;

        Assert.Equal("English Title", NdsBanner.PreferredTitle(banner));
    }

    [Fact]
    public void PreferredTitleFallsBackToJapaneseThenFirstNonEmpty()
    {
        var japaneseOnly = NdsBanner.Read(BuildBanner((0, 0, 0), ["日本語のみ", "", "", "", "", ""]))!;
        Assert.Equal("日本語のみ", NdsBanner.PreferredTitle(japaneseOnly));

        var frenchOnly = NdsBanner.Read(BuildBanner((0, 0, 0), ["", "", "Titre français", "", "", ""]))!;
        Assert.Equal("Titre français", NdsBanner.PreferredTitle(frenchOnly));

        var empty = NdsBanner.Read(BuildBanner((0, 0, 0)))!;
        Assert.Equal("", NdsBanner.PreferredTitle(empty));
    }

    [Fact]
    public void ReturnsNullWhenTooShortToCoverTheTrustedPrefix()
    {
        Assert.Null(NdsBanner.Read(new byte[0x100]));
    }

    [Fact]
    public void LocatesAndReadsTheBannerFromARealNdsFileGivenTheHeaderOffset()
    {
        const uint bannerOffset = 0x4000;
        var header = new byte[0x200];
        Encoding.ASCII.GetBytes("POKEMON D").CopyTo(header, 0x00);
        Encoding.ASCII.GetBytes("ADAE").CopyTo(header, 0x0C);
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(0x68), bannerOffset);

        var banner = BuildBanner((3, 31, 1), ["", "Pokémon Diamond", "", "", "", ""]);
        var image = new byte[bannerOffset + banner.Length];
        header.CopyTo(image, 0);
        banner.CopyTo(image, bannerOffset);

        var dir = Directory.CreateTempSubdirectory("tallgrass-nds-banner-");
        try
        {
            var path = Path.Combine(dir.FullName, "d.nds");
            File.WriteAllBytes(path, image);

            var result = NdsBanner.Locate(path);

            Assert.NotNull(result);
            Assert.Equal("Pokémon Diamond", NdsBanner.PreferredTitle(result!));
            AssertPixel(result!.IconRgb, 0, 0, (Expand5(3), Expand5(31), Expand5(1)));
        }
        finally
        {
            dir.Delete(recursive: true);
        }
    }

    [Fact]
    public void ReturnsNullWhenTheHeaderHasNoBannerOffset()
    {
        var header = new byte[0x200]; // IconBannerOffset stays 0
        var dir = Directory.CreateTempSubdirectory("tallgrass-nds-banner-");
        try
        {
            var path = Path.Combine(dir.FullName, "no-banner.nds");
            File.WriteAllBytes(path, header);

            Assert.Null(NdsBanner.Locate(path));
        }
        finally
        {
            dir.Delete(recursive: true);
        }
    }
}
