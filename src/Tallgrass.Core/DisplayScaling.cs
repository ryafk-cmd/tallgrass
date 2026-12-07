namespace Tallgrass.Core;

/// <summary>Task V200-25: where the game picture goes in the window. <see cref="X"/>, <see cref="Y"/>, <see cref="W"/>, <see cref="H"/>
/// are the destination rectangle in window pixels; <see cref="Unit"/> is the whole-number scale the LCD/CRT overlays draw at;
/// <see cref="Prescale"/> is the whole-number size the picture is first drawn at (nearest) before it is smoothed down to the
/// rectangle (Sharp fill only, else 1); <see cref="Linear"/> is true when the last step smooths.</summary>
public readonly record struct ScalePlan(int X, int Y, int W, int H, int Unit, int Prescale, bool Linear);

/// <summary>Task V200-25b: the Player's three ways to draw the picture. <see cref="Direct"/>: the game texture straight to the
/// rectangle (today's draw); <see cref="DirectLinear"/>: the same, smoothed; <see cref="Target"/>: nearest into a render target at
/// whole scale K, then smoothed to the rectangle.</summary>
public enum LookPath
{
    Direct,
    DirectLinear,
    Target,
}

/// <summary>Task V200-25b: a <see cref="LookPath"/> and its whole scale K (Direct: the plan's unit; DirectLinear: 1; Target: the
/// target's scale, which the LCD/CRT overlays draw at).</summary>
public readonly record struct LookRoute(LookPath Path, int K);

/// <summary>Task V200-25: the maths of the three <see cref="ScaleMode"/>s; the Player places and routes every Game Boy / Color /
/// Advance frame with it since V200-25b (plans/V200-25.md).</summary>
public static class DisplayScaling
{
    /// <summary>The largest side of the Sharp fill texture (4096 x 4096 RGBA = 64 MB).</summary>
    public const int MaxTextureSide = 4096;

    /// <summary>WholePixels is <see cref="IntegerScaling.Fit"/> exactly (a window smaller than the game overflows with a negative X/Y,
    /// as today). Fit and SharpBilinear: the largest centred rectangle of the game's shape (floor rounding) inside the window, a
    /// window under 1 pixel read as 1.</summary>
    public static ScalePlan Place(ScaleMode mode, int gameW, int gameH, int winW, int winH)
    {
        if (mode == ScaleMode.WholePixels)
        {
            var fit = IntegerScaling.Fit(gameW, gameH, winW, winH);
            return new ScalePlan(fit.X, fit.Y, fit.Width, fit.Height, fit.Scale, 1, false);
        }

        if (gameW <= 0 || gameH <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(gameW), "game dimensions must be positive");
        }

        long ww = Math.Max(1, winW), wh = Math.Max(1, winH);
        long w, h;
        if (ww * gameH <= wh * gameW)
        {
            w = ww;
            h = ww * gameH / gameW;
        }
        else
        {
            h = wh;
            w = wh * gameW / gameH;
        }

        w = Math.Max(1, w);
        h = Math.Max(1, h);
        var unit = (int)Math.Max(1, Math.Min(w / gameW, h / gameH));
        var prescale = 1;
        if (mode == ScaleMode.SharpBilinear)
        {
            var up = Math.Min(CeilDiv(ww, gameW), CeilDiv(wh, gameH));
            var cap = MaxTextureSide / Math.Max(gameW, gameH);
            prescale = (int)Math.Max(1, Math.Min(up, cap));
        }

        return new ScalePlan((int)((ww - w) / 2), (int)((wh - h) / 2), (int)w, (int)h, unit, prescale, true);
    }

    /// <summary>Task V200-25b: how the Player draws a <paramref name="plan"/> (plans/V200-25.md D7-D9). WholePixels, or a failed look,
    /// is <see cref="LookPath.Direct"/> (today's draw, K = the plan's unit). Fit without a filter is <see cref="LookPath.DirectLinear"/>.
    /// Sharp fill, and Fit with the LCD or CRT filter, draw nearest into a target at whole scale K (Sharp: the prescale; Fit: the
    /// rectangle's scale rounded up), capped at <see cref="MaxTextureSide"/>, then smooth it to the rectangle; at K 1 (a window
    /// smaller than the game) a target adds nothing, so it is a plain smooth draw.</summary>
    public static LookRoute Route(ScaleMode mode, HandheldFilter filter, ScalePlan plan, int gameW, int gameH, bool failed)
    {
        if (failed || mode == ScaleMode.WholePixels)
        {
            return new LookRoute(LookPath.Direct, plan.Unit);
        }

        if (gameW <= 0 || gameH <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(gameW), "game dimensions must be positive");
        }

        int k;
        if (mode == ScaleMode.SharpBilinear)
        {
            k = plan.Prescale;
        }
        else if (filter != HandheldFilter.None)
        {
            var up = Math.Min(CeilDiv(plan.W, gameW), CeilDiv(plan.H, gameH));
            k = (int)Math.Max(1, Math.Min(up, MaxTextureSide / Math.Max(gameW, gameH)));
        }
        else
        {
            k = 1;
        }

        return k <= 1 ? new LookRoute(LookPath.DirectLinear, 1) : new LookRoute(LookPath.Target, k);
    }

    private static long CeilDiv(long a, long b) => (a + b - 1) / b;
}
