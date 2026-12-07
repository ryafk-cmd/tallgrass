using Xunit;

namespace Tallgrass.Core.Tests;

public class PlayerProcessCheckTests
{
    private const string Install = @"C:\Users\x\AppData\Local\Tallgrass\current";

    [Fact]
    public void OtherFolderDoesNotBlock()
    {
        Assert.False(PlayerProcessCheck.AnyInsideInstall([@"C:\Users\x\Documents\Tallgrass\studio\player\Tallgrass.Player.exe"], Install));
    }

    [Fact]
    public void InstallFolderPlayerBlocks()
    {
        Assert.True(PlayerProcessCheck.AnyInsideInstall([Install + @"\Tallgrass.Player.exe"], Install));
        Assert.True(PlayerProcessCheck.AnyInsideInstall([Install.ToLowerInvariant() + @"\Tallgrass.Player.exe"], Install + @"\"));
    }

    [Fact]
    public void SiblingFolderWithSamePrefixDoesNotBlock()
    {
        Assert.False(PlayerProcessCheck.AnyInsideInstall([Install + @"-dev\Tallgrass.Player.exe"], Install));
    }

    [Fact]
    public void OneOfSeveralInsideBlocks()
    {
        Assert.True(PlayerProcessCheck.AnyInsideInstall([@"D:\other\Tallgrass.Player.exe", Install + @"\Tallgrass.Player.exe"], Install));
    }

    [Fact]
    public void BackgroundCoverPictureProcessDoesNotCountAsAGameOpen()
    {
        var shot = (Pid: 424242, Path: (string?)(Install + @"\Tallgrass.Player.exe"));
        Assert.True(PlayerProcessCheck.AnyForegroundInsideInstall([shot], Install));
        PlayerProcessCheck.MarkBackground(shot.Pid);
        try
        {
            Assert.False(PlayerProcessCheck.AnyForegroundInsideInstall([shot], Install));
            Assert.True(PlayerProcessCheck.AnyForegroundInsideInstall([shot, (Pid: 424243, Path: (string?)(Install + @"\Tallgrass.Player.exe"))], Install));
        }
        finally
        {
            PlayerProcessCheck.UnmarkBackground(shot.Pid);
        }

        Assert.True(PlayerProcessCheck.AnyForegroundInsideInstall([shot], Install));
    }

    [Fact]
    public void UnreadablePathBlocksAndNothingRunningDoesNot()
    {
        Assert.True(PlayerProcessCheck.AnyInsideInstall([null], Install));
        Assert.False(PlayerProcessCheck.AnyInsideInstall([], Install));
    }
}
