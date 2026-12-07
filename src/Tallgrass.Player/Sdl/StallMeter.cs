using System.Globalization;

namespace Tallgrass.Player.Sdl;

/// <summary>Task V200-27c: when two presents are more than <see cref="ThresholdMs"/> apart, says where the time went (the
/// play loop's timed parts, the longest single 0.5 ms frame-wait sleep, and the untimed rest), so the next stall can be pinned on
/// the core, the renderer, the save tick, the audio sync or the OS not running the thread. The play report keeps the first
/// <see cref="MaxLines"/> lines.</summary>
internal sealed class StallMeter
{
    public const double ThresholdMs = 1000;
    public const int MaxLines = 8;

    private readonly Dictionary<string, double> parts = new(StringComparer.Ordinal);
    private readonly List<string> lines = [];
    private double lastPresentMs = -1;
    private long lastFrame;
    private double longestSleepMs;

    public int Count { get; private set; }

    public IReadOnlyList<string> Lines => lines;

    /// <summary>Charges <paramref name="ms"/> to <paramref name="what"/> in the gap since the last present.</summary>
    public void Add(string what, double ms)
    {
        if (lastPresentMs >= 0 && ms > 0)
        {
            parts[what] = parts.GetValueOrDefault(what) + ms;
        }
    }

    /// <summary>One frame-wait sleep (asked for 0.5 ms) took <paramref name="ms"/>; also charged to "frame wait".</summary>
    public void Sleep(double ms)
    {
        Add("frame wait", ms);
        longestSleepMs = Math.Max(longestSleepMs, ms);
    }

    public void Present(double nowMs, long frame)
    {
        if (lastPresentMs >= 0 && nowMs - lastPresentMs > ThresholdMs)
        {
            Count++;
            if (lines.Count < MaxLines)
            {
                lines.Add(Format(lastPresentMs, nowMs, lastFrame, frame));
            }
        }

        parts.Clear();
        longestSleepMs = 0;
        lastPresentMs = nowMs;
        lastFrame = frame;
    }

    private string Format(double fromMs, double toMs, long fromFrame, long toFrame)
    {
        var gap = toMs - fromMs;
        var untimed = Math.Max(0, gap - parts.Values.Sum());
        var named = parts.OrderByDescending(p => p.Value).Select(p => string.Create(CultureInfo.InvariantCulture, $"{p.Key} {p.Value:0} ms"));
        return string.Create(CultureInfo.InvariantCulture,
            $"stall: {gap:0} ms between presents from {fromMs / 1000:0.00} s (frames {fromFrame}->{toFrame}): {string.Join(", ", named.Append(string.Create(CultureInfo.InvariantCulture, $"untimed {untimed:0} ms")))}; longest 0.5 ms sleep {longestSleepMs:0} ms");
    }
}
