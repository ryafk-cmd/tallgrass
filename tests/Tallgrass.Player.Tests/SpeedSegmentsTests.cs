using System.Diagnostics;
using Tallgrass.Player.Sdl;
using Xunit;

namespace Tallgrass.Player.Tests;

public sealed class SpeedSegmentsTests
{
    [Fact]
    public void SegmentsIgnoreZeroOrNegativeMultipliers()
    {
        var clock = new Stopwatch();
        clock.Start();
        var segments = new SpeedSegments(60.0, clock);

        segments.Set(0); // paused
        for (var i = 0; i < 100; i++) segments.Frame();
        segments.Set(-1); // close

        Assert.Empty(segments.Lines);
    }

    [Fact]
    public void SegmentsRecordNormalAndFastPacingWhenExceedingMinDuration()
    {
        var clock = new Stopwatch();
        clock.Start();
        var segments = new SpeedSegments(60.0, clock);

        segments.Set(2.0);
        // Simulate running frames
        for (var i = 0; i < 60; i++) segments.Frame();

        // Wait slightly over MinSeconds (0.3s) so the segment qualifies
        Thread.Sleep(350);

        segments.Set(1.0); // closes 2x segment
        Assert.Single(segments.Lines);
        Assert.Contains("2x", segments.Lines[0]);
    }

    [Fact]
    public void CurrentMultiplierMeasuresNormal2xAndMaxOverRollingWindow()
    {
        var now = 0.0;
        var segments = new SpeedSegments(60.0, () => now);

        // Paused -> null
        segments.Set(0);
        segments.Frame();
        Assert.Null(segments.CurrentMultiplier);

        // Normal 1x: 60 frames over 1.0 s (step 1/60 s) -> ~1.0x
        segments.Set(1.0);
        for (var i = 0; i <= 30; i++)
        {
            now = i / 60.0;
            segments.Frame();
        }

        Assert.NotNull(segments.CurrentMultiplier);
        Assert.InRange(segments.CurrentMultiplier!.Value, 0.95, 1.05);

        // 2x: 120 fps over 0.4 s -> ~2.0x
        segments.Set(2.0);
        Assert.Null(segments.CurrentMultiplier); // reset on speed change
        var t0 = 10.0;
        for (var i = 0; i <= 48; i++)
        {
            now = t0 + (i / 120.0);
            segments.Frame();
        }

        Assert.NotNull(segments.CurrentMultiplier);
        Assert.InRange(segments.CurrentMultiplier!.Value, 1.95, 2.05);

        // MAX (Unlimited): 204 fps (3.4x of 60 fps) over 0.5 s -> ~3.4x
        segments.Set(double.PositiveInfinity);
        t0 = 20.0;
        for (var i = 0; i <= 102; i++)
        {
            now = t0 + (i / 204.0);
            segments.Frame();
        }

        Assert.NotNull(segments.CurrentMultiplier);
        Assert.InRange(segments.CurrentMultiplier!.Value, 3.3, 3.5);
    }

    [Fact]
    public void FormatHudLabelShowsMeasuredSpeedBesideTarget()
    {
        var speed = new Tallgrass.Core.PlaySpeed { Setting = Tallgrass.Core.FastForwardSpeed.X2, Toggled = true };
        Assert.Equal(">> 2x (1.9x)", SpeedSegments.FormatHudLabel(speed, 1.92));
        Assert.Equal(">> 2x", SpeedSegments.FormatHudLabel(speed, null));

        speed.Setting = Tallgrass.Core.FastForwardSpeed.Unlimited;
        Assert.Equal(">> MAX (3.4x)", SpeedSegments.FormatHudLabel(speed, 3.41));
        Assert.Equal(">> MAX", SpeedSegments.FormatHudLabel(speed, null));
    }
}
