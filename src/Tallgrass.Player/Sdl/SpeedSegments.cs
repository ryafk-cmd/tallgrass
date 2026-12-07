using System.Diagnostics;
using System.Globalization;
using Tallgrass.Core;

namespace Tallgrass.Player.Sdl;

/// <summary>
/// Measures how fast the game really ran at each speed (task V1-13): one line per stretch of play at a constant
/// speed (1x, 2x, 4x, unlimited), with frames, seconds and the ratio to the target. The pause menu (multiplier 0)
/// is not a segment. The play report carries the lines, so a scripted run can prove 2x and 4x hold their pacing.
/// Also tracks a 0.5 s rolling-window <see cref="CurrentMultiplier"/> for the HUD fast-forward readout (works in
/// 2x, 4x, and MAX/Unlimited where FramePacer is null).
/// </summary>
internal sealed class SpeedSegments
{
    private const double MinSeconds = 0.3;
    private const double WindowSeconds = 0.5;
    private const double MinWindowSpan = 0.1;

    private readonly double baseFps;
    private readonly Func<double> nowSeconds;
    private readonly List<string> lines = [];
    private readonly Queue<double> window = new(64);
    private double current = -1;
    private double startedAt;
    private double lastSampleAt;
    private long frames;

    public SpeedSegments(double baseFps, Stopwatch clock)
        : this(baseFps, () => clock.Elapsed.TotalSeconds)
    {
    }

    internal SpeedSegments(double baseFps, Func<double> nowSeconds)
    {
        this.baseFps = baseFps;
        this.nowSeconds = nowSeconds;
    }

    public IReadOnlyList<string> Lines => lines;

    /// <summary>Measured real speed multiplier over the last 0.5 s rolling window, or null when paused or warming up.</summary>
    public double? CurrentMultiplier
    {
        get
        {
            if (current <= 0 || baseFps <= 0 || window.Count < 2)
            {
                return null;
            }

            var span = lastSampleAt - window.Peek();
            if (span < MinWindowSpan)
            {
                return null;
            }

            var measuredFps = (window.Count - 1) / span;
            return measuredFps / baseFps;
        }
    }

    /// <summary>Formats the fast-forward HUD indicator, e.g. <c>&gt;&gt; 2x (1.9x)</c> or <c>&gt;&gt; MAX (3.4x)</c>.</summary>
    public static string FormatHudLabel(PlaySpeed speed, double? measuredMultiplier)
    {
        var target = speed.IsUnlimited ? "MAX" : PlaySpeed.Label(speed.Setting);
        return measuredMultiplier is { } measured && measured > 0
            ? string.Create(CultureInfo.InvariantCulture, $">> {target} ({measured:0.0}x)")
            : ">> " + target;
    }

    /// <summary>Call every loop pass with the speed now in force (1, 2, 4, infinity, or 0 while paused; -1 closes the last one).</summary>
    public void Set(double multiplier)
    {
        if (multiplier == current)
        {
            return;
        }

        Close();
        current = multiplier;
        startedAt = nowSeconds();
        frames = 0;
        window.Clear();
    }

    /// <summary>One emulated frame ran at the current speed.</summary>
    public void Frame()
    {
        frames++;
        if (current > 0)
        {
            var now = nowSeconds();
            lastSampleAt = now;
            window.Enqueue(now);
            var cutoff = now - WindowSeconds;
            while (window.Count > 1 && window.Peek() < cutoff)
            {
                window.Dequeue();
            }
        }
    }

    private void Close()
    {
        var seconds = nowSeconds() - startedAt;
        if (current <= 0 || seconds < MinSeconds)
        {
            return;
        }

        var fps = frames / seconds;
        var name = double.IsInfinity(current) ? "unlimited" : $"{current:0}x";
        var ratio = double.IsInfinity(current)
            ? ""
            : string.Create(CultureInfo.InvariantCulture, $" ratio={fps / (baseFps * current):F3}");
        lines.Add(string.Create(CultureInfo.InvariantCulture, $"speed segment: {name} frames={frames} seconds={seconds:F2} fps={fps:F1}{ratio}"));
    }
}
