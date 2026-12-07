namespace Tallgrass.Core;

/// <summary>
/// Task V131-3: a small animated GIF writer for game clips. Takes 24-bit RGB frames of one size and writes a looping GIF89a with one
/// global palette of up to 255 colours (index 255 is not used: the last palette slot is the "unchanged" transparent colour, so a pixel
/// equal to the one in the frame before costs almost nothing after LZW). A game with 255 colours or fewer (every Game Boy palette)
/// keeps its exact colours; richer pictures (Game Boy Color, Advance) are cut down by median cut over 5-bit-per-channel bins.
/// </summary>
public static class GifEncoder
{
    public const int MaxPaletteColours = 255;

    /// <summary>Encodes <paramref name="frames"/> (each width * height * 3 bytes, R G B) as a looping GIF with <paramref name="delayCentiseconds"/> per frame.</summary>
    public static byte[] Encode(IReadOnlyList<byte[]> frames, int width, int height, int delayCentiseconds)
    {
        if (frames.Count == 0 || width <= 0 || height <= 0 || width > ushort.MaxValue || height > ushort.MaxValue)
        {
            throw new ArgumentException("A GIF needs at least one frame and a size from 1 to 65535.");
        }

        var pixels = width * height;
        foreach (var frame in frames)
        {
            if (frame.Length != pixels * 3)
            {
                throw new ArgumentException("Every frame must be width * height * 3 bytes.");
            }
        }

        var palette = BuildPalette(frames, out var lookup);
        var transparent = palette.Length / 3;
        var tableBits = 1;
        while ((1 << tableBits) < transparent + 1)
        {
            tableBits++;
        }

        var tableSize = 1 << tableBits;
        var minCode = Math.Max(2, tableBits);

        using var output = new MemoryStream();
        output.Write("GIF89a"u8);
        WriteShort(output, width);
        WriteShort(output, height);
        output.WriteByte((byte)(0x80 | ((tableBits - 1) << 4) | (tableBits - 1)));
        output.WriteByte(0);
        output.WriteByte(0);
        output.Write(palette);
        for (var i = palette.Length; i < tableSize * 3; i++)
        {
            output.WriteByte(0);
        }

        // Netscape extension: loop forever.
        output.Write(new byte[] { 0x21, 0xFF, 0x0B });
        output.Write("NETSCAPE2.0"u8);
        output.Write(new byte[] { 0x03, 0x01, 0x00, 0x00, 0x00 });

        var previous = new byte[pixels];
        var current = new byte[pixels];
        for (var f = 0; f < frames.Count; f++)
        {
            var rgb = frames[f];
            for (var p = 0; p < pixels; p++)
            {
                current[p] = (byte)lookup(rgb[p * 3], rgb[(p * 3) + 1], rgb[(p * 3) + 2]);
            }

            var indices = new byte[pixels];
            for (var p = 0; p < pixels; p++)
            {
                indices[p] = f > 0 && current[p] == previous[p] ? (byte)transparent : current[p];
            }

            // Graphic control: disposal 1 (leave in place), transparent colour on after the first frame.
            output.Write(new byte[] { 0x21, 0xF9, 0x04, (byte)(f > 0 ? 0x05 : 0x04) });
            WriteShort(output, Math.Max(2, delayCentiseconds));
            output.WriteByte((byte)transparent);
            output.WriteByte(0);

            output.WriteByte(0x2C);
            WriteShort(output, 0);
            WriteShort(output, 0);
            WriteShort(output, width);
            WriteShort(output, height);
            output.WriteByte(0);
            output.WriteByte((byte)minCode);
            WriteBlocks(output, Lzw(indices, minCode));
            (previous, current) = (current, previous);
        }

        output.WriteByte(0x3B);
        return output.ToArray();
    }

    private static void WriteShort(Stream s, int value)
    {
        s.WriteByte((byte)(value & 0xFF));
        s.WriteByte((byte)((value >> 8) & 0xFF));
    }

    private static void WriteBlocks(Stream s, byte[] data)
    {
        for (var at = 0; at < data.Length; at += 255)
        {
            var n = Math.Min(255, data.Length - at);
            s.WriteByte((byte)n);
            s.Write(data, at, n);
        }

        s.WriteByte(0);
    }

    /// <summary>GIF's variable-width LZW (clear code and end code, widths 3..12, clear when the table is full).</summary>
    internal static byte[] Lzw(byte[] indices, int minCode)
    {
        var clear = 1 << minCode;
        var end = clear + 1;
        var bytes = new List<byte>(indices.Length / 4 + 16);
        uint bitBuffer = 0;
        var bitCount = 0;
        var codeSize = minCode + 1;
        var next = end + 1;
        var table = new Dictionary<int, int>();

        void Emit(int code)
        {
            bitBuffer |= (uint)code << bitCount;
            bitCount += codeSize;
            while (bitCount >= 8)
            {
                bytes.Add((byte)(bitBuffer & 0xFF));
                bitBuffer >>= 8;
                bitCount -= 8;
            }
        }

        Emit(clear);
        int prefix = indices[0];
        for (var i = 1; i < indices.Length; i++)
        {
            var c = indices[i];
            var key = (prefix << 8) | c;
            if (table.TryGetValue(key, out var found))
            {
                prefix = found;
                continue;
            }

            Emit(prefix);
            if (next < 4096)
            {
                table[key] = next++;
                if (next - 1 > (1 << codeSize) - 1 && codeSize < 12)
                {
                    codeSize++;
                }
            }
            else
            {
                Emit(clear);
                table.Clear();
                next = end + 1;
                codeSize = minCode + 1;
            }

            prefix = c;
        }

        Emit(prefix);
        Emit(end);
        if (bitCount > 0)
        {
            bytes.Add((byte)(bitBuffer & 0xFF));
        }

        return [.. bytes];
    }

    /// <summary>Builds the RGB palette (3 bytes per colour, at most 255 colours) and a function from an RGB pixel to its palette index.</summary>
    private static byte[] BuildPalette(IReadOnlyList<byte[]> frames, out Func<int, int, int, int> lookup)
    {
        var exact = new Dictionary<int, int>();
        var tooMany = false;
        foreach (var frame in frames)
        {
            for (var p = 0; p < frame.Length; p += 3)
            {
                var key = (frame[p] << 16) | (frame[p + 1] << 8) | frame[p + 2];
                if (!exact.TryAdd(key, 0))
                {
                    continue;
                }

                if (exact.Count > MaxPaletteColours)
                {
                    tooMany = true;
                    break;
                }
            }

            if (tooMany)
            {
                break;
            }
        }

        if (!tooMany)
        {
            var rgb = new byte[exact.Count * 3];
            var at = 0;
            foreach (var key in exact.Keys.ToArray())
            {
                rgb[(at * 3)] = (byte)(key >> 16);
                rgb[(at * 3) + 1] = (byte)(key >> 8);
                rgb[(at * 3) + 2] = (byte)key;
                exact[key] = at++;
            }

            lookup = (r, g, b) => exact[(r << 16) | (g << 8) | b];
            return rgb;
        }

        return MedianCut(frames, out lookup);
    }

    private sealed class Box(List<int> bins)
    {
        public List<int> Bins { get; set; } = bins;
    }

    private static byte[] MedianCut(IReadOnlyList<byte[]> frames, out Func<int, int, int, int> lookup)
    {
        var counts = new long[32768];
        foreach (var frame in frames)
        {
            for (var p = 0; p < frame.Length; p += 3)
            {
                counts[((frame[p] >> 3) << 10) | ((frame[p + 1] >> 3) << 5) | (frame[p + 2] >> 3)]++;
            }
        }

        var used = new List<int>();
        for (var b = 0; b < counts.Length; b++)
        {
            if (counts[b] > 0)
            {
                used.Add(b);
            }
        }

        var boxes = new List<Box> { new(used) };
        while (boxes.Count < MaxPaletteColours)
        {
            Box? best = null;
            long bestWeight = 0;
            foreach (var box in boxes)
            {
                if (box.Bins.Count < 2)
                {
                    continue;
                }

                var weight = box.Bins.Sum(b => counts[b]);
                if (weight > bestWeight)
                {
                    best = box;
                    bestWeight = weight;
                }
            }

            if (best is null)
            {
                break;
            }

            var channel = WidestChannel(best.Bins);
            var sorted = best.Bins.OrderBy(b => Channel(b, channel)).ToList();
            var half = bestWeight / 2;
            long running = 0;
            var cut = 1;
            for (var i = 0; i < sorted.Count - 1; i++)
            {
                running += counts[sorted[i]];
                cut = i + 1;
                if (running >= half)
                {
                    break;
                }
            }

            best.Bins = sorted.GetRange(0, cut);
            boxes.Add(new Box(sorted.GetRange(cut, sorted.Count - cut)));
        }

        var rgb = new byte[boxes.Count * 3];
        var binToIndex = new int[32768];
        for (var i = 0; i < boxes.Count; i++)
        {
            double r = 0, g = 0, bl = 0, total = 0;
            foreach (var b in boxes[i].Bins)
            {
                var w = counts[b];
                r += ((b >> 10) & 31) * w;
                g += ((b >> 5) & 31) * w;
                bl += (b & 31) * w;
                total += w;
                binToIndex[b] = i;
            }

            rgb[i * 3] = Expand5(r / total);
            rgb[(i * 3) + 1] = Expand5(g / total);
            rgb[(i * 3) + 2] = Expand5(bl / total);
        }

        lookup = (r, g, b) => binToIndex[((r >> 3) << 10) | ((g >> 3) << 5) | (b >> 3)];
        return rgb;
    }

    private static byte Expand5(double v) => (byte)Math.Clamp((int)Math.Round((v * 255.0) / 31.0), 0, 255);

    private static int Channel(int bin, int channel) => channel switch
    {
        0 => (bin >> 10) & 31,
        1 => (bin >> 5) & 31,
        _ => bin & 31,
    };

    private static int WidestChannel(List<int> bins)
    {
        int[] lo = [31, 31, 31];
        int[] hi = [0, 0, 0];
        foreach (var b in bins)
        {
            for (var c = 0; c < 3; c++)
            {
                var v = Channel(b, c);
                lo[c] = Math.Min(lo[c], v);
                hi[c] = Math.Max(hi[c], v);
            }
        }

        var widest = 0;
        for (var c = 1; c < 3; c++)
        {
            if (hi[c] - lo[c] > hi[widest] - lo[widest])
            {
                widest = c;
            }
        }

        return widest;
    }
}
