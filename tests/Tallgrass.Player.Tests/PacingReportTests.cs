using Tallgrass.Core;
using Tallgrass.Player.Sdl;
using Xunit;

namespace Tallgrass.Player.Tests;

public sealed class PacingReportTests
{
    [Fact]
    public void LineHasTheFixedFormat()
    {
        var stats = new PresentGapStats();
        foreach (var g in new[] { 16.6, 16.7, 16.8, 33.4 })
        {
            stats.Add(g);
        }

        stats.AddFrames(1);
        stats.AddFrames(1);
        stats.AddFrames(2);
        Assert.Equal(
            "present gaps (normal speed): 4 gaps, p50 16.7 ms, p95 33.4 ms, p99 33.4 ms, worst 33.4 ms, gaps > 25 ms: 1; dropped 25.00% (1 of 4 frames)",
            PacingReport.Line(stats));
    }

    [Fact]
    public void LineForAnEmptySessionSaysZero()
    {
        Assert.Equal(
            "present gaps (normal speed): 0 gaps, p50 0.0 ms, p95 0.0 ms, p99 0.0 ms, worst 0.0 ms, gaps > 25 ms: 0; dropped 0.00% (0 of 0 frames)",
            PacingReport.Line(new PresentGapStats()));
    }

    [Fact]
    public void WindowShareChargesEachIntervalToTheFlagsAtItsStart()
    {
        var w = new WindowShare();
        w.Note(Sdl3.WindowInputFocus, 0);             // 0-600 ms visible and focused
        w.Note(Sdl3.WindowOccluded, 600);             // 600-800 ms occluded
        w.Note(Sdl3.WindowMinimized | Sdl3.WindowHidden, 800); // 800-1000 ms minimised
        w.Note(0, 1000);
        Assert.Equal(1000, w.TotalMs);
        Assert.Equal(600, w.VisibleMs);
        Assert.Equal(600, w.FocusedMs);
        Assert.Equal(400, w.OccludedMs);
        Assert.Equal(0.6, WindowShare.Share(w.VisibleMs, w.TotalMs), 10);
        Assert.Equal(0, WindowShare.Share(1, 0));
    }

    [Fact]
    public void BenchFileHasEveryFieldInOrder()
    {
        var stats = new PresentGapStats();
        foreach (var g in new[] { 16.6, 16.7, 16.8, 33.4 })
        {
            stats.Add(g);
        }

        stats.AddFrames(1);
        stats.AddFrames(1);
        stats.AddFrames(2);
        var w = new WindowShare();
        w.Note(Sdl3.WindowInputFocus, 0);
        w.Note(Sdl3.WindowOccluded, 750);
        w.Note(0, 1000);
        var text = PacingReport.BenchFile(new PacingBenchResult("Pokemon - Emerald Version (USA, Europe).zip", 59.727500569606, 59.999, 20, 300, 300.04, w, 5, stats, 312, 633));
        Assert.Equal(
            "pacing bench (V200-20)\n" +
            "game: Pokemon - Emerald Version (USA, Europe).zip\n" +
            "core fps: 59.7275\n" +
            "panel refresh: 59.999 Hz\n" +
            "warm-up discarded: 20 s\n" +
            "measured: 300.0 s of 300 s requested\n" +
            "window visible: 75.0% (not hidden, minimised or occluded)\n" +
            "window focused: 75.0%\n" +
            "window occluded or minimised: 25.0%\n" +
            "frames: 4\n" +
            "presents: 5\n" +
            "gaps measured: 4\n" +
            "p50: 16.70 ms\n" +
            "p95: 33.40 ms\n" +
            "p99: 33.40 ms\n" +
            "worst gap: 33.40 ms\n" +
            "gaps over 25 ms: 1\n" +
            "dropped frames: 25.00% (1 of 4 frames)\n" +
            "dropped definition: when the frame pacer finds k > 1 frames due at once, the k - 1 run back to back without a picture count as dropped; % of frames run at normal speed after warm-up\n" +
            "percentile method: nearest rank over normal-speed, unpaused present gaps after warm-up\n" +
            "idle at start: 312 s since the last keyboard or mouse input\n" +
            "idle at end: 633 s since the last keyboard or mouse input\n" +
            "qos: off\n" +
            "audio (measured part): not recorded\n",
            text);
    }

    [Fact]
    public void BenchFileCarriesTheMeasuredAudioCountsOnly()
    {
        var start = new AudioCounts(UnderrunFrames: 1057, UnderrunEvents: 1, OverrunFrames: 0);
        var end = new AudioCounts(UnderrunFrames: 3171, UnderrunEvents: 3, OverrunFrames: 512);
        var text = PacingReport.BenchFile(new PacingBenchResult("g.gba", 60, null, 0, 20, 20, new WindowShare(), 0, new PresentGapStats(), null, null,
            Qos: "on; timer 1 ms ok", Audio: PacingReport.AudioLine(end.Minus(start))));
        Assert.EndsWith("qos: on; timer 1 ms ok\naudio (measured part): underrun 2 events (2114 frames), overrun 512 frames\n", text);
        Assert.Equal(PacingReport.AudioNotRecorded, PacingReport.AudioLine(null));
    }

    [Fact]
    public void BenchFileSaysUnknownForMissingPanelAndIdle()
    {
        var text = PacingReport.BenchFile(new PacingBenchResult("g.gba", 60, null, 0, 20, 20, new WindowShare(), 0, new PresentGapStats(), null, null));
        Assert.Contains("panel refresh: unknown\n", text);
        Assert.Contains("window visible: 0.0% (not hidden, minimised or occluded)\n", text);
        Assert.Contains("idle at start: unknown since", text);
        Assert.Contains("idle at end: unknown since", text);
    }

    [Fact]
    public void LineIgnoresTheCurrentCulture()
    {
        var before = Thread.CurrentThread.CurrentCulture;
        try
        {
            Thread.CurrentThread.CurrentCulture = new System.Globalization.CultureInfo("de-DE");
            var stats = new PresentGapStats();
            stats.Add(16.76);
            Assert.StartsWith(PacingReport.LinePrefix + "1 gaps, p50 16.8 ms", PacingReport.Line(stats));
        }
        finally
        {
            Thread.CurrentThread.CurrentCulture = before;
        }
    }
}
