namespace Tallgrass.Core;

/// <summary>V200-18 A2 (look rule 11): the one place a pixel-art picture's size is chosen. The scale is a whole number of device
/// pixels per game pixel (so edges stay crisp at 125 % and 150 %), never below 1. The size wanted (in layout units, epx) is rounded
/// to the nearest multiple, or down when the picture must not outgrow its slot; then raised to the least multiple that reaches
/// <c>minEpx</c> (a party card's 96 px floor); then capped by the width the layout offers (<c>roomEpx</c>).</summary>
public static class PixelScale
{
    private const double Slack = 1e-9; // 2.9999999997 is 3, not 2

    public static int Multiple(int sourcePixels, double wantEpx, double renderScale, bool roundDown,
        double minEpx = 0, double roomEpx = double.PositiveInfinity)
    {
        if (sourcePixels <= 0)
        {
            return 1;
        }

        var scale = renderScale > 0 ? renderScale : 1.0;
        var raw = wantEpx * scale / sourcePixels;
        var k = (int)(roundDown ? Math.Floor(raw + Slack) : Math.Round(raw, MidpointRounding.AwayFromZero));
        if (minEpx > 0)
        {
            k = Math.Max(k, (int)Math.Ceiling(minEpx * scale / sourcePixels - Slack));
        }

        if (!double.IsPositiveInfinity(roomEpx))
        {
            k = Math.Min(k, (int)Math.Floor(roomEpx * scale / sourcePixels + Slack));
        }

        return Math.Max(1, k);
    }

    /// <summary>The picture's side in epx at <paramref name="multiple"/> device pixels per game pixel.</summary>
    public static double Side(int sourcePixels, int multiple, double renderScale) =>
        sourcePixels * multiple / (renderScale > 0 ? renderScale : 1.0);
}
