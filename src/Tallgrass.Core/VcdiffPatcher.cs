using System.Buffers.Binary;
using System.Text;

namespace Tallgrass.Core;

/// <summary>The patch's own Adler-32 check failed after decoding: the usual sign of a wrong base game (VCDIFF carries no base
/// checksum). Task V183-4 offers "Apply anyway" on this one, like UPS/BPS base checks.</summary>
public sealed class VcdiffChecksumException : PatchException
{
    public VcdiffChecksumException(string message)
        : base(message)
    {
    }

    public VcdiffChecksumException()
    {
    }

    public VcdiffChecksumException(string message, Exception inner)
        : base(message, inner)
    {
    }
}

/// <summary>What an xdelta / VCDIFF patch says about itself, without decoding it.</summary>
/// <param name="MinSourceLength">The smallest base the patch can read from (largest source segment end).</param>
/// <param name="TargetLength">Length of the finished game.</param>
/// <param name="WindowCount">Windows in the patch (xdelta3 cuts a big game into several).</param>
/// <param name="AppHeader">xdelta3's application header (usually the file names), or null.</param>
public sealed record VcdiffInfo(long MinSourceLength, long TargetLength, int WindowCount, string? AppHeader);

/// <summary>Task V183-4: xdelta3 / VCDIFF (RFC 3284) patches, written from the RFC and xdelta3's documented extension
/// (the per-window Adler-32). Supports the default code table, source and target segments, several windows and the
/// application header. A secondary compressor (DJW, LZMA, FGK), a custom code table and unknown flags are refused with a
/// message naming them, never guessed. Never shells out to xdelta.</summary>
public static class VcdiffPatcher
{
    /// <summary>The finished game may not exceed this (the largest DS game is 512 MB); a bigger claim is a corrupt patch.</summary>
    internal const long MaxTargetLength = RomPatcher.MaxTargetLength;

    private const byte HdrSecondary = 0x01;
    private const byte HdrCodeTable = 0x02;
    private const byte HdrAppHeader = 0x04;
    private const byte WinSource = 0x01;
    private const byte WinTarget = 0x02;
    private const byte WinAdler = 0x04;

    private const int NearSize = 4;
    private const int SameSize = 3;

    private const int OpNone = 0;
    private const int OpAdd = 1;
    private const int OpRun = 2;
    private const int OpCopy = 3;

    private static readonly (int Type, int Size, int Mode)[][] CodeTable = BuildCodeTable();

    private readonly record struct Window(
        byte Indicator,
        long SourcePos,
        long SourceLen,
        long TargetLen,
        int DataStart,
        int DataLen,
        int InstStart,
        int InstLen,
        int AddrStart,
        int AddrLen,
        uint? Adler);

    public static bool HasMagic(ReadOnlySpan<byte> patch) => patch.Length >= 4 && patch[0] == 0xD6 && patch[1] == 0xC3 && patch[2] == 0xC4 && patch[3] == 0x00;

    public static VcdiffInfo Inspect(ReadOnlySpan<byte> patch)
    {
        var windows = ReadWindows(patch, out var appHeader);
        long minSource = 0;
        long target = 0;
        foreach (var w in windows)
        {
            if ((w.Indicator & WinSource) != 0)
            {
                minSource = Math.Max(minSource, w.SourcePos + w.SourceLen);
            }

            target += w.TargetLen;
        }

        return new VcdiffInfo(minSource, target, windows.Count, appHeader);
    }

    /// <summary>Decodes the patch against <paramref name="source"/>. With <paramref name="skipChecks"/> (the player chose "Apply
    /// anyway") the Adler-32 checks are skipped; every bounds check still applies.</summary>
    public static byte[] Apply(ReadOnlySpan<byte> patch, ReadOnlySpan<byte> source, bool skipChecks = false)
    {
        var windows = ReadWindows(patch, out _);
        long total = 0;
        foreach (var w in windows)
        {
            total += w.TargetLen;
        }

        if (total > MaxTargetLength)
        {
            throw new PatchException("The patch asks for a game far larger than any real one, so it is corrupt.");
        }

        var output = new byte[total];
        long written = 0;
        for (var i = 0; i < windows.Count; i++)
        {
            var w = windows[i];
            DecodeWindow(patch, source, output, written, w, i + 1, skipChecks);
            written += w.TargetLen;
        }

        return output;
    }

    private static List<Window> ReadWindows(ReadOnlySpan<byte> patch, out string? appHeader)
    {
        appHeader = null;
        if (!HasMagic(patch))
        {
            throw new PatchException("Not an xdelta (VCDIFF) patch (unknown header).");
        }

        var pos = 4;
        var hdr = Next(patch, ref pos, "header");
        if ((hdr & ~(HdrSecondary | HdrCodeTable | HdrAppHeader)) != 0)
        {
            throw new PatchException("This xdelta patch uses a feature Tallgrass does not read (unknown header flags).");
        }

        if ((hdr & HdrSecondary) != 0)
        {
            var id = Next(patch, ref pos, "header");
            throw new PatchException(
                $"This xdelta patch is compressed with {SecondaryName(id)}; Tallgrass reads uncompressed xdelta patches only. Re-make it with xdelta3 -S none.");
        }

        if ((hdr & HdrCodeTable) != 0)
        {
            throw new PatchException("This xdelta patch carries its own instruction table, which Tallgrass does not read.");
        }

        if ((hdr & HdrAppHeader) != 0)
        {
            var len = ReadVarint(patch, ref pos);
            Need(patch, pos, len, "application header");
            appHeader = Encoding.UTF8.GetString(patch.Slice(pos, (int)len)).Trim('\0', ' ');
            pos += (int)len;
        }

        var windows = new List<Window>();
        long total = 0;
        while (pos < patch.Length)
        {
            var w = ReadWindow(patch, ref pos);
            total += w.TargetLen;
            if (total > MaxTargetLength)
            {
                throw new PatchException("The patch asks for a game far larger than any real one, so it is corrupt.");
            }

            windows.Add(w);
        }

        return windows;
    }

    private static string SecondaryName(byte id) => id switch
    {
        1 => "DJW",
        2 => "LZMA",
        16 => "FGK",
        _ => $"an unknown secondary compressor (id {id})",
    };

    private static Window ReadWindow(ReadOnlySpan<byte> patch, ref int pos)
    {
        var ind = Next(patch, ref pos, "window");
        if ((ind & ~(WinSource | WinTarget | WinAdler)) != 0 || (ind & WinSource) != 0 && (ind & WinTarget) != 0)
        {
            throw new PatchException("The patch is corrupt (bad window flags).");
        }

        long srcPos = 0;
        long srcLen = 0;
        if ((ind & (WinSource | WinTarget)) != 0)
        {
            srcLen = ReadVarint(patch, ref pos);
            srcPos = ReadVarint(patch, ref pos);
            if (srcLen > MaxTargetLength || srcPos > MaxTargetLength)
            {
                throw new PatchException("The patch asks for a game far larger than any real one, so it is corrupt.");
            }
        }

        var deltaLen = ReadVarint(patch, ref pos);
        Need(patch, pos, deltaLen, "window");
        var end = pos + (int)deltaLen;
        var targetLen = ReadVarint(patch, ref pos);
        if (targetLen > MaxTargetLength)
        {
            throw new PatchException("The patch asks for a game far larger than any real one, so it is corrupt.");
        }

        var deltaInd = Next(patch, ref pos, "window");
        if (deltaInd != 0)
        {
            throw new PatchException(
                "This xdelta patch is compressed with a secondary compressor; Tallgrass reads uncompressed xdelta patches only. Re-make it with xdelta3 -S none.");
        }

        var dataLen = ReadVarint(patch, ref pos);
        var instLen = ReadVarint(patch, ref pos);
        var addrLen = ReadVarint(patch, ref pos);
        uint? adler = null;
        if ((ind & WinAdler) != 0)
        {
            Need(patch, pos, 4, "window");
            adler = BinaryPrimitives.ReadUInt32BigEndian(patch.Slice(pos, 4));
            pos += 4;
        }

        if (pos > end || dataLen > end - pos || instLen > end - pos - dataLen || addrLen > end - pos - dataLen - instLen)
        {
            throw new PatchException("The patch is corrupt (a window's sections run past its end).");
        }

        var w = new Window(ind, srcPos, srcLen, targetLen, pos, (int)dataLen, pos + (int)dataLen, (int)instLen,
            pos + (int)dataLen + (int)instLen, (int)addrLen, adler);
        pos = end;
        return w;
    }

    private static void DecodeWindow(ReadOnlySpan<byte> patch, ReadOnlySpan<byte> source, byte[] output, long outStart, Window w, int number, bool skipChecks)
    {
        // The address space of a window: the source (or earlier target) segment, then the window's own output so far.
        ReadOnlySpan<byte> segment = default;
        if ((w.Indicator & WinSource) != 0)
        {
            if (w.SourcePos + w.SourceLen > source.Length)
            {
                throw new PatchException(
                    $"This patch reads {w.SourcePos + w.SourceLen} bytes of the base game, but this game is only {source.Length} bytes, so it is the wrong game.");
            }

            segment = source.Slice((int)w.SourcePos, (int)w.SourceLen);
        }
        else if ((w.Indicator & WinTarget) != 0)
        {
            if (w.SourcePos + w.SourceLen > outStart)
            {
                throw new PatchException("The patch is corrupt (a window reads output that does not exist yet).");
            }

            segment = output.AsSpan((int)w.SourcePos, (int)w.SourceLen);
        }

        var segLen = (int)w.SourceLen;
        var win = output.AsSpan((int)outStart, (int)w.TargetLen);
        var data = patch.Slice(w.DataStart, w.DataLen);
        var inst = patch.Slice(w.InstStart, w.InstLen);
        var addr = patch.Slice(w.AddrStart, w.AddrLen);
        int dp = 0, ip = 0, ap = 0, tp = 0;
        var near = new long[NearSize];
        var nextNear = 0;
        var same = new long[SameSize * 256];

        while (ip < inst.Length)
        {
            var entry = CodeTable[inst[ip++]];
            for (var half = 0; half < 2; half++)
            {
                var (type, size, mode) = entry[half];
                if (type == OpNone)
                {
                    continue;
                }

                long n = size != 0 ? size : ReadVarint(inst, ref ip);
                if (n > win.Length - tp)
                {
                    throw new PatchException("The patch is corrupt (an instruction writes past the end of its window).");
                }

                var count = (int)n;
                switch (type)
                {
                    case OpAdd:
                        if (count > data.Length - dp)
                        {
                            throw new PatchException("The patch is corrupt (it adds more bytes than it carries).");
                        }

                        data.Slice(dp, count).CopyTo(win[tp..]);
                        dp += count;
                        break;
                    case OpRun:
                        if (dp >= data.Length)
                        {
                            throw new PatchException("The patch is corrupt (a run has no byte to repeat).");
                        }

                        win.Slice(tp, count).Fill(data[dp++]);
                        break;
                    default:
                        var here = (long)segLen + tp;
                        var a = ReadAddress(addr, ref ap, mode, here, near, ref nextNear, same);
                        if (a < 0 || a >= here)
                        {
                            throw new PatchException("The patch is corrupt (a copy starts outside the data it can read).");
                        }

                        CopyBytes(segment, win, segLen, a, tp, count);
                        break;
                }

                tp += count;
            }
        }

        if (tp != win.Length)
        {
            throw new PatchException("The patch is corrupt (a window decoded to the wrong length).");
        }

        if (w.Adler is { } want && !skipChecks)
        {
            var got = Adler32(win);
            if (got != want)
            {
                throw new VcdiffChecksumException(
                    $"This patch's checks failed in window {number} (expected {want:X8}, got {got:X8}); it was made for a different game or version.");
            }
        }
    }

    /// <summary>Copies <paramref name="count"/> bytes from address <paramref name="a"/> (segment first, then the window's own
    /// output). A copy may overlap its own output: it then repeats the span between source and destination, doubling the
    /// copied length each pass (a distance-1 copy of a billion bytes takes 30 passes, not a billion).</summary>
    private static void CopyBytes(ReadOnlySpan<byte> segment, Span<byte> win, int segLen, long a, int tp, int count)
    {
        for (var i = 0; i < count;)
        {
            var from = a + i;
            if (from < segLen)
            {
                var run = (int)Math.Min(count - i, segLen - from);
                segment.Slice((int)from, run).CopyTo(win[(tp + i)..]);
                i += run;
            }
            else
            {
                var src = (int)(from - segLen);
                var dst = tp + i;
                var run = Math.Min(count - i, dst - src);
                win.Slice(src, run).CopyTo(win[dst..]);
                // The span just written is the same pattern again, so the next pass may copy twice as far back.
                a -= run;
                i += run;
            }
        }
    }

    private static long ReadAddress(ReadOnlySpan<byte> addr, ref int ap, int mode, long here, long[] near, ref int nextNear, long[] same)
    {
        long a;
        if (mode == 0)
        {
            a = ReadVarint(addr, ref ap);
        }
        else if (mode == 1)
        {
            a = here - ReadVarint(addr, ref ap);
        }
        else if (mode < 2 + NearSize)
        {
            a = near[mode - 2] + ReadVarint(addr, ref ap);
        }
        else
        {
            if (ap >= addr.Length)
            {
                throw new PatchException("The patch is corrupt (it ran out of addresses).");
            }

            a = same[((mode - 2 - NearSize) * 256) + addr[ap++]];
        }

        if (a >= 0 && a < here)
        {
            near[nextNear] = a;
            nextNear = (nextNear + 1) % NearSize;
            same[(int)(a % (SameSize * 256))] = a;
        }

        return a;
    }

    internal static uint Adler32(ReadOnlySpan<byte> data)
    {
        uint a = 1;
        uint b = 0;
        var i = 0;
        while (i < data.Length)
        {
            var end = Math.Min(data.Length, i + 5552);
            for (; i < end; i++)
            {
                a += data[i];
                b += a;
            }

            a %= 65521;
            b %= 65521;
        }

        return (b << 16) | a;
    }

    private static byte Next(ReadOnlySpan<byte> patch, ref int pos, string what)
    {
        if (pos >= patch.Length)
        {
            throw new PatchException($"The patch is truncated (it ends inside the {what}).");
        }

        return patch[pos++];
    }

    private static void Need(ReadOnlySpan<byte> patch, int pos, long length, string what)
    {
        if (length < 0 || length > patch.Length - pos)
        {
            throw new PatchException($"The patch is truncated (the {what} runs past its end).");
        }
    }

    /// <summary>Big-endian base-128: seven bits per byte, the high bit says another byte follows.</summary>
    private static long ReadVarint(ReadOnlySpan<byte> data, ref int pos)
    {
        long value = 0;
        for (var i = 0; i < 9; i++)
        {
            if (pos >= data.Length)
            {
                throw new PatchException("The patch is truncated (it ends inside a number).");
            }

            var b = data[pos++];
            value = (value << 7) | (long)(b & 0x7F);
            if ((b & 0x80) == 0)
            {
                return value;
            }
        }

        throw new PatchException("The patch is corrupt (a number is far too long).");
    }

    private static (int Type, int Size, int Mode)[][] BuildCodeTable()
    {
        var t = new (int Type, int Size, int Mode)[256][];
        var none = (OpNone, 0, 0);
        var i = 0;
        t[i++] = [(OpRun, 0, 0), none];
        for (var size = 0; size <= 17; size++)
        {
            t[i++] = [(OpAdd, size, 0), none];
        }

        for (var mode = 0; mode <= 8; mode++)
        {
            t[i++] = [(OpCopy, 0, mode), none];
            for (var size = 4; size <= 18; size++)
            {
                t[i++] = [(OpCopy, size, mode), none];
            }
        }

        for (var mode = 0; mode <= 5; mode++)
        {
            for (var add = 1; add <= 4; add++)
            {
                for (var copy = 4; copy <= 6; copy++)
                {
                    t[i++] = [(OpAdd, add, 0), (OpCopy, copy, mode)];
                }
            }
        }

        for (var mode = 6; mode <= 8; mode++)
        {
            for (var add = 1; add <= 4; add++)
            {
                t[i++] = [(OpAdd, add, 0), (OpCopy, 4, mode)];
            }
        }

        for (var mode = 0; mode <= 8; mode++)
        {
            t[i++] = [(OpCopy, 4, mode), (OpAdd, 1, 0)];
        }

        return t;
    }
}
