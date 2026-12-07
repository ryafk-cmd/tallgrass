using System.Text;

namespace Tallgrass.Core;

/// <summary>Parses a 3DS SMDH (icon + metadata) blob far enough to read a title (reviewer follow-up, task
/// 1.3's "SMDH title part"). Layout per libctru/3dbrew: magic "SMDH" (4 literal ASCII bytes), version
/// (u16), reserved (u16), then 16 per-language title entries of 0x200 bytes each (short description: 0x40
/// UTF-16LE code units, long description: 0x80, publisher: 0x40 - only the short description is read
/// here). Language order matches libctru's CFG_Language: 0 Japanese, 1 English, 2 French, 3 German,
/// 4 Italian, 5 Spanish, 6 Simplified Chinese, 7 Korean, 8 Dutch, 9 Portuguese, 10 Russian,
/// 11 Traditional Chinese (indices 12-15 reserved, unused).
/// <para>Locating the SMDH inside an actual .3ds/.cci/.cxi/.cia container (NCSD/NCCH/ExeFS/CIA meta
/// parsing) is out of scope here — this only reads a title given the raw SMDH bytes.</para></summary>
public static class SmdhInfo
{
    public const int EnglishLanguageIndex = 1;
    public const int JapaneseLanguageIndex = 0;
    private const int LanguageCount = 16;
    private const int TitlesOffset = 8; // magic(4) + version(2) + reserved(2)
    private const int TitleEntrySize = 0x200;
    private const int ShortDescriptionChars = 0x40;

    /// <summary>True if this looks like an SMDH blob (starts with the "SMDH" magic).</summary>
    public static bool IsSmdh(ReadOnlySpan<byte> data)
        => data.Length >= 4 && data[0] == (byte)'S' && data[1] == (byte)'M' && data[2] == (byte)'D' && data[3] == (byte)'H';

    /// <summary>The short-description title for one language index (0-15). "" if the index is out of
    /// range, the blob is too short to contain that entry, or the title is unset for that language.</summary>
    public static string ReadTitle(ReadOnlySpan<byte> smdh, int languageIndex)
    {
        if (languageIndex < 0 || languageIndex >= LanguageCount)
        {
            return "";
        }

        var offset = TitlesOffset + (languageIndex * TitleEntrySize);
        var byteLength = ShortDescriptionChars * 2;
        if (smdh.Length < offset + byteLength)
        {
            return "";
        }

        return DecodeNulTerminatedUtf16(smdh.Slice(offset, byteLength));
    }

    /// <summary>The application's title: English if set, else Japanese (always present on a real dump),
    /// else the first non-empty language found. "" if this isn't a recognized SMDH blob at all.</summary>
    public static string ReadTitle(ReadOnlySpan<byte> smdh)
    {
        if (!IsSmdh(smdh))
        {
            return "";
        }

        var english = ReadTitle(smdh, EnglishLanguageIndex);
        if (english.Length > 0)
        {
            return english;
        }

        var japanese = ReadTitle(smdh, JapaneseLanguageIndex);
        if (japanese.Length > 0)
        {
            return japanese;
        }

        for (var i = 0; i < LanguageCount; i++)
        {
            var title = ReadTitle(smdh, i);
            if (title.Length > 0)
            {
                return title;
            }
        }

        return "";
    }

    public const int LargeIconSize = 48;
    public const int SmallIconSize = 24;
    private const int SmallIconOffset = 0x2040; // after 16 titles (0x2000), settings (0x30) and 8 reserved bytes
    private const int LargeIconOffset = 0x24C0; // small icon is 24*24*2 = 0x480 bytes
    private const int SmdhMinSize = 0x36C0;

    /// <summary>The 48x48 game icon as RGB24 (row by row, top to bottom), or null if this isn't a full SMDH.
    /// Stored as RGB565 little-endian in 8x8 tiles laid out left to right, top to bottom, with the pixels inside
    /// a tile in Morton (Z-order) order (3dbrew SMDH; libctru/pyctr icon decoders).</summary>
    public static byte[]? ReadLargeIconRgb(ReadOnlySpan<byte> smdh) => ReadIconRgb(smdh, LargeIconOffset, LargeIconSize);

    /// <summary>The 24x24 small icon as RGB24, or null if this isn't a full SMDH.</summary>
    public static byte[]? ReadSmallIconRgb(ReadOnlySpan<byte> smdh) => ReadIconRgb(smdh, SmallIconOffset, SmallIconSize);

    private static byte[]? ReadIconRgb(ReadOnlySpan<byte> smdh, int offset, int size)
    {
        if (!IsSmdh(smdh) || smdh.Length < SmdhMinSize)
        {
            return null;
        }

        var rgb = new byte[size * size * 3];
        var tilesPerRow = size / 8;
        for (var tile = 0; tile < tilesPerRow * tilesPerRow; tile++)
        {
            for (var p = 0; p < 64; p++)
            {
                var x = ((tile % tilesPerRow) * 8) + Compact(p);
                var y = ((tile / tilesPerRow) * 8) + Compact(p >> 1);
                var value = System.Buffers.Binary.BinaryPrimitives.ReadUInt16LittleEndian(smdh[(offset + (((tile * 64) + p) * 2))..]);
                var o = ((y * size) + x) * 3;
                rgb[o] = Expand(value >> 11, 5);
                rgb[o + 1] = Expand((value >> 5) & 0x3F, 6);
                rgb[o + 2] = Expand(value & 0x1F, 5);
            }
        }

        return rgb;
    }

    // Keeps every second bit of a 6-bit Morton index (bits 0, 2, 4 -> 0, 1, 2).
    private static int Compact(int v) => (v & 1) | ((v >> 1) & 2) | ((v >> 2) & 4);

    private static byte Expand(int v, int bits) => (byte)((v * 255) / ((1 << bits) - 1));

    private static string DecodeNulTerminatedUtf16(ReadOnlySpan<byte> utf16LeBytes)
    {
        var text = Encoding.Unicode.GetString(utf16LeBytes);
        var nul = text.IndexOf('\0');
        return (nul >= 0 ? text[..nul] : text).Trim();
    }
}
