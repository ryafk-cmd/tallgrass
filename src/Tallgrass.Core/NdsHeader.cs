using System.Buffers.Binary;
using System.Text;

namespace Tallgrass.Core;

/// <summary>What the header's unit-code byte (0x12) says a DS cartridge targets.</summary>
public enum NdsUnitCode : byte
{
    Nds = 0x00,
    NdsAndDsi = 0x02,
    DsiExclusive = 0x03,
}

/// <summary>The header's region byte (0x1D). Every Gen 4-5 test target is Normal (worldwide/US/EU); Korea
/// and China are named here only so an unexpected dump reads as itself instead of a raw number.</summary>
public enum NdsRegion : byte
{
    Normal = 0x00,
    Korea = 0x40,
    China = 0x80,
}

/// <summary>The NDS ROM header (task 2.1): title, game code, maker code, unit code, region, and the
/// banner/icon offset NdsBanner needs. Offsets are the standard public NDS cartridge header layout,
/// cross-checked live against two independent public sources: devkitPro/ndstool's header.h (C struct,
/// byte-exact via #pragma pack(1)) and RoadrunnerWMC/ndspy's rom.py (an independent Python reader used
/// against real-world ROMs) — both agree field-for-field through the banner offset at 0x68. The region
/// byte's three named values (0x00/0x40/0x80) are corroborated by GBATEK (the field's usual primary
/// source, itself unreachable from this sandbox's network — same restriction 3DS work hit for 3dbrew).</summary>
public sealed record NdsHeaderInfo(
    string Title,
    string GameCode,
    string MakerCode,
    NdsUnitCode UnitCode,
    NdsRegion Region,
    uint IconBannerOffset)
{
    private const int MinHeaderLength = 0x6C; // through the banner-offset field (0x68, 4 bytes)

    public static readonly NdsHeaderInfo Empty = new("", "", "", 0, 0, 0);

    /// <summary>Parses the header fields from a ROM's first bytes. <see cref="Empty"/> if too short to
    /// safely reach the banner offset at 0x68.</summary>
    public static NdsHeaderInfo Parse(ReadOnlySpan<byte> header)
    {
        if (header.Length < MinHeaderLength)
        {
            return Empty;
        }

        return new NdsHeaderInfo(
            Ascii(header, 0x00, 12),
            Ascii(header, 0x0C, 4),
            Ascii(header, 0x10, 2),
            (NdsUnitCode)header[0x12],
            (NdsRegion)header[0x1D],
            BinaryPrimitives.ReadUInt32LittleEndian(header[0x68..]));
    }

    private static string Ascii(ReadOnlySpan<byte> b, int offset, int length)
    {
        var slice = b.Slice(offset, length);
        var end = slice.IndexOf((byte)0);
        return Encoding.ASCII.GetString(end >= 0 ? slice[..end] : slice);
    }
}
