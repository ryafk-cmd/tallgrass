using Tallgrass.Core;
using Tallgrass.Player.Sdl;
using Xunit;

namespace Tallgrass.Player.Tests;

/// <summary>V200-29c seam 2: the play loop's per-frame decisions (pacing, fast-forward, pause, rewind).</summary>
public sealed class PlaySessionLoopTests
{
    [Theory]
    [InlineData(9.99, 10.0, null, 0.0, false)]
    [InlineData(10.0, 10.0, null, 0.0, true)]   // --seconds reached
    [InlineData(10.5, null, null, 0.0, false)]   // no limit at all
    [InlineData(39.9, null, 30.0, 10_000.0, false)] // bench: 10 s warm-up + 30 s measured
    [InlineData(40.0, null, 30.0, 10_000.0, true)]
    [InlineData(5.0, 100.0, 4.0, 1_000.0, true)]  // either limit ends it
    public void TimeUpOnSecondsOrBenchEnd(double elapsedSeconds, double? seconds, double? benchSeconds, double pacingFromMs, bool expected)
    {
        Assert.Equal(expected, PlayLoop.TimeUp(TimeSpan.FromSeconds(elapsedSeconds), seconds, benchSeconds, pacingFromMs));
    }

    [Theory]
    [InlineData(false, true, 600, 600, true)]
    [InlineData(false, true, 601, 600, true)]
    [InlineData(false, true, 599, 600, false)]  // finished firing but not yet at the end frame
    [InlineData(false, false, 900, 600, false)] // steps still to fire
    [InlineData(true, true, 900, 600, false)]   // --seconds decides instead
    public void ScriptDoneOnlyWithoutSecondsAndAtTheEndFrame(bool timed, bool finished, long frame, long end, bool expected)
    {
        Assert.Equal(expected, PlayLoop.ScriptDone(timed, finished, frame, end));
    }

    [Theory]
    [InlineData(false, false, false)]
    [InlineData(true, false, true)]
    [InlineData(false, true, true)]
    [InlineData(true, true, true)]
    public void HeldByTheMenuOrABackgroundPause(bool paused, bool focusPaused, bool expected)
    {
        Assert.Equal(expected, PlayLoop.Held(paused, focusPaused));
    }

    [Fact]
    public void MultiplierIsZeroWhileHeldElseTheSpeed()
    {
        Assert.Equal(0.0, PlayLoop.Multiplier(held: true, 4));
        Assert.Equal(1.0, PlayLoop.Multiplier(held: false, 1));
        Assert.Equal(4.0, PlayLoop.Multiplier(held: false, 4));
    }

    [Theory]
    [InlineData(false, false, false, false)]
    [InlineData(true, false, false, true)]
    [InlineData(false, true, false, true)]
    [InlineData(false, false, true, true)]
    public void MutedWhileHeldFastOrRewinding(bool held, bool fast, bool rewinding, bool expected)
    {
        Assert.Equal(expected, PlayLoop.Muted(held, fast, rewinding));
    }

    [Fact]
    public void ModeForThisPass()
    {
        Assert.Equal(FrameMode.Held, PlayLoop.Mode(held: true, unlimited: true)); // held wins over unlimited fast-forward
        Assert.Equal(FrameMode.Held, PlayLoop.Mode(held: true, unlimited: false));
        Assert.Equal(FrameMode.Unlimited, PlayLoop.Mode(held: false, unlimited: true));
        Assert.Equal(FrameMode.Paced, PlayLoop.Mode(held: false, unlimited: false));
    }

    [Fact]
    public void UnlimitedSliceStopsOnQuitPauseSpeedChangeOrSliceEnd()
    {
        Assert.Equal(12.0, PlayLoop.UnlimitedSliceMs);
        Assert.True(PlayLoop.KeepSlicing(false, false, true, 100, 112));
        Assert.False(PlayLoop.KeepSlicing(false, false, true, 112, 112));
        Assert.False(PlayLoop.KeepSlicing(true, false, true, 100, 112));
        Assert.False(PlayLoop.KeepSlicing(false, true, true, 100, 112));
        Assert.False(PlayLoop.KeepSlicing(false, false, false, 100, 112));
    }

    [Fact]
    public void PacerIsRebuiltWhenMissingOrTheSpeedChanged()
    {
        var pacer = new FramePacer(60, () => DateTimeOffset.UnixEpoch);
        Assert.True(PlayLoop.RebuildPacer(null, 1, 1));
        Assert.True(PlayLoop.RebuildPacer(pacer, 2, 1));
        Assert.False(PlayLoop.RebuildPacer(pacer, 2, 2));
    }

    [Theory]
    [InlineData(0, 1.0, 0)]
    [InlineData(1, 1.0, 0)]
    [InlineData(2, 1.0, 1)]
    [InlineData(4, 1.0, 3)]
    [InlineData(4, 2.0, 0)] // fast-forward catch-up is not a drop
    public void DroppedFramesOnlyAtNormalSpeed(int due, double multiplier, int expected)
    {
        Assert.Equal(expected, PlayLoop.DroppedFrames(due, multiplier));
    }

    [Fact]
    public void PacingCountsNormalSpeedAfterTheWarmUp()
    {
        Assert.True(PlayLoop.CountsForPacing(1, 5_000, 5_000));
        Assert.False(PlayLoop.CountsForPacing(1, 4_999, 5_000));
        Assert.False(PlayLoop.CountsForPacing(2, 9_000, 5_000));
    }

    [Fact]
    public void FrameSkipDrawsOnlyTheNewestCatchUpFrame()
    {
        Assert.Equal("001", string.Concat(Enumerable.Range(0, 3).Select(i => PlayLoop.DrawCatchUpFrame(frameSkip: true, i, 3) ? "1" : "0")));
        Assert.Equal("111", string.Concat(Enumerable.Range(0, 3).Select(i => PlayLoop.DrawCatchUpFrame(frameSkip: false, i, 3) ? "1" : "0")));
    }

    [Fact]
    public void FastForwardRendersAtMostEvery12Ms()
    {
        Assert.True(PlayLoop.SkipRender(4, 111.9, 100));
        Assert.False(PlayLoop.SkipRender(4, 112, 100));
        Assert.False(PlayLoop.SkipRender(1, 100.5, 100)); // normal speed draws every pass
    }

    [Fact]
    public void PresentIsNormalOnlyAtNormalSpeedRunning()
    {
        Assert.True(PlayLoop.PresentIsNormal(1, paused: false, unlimited: false));
        Assert.False(PlayLoop.PresentIsNormal(2, paused: false, unlimited: false));
        Assert.False(PlayLoop.PresentIsNormal(1, paused: true, unlimited: false));
        Assert.False(PlayLoop.PresentIsNormal(1, paused: false, unlimited: true));
    }

    [Fact]
    public void RewindStepsBackEverySecondTick()
    {
        Assert.Equal("1010", string.Concat(Enumerable.Range(0, 4).Select(t => PlayLoop.RewindStepsBack(t) ? "1" : "0")));
    }
}
