using System.Security.Cryptography;

namespace Tallgrass.Core;

/// <summary>The checksums ROM patch formats and No-Intro style base-ROM checks use: CRC32 (IEEE, the value
/// UPS/BPS carry for source, target and patch) and SHA-1 (what the hack records and the report keep).</summary>
public static class RomHashes
{
    private static readonly uint[] Table = BuildTable();

    public static uint Crc32(ReadOnlySpan<byte> data)
    {
        var crc = 0xFFFFFFFFu;
        foreach (var b in data)
        {
            crc = Table[(crc ^ b) & 0xFF] ^ (crc >> 8);
        }

        return ~crc;
    }

    public static string Crc32Hex(ReadOnlySpan<byte> data) => Crc32(data).ToString("X8", System.Globalization.CultureInfo.InvariantCulture);

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Security", "CA5350:Do Not Use Weak Cryptographic Algorithms",
        Justification = "SHA-1 is the ROM-identity hash No-Intro/DAT files publish; it labels a file, it protects nothing.")]
    public static string Sha1Hex(ReadOnlySpan<byte> data) => Convert.ToHexString(SHA1.HashData(data));

    private static uint[] BuildTable()
    {
        var table = new uint[256];
        for (uint n = 0; n < 256; n++)
        {
            var c = n;
            for (var k = 0; k < 8; k++)
            {
                c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
            }

            table[n] = c;
        }

        return table;
    }
}
