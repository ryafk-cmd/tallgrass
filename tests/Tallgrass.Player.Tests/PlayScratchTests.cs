using Tallgrass.Core;
using Tallgrass.Player.Sdl;
using Xunit;

namespace Tallgrass.Player.Tests;

/// <summary>V200 S0 step 6: a worktree track's 3DS run keeps its play scratch (shader cache, SD card) under TALLGRASS_PLAY, never in
/// %LocalAppData%\Tallgrass\play; other systems use this instance's %TEMP% play folder.</summary>
public sealed class PlayScratchTests
{
    [Fact]
    public void AThreeDsGamesScratchFollowsTheTallgrassPlaySetting()
    {
        var track = Path.Combine("C:\\Tallgrass", "worktrees", "P", "artifacts", "track", "play");
        Assert.Equal(track, PlaySession.ScratchRootFor(GameSystem.Nintendo3DS, track));
        Assert.Equal("TALLGRASS_PLAY", PlaySession.PlayFolderVariable);
    }

    [Fact]
    public void OtherGamesUseThisInstancesSharedTempPlayFolder()
    {
        var track = Path.Combine("C:\\Tallgrass", "worktrees", "P", "artifacts", "track", "play");
        foreach (var system in new[] { GameSystem.GameBoy, GameSystem.GameBoyAdvance, GameSystem.NintendoDS })
        {
            Assert.Equal(TempScratch.Shared("play"), PlaySession.ScratchRootFor(system, track));
        }
    }
}
