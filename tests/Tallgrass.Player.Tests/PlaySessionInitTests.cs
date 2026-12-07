using Tallgrass.Player.Sdl;
using Xunit;

namespace Tallgrass.Player.Tests;

/// <summary>V200-29c seam 1: PlaySession's start-up choices (start scale, display fit, bench option default).</summary>
public sealed class PlaySessionInitTests
{
    [Theory]
    [InlineData(0, false, 3)]  // no --scale, one screen: 3x
    [InlineData(0, true, 2)]   // no --scale, DS or 3DS: 2x
    [InlineData(-1, false, 3)]
    [InlineData(-5, true, 2)]
    [InlineData(1, false, 1)]  // --scale wins on either kind of game
    [InlineData(4, true, 4)]
    [InlineData(5, false, 5)]
    public void StartScaleIsTheGivenScaleOrThreeOrTwoForTwoScreens(int requested, bool twoScreens, int expected)
    {
        Assert.Equal(expected, PlaySessionInit.StartScale(requested, twoScreens));
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(-1, true)]
    [InlineData(1, false)]
    [InlineData(3, false)]
    public void TheDisplayIsFittedOnlyWithoutAScale(int requested, bool expected)
    {
        Assert.Equal(expected, PlaySessionInit.FitsToDisplay(requested));
    }

    [Fact]
    public void ThePacingBenchNeverPausesInTheBackgroundAndDoesNotReadTheSetting()
    {
        var reads = 0;
        Assert.False(PlaySessionInit.PauseInBackground(bench: true, () => { reads++; return true; }));
        Assert.Equal(0, reads);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void WithoutTheBenchTheSavedSettingIsUsedOnce(bool saved)
    {
        var reads = 0;
        Assert.Equal(saved, PlaySessionInit.PauseInBackground(bench: false, () => { reads++; return saved; }));
        Assert.Equal(1, reads);
    }

    [Theory]
    [InlineData(true, false, true)]   // fullscreen non-DS: hide cursor
    [InlineData(true, true, false)]   // fullscreen DS/3DS: keep stylus pointer visible
    [InlineData(false, false, false)] // windowed non-DS: show cursor
    [InlineData(false, true, false)]  // windowed DS/3DS: show cursor
    public void ShouldHideCursorOnlyInFullscreenWithoutStylus(bool fullscreen, bool hasStylus, bool expected)
    {
        Assert.Equal(expected, PlaySessionInit.ShouldHideCursor(fullscreen, hasStylus));
    }
}
