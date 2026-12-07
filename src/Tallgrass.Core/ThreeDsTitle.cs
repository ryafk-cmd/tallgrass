using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;

namespace Tallgrass.Core;

/// <summary>
/// Locates a 3DS game's SMDH (icon/metadata) file inside the NCSD/NCCH/ExeFS container and reads its title
/// with SmdhInfo (task 1.3's remainder, fixed for real dumps in V13-1). Field offsets are the standard public
/// NCCH/ExeFS layout (3dbrew's documented format, cross-checked against ihaveamac/pyctr's ncch.py and exefs.py).
/// CIA is a different container entirely (its own header/cert-chain/TMD wrapping, not a bare NCSD/NCCH image)
/// and is out of scope here, same as ThreeDsCrypto; the locators return empty for one.
///
/// Verified against the real Sun/Moon/Ultra Sun/Ultra Moon/X/Y/Omega Ruby/Alpha Sapphire dumps (V13-1). The
/// icon is NOT near the start of the ExeFS: it comes after '.code' and 'banner', so on a real dump it sits about
/// 6 MB into the image (Sun: ExeFS at 0x6E00, icon at +0x62E800). The first version read a 1 MiB prefix and so
/// found no title on any real dump; reading is now by offset, forward only, so it also works on a zip entry's
/// (non-seekable) decompression stream without inflating the whole 4 GiB image.
/// </summary>
public static class ThreeDsTitle
{
    private const int MediaUnit = 0x200;
    private const int NcchHeaderSize = 0x200;
    private const int ExeFsHeaderSize = 0x200;
    private const int ExeFsEntryCount = 10;
    private const int ExeFsEntrySize = 0x10;

    // An icon file is exactly 0x36C0 bytes on every real title; refuse anything absurd rather than allocate it.
    private const int MaxSmdhSize = 1 << 20;

    private static readonly string[] ContainerExtensions = [".3ds", ".cci", ".cxi"];

    /// <summary>Reads a .3ds/.cci/.cxi file, or the first such entry inside a .zip. "" if no title could
    /// be located (not an NCSD/NCCH image, no icon entry, or the image ends before the icon).</summary>
    public static string Locate(string path)
    {
        var smdh = LocateSmdh(path);
        return smdh.Length == 0 ? "" : SmdhInfo.ReadTitle(smdh);
    }

    /// <summary>Locates and reads the title from an NCSD/NCCH image already in memory.</summary>
    public static string Locate(ReadOnlySpan<byte> image)
    {
        var smdh = LocateSmdh(image);
        return smdh.Length == 0 ? "" : SmdhInfo.ReadTitle(smdh);
    }

    /// <summary>The raw SMDH blob (title, flags, icons) of a .3ds/.cci/.cxi file or the first such entry of a
    /// .zip; empty if none could be located.</summary>
    public static byte[] LocateSmdh(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        if (path.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
        {
            using var zip = ZipFile.OpenRead(path);
            var entry = zip.Entries.FirstOrDefault(e => ContainerExtensions.Contains(Path.GetExtension(e.Name).ToLowerInvariant()));
            if (entry is null)
            {
                return [];
            }

            using var zs = entry.Open();
            return LocateSmdh(zs);
        }

        using var f = File.OpenRead(path);
        return LocateSmdh(f);
    }

    /// <summary>The raw SMDH blob of an NCSD/NCCH image already in memory; empty if none could be located.</summary>
    public static byte[] LocateSmdh(ReadOnlySpan<byte> image)
    {
        using var ms = new MemoryStream(image.ToArray());
        return LocateSmdh(ms);
    }

    private static byte[] LocateSmdh(Stream image)
    {
        var reader = new ForwardReader(image);
        var head = reader.ReadAt(0, 0x128);
        if (head is null)
        {
            return [];
        }

        var ncchOffset = 0L;
        if (Magic(head, 0x100) == "NCSD")
        {
            // Partition table at 0x120: 8 x (offset u32, length u32), in media units. Partition 0 is the
            // executable content NCCH that carries ExeFS/RomFS (same table ThreeDsCrypto.Inspect uses).
            ncchOffset = (long)BinaryPrimitives.ReadUInt32LittleEndian(head.AsSpan(0x120)) * MediaUnit;
        }

        var ncch = reader.ReadAt(ncchOffset, NcchHeaderSize);
        if (ncch is null || Magic(ncch, 0x100) != "NCCH")
        {
            return [];
        }

        // NCCH header (relative to the NCCH's own start): ExeFS offset/size at 0x1A0/0x1A4, in media units.
        var exeFsOffsetMediaUnits = BinaryPrimitives.ReadUInt32LittleEndian(ncch.AsSpan(0x1A0));
        var exeFsSizeMediaUnits = BinaryPrimitives.ReadUInt32LittleEndian(ncch.AsSpan(0x1A4));
        if (exeFsOffsetMediaUnits == 0 || exeFsSizeMediaUnits == 0)
        {
            return [];
        }

        var exeFsOffset = ncchOffset + ((long)exeFsOffsetMediaUnits * MediaUnit);
        var exeFsHeader = reader.ReadAt(exeFsOffset, ExeFsHeaderSize);
        if (exeFsHeader is null)
        {
            return [];
        }

        for (var i = 0; i < ExeFsEntryCount; i++)
        {
            var entry = exeFsHeader.AsSpan(i * ExeFsEntrySize, ExeFsEntrySize);
            if (Ascii(entry, 0, 8) != "icon")
            {
                continue;
            }

            // File offsets in the ExeFS entry table are relative to the end of the 0x200-byte ExeFS header.
            var fileOffset = BinaryPrimitives.ReadUInt32LittleEndian(entry[8..]);
            var fileSize = BinaryPrimitives.ReadUInt32LittleEndian(entry[12..]);
            if (fileSize == 0 || fileSize > MaxSmdhSize)
            {
                return [];
            }

            return reader.ReadAt(exeFsOffset + ExeFsHeaderSize + fileOffset, (int)fileSize) ?? [];
        }

        return [];
    }

    private static string Magic(ReadOnlySpan<byte> b, int offset) => Encoding.ASCII.GetString(b.Slice(offset, 4));

    private static string Ascii(ReadOnlySpan<byte> b, int offset, int length)
    {
        var slice = b.Slice(offset, length);
        var end = slice.IndexOf((byte)0);
        return Encoding.ASCII.GetString(end >= 0 ? slice[..end] : slice);
    }

    /// <summary>Reads at increasing offsets. A seekable stream seeks; a non-seekable one (a zip entry's
    /// decompression stream) reads and discards up to the offset, so a request behind the current position fails.</summary>
    private sealed class ForwardReader(Stream s)
    {
        private long _pos;

        public byte[]? ReadAt(long offset, int length)
        {
            if (offset < 0)
            {
                return null;
            }

            if (s.CanSeek)
            {
                if (offset + length > s.Length)
                {
                    return null;
                }

                s.Seek(offset, SeekOrigin.Begin);
                _pos = offset;
            }
            else if (offset < _pos)
            {
                return null;
            }
            else if (!Skip(offset - _pos))
            {
                return null;
            }

            var buf = new byte[length];
            if (s.ReadAtLeast(buf, length, throwOnEndOfStream: false) < length)
            {
                return null;
            }

            _pos = offset + length;
            return buf;
        }

        private bool Skip(long count)
        {
            var scratch = new byte[81920];
            while (count > 0)
            {
                var n = s.Read(scratch, 0, (int)Math.Min(scratch.Length, count));
                if (n <= 0)
                {
                    return false;
                }

                count -= n;
                _pos += n;
            }

            return true;
        }
    }
}
