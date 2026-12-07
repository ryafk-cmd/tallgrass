using System.Globalization;

namespace Tallgrass.Core;

/// <summary>Task V125-6: what the dropped-frame log says about one play session. Parsed from the lines
/// <see cref="DroppedFrameLog"/> writes ("2026-10-11T03:00:00.0000000+00:00 frame 1200: dropped 3"); lines that do not
/// parse are skipped, so a half-written last line never hides the rest.</summary>
public sealed record DropStats(int Events, long DroppedFrames, long FirstFrame, long LastFrame, long LongestBurst)
{
    public static DropStats None { get; } = new(0, 0, 0, 0, 0);

    public static DropStats Parse(IEnumerable<string> lines)
    {
        int events = 0;
        long dropped = 0, first = long.MaxValue, last = 0, burst = 0;
        foreach (var line in lines)
        {
            var f = line.IndexOf(" frame ", StringComparison.Ordinal);
            var d = line.IndexOf(": dropped ", StringComparison.Ordinal);
            if (f < 0 || d <= f
                || !long.TryParse(line.AsSpan(f + 7, d - f - 7), NumberStyles.None, CultureInfo.InvariantCulture, out var frame)
                || !long.TryParse(line.AsSpan(d + 10).Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var count))
            {
                continue;
            }

            events++;
            dropped += count;
            first = Math.Min(first, frame);
            last = Math.Max(last, frame);
            burst = Math.Max(burst, count);
        }

        return events == 0 ? None : new DropStats(events, dropped, first, last, burst);
    }

    public static DropStats ParseFile(string path) => File.Exists(path) ? Parse(File.ReadLines(path)) : None;
}

/// <summary>Task V125-6: the few facts about this PC the advice cares about, read from the plain text
/// <c>HardwareInfo.Describe</c> writes ("Logical CPUs: 8", "RAM: 15.8 GB"). Unknown values stay zero and never count as weak.</summary>
public sealed record MachineProfile(int LogicalCpus, double RamGb, string Gpu)
{
    public static MachineProfile Unknown { get; } = new(0, 0, "");

    /// <summary>A PC where 3D games are likely to struggle: 4 or fewer logical CPUs, or under 8 GB of memory.</summary>
    public bool IsWeak => (LogicalCpus is > 0 and <= 4) || (RamGb is > 0 and < 8);

    public static MachineProfile Parse(string describe)
    {
        int cpus = 0;
        double ram = 0;
        string gpu = "";
        foreach (var raw in describe.Split('\n'))
        {
            var line = raw.Trim();
            if (line.StartsWith("Logical CPUs:", StringComparison.Ordinal))
            {
                _ = int.TryParse(line.AsSpan(13).Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out cpus);
            }
            else if (line.StartsWith("RAM:", StringComparison.Ordinal))
            {
                var text = line[4..].Replace("GB", "", StringComparison.Ordinal).Trim();
                _ = double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out ram);
            }
            else if (gpu.Length == 0 && line.StartsWith("GPU:", StringComparison.Ordinal))
            {
                gpu = line[4..].Trim();
            }
        }

        return new MachineProfile(cpus, ram, gpu);
    }
}

public enum PerformanceFix
{
    /// <summary>Nothing to change: no drops worth acting on.</summary>
    None,

    /// <summary>Draw the 3D screens at a lower resolution (3DS only).</summary>
    LowerResolution,

    /// <summary>Let the Player skip drawing a frame to keep the game at full speed.</summary>
    TurnOnFrameSkip,

    /// <summary>Both fixes are already in use and the game still drops frames: this PC is the limit.</summary>
    NoFurtherFix,
}

/// <summary>The one suggestion. <see cref="NewResolutionFactor"/> is set only for <see cref="PerformanceFix.LowerResolution"/>.
/// Nothing here changes a setting: the Game page card applies it only when the player says so.</summary>
public sealed record PerformanceAdvice(PerformanceFix Fix, string Summary, int? NewResolutionFactor = null);

/// <summary>What the game is set to now, so the advice never suggests what is already done.</summary>
public sealed record PerformanceSettings(int ResolutionFactor = 1, bool FrameSkip = false);

/// <summary>Task V125-6: turns a dropped-frame log and the machine's facts into at most one plain-words fix. Pure rules, no
/// window and no file access except the optional <see cref="DropStats.ParseFile"/>. A few early drops are normal (the 3DS
/// core compiles shaders the first time a scene is drawn, see AzaharCoreOptions) and never produce advice.</summary>
public static class PerformanceAdvisor
{
    /// <summary>Below this share of dropped frames a game plays fine.</summary>
    public const double IgnorableRate = 0.01;

    /// <summary>At or above this share (or 3 % on a weak PC) the fix is the biggest step, not one step.</summary>
    public const double SevereRate = 0.10;

    public const double SevereRateWeakPc = 0.03;

    /// <summary>Drops that all land in the first 10 seconds at 60 frames a second are shader warm-up, not a slow PC.</summary>
    public const long WarmUpFrames = 600;

    /// <summary>The lowest session the advice trusts: under 10 seconds of play says nothing.</summary>
    public const long MinFramesRun = 600;

    public static PerformanceAdvice Advise(GameSystem system, DropStats drops, long framesRun, MachineProfile machine, PerformanceSettings current)
    {
        if (framesRun < MinFramesRun || drops.DroppedFrames == 0)
        {
            return Ok("Too little play to judge yet, or no dropped frames.");
        }

        var rate = (double)drops.DroppedFrames / framesRun;
        if (rate < IgnorableRate || drops.LastFrame < WarmUpFrames)
        {
            return Ok("Frames dropped only a little or only at the start; the game runs fine.");
        }

        var severe = rate >= SevereRate || (machine.IsWeak && rate >= SevereRateWeakPc);
        var percent = (rate * 100).ToString("0.#", CultureInfo.InvariantCulture);

        if (system == GameSystem.Nintendo3DS && current.ResolutionFactor > 1)
        {
            var to = severe ? 1 : current.ResolutionFactor - 1;
            return new PerformanceAdvice(
                PerformanceFix.LowerResolution,
                $"{percent}% of frames were dropped. Draw the 3D screens at {to}x instead of {current.ResolutionFactor}x.",
                to);
        }

        if (!current.FrameSkip)
        {
            return new PerformanceAdvice(
                PerformanceFix.TurnOnFrameSkip,
                $"{percent}% of frames were dropped. Turn on frame skip so the game keeps its speed.");
        }

        return new PerformanceAdvice(
            PerformanceFix.NoFurtherFix,
            $"{percent}% of frames were dropped even with frame skip on. This PC is the limit for this game; closing other apps may help.");
    }

    private static PerformanceAdvice Ok(string summary) => new(PerformanceFix.None, summary);
}

/// <summary>Task V125-7: the last play session as the Player left it in its log folder: the game file's name and frame count
/// from play-report.txt, and the drops from dropped-frames.log. The Player overwrites both at every start, so this is the
/// newest session of any game; the Game page card uses it only when <see cref="GameFile"/> is its own game.</summary>
public sealed record LastSession(string GameFile, long FramesRun, DropStats Drops, DateTime WrittenUtc)
{
    public const string ReportFileName = "play-report.txt";
    public const string DropLogFileName = "dropped-frames.log";

    /// <summary>Null when there is no readable report, or it has no "game:" or "ran N frames" line.</summary>
    public static LastSession? Read(string logFolder)
    {
        var report = Path.Combine(logFolder, ReportFileName);
        try
        {
            if (!File.Exists(report))
            {
                return null;
            }

            string? game = null;
            long frames = -1;
            foreach (var line in File.ReadLines(report))
            {
                if (game is null && line.StartsWith("game: ", StringComparison.Ordinal))
                {
                    game = line[6..].Trim();
                }
                else if (frames < 0 && line.StartsWith("ran ", StringComparison.Ordinal))
                {
                    var end = line.IndexOf(" frames", 4, StringComparison.Ordinal);
                    if (end > 4 && long.TryParse(line.AsSpan(4, end - 4), NumberStyles.None, CultureInfo.InvariantCulture, out var n))
                    {
                        frames = n;
                    }
                }
            }

            return game is null || frames < 0
                ? null
                : new LastSession(game, frames, DropStats.ParseFile(Path.Combine(logFolder, DropLogFileName)), File.GetLastWriteTimeUtc(report));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
