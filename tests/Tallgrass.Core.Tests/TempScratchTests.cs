using Tallgrass.Core;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>V200 S0: %TEMP% scratch folders keyed by TALLGRASS_INSTANCE and pid, so a worktree track never shares or deletes another run's folder.</summary>
public sealed class TempScratchTests
{
    [Fact]
    public void ARunsFolderIsKeyedByKindInstanceAndPid()
    {
        Assert.Equal("tallgrass-golden-boot-ds-main-4242", TempScratch.RunName("golden-boot-ds", null, 4242));
        Assert.Equal("tallgrass-golden-boot-ds-track-P-4242", TempScratch.RunName("golden-boot-ds", "track-P", 4242));
        Assert.NotEqual(TempScratch.RunName("soak-red", "track-P", 10), TempScratch.RunName("soak-red", null, 10));
        Assert.NotEqual(TempScratch.RunName("soak-red", null, 10), TempScratch.RunName("soak-red", null, 11));
    }

    [Fact]
    public void ForRunIsThisProcesssOwnFolderUnderTemp()
    {
        var mine = TempScratch.ForRun("startup-red");
        Assert.Equal(Path.GetTempPath(), Path.GetDirectoryName(mine) + Path.DirectorySeparatorChar);
        Assert.Equal(TempScratch.RunName("startup-red", TempScratch.Instance(), Environment.ProcessId), Path.GetFileName(mine));
        Assert.EndsWith("-77", TempScratch.ForRun("title-shot", 77), StringComparison.Ordinal);
    }

    [Fact]
    public void ASharedFolderIsAsBeforeWithoutAnInstanceAndKeyedWithOne()
    {
        Assert.Equal("tallgrass-play", TempScratch.SharedName("play", null));
        Assert.Equal("tallgrass-play-track-U", TempScratch.SharedName("play", "track-U"));
        Assert.Equal(Path.Combine(Path.GetTempPath(), TempScratch.SharedName("play", TempScratch.Instance())), TempScratch.Shared("play"));
    }

    [Fact]
    public void TheInstanceKeyIsFolderSafeAscii()
    {
        Assert.Null(TempScratch.InstanceKey(null));
        Assert.Null(TempScratch.InstanceKey(" "));
        Assert.Equal("track-P", TempScratch.InstanceKey(" track-P "));
        Assert.Equal("a_b_c__d", TempScratch.InstanceKey("a b\\c/ëd"));
    }
}
