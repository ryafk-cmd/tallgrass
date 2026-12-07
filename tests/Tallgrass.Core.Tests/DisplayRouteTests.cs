using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V200-25b S3: how the Player draws each <see cref="ScaleMode"/> (plans/V200-25.md section 7.2 S3, D7-D9).</summary>
public sealed class DisplayRouteTests
{
    [Fact]
    public void WholePixelsIsDirectToday()
    {
        foreach (var filter in Enum.GetValues<HandheldFilter>())
        {
            var plan = DisplayScaling.Place(ScaleMode.WholePixels, 240, 160, 731, 517);
            Assert.Equal(new LookRoute(LookPath.Direct, plan.Unit), DisplayScaling.Route(ScaleMode.WholePixels, filter, plan, 240, 160, failed: false));
        }
    }

    [Fact]
    public void FitIsLinear()
    {
        var plan = DisplayScaling.Place(ScaleMode.Fit, 240, 160, 731, 517);
        Assert.Equal(LookPath.DirectLinear, DisplayScaling.Route(ScaleMode.Fit, HandheldFilter.None, plan, 240, 160, false).Path);
    }

    [Fact]
    public void SharpUsesTargetAtPrescale()
    {
        foreach (var filter in Enum.GetValues<HandheldFilter>())
        {
            var plan = DisplayScaling.Place(ScaleMode.SharpBilinear, 240, 160, 731, 517);
            Assert.Equal(4, plan.Prescale);
            Assert.Equal(new LookRoute(LookPath.Target, 4), DisplayScaling.Route(ScaleMode.SharpBilinear, filter, plan, 240, 160, false));
        }
    }

    [Fact]
    public void FitWithFilterUsesTargetAtCeilScale()
    {
        // 731x517 holds 240x160 at 3.04x: the filter is drawn at 4x in the target, then smoothed down (D7).
        var plan = DisplayScaling.Place(ScaleMode.Fit, 240, 160, 731, 517);
        Assert.Equal(new LookRoute(LookPath.Target, 4), DisplayScaling.Route(ScaleMode.Fit, HandheldFilter.Lcd, plan, 240, 160, false));
        Assert.Equal(new LookRoute(LookPath.Target, 4), DisplayScaling.Route(ScaleMode.Fit, HandheldFilter.Crt, plan, 240, 160, false));
        // An exact multiple needs no rounding up.
        var exact = DisplayScaling.Place(ScaleMode.Fit, 240, 160, 720, 480);
        Assert.Equal(new LookRoute(LookPath.Target, 3), DisplayScaling.Route(ScaleMode.Fit, HandheldFilter.Lcd, exact, 240, 160, false));
    }

    [Fact]
    public void TargetCappedAt64Mb()
    {
        foreach (var mode in new[] { ScaleMode.Fit, ScaleMode.SharpBilinear })
        {
            var plan = DisplayScaling.Place(mode, 240, 160, 7680, 4320);
            var route = DisplayScaling.Route(mode, HandheldFilter.Lcd, plan, 240, 160, false);
            Assert.Equal(LookPath.Target, route.Path);
            Assert.True(route.K * 240 <= DisplayScaling.MaxTextureSide, $"{mode}: k {route.K}");
            Assert.Equal(DisplayScaling.MaxTextureSide / 240, route.K);
        }
    }

    [Fact]
    public void ShrinkIsPlainSmooth()
    {
        // A window smaller than the game: Fit and Sharp fill shrink with a plain smooth draw (k = 1), no target, no filter.
        foreach (var mode in new[] { ScaleMode.Fit, ScaleMode.SharpBilinear })
        {
            var plan = DisplayScaling.Place(mode, 240, 160, 200, 150);
            Assert.Equal(new LookRoute(LookPath.DirectLinear, 1), DisplayScaling.Route(mode, HandheldFilter.Lcd, plan, 240, 160, false));
        }
    }

    [Fact]
    public void FailedFallsBackToWholePixels()
    {
        foreach (var mode in Enum.GetValues<ScaleMode>())
        {
            var plan = DisplayScaling.Place(ScaleMode.WholePixels, 240, 160, 731, 517);
            Assert.Equal(new LookRoute(LookPath.Direct, plan.Unit), DisplayScaling.Route(mode, HandheldFilter.Lcd, plan, 240, 160, failed: true));
        }
    }

    [Fact]
    public void NoLookSystemIsWholePixels()
    {
        var all = new HandheldLookChoice(ColourCorrection.On, FrameBlending.Smart, ScaleMode.SharpBilinear);
        var prefs = new DisplayPrefs().WithLook(GameSystem.GameBoyAdvance, all);
        foreach (var system in new[] { GameSystem.NintendoDS, GameSystem.Nintendo3DS })
        {
            var mode = prefs.LookFor(system).Scale;
            Assert.Equal(ScaleMode.WholePixels, mode);
            var plan = DisplayScaling.Place(mode, 400, 240, 1280, 720);
            Assert.Equal(LookPath.Direct, DisplayScaling.Route(mode, HandheldFilter.None, plan, 400, 240, false).Path);
        }
    }
}
