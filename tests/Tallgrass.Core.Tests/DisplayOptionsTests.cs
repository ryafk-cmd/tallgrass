using Tallgrass.Core;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V19-5: the screen filter and smoothing choices, their geometry and their storage.</summary>
public class DisplayOptionsTests
{
    [Fact]
    public void DefaultsAreTheClassicLookEverywhere()
    {
        var display = new AppPrefs().Display;
        foreach (var system in new[] { GameSystem.GameBoy, GameSystem.GameBoyColor, GameSystem.GameBoyAdvance })
        {
            Assert.Equal(HandheldFilter.None, display.FilterFor(system));
        }

        Assert.Equal(ScreenSmoothing.Sharp, display.SmoothingFor(GameSystem.NintendoDS));
        Assert.Equal(ScreenSmoothing.Sharp, display.SmoothingFor(GameSystem.Nintendo3DS));
    }

    [Fact]
    public void NoOverlayForNoneOrBelowTwoTimes()
    {
        Assert.Empty(DisplayFilter.Overlay(HandheldFilter.None, 160, 144, 4, 0, 0));
        Assert.Empty(DisplayFilter.Overlay(HandheldFilter.Crt, 160, 144, 1, 0, 0));
        Assert.Empty(DisplayFilter.Overlay(HandheldFilter.Lcd, 160, 144, 1, 0, 0));
        Assert.Empty(DisplayFilter.Overlay(HandheldFilter.Crt, 0, 144, 3, 0, 0));
    }

    [Fact]
    public void CrtIsOneBarUnderEveryRowOfGamePixels()
    {
        var rects = DisplayFilter.Overlay(HandheldFilter.Crt, 160, 144, 3, 10, 20);
        Assert.Equal(144, rects.Count);
        Assert.Equal(new OverlayRect(10, 22, 480, 1, DisplayFilter.CrtAlpha), rects[0]);
        Assert.Equal(20 + (143 * 3) + 2, rects[^1].Y);
        Assert.All(rects, r => Assert.True(r.Y >= 20 && r.Y + r.H <= 20 + (144 * 3)));
    }

    [Fact]
    public void LcdIsAGridOfColumnsAndRows()
    {
        var rects = DisplayFilter.Overlay(HandheldFilter.Lcd, 160, 144, 4, 0, 0);
        Assert.Equal(160 + 144, rects.Count);
        Assert.Equal(new OverlayRect(3, 0, 1, 576, DisplayFilter.LcdAlpha), rects[0]);
        Assert.Equal(new OverlayRect(0, 3, 640, 1, DisplayFilter.LcdAlpha), rects[160]);
    }

    [Fact]
    public void PrefsRoundTripAndSurviveChooseAndReset()
    {
        var dir = Directory.CreateTempSubdirectory("tallgrass-display-").FullName;
        var store = new AppPrefsStore(dir);
        store.Update(p => p with { Display = p.Display.WithFilter(GameSystem.GameBoyAdvance, HandheldFilter.Crt) });
        store.Update(p => p with { Display = p.Display.WithFilter(GameSystem.GameBoy, HandheldFilter.Lcd) });
        store.Update(p => p with { Display = p.Display.WithSmoothing(GameSystem.NintendoDS, ScreenSmoothing.Smooth) });
        Assert.Equal(ThreeDsQuality.Balanced, store.Read().Display.Quality3ds);
        Assert.DoesNotContain("Quality3ds", File.ReadAllText(store.Path), StringComparison.Ordinal);
        store.Update(p => p with { Display = p.Display.WithQuality3ds(ThreeDsQuality.Quality) });

        var read = new AppPrefsStore(dir).Read().Display;
        Assert.Equal(ThreeDsQuality.Quality, read.Quality3ds);
        Assert.Equal(HandheldFilter.Crt, read.FilterFor(GameSystem.GameBoyAdvance));
        Assert.Equal(HandheldFilter.Lcd, read.FilterFor(GameSystem.GameBoy));
        Assert.Equal(HandheldFilter.None, read.FilterFor(GameSystem.GameBoyColor));
        Assert.Equal(ScreenSmoothing.Smooth, read.SmoothingFor(GameSystem.NintendoDS));
        Assert.Equal(ScreenSmoothing.Sharp, read.SmoothingFor(GameSystem.Nintendo3DS));

        store.Choose(PlayStyle.Helper, "1.9.0");
        Assert.Equal(read, store.Read().Display);
        store.ResetToClassic();
        Assert.Equal(read, store.Read().Display);
    }

    [Fact]
    public void FilterAndSmoothingIgnoreOtherSystems()
    {
        var display = new DisplayPrefs();
        Assert.Equal(display, display.WithFilter(GameSystem.NintendoDS, HandheldFilter.Crt));
        Assert.Equal(display, display.WithSmoothing(GameSystem.GameBoy, ScreenSmoothing.Smooth));
        Assert.Equal(HandheldFilter.None, display.FilterFor(GameSystem.Nintendo3DS));
    }
}
