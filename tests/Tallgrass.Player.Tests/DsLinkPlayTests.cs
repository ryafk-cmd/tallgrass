using Tallgrass.Player.Sdl;
using Xunit;

namespace Tallgrass.Player.Tests;

/// <summary>Task V200-27 (B8): a window of a DS link pair on melonDS DS (--ds-link a|b).</summary>
public class DsLinkPlayTests
{
    [Fact]
    public void ADsLinkSessionWritesNoResumeState()
    {
        var plain = new PlayOptions("melondsds_libretro.dll", "platinum.zip", "out", 0, null, null, false);

        Assert.True(PlaySession.KeepsResumeState(plain)); // a normal play loads and writes auto.state as before
        Assert.False(PlaySession.KeepsResumeState(plain with { DsLink = "a", DsLinkPipe = "tallgrass-dslink-main-x" }));
        Assert.False(PlaySession.KeepsResumeState(plain with { DsLink = "b", DsLinkPipe = "tallgrass-dslink-main-x" }));
    }
}
