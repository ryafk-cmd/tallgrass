using Xunit;

namespace Tallgrass.Core.Tests;

public class FramePacerTests
{
    private sealed class ManualClock
    {
        public DateTimeOffset Now { get; set; } = new(2026, 9, 26, 0, 0, 0, TimeSpan.Zero);

        public DateTimeOffset Get() => Now;
    }

    [Fact]
    public void FirstCallRunsExactlyOneFrame()
    {
        var clock = new ManualClock();
        var pacer = new FramePacer(60.0, clock.Get);

        Assert.Equal(1, pacer.FramesDueNow());
        Assert.Equal(0, pacer.DroppedFrames);
    }

    [Fact]
    public void ReturnsZeroWhenCalledAgainBeforeTheNextFrameIsDue()
    {
        var clock = new ManualClock();
        var pacer = new FramePacer(60.0, clock.Get);
        pacer.FramesDueNow();

        clock.Now = clock.Now.AddMilliseconds(1);

        Assert.Equal(0, pacer.FramesDueNow());
    }

    [Fact]
    public void ReturnsOneAfterExactlyOneFrameIntervalPasses()
    {
        var clock = new ManualClock();
        var pacer = new FramePacer(60.0, clock.Get);
        pacer.FramesDueNow();

        clock.Now = clock.Now.AddSeconds(1.0 / 60.0);

        Assert.Equal(1, pacer.FramesDueNow());
        Assert.Equal(2, pacer.FramesRun);
        Assert.Equal(0, pacer.DroppedFrames);
    }

    [Fact]
    public void FallingBehindReturnsMultipleFramesAndCountsTheExtrasAsDropped()
    {
        var clock = new ManualClock();
        var pacer = new FramePacer(60.0, clock.Get);
        pacer.FramesDueNow();

        clock.Now = clock.Now.AddSeconds(1.0); // ~60 frames' worth of real time passed

        var due = pacer.FramesDueNow(maxCatchUp: 10);

        Assert.Equal(10, due);
        Assert.Equal(9, pacer.DroppedFrames);
    }

    [Fact]
    public void MaxCatchUpCapsHowManyFramesCatchUpDemandsAtOnce()
    {
        var clock = new ManualClock();
        var pacer = new FramePacer(60.0, clock.Get);
        pacer.FramesDueNow();

        clock.Now = clock.Now.AddSeconds(10.0); // way behind

        Assert.Equal(3, pacer.FramesDueNow(maxCatchUp: 3));
    }

    [Fact]
    public void RejectsNonPositiveTargetFps()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new FramePacer(0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new FramePacer(-30));
    }
}
