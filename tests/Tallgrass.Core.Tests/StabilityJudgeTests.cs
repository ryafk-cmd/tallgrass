using Tallgrass.Core;
using Xunit;

namespace Tallgrass.Core.Tests;

public class StabilityJudgeTests
{
    private static SoakSample S(string key, int pass, double mem, double ms) => new(key, pass, mem, ms);

    [Fact]
    public void SteadyMemoryAndFrameTimePass()
    {
        var failed = 0;
        var lines = StabilityJudge.Judge([S("red", 1, 300, 1.0), S("red", 2, 310, 1.1), S("red", 3, 312, 1.0)], 150, ref failed);
        Assert.Equal(0, failed);
        Assert.StartsWith("PASS red", Assert.Single(lines), StringComparison.Ordinal);
    }

    [Fact]
    public void WarmUpGrowthInPassOneIsIgnoredWithThreePasses()
    {
        var failed = 0;
        StabilityJudge.Judge([S("gold", 1, 100, 1), S("gold", 2, 400, 1), S("gold", 3, 410, 1)], 150, ref failed);
        Assert.Equal(0, failed);
    }

    [Fact]
    public void GrowthCountsFromPassOneWithTwoPasses()
    {
        var failed = 0;
        var lines = StabilityJudge.Judge([S("gold", 1, 100, 1), S("gold", 2, 400, 1)], 150, ref failed);
        Assert.Equal(1, failed);
        Assert.Contains("memory grew 300 MB", Assert.Single(lines));
    }

    [Fact]
    public void LeakAcrossPassesFails()
    {
        var failed = 0;
        var lines = StabilityJudge.Judge([S("emerald", 1, 300, 1), S("emerald", 2, 320, 1), S("emerald", 3, 400, 1), S("emerald", 4, 520, 1)], 150, ref failed);
        Assert.Equal(1, failed);
        Assert.StartsWith("FAIL emerald: memory grew 200 MB over 2 pass(es)", Assert.Single(lines));
    }

    [Fact]
    public void SlowdownFailsAndNamesBothTimes()
    {
        var failed = 0;
        var lines = StabilityJudge.Judge([S("red", 1, 300, 1.0), S("red", 2, 300, 2.5)], 150, ref failed);
        Assert.Equal(1, failed);
        Assert.Contains("1.00 -> 2.50 ms (2.5x", Assert.Single(lines));
    }

    [Fact]
    public void TheMeasuredPerLoadCreepOverANightIsNotAFailure()
    {
        // 2000 passes at the measured 0.5 MB a pass: 1000 MB, inside 150 + 2 * 1999
        var failed = 0;
        StabilityJudge.Judge([S("red", 1, 170, 1), S("red", 2, 171, 1), S("red", 2000, 1171, 1)], 150, ref failed);
        Assert.Equal(0, failed);
    }

    [Fact]
    public void APerFrameLeakOverANightIsCaught()
    {
        // 1 KB a frame at 3600 frames a pass is 3.6 MB a pass: 8 GB over 2000 passes
        var failed = 0;
        var lines = StabilityJudge.Judge([S("red", 1, 170, 1), S("red", 2, 174, 1), S("red", 2000, 8200, 1)], 150, ref failed);
        Assert.Equal(1, failed);
        Assert.StartsWith("FAIL red: memory grew", Assert.Single(lines), StringComparison.Ordinal);
    }

    [Fact]
    public void OnePassIsInfoNotAPass()
    {
        var failed = 0;
        var lines = StabilityJudge.Judge([S("red", 1, 300, 1.0)], 150, ref failed);
        Assert.Equal(0, failed);
        Assert.StartsWith("INFO red", Assert.Single(lines));
    }

    [Fact]
    public void EachGameIsJudgedOnItsOwn()
    {
        var failed = 0;
        var lines = StabilityJudge.Judge([S("red", 1, 300, 1), S("red", 2, 301, 1), S("gold", 1, 300, 1), S("gold", 2, 900, 1)], 150, ref failed);
        Assert.Equal(1, failed);
        Assert.Contains(lines, l => l.StartsWith("PASS red", StringComparison.Ordinal));
        Assert.Contains(lines, l => l.StartsWith("FAIL gold", StringComparison.Ordinal));
    }

    [Fact]
    public void StartupWithinToleranceIsFine()
    {
        Assert.Null(StabilityJudge.CompareStartup(800, 90, 500, 80));
        Assert.Null(StabilityJudge.CompareStartup(1900, 120, 500, 80));
    }

    [Fact]
    public void StartupSlowLoadFails()
    {
        Assert.Contains("load took 3000 ms", StabilityJudge.CompareStartup(3000, 80, 500, 80));
    }

    [Fact]
    public void StartupMemoryJumpFails()
    {
        Assert.Contains("memory +400 MB", StabilityJudge.CompareStartup(500, 400, 500, 80));
    }

    [Fact]
    public void StartupSmallBaselineKeepsAnAbsoluteMargin()
    {
        // 10 -> 55 MB is more than 1.5x but inside the 50 MB margin: noise, not a regression
        Assert.Null(StabilityJudge.CompareStartup(100, 55, 100, 10));
    }
}
