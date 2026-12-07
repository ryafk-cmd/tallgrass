using Tallgrass.Core;
using Xunit;

namespace Tallgrass.Core.Tests;

public sealed class CustomCoverTests : IDisposable
{
    private readonly string _library = Path.Combine(Path.GetTempPath(), "tg-customcover-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try
        {
            Directory.Delete(_library, true);
        }
        catch (IOException)
        {
        }
    }

    private static LibraryEntry Game() =>
        new(GameSystem.GameBoy, "Red", "", "USA", 1, "red.gb", "shared", DateTimeOffset.UnixEpoch, "red.gb");

    [Fact]
    public void ACustomCoverWinsOverTheCaptureAndResetBringsTheCaptureBack()
    {
        var game = Game();
        Assert.Equal(TitlePictureCache.PathFor(_library, game), CustomCover.Chosen(_library, game));
        Assert.True(CustomCover.SavePng(_library, game, PngWriter.Write(new byte[8 * 8 * 3], 8, 8)));
        Assert.True(CustomCover.Exists(_library, game));
        Assert.EndsWith(".custom.png", CustomCover.Chosen(_library, game), StringComparison.Ordinal);
        Assert.False(File.Exists(CustomCover.PathFor(_library, game) + ".tmp"));
        Assert.True(CustomCover.Reset(_library, game));
        Assert.False(CustomCover.Reset(_library, game));
        Assert.Equal(TitlePictureCache.PathFor(_library, game), CustomCover.Chosen(_library, game));
    }

    [Fact]
    public void BytesThatAreNotAPngAreRefusedAndKeepTheOldCover()
    {
        var game = Game();
        Assert.True(CustomCover.SavePng(_library, game, PngWriter.Write(new byte[8 * 8 * 3], 8, 8)));
        var before = File.ReadAllBytes(CustomCover.PathFor(_library, game));
        Assert.False(CustomCover.SavePng(_library, game, [1, 2, 3, 4]));
        Assert.Equal(before, File.ReadAllBytes(CustomCover.PathFor(_library, game)));
    }
}
