namespace Tallgrass.Core;

/// <summary>Task V115-8 (a, b, c): other moments to capture when a game's first cover looks like another game's. The first capture
/// is <see cref="TitlePictureCache.FramesFor"/> frames after power-on (the title screen); attempt 1..3 take a shorter run (an intro
/// scene before the logo), a longer one (the demo after it) and a much shorter one. Which attempt a game is on is kept in
/// &lt;library&gt;\Covers\&lt;sha256&gt;.attempt so a game is not retried at every start. No box art is involved: every frame is the
/// game's own, played from Ryan's own file.</summary>
public static class CoverMoments
{
    /// <summary>How many extra captures a game gets after its first picture.</summary>
    public const int MaxRetries = 3;

    private static readonly int[] Percent = [100, 60, 140, 35];

    /// <summary>Frames to run for attempt <paramref name="attempt"/> (0 = the title capture) of a game whose title is at <paramref name="baseFrames"/>.</summary>
    public static int Frames(int baseFrames, int attempt) =>
        Math.Max(60, baseFrames * Percent[Math.Clamp(attempt, 0, MaxRetries)] / 100);

    public static string AttemptPath(string libraryRoot, LibraryEntry entry) =>
        Path.ChangeExtension(TitlePictureCache.PathFor(libraryRoot, entry), ".attempt");

    /// <summary>Where a retry is written before it is judged; the real cover is replaced only by an accepted one.</summary>
    public static string TryPath(string libraryRoot, LibraryEntry entry) =>
        Path.ChangeExtension(TitlePictureCache.PathFor(libraryRoot, entry), ".try.png");

    /// <summary>How many retries this game has had (0 when none or the marker is unreadable).</summary>
    public static int Attempts(string libraryRoot, LibraryEntry entry)
    {
        try
        {
            return int.TryParse(File.ReadAllText(AttemptPath(libraryRoot, entry)).Trim(), out var n) ? Math.Clamp(n, 0, MaxRetries) : 0;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return 0;
        }
    }

    public static void RecordAttempts(string libraryRoot, LibraryEntry entry, int attempts)
    {
        try
        {
            var path = AttemptPath(libraryRoot, entry);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            AtomicFile.WriteAllText(path, attempts.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }

    /// <summary>False for a capture that shows nothing (a black or white fade, a flat colour): mean brightness outside 8..247 or
    /// almost no variation (standard deviation of the grey under 12).</summary>
    public static bool IsUsable(PngReader.Image image)
    {
        ArgumentNullException.ThrowIfNull(image);
        double sum = 0, sumSq = 0;
        var n = 0;
        var step = Math.Max(1, (int)Math.Sqrt((double)image.Width * image.Height / 4096));
        for (var y = 0; y < image.Height; y += step)
        {
            for (var x = 0; x < image.Width; x += step)
            {
                var i = (y * image.Width + x) * 4;
                var g = 0.299 * image.Rgba[i] + 0.587 * image.Rgba[i + 1] + 0.114 * image.Rgba[i + 2];
                sum += g;
                sumSq += g * g;
                n++;
            }
        }

        if (n == 0)
        {
            return false;
        }

        var mean = sum / n;
        var sd = Math.Sqrt(Math.Max(0, sumSq / n - mean * mean));
        return mean is > 8 and < 247 && sd >= 12;
    }

    /// <summary>Which game of a look-alike pair gets another capture: a hack before a stock game, else the later import (the first
    /// import keeps the title screen); ties go to the higher hash so the choice is stable.</summary>
    public static LibraryEntry Loser(LibraryEntry a, LibraryEntry b)
    {
        ArgumentNullException.ThrowIfNull(a);
        ArgumentNullException.ThrowIfNull(b);
        if (a.IsHack != b.IsHack)
        {
            return a.IsHack ? a : b;
        }

        if (a.ImportedAtUtc != b.ImportedAtUtc)
        {
            return a.ImportedAtUtc > b.ImportedAtUtc ? a : b;
        }

        return string.CompareOrdinal(a.Sha256, b.Sha256) >= 0 ? a : b;
    }
}
