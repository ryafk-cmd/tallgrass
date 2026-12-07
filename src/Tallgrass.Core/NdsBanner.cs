using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;

namespace Tallgrass.Core;

/// <summary>The banner data NdsBanner reads: a 32x32 RGB24 icon bitmap (row-major, PngWriter-ready) and the
/// six base-language localized titles, indexed like NdsBanner.Languages (Japanese, English, French, German,
/// Italian, Spanish).</summary>
public sealed record NdsBannerInfo(byte[] IconRgb, IReadOnlyList<string> Titles);

/// <summary>Locates and reads a DS cartridge's banner (icon + localized titles), task 2.1's "banner" half.
/// The banner sits at the file offset NdsHeader's IconBannerOffset points to (header.cs already parses that
/// field); its own layout is: u16 version, u16 crc, 28 bytes reserved, then a fixed, version-independent
/// prefix this class reads in full: a 32x32 4bpp tiled icon bitmap (0x20, 512 bytes), a 16-color palette
/// (0x220, 32 bytes) and six 128-UTF16-char title strings — Japanese, English, French, German, Italian,
/// Spanish, in that order (0x240, 256 bytes each, 1536 bytes total). Offsets cross-checked live against two
/// independent public sources: devkitPro/ndstool's banner.h/banner.cpp (C struct + the RGB16/tile_data
/// packing the original write-side code uses) and CTurt/IconExtractor's nds.h (an independent read-side
/// struct) — both agree field-for-field on this prefix.
/// <para>Out of scope, deliberately: newer banner versions (0x0002 adds a Chinese title, 0x0003 Korean,
/// 0x0103 a DSi animated icon) beyond this fixed six-language prefix — the two sources above actually
/// disagree on the total banner size those versions occupy (ndstool's own CalcBannerSize vs. ndspy's
/// _ICON_BANNER_LENGTHS differ for v2/v3 by hundreds of bytes, and GBATEK — normally the tie-breaker — is
/// blocked by this sandbox's network proxy, same restriction 3DS work hit for 3dbrew). Every Phase 1/2 test
/// target is a worldwide/US/EU release using the base six languages, so this doesn't block real dumps; a
/// genuinely Chinese/Korean-only release would just read its banner's Japanese/English/... slots as empty
/// (garbage past the trusted 0x840 prefix is never read) and fall back like SmdhInfo's title selection
/// does. Same shape as ThreeDsTitle explicitly leaving CIA out of scope.</para>
/// <para>Palette index 0 is conventionally "no color"/backdrop on a real icon, not decoded specially here
/// (no alpha channel — PngWriter is RGB24-only, same as every other Tallgrass-generated PNG); it renders as
/// whatever color the cartridge's author put in palette slot 0.</para></summary>
public static class NdsBanner
{
    public static readonly string[] Languages = ["Japanese", "English", "French", "German", "Italian", "Spanish"];
    public const int EnglishLanguageIndex = 1;
    public const int JapaneseLanguageIndex = 0;

    public const int IconWidth = 32;
    public const int IconHeight = 32;

    private const int IconOffset = 0x20;
    private const int IconBytes = 0x200;
    private const int PaletteOffset = 0x220;
    private const int PaletteColors = 16;
    private const int TitlesOffset = 0x240;
    private const int TitleEntryChars = 128;
    private const int TitleEntryBytes = TitleEntryChars * 2;
    private const int TrustedPrefixLength = TitlesOffset + (6 * TitleEntryBytes); // 0x840

    /// <summary>Reads a .nds file, or the first one inside a .zip, and returns its banner — or null if the
    /// file is too short, isn't recognized as NDS, or has no banner offset.</summary>
    public static NdsBannerInfo? Locate(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        if (path.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
        {
            using var zip = ZipFile.OpenRead(path);
            var entry = zip.Entries.FirstOrDefault(e => Path.GetExtension(e.Name).Equals(".nds", StringComparison.OrdinalIgnoreCase));
            if (entry is null)
            {
                return null;
            }

            using var zs = entry.Open();
            using var buffered = Buffer(zs);
            return Locate(buffered);
        }

        using var f = File.OpenRead(path);
        return Locate(f);
    }

    /// <summary>The game's cover for a library tile (review D1-8, M2): the banner icon upscaled with a border, as PNG bytes,
    /// or null when the file has no readable banner (a missing, unreadable or non-NDS file never throws).</summary>
    public static byte[]? TryComposeCoverPng(string path)
    {
        try
        {
            var banner = Locate(path);
            return banner is null ? null : IconCoverCompositor.ComposeToPng(banner.IconRgb, IconWidth, IconHeight);
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>Task LF2-3: the banner icon at its native 32x32, no upscale and no border, as PNG bytes (the app scales it by a whole
    /// number itself so it stays crisp); null when the file has no readable banner (never throws).</summary>
    public static byte[]? TryIconPng(string path)
    {
        try
        {
            var banner = Locate(path);
            return banner is null ? null : PngWriter.Write(banner.IconRgb, IconWidth, IconHeight);
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static NdsBannerInfo? Locate(Stream s)
    {
        var headerBuf = new byte[0x200];
        var headerLen = s.ReadAtLeast(headerBuf, headerBuf.Length, throwOnEndOfStream: false);
        var header = NdsHeaderInfo.Parse(headerBuf.AsSpan(0, headerLen));
        if (header.IconBannerOffset == 0)
        {
            return null;
        }

        if (!s.CanSeek)
        {
            return null;
        }

        s.Seek(header.IconBannerOffset, SeekOrigin.Begin);
        var bannerBuf = new byte[TrustedPrefixLength];
        var bannerLen = s.ReadAtLeast(bannerBuf, bannerBuf.Length, throwOnEndOfStream: false);
        return Read(bannerBuf.AsSpan(0, bannerLen));
    }

    /// <summary>Reads a banner already in memory, starting at its own version field (offset 0 = the
    /// banner's own start, not the ROM's). Null if too short to cover the trusted six-language prefix.</summary>
    public static NdsBannerInfo? Read(ReadOnlySpan<byte> banner)
    {
        if (banner.Length < TrustedPrefixLength)
        {
            return null;
        }

        return new NdsBannerInfo(DecodeIconRgb(banner), DecodeTitles(banner));
    }

    private static byte[] DecodeIconRgb(ReadOnlySpan<byte> banner)
    {
        var palette = new (byte R, byte G, byte B)[PaletteColors];
        for (var i = 0; i < PaletteColors; i++)
        {
            palette[i] = FromNdsColor(BinaryPrimitives.ReadUInt16LittleEndian(banner[(PaletteOffset + (i * 2))..]));
        }

        var icon = banner.Slice(IconOffset, IconBytes);
        var rgb = new byte[IconWidth * IconHeight * 3];
        for (var row = 0; row < 4; row++)
        {
            for (var col = 0; col < 4; col++)
            {
                for (var y = 0; y < 8; y++)
                {
                    for (var xByte = 0; xByte < 4; xByte++)
                    {
                        var b = icon[(((((row * 4) + col) * 8) + y) * 4) + xByte];
                        var low = b & 0xF;
                        var high = (b >> 4) & 0xF;
                        WritePixel(rgb, (col * 8) + (xByte * 2), (row * 8) + y, palette[low]);
                        WritePixel(rgb, (col * 8) + (xByte * 2) + 1, (row * 8) + y, palette[high]);
                    }
                }
            }
        }

        return rgb;
    }

    private static void WritePixel(byte[] rgb, int x, int y, (byte R, byte G, byte B) color)
    {
        var o = ((y * IconWidth) + x) * 3;
        rgb[o] = color.R;
        rgb[o + 1] = color.G;
        rgb[o + 2] = color.B;
    }

    // NDS icon palette: X BBBBB GGGGG RRRRR (red in the low 5 bits) — devkitPro/ndstool's own
    // RGB16(r,g,b) = r | (g<<5) | (b<<10) macro, the reverse bit order from libretro's RGB1555.
    private static (byte R, byte G, byte B) FromNdsColor(ushort v)
    {
        var r5 = v & 0x1F;
        var g5 = (v >> 5) & 0x1F;
        var b5 = (v >> 10) & 0x1F;
        return ((byte)((r5 << 3) | (r5 >> 2)), (byte)((g5 << 3) | (g5 >> 2)), (byte)((b5 << 3) | (b5 >> 2)));
    }

    private static string[] DecodeTitles(ReadOnlySpan<byte> banner)
    {
        var titles = new string[Languages.Length];
        for (var i = 0; i < Languages.Length; i++)
        {
            var slice = banner.Slice(TitlesOffset + (i * TitleEntryBytes), TitleEntryBytes);
            titles[i] = DecodeNulTerminatedUtf16(slice);
        }

        return titles;
    }

    private static string DecodeNulTerminatedUtf16(ReadOnlySpan<byte> utf16LeBytes)
    {
        var text = Encoding.Unicode.GetString(utf16LeBytes);
        var nul = text.IndexOf('\0');
        return (nul >= 0 ? text[..nul] : text).Trim();
    }

    private static MemoryStream Buffer(Stream s)
    {
        var ms = new MemoryStream();
        s.CopyTo(ms);
        ms.Position = 0;
        return ms;
    }

    /// <summary>The banner's title: English if set, else Japanese, else the first non-empty language found
    /// — same preference order SmdhInfo uses for 3DS titles. "" if every language slot is empty.</summary>
    public static string PreferredTitle(NdsBannerInfo banner)
    {
        ArgumentNullException.ThrowIfNull(banner);
        var english = banner.Titles[EnglishLanguageIndex];
        if (english.Length > 0)
        {
            return english;
        }

        var japanese = banner.Titles[JapaneseLanguageIndex];
        if (japanese.Length > 0)
        {
            return japanese;
        }

        foreach (var title in banner.Titles)
        {
            if (title.Length > 0)
            {
                return title;
            }
        }

        return "";
    }
}
