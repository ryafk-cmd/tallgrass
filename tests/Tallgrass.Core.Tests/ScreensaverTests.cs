using Tallgrass.Core;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V115-S4: the screensaver's pure rules (idle times, caption, picture list, slide order).</summary>
public sealed class ScreensaverTests
{
    [Theory]
    [InlineData(0, 0)]
    [InlineData(5, 5)]
    [InlineData(20, 20)]
    [InlineData(1, 0)]
    [InlineData(-5, 0)]
    public void OnlyOfferedTimesSurvive(int stored, int expected) => Assert.Equal(expected, Screensaver.Normalise(stored));

    [Fact]
    public void IsDueNeedsAChosenTimeAndEnoughIdle()
    {
        Assert.False(Screensaver.IsDue(0, TimeSpan.FromDays(1)));
        Assert.False(Screensaver.IsDue(5, TimeSpan.FromMinutes(4.9)));
        Assert.True(Screensaver.IsDue(5, TimeSpan.FromMinutes(5)));
        Assert.False(Screensaver.IsDue(3, TimeSpan.FromHours(1))); // 3 is not an offered time
    }

    [Fact]
    public void CaptionIsTheGameNameWithoutTheStamp()
    {
        var name = ScreenshotsFolder.FileName("Pokemon Red", new DateTime(2026, 10, 3, 21, 5, 9));
        Assert.Equal("Pokemon Red", Screensaver.Caption(Path.Combine("x", name)));
        Assert.Equal("Tallgrass", Screensaver.Caption(ScreenshotsFolder.FileName("", new DateTime(2026, 10, 3, 21, 5, 9))));
        Assert.Equal("holiday", Screensaver.Caption("holiday.png")); // a file the player dropped in keeps its own name
    }

    [Fact]
    public void NextWrapsAndHandlesNothing()
    {
        Assert.Equal(1, Screensaver.Next(0, 3));
        Assert.Equal(0, Screensaver.Next(2, 3));
        Assert.Equal(-1, Screensaver.Next(0, 0));
    }

    [Fact]
    public void PicturesListsOnlyPngsAndToleratesAMissingFolder()
    {
        var root = Path.Combine(Directory.CreateTempSubdirectory("tallgrass-saver-").FullName, "library");
        Assert.Empty(Screensaver.Pictures(root));
        var folder = ScreenshotsFolder.Path(root);
        Directory.CreateDirectory(folder);
        File.WriteAllBytes(Path.Combine(folder, "b.png"), [1]);
        File.WriteAllBytes(Path.Combine(folder, "a.PNG"), [1]);
        File.WriteAllText(Path.Combine(folder, "notes.txt"), "x");
        Assert.Equal(["a.PNG", "b.png"], Screensaver.Pictures(root).Select(Path.GetFileName).ToList());
    }
}
