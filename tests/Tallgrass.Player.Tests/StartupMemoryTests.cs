using Xunit;

namespace Tallgrass.Player.Tests;

/// <summary>V200-27c: the startup check's memory breakdown (stages and the allocations a core added).</summary>
public class StartupMemoryTests
{
    private static readonly double[] ExpectedGrown = [128.0, 64.0];

    [Fact]
    public void DetailNamesEveryStageAndTheJudgedFigure() =>
        Assert.Equal(
            "private MB added: core loaded +129, game loaded +480, first frame +481, after 600 frames +482 (judged); working set +393; core melondsds_libretro.dll",
            Stability.StartupDetail(128.6, 480.2, 480.9, 482.1, 393.4, "melondsds_libretro.dll"));

    [Fact]
    public void GrownListsNewAndGrownAllocationsLargestFirst()
    {
        var before = new Dictionary<long, long> { [0x1000] = 10L << 20, [0x2000] = 1L << 20 };
        var after = new Dictionary<long, long> { [0x1000] = 74L << 20, [0x2000] = 2L << 20, [0x3000] = 128L << 20, [0x4000] = 3L << 20 };
        var grown = MemoryMap.Grown(before, after, 4);
        Assert.Equal(ExpectedGrown, grown);
        Assert.Equal("private allocations of 4 MB or more added: 128.0, 64.0 MB (192.0 MB)", MemoryMap.Describe(grown, 4));
        Assert.Equal("private allocations of 4 MB or more added: none (0.0 MB)", MemoryMap.Describe([], 4));
    }

    [Fact]
    public void SnapshotSeesThisProcessOnWindows()
    {
        var map = MemoryMap.Snapshot();
        if (OperatingSystem.IsWindows())
        {
            Assert.NotEmpty(map);
            Assert.All(map.Values, v => Assert.True(v > 0));
        }
        else
        {
            Assert.Empty(map);
        }
    }
}
