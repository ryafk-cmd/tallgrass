namespace Tallgrass.Core;

/// <summary>Task V115-8 (e): finds covers that look alike. Each cover picture gets a 64-bit difference hash (grey, 9 x 8 cells, a bit
/// per "left cell darker than its right neighbour"); two covers whose hashes differ in <see cref="MaxDistance"/> bits or fewer would
/// be told apart by nobody in a grid, so they are listed. Crystal twice and Crystal Legacy share one title screen: a distance of 0.</summary>
public static class CoverLookAlike
{
    /// <summary>Hamming distance (of 64 bits) at or below which two covers count as look-alikes.</summary>
    public const int MaxDistance = 6;

    public sealed record Cover(string Name, ulong Hash);

    public sealed record Pair(string A, string B, int Distance);

    /// <summary>The difference hash of a decoded cover; the whole picture counts (a title screen is mostly logo and background).</summary>
    public static ulong Hash(PngReader.Image image)
    {
        ArgumentNullException.ThrowIfNull(image);
        const int cols = 9;
        const int rows = 8;
        var grey = new double[rows, cols];
        for (var r = 0; r < rows; r++)
        {
            var y0 = r * image.Height / rows;
            var y1 = Math.Max(y0 + 1, (r + 1) * image.Height / rows);
            for (var c = 0; c < cols; c++)
            {
                var x0 = c * image.Width / cols;
                var x1 = Math.Max(x0 + 1, (c + 1) * image.Width / cols);
                double sum = 0;
                var n = 0;
                for (var y = y0; y < y1 && y < image.Height; y++)
                {
                    for (var x = x0; x < x1 && x < image.Width; x++)
                    {
                        var i = (y * image.Width + x) * 4;
                        sum += 0.299 * image.Rgba[i] + 0.587 * image.Rgba[i + 1] + 0.114 * image.Rgba[i + 2];
                        n++;
                    }
                }

                grey[r, c] = n == 0 ? 0 : sum / n;
            }
        }

        ulong hash = 0;
        for (var r = 0; r < rows; r++)
        {
            for (var c = 0; c < cols - 1; c++)
            {
                hash <<= 1;
                if (grey[r, c] < grey[r, c + 1])
                {
                    hash |= 1;
                }
            }
        }

        return hash;
    }

    public static int Distance(ulong a, ulong b) => System.Numerics.BitOperations.PopCount(a ^ b);

    /// <summary>Every pair of covers within <paramref name="maxDistance"/> bits, closest first.</summary>
    public static IReadOnlyList<Pair> Find(IReadOnlyList<Cover> covers, int maxDistance = MaxDistance)
    {
        ArgumentNullException.ThrowIfNull(covers);
        var pairs = new List<Pair>();
        for (var i = 0; i < covers.Count; i++)
        {
            for (var j = i + 1; j < covers.Count; j++)
            {
                var d = Distance(covers[i].Hash, covers[j].Hash);
                if (d <= maxDistance)
                {
                    pairs.Add(new Pair(covers[i].Name, covers[j].Name, d));
                }
            }
        }

        return [.. pairs.OrderBy(p => p.Distance).ThenBy(p => p.A, StringComparer.Ordinal)];
    }

    /// <summary>Hashes the cached picture of each entry (a game with no picture, or an unreadable one, is skipped) and returns the
    /// look-alike pairs, named by the entries' titles (a repeat of a title gets its file name so the two can be told apart).</summary>
    public static IReadOnlyList<Pair> Scan(string libraryRoot, IEnumerable<LibraryEntry> entries, int maxDistance = MaxDistance)
    {
        var covers = Hashes(libraryRoot, entries)
            .Select(h => new Cover(h.Entry.Title + " [" + h.Entry.LibraryFileName + "]", h.Hash)).ToList();
        return Find(covers, maxDistance);
    }

    /// <summary>The hash of each entry's cached picture (a game with no picture, or an unreadable one, is left out).</summary>
    public static IReadOnlyList<(LibraryEntry Entry, ulong Hash)> Hashes(string libraryRoot, IEnumerable<LibraryEntry> entries)
    {
        var covers = new List<(LibraryEntry Entry, ulong Hash)>();
        foreach (var entry in entries)
        {
            var path = TitlePictureCache.PathFor(libraryRoot, entry);
            if (!File.Exists(path))
            {
                continue;
            }

            PngReader.Image? image;
            try
            {
                image = PngReader.Decode(File.ReadAllBytes(path));
            }
            catch (IOException)
            {
                continue;
            }

            if (image is not null)
            {
                covers.Add((entry, Hash(image)));
            }
        }

        return covers;
    }

    /// <summary>The report text: a header line with the count, then one line per pair.</summary>
    public static IReadOnlyList<string> Report(IReadOnlyList<Pair> pairs, int coverCount)
    {
        var lines = new List<string>
        {
            $"COVERS {coverCount} covers, {pairs.Count} look-alike pair(s) within {MaxDistance} of 64 bits",
        };
        lines.AddRange(pairs.Select(p => $"LOOKALIKE d={p.Distance} · {p.A} ~ {p.B}"));
        return lines;
    }
}
