using System.Diagnostics;
using System.Globalization;
using System.Text.RegularExpressions;

namespace Tallgrass.Core;

/// <summary>What one run of the Player on the scratch copy gave back: its exit code, the text of its play-report.txt (null when none
/// was written), whether it had to be stopped for taking too long, and its first line of error output.</summary>
public sealed record BootRunResult(int ExitCode, string? ReportText, bool TimedOut, string? ErrorLine = null);

/// <summary>What the boot check asks the runner to start: the Player, its arguments and the folder it writes its report into.</summary>
public sealed record BootRequest(string PlayerPath, IReadOnlyList<string> Arguments, string OutDir, TimeSpan Limit, CancellationToken Cancel = default);

/// <summary>Task V126-1: boots a scratch copy of a game in the real Player for about a minute and reports whether the picture was
/// moving. The ROM is copied (a zip is unpacked) into a fresh temp folder and only that copy is ever played, so the original game,
/// its save, its states and its clock file are never touched; the temp folder is removed afterwards. Advice only. The process start
/// is injected so tests run without a Player.</summary>
public static partial class HackBootCheck
{
    public static readonly TimeSpan DefaultDuration = TimeSpan.FromSeconds(60);

    /// <summary>Frames per second the Player's script counts in (the GB, GBC and GBA cores all run at about 60).</summary>
    private const int FramesPerSecond = 60;

    /// <summary>The script text for a run of <paramref name="duration"/>: a frame fingerprint at the half-way point and at the end.</summary>
    public static string ScriptFor(TimeSpan duration)
    {
        var half = Math.Max(60, (int)(duration.TotalSeconds * FramesPerSecond / 2));
        return string.Create(CultureInfo.InvariantCulture, $"wait:{half},snap:boot1,wait:{half},snap:boot2,");
    }

    public static IReadOnlyList<HealthFinding> Run(
        string romPath,
        string playerPath,
        TimeSpan? duration = null,
        Func<BootRequest, BootRunResult>? runner = null,
        string? scratchRoot = null,
        CancellationToken cancel = default)
    {
        ArgumentNullException.ThrowIfNull(romPath);
        playerPath = Path.GetFullPath(playerPath);
        var length = duration ?? DefaultDuration;
        var rom = RomInfo.ReadRom(romPath);
        if (rom is null)
        {
            return [new("Boot", HealthLevel.Problem, "There is no game file to start.")];
        }

        if (!File.Exists(playerPath))
        {
            return [new("Boot", HealthLevel.Note, "The game player was not found, so the start-up test was skipped.")];
        }

        var scratch = Path.Combine(scratchRoot ?? TempScratch.Shared("hack-health"), Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(scratch);
            var copy = Path.Combine(scratch, Path.GetFileName(rom.Value.Name));
            File.WriteAllBytes(copy, rom.Value.Bytes);
            var outDir = Path.Combine(scratch, "out");
            Directory.CreateDirectory(outDir);
            var script = Path.Combine(scratch, "boot-script.txt");
            File.WriteAllText(script, ScriptFor(length));

            var seconds = ((int)length.TotalSeconds + 5).ToString(CultureInfo.InvariantCulture);
            var request = new BootRequest(playerPath, ["--play", copy, "--out", outDir, "--script", script, "--seconds", seconds], outDir, length + TimeSpan.FromSeconds(45), cancel);
            BootRunResult result;
            try
            {
                result = (runner ?? Start)(request);
            }
            catch (Exception ex) when (ex is IOException or InvalidOperationException or global::System.ComponentModel.Win32Exception)
            {
                return [new("Boot", HealthLevel.Note, $"The start-up test could not run ({ex.Message}).")];
            }

            return [Judge(result, (int)length.TotalSeconds)];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return [new("Boot", HealthLevel.Note, $"The start-up test could not set up its scratch copy ({ex.Message}).")];
        }
        finally
        {
            try
            {
                Directory.Delete(scratch, recursive: true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // a leftover temp folder is harmless
            }
        }
    }

    /// <summary>Turns the Player's result into one finding. Two different frame fingerprints mean the picture moved. Identical ones
    /// are only a note: some hacks wait on the title screen for a button (Pokémon Odyssey, RH-2), so a still picture is not proof of a freeze.</summary>
    public static HealthFinding Judge(BootRunResult result, int seconds)
    {
        ArgumentNullException.ThrowIfNull(result);
        if (result.TimedOut)
        {
            return new("Boot", HealthLevel.Problem, $"The game did not finish its {seconds}-second test; it may have frozen the player.");
        }

        if (result.ExitCode != 0)
        {
            var why = string.IsNullOrWhiteSpace(result.ErrorLine) ? "" : " " + result.ErrorLine.Trim();
            return new("Boot", HealthLevel.Problem, $"The player could not run this game.{why}");
        }

        var hashes = result.ReportText is null ? [] : FrameHash().Matches(result.ReportText).Select(m => m.Groups[1].Value).ToList();
        if (hashes.Count < 2)
        {
            return new("Boot", HealthLevel.Warning, $"The game ran for {seconds} seconds but the player gave no picture check, so nothing is proven.");
        }

        return hashes[0] != hashes[1]
            ? new("Boot", HealthLevel.Ok, $"Started and ran for {seconds} seconds with the picture changing. Your game file and saves were not touched.")
            : new("Boot", HealthLevel.Note, $"Started and ran for {seconds} seconds, but the picture was the same at both checks. Some hacks wait on a title screen for a button, so this may be fine. Your game file and saves were not touched.");
    }

    private static BootRunResult Start(BootRequest request)
    {
        var info = new ProcessStartInfo(request.PlayerPath) { UseShellExecute = false, RedirectStandardError = true, RedirectStandardOutput = true, CreateNoWindow = true };
        foreach (var a in request.Arguments)
        {
            info.ArgumentList.Add(a);
        }

        using var process = Process.Start(info) ?? throw new InvalidOperationException("the player did not start");
        var stderr = process.StandardError.ReadToEndAsync();
        _ = process.StandardOutput.ReadToEndAsync();
        void Kill()
        {
            try
            {
                process.Kill(entireProcessTree: true);
            }
            catch (Exception ex) when (ex is InvalidOperationException or global::System.ComponentModel.Win32Exception)
            {
                // it ended on its own just now
            }
        }

        using var stop = CancellationTokenSource.CreateLinkedTokenSource(request.Cancel);
        stop.CancelAfter(request.Limit);
        using var killOnCancel = request.Cancel.Register(Kill); // runs inside Cancel(), so the Player is gone before the App exits
        var finished = true;
        try
        {
            process.WaitForExitAsync(stop.Token).GetAwaiter().GetResult();
        }
        catch (OperationCanceledException)
        {
            finished = false;
        }

        if (!finished)
        {
            Kill();
            process.WaitForExit(TimeSpan.FromSeconds(5)); // let go of the scratch copy before it is deleted
            return request.Cancel.IsCancellationRequested ? new BootRunResult(-1, null, false, "The test was stopped.") : new BootRunResult(-1, null, true);
        }

        process.WaitForExit();
        var first = stderr.Wait(TimeSpan.FromSeconds(2)) ? stderr.Result.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).FirstOrDefault() : null;
        var report = Path.Combine(request.OutDir, "play-report.txt");
        return new BootRunResult(process.ExitCode, File.Exists(report) ? File.ReadAllText(report) : null, false, first);
    }

    [GeneratedRegex(@"core frame hash (\w+)")]
    private static partial Regex FrameHash();
}
