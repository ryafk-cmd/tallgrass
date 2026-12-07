using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;

namespace Tallgrass.Core;

/// <summary>Encryption state of a 3DS game's main (partition 0) NCCH, read from its header flags only.</summary>
public enum ThreeDsCryptoState
{
    /// <summary>Not a readable NCSD/NCCH image (bad magic, truncated, or a CIA).</summary>
    Unknown = 0,

    /// <summary>NoCrypto flag set: the contents are plaintext. Any emulator can load it without keys.</summary>
    Decrypted,

    /// <summary>Encrypted with the publicly-known fixed key (dev/system titles). Emulators handle it without console keys.</summary>
    FixedKey,

    /// <summary>Encrypted with a console secret key. Needs AES keys dumped from a 3DS; Tallgrass never obtains or uses them.</summary>
    Encrypted,
}

/// <summary>What the partition-0 NCCH header of a .3ds/.cci/.cxi says about the dump.</summary>
/// <param name="State">Encryption state from NCCH flags[7].</param>
/// <param name="ProductCode">e.g. "CTR-P-BNDA"; empty when unreadable.</param>
/// <param name="ProgramId">64-bit title/program id; 0 when unreadable.</param>
/// <param name="CryptoMethod">NCCH flags[3] (0 = original 7.x-less keyslot 0x2C); only meaningful when encrypted.</param>
/// <param name="SeedCrypto">NCCH flags[7] bit 5: the title also needs a per-title seed.</param>
public sealed record ThreeDsCrypto(ThreeDsCryptoState State, string ProductCode, ulong ProgramId, byte CryptoMethod, bool SeedCrypto)
{
    private const int MediaUnit = 0x200;
    private const int NcchHeaderSize = 0x200;
    private const byte FlagFixedKey = 0x01;
    private const byte FlagNoCrypto = 0x04;
    private const byte FlagSeedCrypto = 0x20;

    private static readonly ThreeDsCrypto None = new(ThreeDsCryptoState.Unknown, "", 0, 0, false);

    /// <summary>Reads a .3ds/.cci/.cxi file, or the first such entry inside a .zip. Reads only the headers, never the whole image.</summary>
    public static ThreeDsCrypto Inspect(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        if (path.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
        {
            using var zip = ZipFile.OpenRead(path);
            var entry = zip.Entries.FirstOrDefault(e => Path.GetExtension(e.Name).ToLowerInvariant() is ".3ds" or ".cci" or ".cxi");
            if (entry is null)
            {
                return None;
            }

            using var zs = entry.Open();
            return Inspect(ReadPrefix(zs));
        }

        using var f = File.OpenRead(path);
        return Inspect(ReadPrefix(f));
    }

    /// <summary>Inspects the start of an image. For NCSD this must reach past partition 0's NCCH header (normally 0x4200 bytes).</summary>
    public static ThreeDsCrypto Inspect(ReadOnlySpan<byte> image)
    {
        if (image.Length < NcchHeaderSize)
        {
            return None;
        }

        var ncchOffset = 0L;
        if (Magic(image, 0x100) == "NCSD")
        {
            // Partition table at 0x120: 8 x (offset u32, length u32), in media units.
            ncchOffset = (long)BinaryPrimitives.ReadUInt32LittleEndian(image[0x120..]) * MediaUnit;
        }

        if (ncchOffset + NcchHeaderSize > image.Length)
        {
            return None;
        }

        var ncch = image.Slice((int)ncchOffset, NcchHeaderSize);
        if (Magic(ncch, 0x100) != "NCCH")
        {
            return None;
        }

        var flags7 = ncch[0x18F];
        var state = (flags7 & FlagNoCrypto) != 0 ? ThreeDsCryptoState.Decrypted
            : (flags7 & FlagFixedKey) != 0 ? ThreeDsCryptoState.FixedKey
            : ThreeDsCryptoState.Encrypted;
        var product = Encoding.ASCII.GetString(ncch.Slice(0x150, 0x10)).TrimEnd('\0').Trim();
        var programId = BinaryPrimitives.ReadUInt64LittleEndian(ncch[0x118..]);
        return new ThreeDsCrypto(state, product, programId, ncch[0x18B], (flags7 & FlagSeedCrypto) != 0);
    }

    private static byte[] ReadPrefix(Stream s)
    {
        // Partition 0 almost always starts at 0x4000; 64 KiB covers any sane layout without reading gigabytes.
        var buf = new byte[0x10000];
        var n = s.ReadAtLeast(buf, buf.Length, throwOnEndOfStream: false);
        return buf[..n];
    }

    private static string Magic(ReadOnlySpan<byte> b, int offset) => Encoding.ASCII.GetString(b.Slice(offset, 4));
}
