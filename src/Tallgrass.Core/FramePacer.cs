namespace Tallgrass.Core;

/// <summary>
/// Decides how many emulated frames the player loop should run right now to keep up with wall-clock time
/// at a target FPS, and counts frames it fell behind on (task 1.1's "log dropped frames" — see
/// DroppedFrameLog for the actual log file). Pure scheduling logic: no SDL3, no real timer; the caller
/// supplies "now" (an injectable clock for tests) and calls FramesDueNow once per loop iteration.
/// </summary>
public sealed class FramePacer
{
    private readonly Func<DateTimeOffset> _now;
    private readonly TimeSpan _frameInterval;
    private DateTimeOffset? _nextFrameDue;

    public FramePacer(double targetFps, Func<DateTimeOffset>? clock = null)
    {
        if (targetFps <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(targetFps), "target FPS must be positive");
        }

        _frameInterval = TimeSpan.FromSeconds(1.0 / targetFps);
        _now = clock ?? (() => DateTimeOffset.UtcNow);
    }

    public long FramesRun { get; private set; }

    public long DroppedFrames { get; private set; }

    /// <summary>
    /// How many emulated frames are due right now (0 if it's not yet time for the next one). Normally 1;
    /// more than 1 means the loop fell behind since the last call — every frame beyond the first counts as
    /// dropped, capped at maxCatchUp so something like a debugger pause doesn't demand thousands of frames
    /// at once.
    /// </summary>
    public int FramesDueNow(int maxCatchUp = 4)
    {
        var now = _now();
        _nextFrameDue ??= now;

        var due = 0;
        while (_nextFrameDue <= now && due < maxCatchUp)
        {
            _nextFrameDue += _frameInterval;
            due++;
        }

        if (due == 0)
        {
            return 0;
        }

        FramesRun += due;
        if (due > 1)
        {
            DroppedFrames += due - 1;
        }

        return due;
    }
}
