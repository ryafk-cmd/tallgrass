using System.Globalization;

namespace Tallgrass.Core;

/// <summary>One game's soak pass (task V114-9): process memory after the core was unloaded and a full GC, and the mean frame time.</summary>
public readonly record struct SoakSample(string Key, int Pass, double MemMb, double AvgFrameMs);

/// <summary>Plain pass/fail rules of the overnight soak and the startup check (task V114-9). The Player measures; this decides.</summary>
public static class StabilityJudge
{
    public const double MaxSlowdown = 2.0;

    /// <summary>Memory the soak may gain per pass (one pass loads and unloads every game once, four games). Measured 4 Oct 2026 (V114-9): about
    /// 0.11 MB per core load and unload, so 0.5 MB per pass of four, the same at 120, 1800 and 3600 frames per cycle with flat managed memory: it is
    /// per load, not per frame. The Player loads one core per session; the soak loads thousands. 2 MB is four times the measurement, so an
    /// overnight cycle does not fail on it, while a per-frame leak of 1 KB a frame (3.6 MB a pass at 3600 frames) still does.</summary>
    public const double PerPassAllowanceMb = 2.0;

    /// <summary>Pass 1 is warm-up (JIT, caches, the core's first allocations): with 3 or more passes memory is compared from pass 2
    /// to the last, with 2 from pass 1; the limit is <paramref name="maxGrowthMb"/> plus <see cref="PerPassAllowanceMb"/> per pass; frame time always from pass 1 to the last. A game with one pass cannot be judged and gets an
    /// INFO line, never a pass claim. <paramref name="failed"/> counts the FAIL lines.</summary>
    public static List<string> Judge(IReadOnlyList<SoakSample> samples, double maxGrowthMb, ref int failed)
    {
        var lines = new List<string>();
        foreach (var group in samples.GroupBy(s => s.Key))
        {
            var byPass = group.OrderBy(s => s.Pass).ToList();
            var last = byPass[^1];
            if (byPass.Count < 2)
            {
                lines.Add(Text($"INFO {group.Key}: only {byPass.Count} pass, growth and slowdown not judged ({last.MemMb:0} MB, {last.AvgFrameMs:0.00} ms/frame)"));
                continue;
            }

            var first = byPass[0];
            var memRef = byPass.Count > 2 ? byPass[1] : first;
            var growth = last.MemMb - memRef.MemMb;
            var passes = last.Pass - memRef.Pass;
            var limit = maxGrowthMb + (PerPassAllowanceMb * passes);
            var slow = first.AvgFrameMs > 0 ? last.AvgFrameMs / first.AvgFrameMs : 1;
            var problems = new List<string>();
            if (growth > limit)
            {
                problems.Add(Text($"memory grew {growth:0} MB over {passes} pass(es) (limit {limit:0})"));
            }

            if (slow > MaxSlowdown)
            {
                problems.Add(Text($"frame time {first.AvgFrameMs:0.00} -> {last.AvgFrameMs:0.00} ms ({slow:0.0}x, limit {MaxSlowdown:0.0}x)"));
            }

            if (problems.Count == 0)
            {
                lines.Add(Text($"PASS {group.Key}: {byPass.Count} passes, memory {memRef.MemMb:0} -> {last.MemMb:0} MB ({growth:+0;-0;0}, {(passes > 0 ? growth / passes : 0):0.00} MB/pass), frame {first.AvgFrameMs:0.00} -> {last.AvgFrameMs:0.00} ms"));
            }
            else
            {
                lines.Add($"FAIL {group.Key}: {string.Join("; ", problems)}");
                failed++;
            }
        }

        return lines;
    }

    /// <summary>Generous on purpose: timings on a shared laptop swing, so a game fails only at 3x the baseline load time (and 1.5 s
    /// more) or 1.5x the baseline memory (and 50 MB more). A real regression is a multiple, not a few percent. Null = fine.</summary>
    public static string? CompareStartup(double loadMs, double memMb, double baseLoadMs, double baseMemMb)
    {
        if (loadMs > Math.Max(baseLoadMs * 3, baseLoadMs + 1500))
        {
            return Text($"load took {loadMs:0} ms, baseline {baseLoadMs:0} ms");
        }

        if (memMb > Math.Max(baseMemMb * 1.5, baseMemMb + 50))
        {
            return Text($"memory +{memMb:0} MB, baseline +{baseMemMb:0} MB");
        }

        return null;
    }

    private static string Text(FormattableString s) => s.ToString(CultureInfo.InvariantCulture);
}
