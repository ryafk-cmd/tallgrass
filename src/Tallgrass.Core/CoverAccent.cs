using System.Collections.Concurrent;

namespace Tallgrass.Core;

/// <summary>Task V115-8: the accent of a game the catalogue has no colour for (a hack, an unknown title), sampled from its own cover
/// picture so two hacks do not both fall back to the default green. The dominant saturated hue wins (pixels count by their saturation),
/// its average colour is lifted until it reads against the dark surface (WCAG ratio at least <see cref="MinRatio"/>, via <see cref="Contrast"/>),
/// and a picture with no saturated pixels answers null (the caller keeps <see cref="GameAccent.Default"/>).</summary>
public static class CoverAccent
{
    /// <summary>Contrast the accent must reach against <see cref="Surface"/> (large-text/graphics bar of WCAG 2.2).</summary>
    public const double MinRatio = 3.0;

    /// <summary>The Dark theme's card surface the accent is measured on.</summary>
    public const string Surface = "#10141A";

    private const int Bins = 12;

    private static readonly ConcurrentDictionary<string, (long Stamp, string? Hex)> Cache = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The sampled accent "#RRGGBB" of a decoded picture, or null when it has no clearly coloured part.</summary>
    public static string? Sample(PngReader.Image image)
    {
        ArgumentNullException.ThrowIfNull(image);
        var weight = new double[Bins];
        var sum = new double[Bins, 3];
        var step = Math.Max(1, (int)Math.Sqrt((double)image.Width * image.Height / 4096));
        for (var y = 0; y < image.Height; y += step)
        {
            for (var x = 0; x < image.Width; x += step)
            {
                var i = (y * image.Width + x) * 4;
                if (i + 3 >= image.Rgba.Length || image.Rgba[i + 3] < 200)
                {
                    continue;
                }

                double r = image.Rgba[i], g = image.Rgba[i + 1], b = image.Rgba[i + 2];
                var max = Math.Max(r, Math.Max(g, b));
                var min = Math.Min(r, Math.Min(g, b));
                if (max < 60 || (max - min) / max < 0.35)
                {
                    continue;
                }

                var hue = Hue(r, g, b, max, min);
                var bin = Math.Min(Bins - 1, (int)(hue / 360 * Bins));
                var w = (max - min) / max;
                weight[bin] += w;
                sum[bin, 0] += r * w;
                sum[bin, 1] += g * w;
                sum[bin, 2] += b * w;
            }
        }

        var best = 0;
        for (var k = 1; k < Bins; k++)
        {
            if (weight[k] > weight[best])
            {
                best = k;
            }
        }

        // A handful of stray pixels is not an accent: the winning hue must cover about 1 % of the samples.
        var samples = (double)((image.Height + step - 1) / step) * ((image.Width + step - 1) / step);
        if (weight[best] < 0.01 * samples)
        {
            return null;
        }

        return Lift($"#{(int)Math.Round(sum[best, 0] / weight[best]):X2}{(int)Math.Round(sum[best, 1] / weight[best]):X2}{(int)Math.Round(sum[best, 2] / weight[best]):X2}");
    }

    /// <summary>Mixes <paramref name="hex"/> towards white until it reaches <see cref="MinRatio"/> on <see cref="Surface"/>.</summary>
    public static string Lift(string hex)
    {
        var (_, r, g, b) = Contrast.Parse(hex);
        var current = hex;
        for (var t = 0; t <= 20 && Contrast.Ratio(current, Surface) < MinRatio; t++)
        {
            var f = t / 20.0;
            current = $"#{(int)Math.Round(r + (255 - r) * f):X2}{(int)Math.Round(g + (255 - g) * f):X2}{(int)Math.Round(b + (255 - b) * f):X2}";
        }

        return current;
    }

    private static int _decodes;
    private static int _uiThreadDecodes;

    /// <summary>V200-4: true on the app's UI thread (the App sets it); a decode there is counted in <see cref="UiThreadDecodes"/>.</summary>
    public static Func<bool>? IsUiThread { get; set; }

    /// <summary>V200-4: cover pictures decoded to sample an accent, and how many of those ran on the UI thread (should stay 0).</summary>
    public static int Decodes => Volatile.Read(ref _decodes);

    public static int UiThreadDecodes => Volatile.Read(ref _uiThreadDecodes);

    /// <summary>V200-4: the accent if it is known without decoding anything: true with the cached accent (or null when the game has no
    /// cover picture); false when the picture still has to be decoded (do that off the UI thread with <see cref="For"/>).</summary>
    public static bool TryCached(string libraryRoot, LibraryEntry entry, out string? hex)
    {
        ArgumentNullException.ThrowIfNull(entry);
        hex = null;
        var path = CustomCover.Chosen(libraryRoot, entry);
        try
        {
            if (!File.Exists(path))
            {
                return true;
            }

            if (Cache.TryGetValue(path, out var hit) && hit.Stamp == File.GetLastWriteTimeUtc(path).Ticks)
            {
                hex = hit.Hex;
                return true;
            }

            return false;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return true;
        }
    }

    /// <summary>The accent sampled from the game's cover picture in <paramref name="libraryRoot"/> (null when it has none yet); cached until the file changes.
    /// It decodes the picture on a miss, so the app calls it off the UI thread.</summary>
    public static string? For(string libraryRoot, LibraryEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        var path = CustomCover.Chosen(libraryRoot, entry);
        try
        {
            if (!File.Exists(path))
            {
                return null;
            }

            var stamp = File.GetLastWriteTimeUtc(path).Ticks;
            if (Cache.TryGetValue(path, out var hit) && hit.Stamp == stamp)
            {
                return hit.Hex;
            }

            Interlocked.Increment(ref _decodes);
            if (IsUiThread?.Invoke() == true)
            {
                Interlocked.Increment(ref _uiThreadDecodes);
            }

            var hex = PngReader.Decode(File.ReadAllBytes(path)) is { } image ? Sample(image) : null;
            Cache[path] = (stamp, hex);
            return hex;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static double Hue(double r, double g, double b, double max, double min)
    {
        var d = max - min;
        var h = max == r ? (g - b) / d % 6 : max == g ? (b - r) / d + 2 : (r - g) / d + 4;
        h *= 60;
        return h < 0 ? h + 360 : h;
    }
}
