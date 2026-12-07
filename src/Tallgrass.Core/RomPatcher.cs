using System.Buffers.Binary;

namespace Tallgrass.Core;

public enum PatchFormat
{
    Ips,
    Ups,
    Bps,

    /// <summary>A scripted patch (task V183-3). It has no magic bytes, so it is known by its .bsp extension only.</summary>
    Bsp,

    /// <summary>xdelta3 / VCDIFF (task V183-4), known by its D6 C3 C4 00 header.</summary>
    Vcdiff,
}

/// <summary>A patch could not be read or applied; the message says which check failed (never forced past).</summary>
public class PatchException : Exception
{
    public PatchException(string message)
        : base(message)
    {
    }

    public PatchException(string message, Exception inner)
        : base(message, inner)
    {
    }

    public PatchException()
    {
    }
}

/// <summary>What a patch says about itself before it is applied. UPS and BPS carry the source and target CRC32
/// (and source size), IPS carries nothing to check against, so those fields are null for IPS.</summary>
public sealed record PatchInfo(PatchFormat Format, long? SourceSize, long? TargetSize, uint? SourceCrc32, uint? TargetCrc32);

/// <summary>ROM patching for the Workshop and the RH-1 hack builder (task RH-1): IPS (including RLE records,
/// the EOF marker and the optional truncate length), UPS and BPS with source, target and patch CRC32 checked.
/// Written from the public format descriptions (byuu's UPS/BPS specs, the IPS layout); never shells out to a
/// third-party patcher. A base ROM that does not match the patch's own source size/CRC is refused unless the player chose
/// "Apply anyway" (task V183-2); the patch's own CRC is always checked.</summary>
public static class RomPatcher
{
    /// <summary>Most a patch may build (V200-3; the xdelta cap of V183-4, now shared): 1 GB, twice the biggest real DS dump.
    /// UPS and BPS declare their target size up front and the output array is allocated from it, so a hostile patch could ask for gigabytes.</summary>
    public const long MaxTargetLength = 1L << 30;

    /// <summary>Largest patch file Tallgrass reads into memory (V200-3): 256 MB. Real patches are kilobytes to a few megabytes.</summary>
    public const long MaxPatchFileLength = 256L << 20;

    /// <summary>Maximum total bytes an IPS patch may write (including RLE runs and zero-padding), preventing RLE CPU/memory DoS.</summary>
    public const long MaxIpsWork = 64L << 20;

    /// <summary>Reads a patch file, refusing one over <see cref="MaxPatchFileLength"/> by its size alone, without reading it.</summary>
    public static byte[] ReadPatchFile(string path)
    {
        var length = new FileInfo(path).Length;
        if (length > MaxPatchFileLength)
        {
            throw new PatchException($"The patch file is {length >> 20} MB, which is far larger than any real patch (the limit is {MaxPatchFileLength >> 20} MB), so it was refused.");
        }

        return File.ReadAllBytes(path);
    }

    private static void CheckTargetSize(ulong targetSize)
    {
        if (targetSize > (ulong)MaxTargetLength)
        {
            throw new PatchException("The patch asks for a game far larger than any real one, so it is corrupt.");
        }
    }

    public static PatchFormat? Detect(ReadOnlySpan<byte> patch)
    {
        if (patch.StartsWith("PATCH"u8))
        {
            return PatchFormat.Ips;
        }

        if (patch.StartsWith("UPS1"u8))
        {
            return PatchFormat.Ups;
        }

        if (patch.StartsWith("BPS1"u8))
        {
            return PatchFormat.Bps;
        }

        if (VcdiffPatcher.HasMagic(patch))
        {
            return PatchFormat.Vcdiff;
        }

        return null;
    }

    public static PatchInfo Inspect(ReadOnlySpan<byte> patch)
    {
        var format = Detect(patch) ?? throw new PatchException("Not an IPS, UPS, BPS or xdelta patch (unknown header).");
        if (format == PatchFormat.Ips)
        {
            return new PatchInfo(format, null, null, null, null);
        }

        if (format == PatchFormat.Vcdiff)
        {
            // No base checksum in VCDIFF: the source size is the least the patch reads from.
            var v = VcdiffPatcher.Inspect(patch);
            return new PatchInfo(format, v.MinSourceLength, v.TargetLength, null, null);
        }

        RequireFooterAndCrc(patch, format);
        var pos = 4;
        var sourceSize = ReadVarint(patch, ref pos);
        var targetSize = ReadVarint(patch, ref pos);
        CheckTargetSize(targetSize);
        return new PatchInfo(
            format,
            (long)sourceSize,
            (long)targetSize,
            BinaryPrimitives.ReadUInt32LittleEndian(patch[^12..]),
            BinaryPrimitives.ReadUInt32LittleEndian(patch[^8..]));
    }

    /// <summary>Applies the patch to <paramref name="source"/> and returns the new ROM. Throws
    /// <see cref="PatchException"/> on any mismatch (wrong base, corrupt patch, bad result). With
    /// <paramref name="skipBaseChecks"/> (task V183-2, the player chose "Apply anyway") the UPS/BPS source and target
    /// CRC checks are skipped; the patch's own CRC and every bounds check still apply.</summary>
    public static byte[] Apply(ReadOnlySpan<byte> patch, ReadOnlySpan<byte> source, bool skipBaseChecks = false)
    {
        var format = Detect(patch) ?? throw new PatchException("Not an IPS, UPS, BPS or xdelta patch (unknown header).");
        try
        {
            return format switch
            {
                PatchFormat.Ips => ApplyIps(patch, source),
                PatchFormat.Ups => ApplyUps(patch, source, skipBaseChecks),
                PatchFormat.Vcdiff => VcdiffPatcher.Apply(patch, source, skipBaseChecks),
                _ => ApplyBps(patch, source, skipBaseChecks),
            };
        }
        catch (IndexOutOfRangeException ex)
        {
            throw new PatchException("The patch is truncated or corrupt (ran past its end).", ex);
        }
        catch (ArgumentOutOfRangeException ex)
        {
            throw new PatchException("The patch is truncated or corrupt (a range fell outside the ROM).", ex);
        }
        catch (Exception ex) when (ex is OverflowException or OutOfMemoryException)
        {
            throw new PatchException("The patch asks for a game far larger than any real one, so it is corrupt.", ex);
        }
    }

    private static byte[] ApplyIps(ReadOnlySpan<byte> patch, ReadOnlySpan<byte> source)
    {
        var output = new List<byte>(source.Length);
        output.AddRange(source.ToArray());
        var pos = 5;
        var truncateTo = -1;
        long work = 0;
        while (true)
        {
            if (pos + 3 > patch.Length)
            {
                throw new PatchException("IPS patch has no EOF marker.");
            }

            if (patch.Slice(pos, 3).SequenceEqual("EOF"u8))
            {
                pos += 3;
                if (pos + 3 == patch.Length)
                {
                    truncateTo = (patch[pos] << 16) | (patch[pos + 1] << 8) | patch[pos + 2];
                }
                else if (pos != patch.Length)
                {
                    throw new PatchException("IPS patch has unexpected bytes after the EOF marker.");
                }

                break;
            }

            var offset = (patch[pos] << 16) | (patch[pos + 1] << 8) | patch[pos + 2];
            var size = (patch[pos + 3] << 8) | patch[pos + 4];
            pos += 5;
            byte[] data;
            if (size == 0)
            {
                var run = (patch[pos] << 8) | patch[pos + 1];
                work += run;
                if (work > MaxIpsWork)
                {
                    throw new PatchException("The IPS patch writes far more data than any real patch, so it was refused.");
                }

                data = new byte[run];
                Array.Fill(data, patch[pos + 2]);
                pos += 3;
            }
            else
            {
                work += size;
                if (work > MaxIpsWork)
                {
                    throw new PatchException("The IPS patch writes far more data than any real patch, so it was refused.");
                }

                data = patch.Slice(pos, size).ToArray();
                pos += size;
            }

            if (offset > output.Count)
            {
                work += offset - output.Count;
                if (work > MaxIpsWork)
                {
                    throw new PatchException("The IPS patch writes far more data than any real patch, so it was refused.");
                }

                while (output.Count < offset)
                {
                    output.Add(0);
                }
            }

            for (var i = 0; i < data.Length; i++)
            {
                if (offset + i < output.Count)
                {
                    output[offset + i] = data[i];
                }
                else
                {
                    output.Add(data[i]);
                }
            }
        }

        if (truncateTo >= 0 && truncateTo < output.Count)
        {
            output.RemoveRange(truncateTo, output.Count - truncateTo);
        }

        return output.ToArray();
    }

    private static byte[] ApplyUps(ReadOnlySpan<byte> patch, ReadOnlySpan<byte> source, bool skipBaseChecks)
    {
        var info = Inspect(patch);
        if (!skipBaseChecks)
        {
            CheckSource(info, source);
        }

        var pos = 4;
        _ = ReadVarint(patch, ref pos);
        var targetSize = checked((int)ReadVarint(patch, ref pos));
        var output = new byte[targetSize];
        source[..Math.Min(source.Length, targetSize)].CopyTo(output);

        var end = patch.Length - 12;
        long offset = 0;
        while (pos < end)
        {
            offset += (long)ReadVarint(patch, ref pos);
            while (true)
            {
                if (pos >= end)
                {
                    throw new PatchException("UPS patch ends inside a hunk.");
                }

                var x = patch[pos++];
                if (offset < targetSize)
                {
                    output[offset] ^= x;
                }

                offset++;
                if (x == 0)
                {
                    break;
                }
            }
        }

        if (!skipBaseChecks)
        {
            CheckTarget(info, output);
        }

        return output;
    }

    private static byte[] ApplyBps(ReadOnlySpan<byte> patch, ReadOnlySpan<byte> source, bool skipBaseChecks)
    {
        var info = Inspect(patch);
        if (!skipBaseChecks)
        {
            CheckSource(info, source);
        }

        var pos = 4;
        _ = ReadVarint(patch, ref pos);
        var targetSize = checked((int)ReadVarint(patch, ref pos));
        var metadataSize = checked((int)ReadVarint(patch, ref pos));
        var end = patch.Length - 12;
        if (metadataSize < 0 || (long)pos + metadataSize > end)
        {
            throw new PatchException("BPS metadata runs past the end of the patch.");
        }

        pos += metadataSize;
        var output = new byte[targetSize];
        var outPos = 0;
        long sourceRel = 0;
        long targetRel = 0;
        while (pos < end)
        {
            var data = ReadVarint(patch, ref pos);
            var command = (int)(data & 3);
            var length = checked((int)(data >> 2) + 1);
            if ((long)outPos + length > targetSize)
            {
                throw new PatchException("BPS patch writes past the target size.");
            }

            switch (command)
            {
                case 0:
                    if ((long)outPos + length > source.Length)
                    {
                        throw new PatchException("BPS SourceRead runs past the end of the base ROM.");
                    }

                    source.Slice(outPos, length).CopyTo(output.AsSpan(outPos));
                    outPos += length;
                    break;
                case 1:
                    if ((long)pos + length > end)
                    {
                        throw new PatchException("BPS TargetRead runs past the end of the patch data.");
                    }

                    patch.Slice(pos, length).CopyTo(output.AsSpan(outPos));
                    pos += length;
                    outPos += length;
                    break;
                case 2:
                    sourceRel += RelativeOffset(ReadVarint(patch, ref pos));
                    if (sourceRel < 0 || sourceRel + length > source.Length)
                    {
                        throw new PatchException("BPS SourceCopy points outside the base ROM.");
                    }

                    source.Slice((int)sourceRel, length).CopyTo(output.AsSpan(outPos));
                    sourceRel += length;
                    outPos += length;
                    break;
                default:
                    targetRel += RelativeOffset(ReadVarint(patch, ref pos));
                    if (targetRel < 0 || targetRel >= outPos)
                    {
                        throw new PatchException("BPS TargetCopy points outside the output written so far.");
                    }

                    for (var i = 0; i < length; i++)
                    {
                        output[outPos++] = output[(int)targetRel++];
                    }

                    break;
            }
        }

        if (outPos != targetSize)
        {
            throw new PatchException("BPS patch produced " + outPos + " bytes but declares " + targetSize + ".");
        }

        if (!skipBaseChecks)
        {
            CheckTarget(info, output);
        }

        return output;
    }

    private static long RelativeOffset(ulong data) => ((data & 1) != 0 ? -1L : 1L) * (long)(data >> 1);

    private static void RequireFooterAndCrc(ReadOnlySpan<byte> patch, PatchFormat format)
    {
        var name = format == PatchFormat.Ups ? "UPS" : "BPS";
        if (patch.Length < 4 + 3 + 12)
        {
            throw new PatchException(name + " patch is too short.");
        }

        var expected = BinaryPrimitives.ReadUInt32LittleEndian(patch[^4..]);
        var actual = RomHashes.Crc32(patch[..^4]);
        if (expected != actual)
        {
            throw new PatchException($"{name} patch is corrupt: its own CRC32 is {actual:X8}, the footer says {expected:X8}.");
        }
    }

    private static void CheckSource(PatchInfo info, ReadOnlySpan<byte> source)
    {
        if (source.Length != info.SourceSize)
        {
            throw new PatchException($"Wrong base ROM: the patch needs {info.SourceSize} bytes, this base is {source.Length}.");
        }

        var crc = RomHashes.Crc32(source);
        if (crc != info.SourceCrc32)
        {
            throw new PatchException($"Wrong base ROM: the patch needs CRC32 {info.SourceCrc32:X8}, this base is {crc:X8}.");
        }
    }

    private static void CheckTarget(PatchInfo info, ReadOnlySpan<byte> output)
    {
        var crc = RomHashes.Crc32(output);
        if (crc != info.TargetCrc32)
        {
            throw new PatchException($"Patched ROM failed its check: expected CRC32 {info.TargetCrc32:X8}, got {crc:X8}.");
        }
    }

    /// <summary>The UPS/BPS variable-length integer: 7 bits per byte, low group first, the high bit marks the last
    /// byte, and every continuation adds one so each value has exactly one encoding.</summary>
    private static ulong ReadVarint(ReadOnlySpan<byte> patch, ref int pos)
    {
        ulong data = 0;
        ulong shift = 1;
        while (true)
        {
            if (pos >= patch.Length)
            {
                throw new PatchException("Patch ends inside a number.");
            }

            var x = patch[pos++];
            data += (ulong)(x & 0x7F) * shift;
            if ((x & 0x80) != 0)
            {
                return data;
            }

            shift <<= 7;
            data += shift;
            if (shift > (1UL << 56))
            {
                throw new PatchException("Patch has an oversized number.");
            }
        }
    }
}
