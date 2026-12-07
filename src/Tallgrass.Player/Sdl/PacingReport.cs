using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using Tallgrass.Core;

namespace Tallgrass.Player.Sdl;

/// <summary>Task V200-20: <c>--pacing-bench</c> for this run: measure <paramref name="Seconds"/> after discarding
/// <paramref name="WarmupSeconds"/> of the game loop.</summary>
internal sealed record PacingBench(double Seconds, double WarmupSeconds);

/// <summary>Task V200-20: <c>--pacing-bench &lt;rom&gt; [--seconds 300] [--out dir] [--warmup 20]</c>.</summary>
internal sealed record PacingBenchArgs(string RomPath, double Seconds, double WarmupSeconds, string? OutDir)
{
    public const string Flag = "--pacing-bench";
    public const string Usage = "usage: --pacing-bench <rom> [--seconds 300] [--out dir] [--warmup 20]";

    /// <summary>Parses the arguments; throws <see cref="ArgumentException"/> (message starts with the usage) when they are wrong.</summary>
    public static PacingBenchArgs Parse(string[] args)
    {
        if (args.Length < 2 || args[0] != Flag || args[1].StartsWith("--", StringComparison.Ordinal))
        {
            throw new ArgumentException(Usage);
        }

        double Number(string name, double fallback, double min)
        {
            var i = Array.IndexOf(args, name);
            if (i < 0)
            {
                return fallback;
            }

            if (i + 1 >= args.Length || !double.TryParse(args[i + 1], NumberStyles.Float, CultureInfo.InvariantCulture, out var value)
                || !double.IsFinite(value) || value < min)
            {
                throw new ArgumentException($"{Usage} ({name} needs a number of at least {min.ToString(CultureInfo.InvariantCulture)})");
            }

            return value;
        }

        var outIndex = Array.IndexOf(args, "--out");
        if (outIndex >= 0 && outIndex + 1 >= args.Length)
        {
            throw new ArgumentException($"{Usage} (--out needs a folder)");
        }

        return new PacingBenchArgs(
            args[1],
            Number("--seconds", 300, 1),
            Number("--warmup", 20, 0),
            outIndex >= 0 ? args[outIndex + 1] : null);
    }
}

/// <summary>Task V200-20: how long the window was visible, focused, or occluded/minimised, weighted by time. Each
/// interval between two notes is charged to the flags seen at its start.</summary>
internal sealed class WindowShare
{
    private double lastMs = -1;
    private ulong lastFlags;

    public double TotalMs { get; private set; }

    public double VisibleMs { get; private set; }

    public double FocusedMs { get; private set; }

    public double OccludedMs { get; private set; }

    public void Note(ulong flags, double nowMs)
    {
        if (lastMs >= 0 && nowMs > lastMs)
        {
            var dt = nowMs - lastMs;
            TotalMs += dt;
            var hiddenOrMinimised = (lastFlags & (Sdl3.WindowHidden | Sdl3.WindowMinimized)) != 0;
            var occluded = (lastFlags & Sdl3.WindowOccluded) != 0;
            if (!hiddenOrMinimised && !occluded)
            {
                VisibleMs += dt;
            }

            if ((lastFlags & Sdl3.WindowInputFocus) != 0)
            {
                FocusedMs += dt;
            }

            if (occluded || (lastFlags & Sdl3.WindowMinimized) != 0)
            {
                OccludedMs += dt;
            }
        }

        lastMs = nowMs;
        lastFlags = flags;
    }

    public static double Share(double part, double total) => total > 0 ? part / total : 0;
}

/// <summary>Task V200-20: everything pacing-bench.txt says.</summary>
internal sealed record PacingBenchResult(
    string Game,
    double CoreFps,
    double? PanelHz,
    double WarmupSeconds,
    double RequestedSeconds,
    double MeasuredSeconds,
    WindowShare Window,
    long Presents,
    PresentGapStats Stats,
    uint? IdleAtStartSeconds,
    uint? IdleAtEndSeconds,
    string Qos = "off",
    string Audio = PacingReport.AudioNotRecorded);

/// <summary>Task V200-20: the fixed-format pacing lines the Player writes. The play-report.txt line sits beside the older
/// "frame pacing (normal speed)" line, which stays as it was (PerformanceAdvisor and check scripts read that one).</summary>
internal static partial class PacingReport
{
    /// <summary>Starts every <see cref="Line"/>; scripts find the line by it.</summary>
    public const string LinePrefix = "present gaps (normal speed): ";

    /// <summary>The benchmark's result file name, written in the --out folder.</summary>
    public const string BenchFileName = "pacing-bench.txt";

    /// <summary>One line, invariant culture, e.g. "present gaps (normal speed): 17940 gaps, p50 16.7 ms, p95 17.4 ms,
    /// p99 19.2 ms, worst 41.0 ms, gaps > 25 ms: 3; dropped 0.12% (22 of 17951 frames)".</summary>
    public static string Line(PresentGapStats stats) => string.Create(CultureInfo.InvariantCulture,
        $"{LinePrefix}{stats.Count} gaps, p50 {stats.P50:F1} ms, p95 {stats.P95:F1} ms, p99 {stats.P99:F1} ms, worst {stats.WorstMs:F1} ms, gaps > 25 ms: {stats.GapsOver25Ms}; dropped {stats.DroppedPercent:F2}% ({stats.DroppedFrames} of {stats.Frames} frames)");

    /// <summary>pacing-bench.txt: one "name: value" line per field, invariant culture.</summary>
    public static string BenchFile(PacingBenchResult r)
    {
        var s = r.Stats;
        var w = r.Window;
        var c = CultureInfo.InvariantCulture;
        var text = new StringBuilder();
        void Add(FormattableString line) => text.Append(line.ToString(c)).Append('\n');
        string Idle(uint? seconds) => seconds is { } v ? v.ToString(c) + " s" : "unknown";
        Add($"pacing bench (V200-20)");
        Add($"game: {r.Game}");
        Add($"core fps: {r.CoreFps:F4}");
        Add($"panel refresh: {(r.PanelHz is { } hz ? hz.ToString("F3", c) + " Hz" : "unknown")}");
        Add($"warm-up discarded: {r.WarmupSeconds:F0} s");
        Add($"measured: {r.MeasuredSeconds:F1} s of {r.RequestedSeconds:F0} s requested");
        Add($"window visible: {100 * WindowShare.Share(w.VisibleMs, w.TotalMs):F1}% (not hidden, minimised or occluded)");
        Add($"window focused: {100 * WindowShare.Share(w.FocusedMs, w.TotalMs):F1}%");
        Add($"window occluded or minimised: {100 * WindowShare.Share(w.OccludedMs, w.TotalMs):F1}%");
        Add($"frames: {s.Frames}");
        Add($"presents: {r.Presents}");
        Add($"gaps measured: {s.Count}");
        Add($"p50: {s.P50:F2} ms");
        Add($"p95: {s.P95:F2} ms");
        Add($"p99: {s.P99:F2} ms");
        Add($"worst gap: {s.WorstMs:F2} ms");
        Add($"gaps over 25 ms: {s.GapsOver25Ms}");
        Add($"dropped frames: {s.DroppedPercent:F2}% ({s.DroppedFrames} of {s.Frames} frames)");
        Add($"dropped definition: when the frame pacer finds k > 1 frames due at once, the k - 1 run back to back without a picture count as dropped; % of frames run at normal speed after warm-up");
        Add($"percentile method: nearest rank over normal-speed, unpaused present gaps after warm-up");
        Add($"idle at start: {Idle(r.IdleAtStartSeconds)} since the last keyboard or mouse input");
        Add($"idle at end: {Idle(r.IdleAtEndSeconds)} since the last keyboard or mouse input");
        Add($"qos: {r.Qos}"); // V200-21: "off", or which of the QoS calls succeeded
        Add($"audio (measured part): {r.Audio}");
        return text.ToString();
    }

    /// <summary>Task V200-21: the audio field when the measured part never started (no counters taken).</summary>
    public const string AudioNotRecorded = "not recorded";

    /// <summary>Task V200-21: the audio field when the session had no audio device (played silent).</summary>
    public const string NoAudio = "none (no audio device; played silent)";

    /// <summary>Task V200-21: audio ring counters between the end of the warm-up and the end of the measured time.</summary>
    public static string AudioLine(AudioCounts? measured) => measured is { } a
        ? string.Create(CultureInfo.InvariantCulture, $"underrun {a.UnderrunEvents} events ({a.UnderrunFrames} frames), overrun {a.OverrunFrames} frames")
        : AudioNotRecorded;

    /// <summary>Seconds since the last keyboard or mouse input anywhere on this PC (GetLastInputInfo); null off Windows or on failure.</summary>
    public static uint? SecondsSinceLastInput()
    {
        if (!OperatingSystem.IsWindows())
        {
            return null;
        }

        var info = new LastInputInfo { Size = (uint)Marshal.SizeOf<LastInputInfo>() };
        return GetLastInputInfo(ref info) ? unchecked((uint)Environment.TickCount - info.Time) / 1000 : null;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct LastInputInfo
    {
        public uint Size;
        public uint Time;
    }

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetLastInputInfo(ref LastInputInfo info);
}
