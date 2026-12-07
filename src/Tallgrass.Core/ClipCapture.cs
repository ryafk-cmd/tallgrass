namespace Tallgrass.Core;

/// <summary>
/// Task V131-3: the numbers behind "save a clip". The rewind ring keeps one save state every <see cref="RewindBuffer.DefaultInterval"/>
/// frames, so a clip shows the picture at each of those moments (10 pictures a second at 60 frames a second), newest last, and plays
/// them back at the same speed. The player puts the live game back exactly as it was when it is done. Clips need Rewind on and
/// a Game Boy, Color or Advance game (the only systems with a ring); they are saved as GIF files in the Screenshots folder.
/// </summary>
public static class ClipCapture
{
    /// <summary>The length of a clip: the last 15 seconds (less when the history is shorter).</summary>
    public const int Seconds = 15;

    /// <summary>The longest a clip may ever be, whatever the ring holds.</summary>
    public const int MaxSeconds = 30;

    /// <summary>A clip is never wider than this many pixels; a bigger picture is shrunk by whole steps (never needed for Game Boy and Advance).</summary>
    public const int MaxWidth = 480;

    /// <summary>The snapshots a clip of <paramref name="seconds"/> uses, given the ring's interval and a 60 frame-a-second game.</summary>
    public static int SnapshotCount(int seconds, int intervalFrames = RewindBuffer.DefaultInterval) =>
        Math.Max(1, Math.Min(seconds, MaxSeconds) * 60 / Math.Max(1, intervalFrames));

    /// <summary>Delay between pictures in hundredths of a second (6 frames at 60 per second = 10).</summary>
    public static int DelayCentiseconds(int intervalFrames = RewindBuffer.DefaultInterval) => Math.Max(2, (int)Math.Round(intervalFrames * 100.0 / 60.0));

    /// <summary>Who can save a clip: the same systems as Rewind, and only while Rewind is on.</summary>
    public static bool Available(GameSystem system, bool rewindOn) => rewindOn && RewindSupport.Supports(system);

    /// <summary>Whole-number shrink step so the width is at most <see cref="MaxWidth"/> (1 = no shrink).</summary>
    public static int ShrinkStep(int width) => Math.Max(1, (width + MaxWidth - 1) / MaxWidth);

    /// <summary>Keeps every <paramref name="step"/>th pixel of an RGB picture (nearest neighbour), for pictures wider than <see cref="MaxWidth"/>.</summary>
    public static byte[] Shrink(byte[] rgb, int width, int height, int step, out int newWidth, out int newHeight)
    {
        newWidth = Math.Max(1, width / step);
        newHeight = Math.Max(1, height / step);
        if (step <= 1)
        {
            return rgb;
        }

        var shrunk = new byte[newWidth * newHeight * 3];
        for (var y = 0; y < newHeight; y++)
        {
            for (var x = 0; x < newWidth; x++)
            {
                Array.Copy(rgb, ((y * step * width) + (x * step)) * 3, shrunk, ((y * newWidth) + x) * 3, 3);
            }
        }

        return shrunk;
    }
}
