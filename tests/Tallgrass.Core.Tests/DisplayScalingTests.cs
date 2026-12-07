using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V200-25 A2: where the game picture goes for each <see cref="ScaleMode"/> (plans/V200-25.md section 3).</summary>
public sealed class DisplayScalingTests
{
    private static readonly (int W, int H)[] Games = [(160, 144), (240, 160), (256, 384), (161, 145), (1, 1), (3841, 2161)];
    private static readonly (int W, int H)[] Windows = [(0, 0), (1, 1), (100, 100), (640, 480), (1280, 720), (1919, 1081), (1920, 1080), (3840, 2160), (7680, 4320)];

    [Fact]
    public void IntegerEqualsFitEverywhere()
    {
        foreach (var (gw, gh) in Games)
        {
            foreach (var (ww, wh) in Windows)
            {
                var fit = IntegerScaling.Fit(gw, gh, ww, wh);
                Assert.Equal(new ScalePlan(fit.X, fit.Y, fit.Width, fit.Height, fit.Scale, 1, false), DisplayScaling.Place(ScaleMode.WholePixels, gw, gh, ww, wh));
            }
        }

        // A window smaller than the game overflows, as today.
        Assert.Equal(new ScalePlan(-30, -22, 160, 144, 1, 1, false), DisplayScaling.Place(ScaleMode.WholePixels, 160, 144, 100, 100));
    }

    [Fact]
    public void Gb160x144()
    {
        Assert.Equal(new ScalePlan(400, 36, 1120, 1008, 7, 1, false), DisplayScaling.Place(ScaleMode.WholePixels, 160, 144, 1920, 1080));
        Assert.Equal(new ScalePlan(360, 0, 1200, 1080, 7, 1, true), DisplayScaling.Place(ScaleMode.Fit, 160, 144, 1920, 1080));
        Assert.Equal(new ScalePlan(360, 0, 1200, 1080, 7, 8, true), DisplayScaling.Place(ScaleMode.SharpBilinear, 160, 144, 1920, 1080));
    }

    [Fact]
    public void Gba240x160()
    {
        Assert.Equal(new ScalePlan(240, 60, 1440, 960, 6, 1, false), DisplayScaling.Place(ScaleMode.WholePixels, 240, 160, 1920, 1080));
        Assert.Equal(new ScalePlan(150, 0, 1620, 1080, 6, 1, true), DisplayScaling.Place(ScaleMode.Fit, 240, 160, 1920, 1080));
        Assert.Equal(new ScalePlan(150, 0, 1620, 1080, 6, 7, true), DisplayScaling.Place(ScaleMode.SharpBilinear, 240, 160, 1920, 1080));
    }

    [Fact]
    public void Ds256x384()
    {
        Assert.Equal(new ScalePlan(512, 168, 256, 384, 1, 1, false), DisplayScaling.Place(ScaleMode.WholePixels, 256, 384, 1280, 720));
        Assert.Equal(new ScalePlan(400, 0, 480, 720, 1, 2, true), DisplayScaling.Place(ScaleMode.SharpBilinear, 256, 384, 1280, 720));
    }

    [Fact]
    public void OddSizes()
    {
        Assert.Equal(new ScalePlan(0, 0, 1, 1, 1, 1, true), DisplayScaling.Place(ScaleMode.SharpBilinear, 1, 1, 1, 1));
        Assert.Equal(new ScalePlan(0, 0, 1919, 1080, 1, 1, true), DisplayScaling.Place(ScaleMode.SharpBilinear, 3841, 2161, 1920, 1080));
        var odd = DisplayScaling.Place(ScaleMode.SharpBilinear, 161, 145, 1000, 700);
        Assert.Equal(new ScalePlan(111, 0, 777, 700, 4, 5, true), odd);
    }

    [Fact]
    public void ZeroWindowNeverThrows()
    {
        foreach (var mode in Enum.GetValues<ScaleMode>())
        {
            foreach (var (ww, wh) in new[] { (0, 0), (-5, -5), (0, 500), (500, 0) })
            {
                var plan = DisplayScaling.Place(mode, 240, 160, ww, wh);
                Assert.True(plan.W >= 1 && plan.H >= 1 && plan.Unit >= 1 && plan.Prescale >= 1);
            }
        }
    }

    [Fact]
    public void FitAndSharpStayInsideWindow()
    {
        foreach (var mode in new[] { ScaleMode.Fit, ScaleMode.SharpBilinear })
        {
            foreach (var (gw, gh) in Games)
            {
                foreach (var (ww, wh) in Windows)
                {
                    var plan = DisplayScaling.Place(mode, gw, gh, ww, wh);
                    int winW = Math.Max(1, ww), winH = Math.Max(1, wh);
                    Assert.True(plan.W >= 1 && plan.H >= 1, $"{mode} {gw}x{gh} in {ww}x{wh}: {plan}");
                    Assert.True(plan.X >= 0 && plan.X + plan.W <= winW, $"{mode} {gw}x{gh} in {ww}x{wh}: {plan}");
                    Assert.True(plan.Y >= 0 && plan.Y + plan.H <= winH, $"{mode} {gw}x{gh} in {ww}x{wh}: {plan}");
                    Assert.True(plan.Linear);
                    Assert.Equal(Math.Max(1, Math.Min(plan.W / gw, plan.H / gh)), plan.Unit);
                }
            }
        }
    }

    [Fact]
    public void PrescaleCapped()
    {
        var plan = DisplayScaling.Place(ScaleMode.SharpBilinear, 160, 144, 7680, 4320);
        Assert.Equal(25, plan.Prescale);
        foreach (var (gw, gh) in Games)
        {
            foreach (var (ww, wh) in Windows)
            {
                var p = DisplayScaling.Place(ScaleMode.SharpBilinear, gw, gh, ww, wh);
                Assert.True(p.Prescale >= 1);
                Assert.True(p.Prescale == 1 || (long)p.Prescale * Math.Max(gw, gh) <= DisplayScaling.MaxTextureSide, $"{gw}x{gh} in {ww}x{wh}: {p}");
                Assert.Equal(1, DisplayScaling.Place(ScaleMode.Fit, gw, gh, ww, wh).Prescale);
            }
        }
    }

    [Fact]
    public void AspectWithinOnePixel()
    {
        foreach (var (gw, gh) in Games)
        {
            foreach (var (ww, wh) in Windows.Where(w => w.W >= gw && w.H >= gh))
            {
                var plan = DisplayScaling.Place(ScaleMode.Fit, gw, gh, ww, wh);
                Assert.True(plan.W == Math.Max(1, ww) || plan.H == Math.Max(1, wh), $"{gw}x{gh} in {ww}x{wh}: {plan}");
                // Floor rounding of one side: the cross products differ by less than one game pixel's worth.
                Assert.True(Math.Abs(((long)plan.W * gh) - ((long)plan.H * gw)) < Math.Max(gw, gh), $"{gw}x{gh} in {ww}x{wh}: {plan}");
            }
        }
    }
}
