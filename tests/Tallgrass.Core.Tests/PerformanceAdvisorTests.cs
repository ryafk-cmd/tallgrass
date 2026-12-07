using Xunit;

namespace Tallgrass.Core.Tests;

public class PerformanceAdvisorTests
{
    private static readonly MachineProfile Strong = new(16, 32, "GPU");
    private static readonly MachineProfile Weak = new(4, 8, "GPU");

    private static string[] Log(params (long Frame, int Dropped)[] events) =>
        [.. events.Select(e => $"2026-10-11T03:00:00.0000000+00:00 frame {e.Frame}: dropped {e.Dropped}")];

    // 6000 frames = 100 s at 60 fps. 900 dropped = 15 %; 300 = 5 %; 30 = 0.5 %.
    private static DropStats Drops(int total, long firstFrame = 1000, int events = 10)
    {
        var each = total / events;
        return DropStats.Parse(Log([.. Enumerable.Range(0, events).Select(i => (firstFrame + i * 100L, each))]));
    }

    [Fact]
    public void ParseReadsTheLinesDroppedFrameLogWrites()
    {
        var path = Path.Combine(Directory.CreateTempSubdirectory("tallgrass-advisor-").FullName, "dropped-frames.log");
        var log = new DroppedFrameLog(path);
        log.Record(1200, 3, DateTimeOffset.UnixEpoch);
        log.Record(1500, 7, DateTimeOffset.UnixEpoch);

        var stats = DropStats.ParseFile(path);

        Assert.Equal(new DropStats(2, 10, 1200, 1500, 7), stats);
        Directory.Delete(Path.GetDirectoryName(path)!, recursive: true);
    }

    [Fact]
    public void ParseSkipsBrokenLinesAndAMissingFileIsEmpty()
    {
        var stats = DropStats.Parse(["", "garbage", "x frame abc: dropped 2", "t frame 700: dropped", "t frame 800: dropped 4"]);

        Assert.Equal(new DropStats(1, 4, 800, 800, 4), stats);
        Assert.Equal(DropStats.None, DropStats.ParseFile(Path.Combine(Path.GetTempPath(), "tallgrass-no-such-log.log")));
    }

    [Fact]
    public void MachineProfileReadsHardwareInfoText()
    {
        var m = MachineProfile.Parse("OS: Windows\nLogical CPUs: 8\nRAM: 15.8 GB\nCPU: x\nGPU: RTX (driver 1)\nGPU: second\n");

        Assert.Equal(new MachineProfile(8, 15.8, "RTX (driver 1)"), m);
        Assert.False(m.IsWeak);
        Assert.True(new MachineProfile(4, 16, "").IsWeak);
        Assert.True(new MachineProfile(12, 6, "").IsWeak);
        Assert.False(MachineProfile.Unknown.IsWeak);
    }

    [Fact]
    public void NoDropsOrTooShortASessionGivesNoAdvice()
    {
        Assert.Equal(PerformanceFix.None, PerformanceAdvisor.Advise(GameSystem.Nintendo3DS, DropStats.None, 6000, Strong, new()).Fix);
        Assert.Equal(PerformanceFix.None, PerformanceAdvisor.Advise(GameSystem.Nintendo3DS, Drops(300), 300, Strong, new(3)).Fix);
    }

    [Fact]
    public void ALittleDroppingIsIgnored()
    {
        Assert.Equal(PerformanceFix.None, PerformanceAdvisor.Advise(GameSystem.Nintendo3DS, Drops(30), 6000, Strong, new(3)).Fix);
    }

    [Fact]
    public void DropsOnlyInTheFirstTenSecondsAreShaderWarmUp()
    {
        var early = DropStats.Parse(Log((100, 20), (200, 20), (300, 20), (400, 20)));

        Assert.Equal(PerformanceFix.None, PerformanceAdvisor.Advise(GameSystem.Nintendo3DS, early, 6000, Strong, new(3)).Fix);
    }

    [Fact]
    public void ThreeDsAboveNativeLowersTheResolutionOneStep()
    {
        var advice = PerformanceAdvisor.Advise(GameSystem.Nintendo3DS, Drops(300), 6000, Strong, new(4));

        Assert.Equal(PerformanceFix.LowerResolution, advice.Fix);
        Assert.Equal(3, advice.NewResolutionFactor);
        Assert.Contains("5%", advice.Summary, StringComparison.Ordinal);
        Assert.Contains("3x instead of 4x", advice.Summary, StringComparison.Ordinal);
    }

    [Fact]
    public void SevereDropsGoStraightToNativeResolution()
    {
        Assert.Equal(1, PerformanceAdvisor.Advise(GameSystem.Nintendo3DS, Drops(900), 6000, Strong, new(4)).NewResolutionFactor);
        // 5 % is not severe on a strong PC but is on a weak one.
        Assert.Equal(3, PerformanceAdvisor.Advise(GameSystem.Nintendo3DS, Drops(300), 6000, Strong, new(4)).NewResolutionFactor);
        Assert.Equal(1, PerformanceAdvisor.Advise(GameSystem.Nintendo3DS, Drops(300), 6000, Weak, new(4)).NewResolutionFactor);
    }

    [Fact]
    public void ANativeThreeDsGameOrAnyOtherSystemGetsFrameSkip()
    {
        var native = PerformanceAdvisor.Advise(GameSystem.Nintendo3DS, Drops(300), 6000, Strong, new(1));
        var ds = PerformanceAdvisor.Advise(GameSystem.NintendoDS, Drops(300), 6000, Strong, new(3));

        Assert.Equal(PerformanceFix.TurnOnFrameSkip, native.Fix);
        Assert.Null(native.NewResolutionFactor);
        Assert.Equal(PerformanceFix.TurnOnFrameSkip, ds.Fix);
    }

    [Fact]
    public void WhenEveryFixIsInUseTheAdviceSaysTheMachineIsTheLimit()
    {
        var advice = PerformanceAdvisor.Advise(GameSystem.Nintendo3DS, Drops(900), 6000, Weak, new(1, FrameSkip: true));

        Assert.Equal(PerformanceFix.NoFurtherFix, advice.Fix);
        Assert.Contains("This PC", advice.Summary, StringComparison.Ordinal);
    }

    [Fact]
    public void AdvisingChangesNoSetting()
    {
        var current = new PerformanceSettings(4);

        _ = PerformanceAdvisor.Advise(GameSystem.Nintendo3DS, Drops(900), 6000, Strong, current);

        Assert.Equal(new PerformanceSettings(4), current);
    }
    [Fact]
    public void LastSessionReadsGameFramesAndDropsFromTheLogFolder()
    {
        var dir = Directory.CreateTempSubdirectory("tallgrass-last-").FullName;
        Assert.Null(LastSession.Read(dir));
        File.WriteAllLines(Path.Combine(dir, LastSession.ReportFileName), ["Tallgrass play session", "game: Pokemon Sun.3ds", "ran 1234 frames in 20.5 s wall clock = 60.1 fps"]);
        File.WriteAllLines(Path.Combine(dir, LastSession.DropLogFileName), Log((700, 5)));

        var last = LastSession.Read(dir);

        Assert.NotNull(last);
        Assert.Equal("Pokemon Sun.3ds", last.GameFile);
        Assert.Equal(1234, last.FramesRun);
        Assert.Equal(5, last.Drops.DroppedFrames);
        Directory.Delete(dir, recursive: true);
    }
}
