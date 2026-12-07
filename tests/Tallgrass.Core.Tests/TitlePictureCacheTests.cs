using Tallgrass.Core;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V17-6b: where a game's cached title picture lives and how long the Player runs to reach it.</summary>
public sealed class TitlePictureCacheTests
{
    private static LibraryEntry Game(GameSystem system, string code, string sha = "ab12") =>
        new(system, "Game", code, "USA", 3, "g.rom", sha, DateTimeOffset.UnixEpoch, "g.rom");

    [Fact]
    public void PictureLivesInCoversFolderNamedByHash()
    {
        var path = TitlePictureCache.PathFor(Path.Combine("lib", "root"), Game(GameSystem.GameBoy, "DMG-APAE"));
        Assert.Equal(Path.Combine("lib", "root", "Covers", "ab12.png"), path);
    }

    [Fact]
    public void FramesComeFromTheLookedAtTitleFrames()
    {
        Assert.Equal(1800, TitlePictureCache.FramesFor(GameSystem.GameBoy, "x"));
        Assert.Equal(3600, TitlePictureCache.FramesFor(GameSystem.GameBoyColor, "x"));
        Assert.Equal(5400, TitlePictureCache.FramesFor(GameSystem.GameBoyAdvance, "BPEE"));
        Assert.Equal(3600, TitlePictureCache.FramesFor(GameSystem.GameBoyAdvance, "BPRE"));
        Assert.Equal(3600, TitlePictureCache.FramesFor(GameSystem.GameBoyAdvance, "BPGE"));
        Assert.Equal(7200, TitlePictureCache.FramesFor(GameSystem.NintendoDS, "CPUE"));
        Assert.Null(TitlePictureCache.FramesFor(GameSystem.Nintendo3DS, "x"));
        Assert.True(TitlePictureCache.TopScreenOnly(GameSystem.NintendoDS));
        Assert.False(TitlePictureCache.TopScreenOnly(GameSystem.GameBoyAdvance));
    }

    [Fact]
    public void NeedsPictureOnlyWhenMissingOrRefreshedAndSystemHasATitleFrame()
    {
        var root = Path.Combine(Path.GetTempPath(), "tg-titlecache-" + Guid.NewGuid().ToString("N"));
        try
        {
            var red = Game(GameSystem.GameBoy, "x");
            Assert.True(TitlePictureCache.NeedsPicture(root, red, refresh: false));
            Directory.CreateDirectory(Path.Combine(root, "Covers"));
            File.WriteAllBytes(TitlePictureCache.PathFor(root, red), [1]);
            Assert.True(TitlePictureCache.Exists(root, red));
            Assert.False(TitlePictureCache.NeedsPicture(root, red, refresh: false));
            Assert.True(TitlePictureCache.NeedsPicture(root, red, refresh: true));
            Assert.False(TitlePictureCache.NeedsPicture(root, Game(GameSystem.Nintendo3DS, "x", "cd34"), refresh: true));
        }
        finally
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, recursive: true);
            }
        }
    }
}
