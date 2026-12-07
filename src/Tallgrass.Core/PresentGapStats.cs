namespace Tallgrass.Core;

/// <summary>
/// Task V200-20: statistics of the present gap (milliseconds between two pictures shown) and of the dropped frames at
/// normal speed, for the Player's pacing report line and its --pacing-bench result file. Pure numbers: the caller
/// decides which gaps count (normal speed, unpaused, no capture, after warm-up).
/// Percentile method: nearest rank. Pn is the smallest gap with at least n% of all gaps at or below it, that is the
/// gap at 1-based rank ceil(n / 100 * count) in ascending order. An empty set gives 0 for every statistic.
/// Dropped frames use FramePacer's definition: when the pacer finds k frames due at once, the k - 1 beyond the first
/// were run back to back without a picture of their own and count as dropped. Dropped % = dropped / frames run x 100.
/// </summary>
public sealed class PresentGapStats
{
    /// <summary>A gap above this is a visible hitch (the old report line's "gaps > 25 ms").</summary>
    public const double SlowGapMs = 25;

    private readonly List<double> _gaps = [];
    private bool _sorted = true;

    /// <summary>Gaps recorded.</summary>
    public int Count => _gaps.Count;

    /// <summary>The longest gap, or 0 when none.</summary>
    public double WorstMs { get; private set; }

    /// <summary>Gaps strictly longer than <see cref="SlowGapMs"/>.</summary>
    public int GapsOver25Ms { get; private set; }

    /// <summary>Emulated frames run at normal speed (see <see cref="AddFrames"/>).</summary>
    public long Frames { get; private set; }

    /// <summary>Frames beyond the first of each pacer tick (FramePacer's dropped frames).</summary>
    public long DroppedFrames { get; private set; }

    /// <summary>Dropped frames as a share of frames run, in percent; 0 when no frames ran.</summary>
    public double DroppedPercent => Frames == 0 ? 0 : 100.0 * DroppedFrames / Frames;

    public double P50 => Percentile(50);

    public double P95 => Percentile(95);

    public double P99 => Percentile(99);

    /// <summary>Records one present gap in milliseconds (finite and not negative).</summary>
    public void Add(double gapMs)
    {
        if (!double.IsFinite(gapMs) || gapMs < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(gapMs), gapMs, "a present gap must be a finite, non-negative number of ms");
        }

        _gaps.Add(gapMs);
        _sorted = false;
        WorstMs = Math.Max(WorstMs, gapMs);
        if (gapMs > SlowGapMs)
        {
            GapsOver25Ms++;
        }
    }

    /// <summary>Records one pacer tick that ran <paramref name="due"/> frames (1 = on time, more = k - 1 dropped).</summary>
    public void AddFrames(int due)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(due, 1);
        Frames += due;
        DroppedFrames += due - 1;
    }

    /// <summary>Nearest-rank percentile (see the class summary); <paramref name="percent"/> in (0, 100].</summary>
    public double Percentile(double percent)
    {
        if (!(percent > 0 && percent <= 100))
        {
            throw new ArgumentOutOfRangeException(nameof(percent), percent, "percent must be in (0, 100]");
        }

        if (_gaps.Count == 0)
        {
            return 0;
        }

        if (!_sorted)
        {
            _gaps.Sort();
            _sorted = true;
        }

        var rank = (int)Math.Ceiling(percent / 100 * _gaps.Count);
        return _gaps[Math.Clamp(rank, 1, _gaps.Count) - 1];
    }
}
