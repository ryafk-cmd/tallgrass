using Xunit;

namespace Tallgrass.App.Tests;

/// <summary>V200 S0 step 8: a second copy with TALLGRASS_INSTANCE set (a check or track run) never activates a window, so it cannot
/// bring Ryan's Tallgrass forward; only a bare second launch activates the open one.</summary>
public sealed class SingleInstanceGuardTests
{
    [Fact]
    public void OnlyABareSecondLaunchActivatesTheOpenWindow()
    {
        Assert.True(Program.ActivatesTheFirstWindow(null));
        Assert.True(Program.ActivatesTheFirstWindow("  "));
        Assert.False(Program.ActivatesTheFirstWindow("track-P"));
        Assert.False(Program.ActivatesTheFirstWindow("frame-check"));
    }

    [Fact]
    public void EachInstanceHasItsOwnGuardBesideRyansWindow()
    {
        var ryans = Program.SingleInstanceName(null);
        Assert.Equal(ryans, Program.SingleInstanceName(" "));
        Assert.Equal(ryans + ".track-P", Program.SingleInstanceName(" track-P "));
        Assert.NotEqual(Program.SingleInstanceName("track-P"), Program.SingleInstanceName("track-U"));
    }
}
