using System.Buffers.Binary;
using System.Text;
using Xunit;

namespace Tallgrass.Core.Tests;

public class ThreeDsTitleTests
{
    private const int TitlesOffset = 8;
    private const int TitleEntrySize = 0x200;

    private static byte[] BuildSmdh(string englishTitle)
    {
        var data = new byte[TitlesOffset + (16 * TitleEntrySize)];
        "SMDH"u8.CopyTo(data);
        var offset = TitlesOffset + (SmdhInfo.EnglishLanguageIndex * TitleEntrySize);
        Encoding.Unicode.GetBytes(englishTitle).CopyTo(data, offset);
        return data;
    }

    /// <summary>Builds a synthetic NCSD image: partition 0's NCCH at 0x4000, its ExeFS right after a small
    /// extended header, with the icon (SMDH) as the ExeFS's only file entry.</summary>
    private static byte[] BuildNcsdWithIcon(byte[] smdh, string iconEntryName = "icon", int iconOffsetInExeFs = 0)
    {
        const int ncchOffset = 0x4000;
        const int exeFsOffset = ncchOffset + 0x1000; // arbitrary gap after the NCCH header, media-unit aligned
        var exeFsHeaderStart = exeFsOffset;
        var iconFileStart = exeFsHeaderStart + 0x200; // right after the ExeFS header
        var totalLength = iconFileStart + iconOffsetInExeFs + smdh.Length;
        var img = new byte[totalLength];

        "NCSD"u8.CopyTo(img.AsSpan(0x100));
        BinaryPrimitives.WriteUInt32LittleEndian(img.AsSpan(0x120), ncchOffset / 0x200); // partition 0 offset, media units

        "NCCH"u8.CopyTo(img.AsSpan(ncchOffset + 0x100));
        BinaryPrimitives.WriteUInt32LittleEndian(img.AsSpan(ncchOffset + 0x1A0), (uint)((exeFsOffset - ncchOffset) / 0x200));
        BinaryPrimitives.WriteUInt32LittleEndian(img.AsSpan(ncchOffset + 0x1A4), (uint)((0x200 + smdh.Length + 0x1FF) / 0x200));

        Encoding.ASCII.GetBytes(iconEntryName).CopyTo(img, exeFsHeaderStart); // entry 0: name (8 bytes, truncated/padded by CopyTo)
        BinaryPrimitives.WriteUInt32LittleEndian(img.AsSpan(exeFsHeaderStart + 8), (uint)iconOffsetInExeFs); // file offset, relative to end of ExeFS header
        BinaryPrimitives.WriteUInt32LittleEndian(img.AsSpan(exeFsHeaderStart + 12), (uint)smdh.Length);

        smdh.CopyTo(img, iconFileStart + iconOffsetInExeFs);
        return img;
    }

    [Fact]
    public void LocatesAndReadsTheTitleFromASyntheticNcsdImage()
    {
        var img = BuildNcsdWithIcon(BuildSmdh("Pokémon Sun"));

        Assert.Equal("Pokémon Sun", ThreeDsTitle.Locate(img));
    }

    [Fact]
    public void ReturnsEmptyWhenThereIsNoIconEntry()
    {
        var img = BuildNcsdWithIcon(BuildSmdh("Pokémon Sun"), iconEntryName: "banner");

        Assert.Equal("", ThreeDsTitle.Locate(img));
    }

    [Fact]
    public void ReturnsEmptyForABareNcchWithNoExeFs()
    {
        var img = new byte[0x200];
        "NCCH"u8.CopyTo(img.AsSpan(0x100));
        // ExeFS offset/size left as zero.

        Assert.Equal("", ThreeDsTitle.Locate(img));
    }

    [Fact]
    public void ReturnsEmptyForGarbageOrTruncatedData()
    {
        Assert.Equal("", ThreeDsTitle.Locate(new byte[0x100]));
        Assert.Equal("", ThreeDsTitle.Locate(new byte[0x5000]));
    }

    [Fact]
    public void ReturnsEmptyWhenTheImageIsTruncatedBeforeTheIconFileEnds()
    {
        var full = BuildNcsdWithIcon(BuildSmdh("Pokémon Sun"));

        Assert.Equal("", ThreeDsTitle.Locate(full.AsSpan(0, full.Length - 10)));
    }

    // Regression for V13-1: on every real dump the icon sits after '.code' and 'banner' (Sun: 0x62E800 into the
    // ExeFS, about 6 MB into the image), far past the 1 MiB prefix the first version read.
    [Fact]
    public void FindsAnIconThatSitsMegabytesIntoTheExeFs()
    {
        var img = BuildNcsdWithIcon(BuildSmdh("PokÃ©mon Sun"), iconOffsetInExeFs: 0x62E800);

        Assert.Equal("PokÃ©mon Sun", ThreeDsTitle.Locate(img));
    }

    [Fact]
    public void ReadsTheTitleThroughAZipEntryStreamThatCannotSeek()
    {
        var img = BuildNcsdWithIcon(BuildSmdh("PokÃ©mon Moon"), iconOffsetInExeFs: 0x62E800);
        var dir = Directory.CreateTempSubdirectory("tallgrass-3ds-zip-");
        try
        {
            var path = Path.Combine(dir.FullName, "moon.zip");
            using (var zip = System.IO.Compression.ZipFile.Open(path, System.IO.Compression.ZipArchiveMode.Create))
            {
                using var s = zip.CreateEntry("Pokemon Moon.3ds", System.IO.Compression.CompressionLevel.Optimal).Open();
                s.Write(img);
            }

            Assert.Equal("PokÃ©mon Moon", ThreeDsTitle.Locate(path));
            Assert.Equal(BuildSmdh("x").Length, ThreeDsTitle.LocateSmdh(path).Length);
        }
        finally
        {
            dir.Delete(recursive: true);
        }
    }

    [Fact]
    public void LargeIconPixelsLandWhereTheTiledMortonLayoutPutsThem()
    {
        var smdh = new byte[0x36C0];
        "SMDH"u8.CopyTo(smdh);
        // Tile 7 = tile column 1, row 1 (6 tiles per row). Pixel 2 inside a tile is (x 0, y 1); pixel 5 is (x 3, y 0).
        BinaryPrimitives.WriteUInt16LittleEndian(smdh.AsSpan(0x24C0 + (((7 * 64) + 2) * 2)), 0xF800); // pure red
        BinaryPrimitives.WriteUInt16LittleEndian(smdh.AsSpan(0x24C0 + (((7 * 64) + 5) * 2)), 0x001F); // pure blue

        var rgb = SmdhInfo.ReadLargeIconRgb(smdh)!;

        Assert.Equal(48 * 48 * 3, rgb.Length);
        var red = ((9 * 48) + 8) * 3;
        Assert.Equal([255, 0, 0], rgb[red..(red + 3)]);
        var blue = ((8 * 48) + 11) * 3;
        Assert.Equal([0, 0, 255], rgb[blue..(blue + 3)]);
        Assert.Equal(2, rgb.Count(b => b != 0)); // nothing else was painted
    }

    [Fact]
    public void IconIsNullWhenTheBlobIsNotAFullSmdh()
    {
        Assert.Null(SmdhInfo.ReadLargeIconRgb(BuildSmdh("Short")));
        Assert.Null(SmdhInfo.ReadLargeIconRgb(new byte[0x36C0]));
    }
    [Fact]
    public void RomInfoIdentifyFillsInTheTitleForA3dsImage()
    {
        var img = BuildNcsdWithIcon(BuildSmdh("Pokémon Sun"));
        var dir = Directory.CreateTempSubdirectory("tallgrass-3ds-title-");
        try
        {
            var path = Path.Combine(dir.FullName, "sun.3ds");
            File.WriteAllBytes(path, img);

            var info = RomInfo.Identify(path);

            Assert.Equal(GameSystem.Nintendo3DS, info.System);
            Assert.Equal("Pokémon Sun", info.Title);
        }
        finally
        {
            dir.Delete(recursive: true);
        }
    }
}
