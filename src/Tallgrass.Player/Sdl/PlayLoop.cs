using System.Diagnostics.CodeAnalysis;
using Tallgrass.Core;

namespace Tallgrass.Player.Sdl;

/// <summary>V200-29c seam 2: what the play loop does this pass. Held = the pause menu or a background pause (the script clock
/// ticks at 60 Hz), Unlimited = fast-forward with no pacing, Paced = FramePacer at the core's fps times the speed.</summary>
internal enum FrameMode
{
    Held,
    Unlimited,
    Paced,
}

/// <summary>V200-29c seam 2: PlaySession's pure per-frame decisions (pacing, fast-forward, pause, rewind); plain arithmetic and
/// state, no window, audio device or core. PlaySession's loop does the native work around them.</summary>
internal static class PlayLoop
{
    /// <summary>No pacing: frames run for this long, then the newest one is shown.</summary>
    internal const double UnlimitedSliceMs = 12;

    /// <summary>Fast-forward shows about 80 pictures a second at most; the frames in between only cost time.</summary>
    internal const double FastRenderGapMs = 12;

    /// <summary>--seconds has passed, or the pacing bench's warm-up plus measured seconds.</summary>
    internal static bool TimeUp(TimeSpan elapsed, double? seconds, double? benchSeconds, double pacingFromMs) =>
        (seconds is { } limit && elapsed.TotalSeconds >= limit)
        || (benchSeconds is { } bench && elapsed.TotalMilliseconds >= pacingFromMs + bench * 1000);

    /// <summary>With a script and no --seconds, the session ends once the script has fired its last step and reached its end frame.</summary>
    internal static bool ScriptDone(bool timed, bool scriptFinished, long scriptFrame, long endFrame) =>
        !timed && scriptFinished && scriptFrame >= endFrame;

    internal static bool Held(bool paused, bool focusPaused) => paused || focusPaused;

    /// <summary>The game's speed this pass: 0 while held, else the fast-forward multiplier (1 at normal speed).</summary>
    internal static double Multiplier(bool held, double speed) => held ? 0 : speed;

    /// <summary>The sound is muted while held, fast-forwarding or rewinding.</summary>
    internal static bool Muted(bool held, bool fastForward, bool rewinding) => held || fastForward || rewinding;

    internal static FrameMode Mode(bool held, bool unlimited) => held ? FrameMode.Held : unlimited ? FrameMode.Unlimited : FrameMode.Paced;

    /// <summary>Unlimited speed: keep stepping until the slice ends, the session quits, the menu opens or the speed changes.</summary>
    internal static bool KeepSlicing(bool quit, bool paused, bool unlimited, double nowMs, double sliceEndMs) =>
        !quit && !paused && unlimited && nowMs < sliceEndMs;

    /// <summary>The pacer is rebuilt whenever the speed changes or the game resumes (no catch-up burst).</summary>
    internal static bool RebuildPacer([NotNullWhen(false)] FramePacer? pacer, double multiplier, double pacerMultiplier) =>
        pacer is null || multiplier != pacerMultiplier;

    /// <summary>Frames dropped this pass: only at normal speed, all but one of the frames due.</summary>
    internal static int DroppedFrames(int due, double multiplier) => due > 1 && multiplier == 1 ? due - 1 : 0;

    /// <summary>The pacing stats count normal-speed frames once the warm-up is over.</summary>
    internal static bool CountsForPacing(double multiplier, double nowMs, double pacingFromMs) => multiplier == 1 && nowMs >= pacingFromMs;

    /// <summary>Task V125-7: with frame skip on, only the newest of the frames played to catch up is drawn.</summary>
    internal static bool DrawCatchUpFrame(bool frameSkip, int index, int due) => !frameSkip || index == due - 1;

    internal static bool SkipRender(double multiplier, double nowMs, double lastRenderMs) => multiplier > 1 && nowMs - lastRenderMs < FastRenderGapMs;

    /// <summary>A present at normal speed with the game running is a pacing sample.</summary>
    internal static bool PresentIsNormal(double multiplier, bool paused, bool unlimited) => multiplier == 1 && !paused && !unlimited;

    /// <summary>Task V17-4d4: every second rewind tick goes back one snapshot (3x speed); the other ticks just draw.</summary>
    internal static bool RewindStepsBack(long rewindTick) => (rewindTick & 1) == 0;
}
