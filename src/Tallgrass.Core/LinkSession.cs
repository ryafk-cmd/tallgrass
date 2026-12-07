using System.Diagnostics;
using PKHeX.Core;

namespace Tallgrass.Core;

/// <summary>A running link player, as <see cref="LinkSession"/> sees it (the real one wraps a Process; tests use a fake).</summary>
public interface ILinkProcess : IDisposable
{
    bool HasExited { get; }

    int ExitCode { get; }

    bool WaitForExit(TimeSpan timeout);

    /// <summary>Asks the player to close normally (its window's close button): it flushes both saves and exits 0. False when
    /// the request could not be delivered (the player has no window yet): the caller kills it instead of waiting out the grace.</summary>
    bool RequestClose();

    void Kill();
}

/// <summary>One game of a link session: the library ROM file, its system and (V118-3, 0 = unknown) its generation.</summary>
public sealed record LinkGame(string RomPath, GameSystem System, int Generation = 0)
{
    public string SavePath => LibrarySavePaths.BatterySavePath(RomPath);
}

public enum LinkOutcome
{
    /// <summary>The session never started; <see cref="LinkSessionResult.Message"/> says why.</summary>
    Refused,

    /// <summary>Both games ran and the player closed normally.</summary>
    Finished,

    /// <summary>The player stopped on an error or was killed; both saves were checked (and restored if unreadable).</summary>
    Crashed,
}

/// <summary>What happened to one game's save in a session: its pre-session backup in save history (null when the game
/// had no save yet) and whether the backup had to be put back.</summary>
public sealed record LinkSaveReport(string RomPath, string? BackupFileName, bool Restored, string Note);

public sealed record LinkSessionResult(LinkOutcome Outcome, string Message, IReadOnlyList<LinkSaveReport> Saves);

/// <summary>Task V16-2: runs two of the player's games over Tallgrass's link cable. Refuses a pair that cannot link, the
/// same game twice, or a game that is already open; backs up both saves into their save history first (the save-safety
/// path every other save writer uses); starts the link player; and when it ends, says how. If the player crashed or was
/// killed, each save is checked and, if it no longer reads as a save while its backup does, the backup is put back
/// (SaveHistory.Restore keeps the unreadable file in history too). The link player itself writes each save only through
/// AtomicFile, so a crash leaves the last complete save, never a half-written one.</summary>
public sealed class LinkSession
{
    private readonly LinkGame _a;
    private readonly LinkGame _b;
    private readonly Func<LinkGame, LinkGame, LinkPlan, ILinkProcess> _start;
    private readonly Func<string, bool> _isRunning;
    private readonly Func<string, bool> _saveReadable;
    private readonly List<(LinkGame Game, SaveVersion? Backup)> _backups = [];
    private ILinkProcess? _process;
    private LinkSessionResult? _result;

    public LinkSession(
        LinkGame a,
        LinkGame b,
        Func<LinkGame, LinkGame, LinkPlan, ILinkProcess> start,
        Func<string, bool>? isRunning = null,
        Func<string, bool>? saveReadable = null)
    {
        ArgumentNullException.ThrowIfNull(a);
        ArgumentNullException.ThrowIfNull(b);
        ArgumentNullException.ThrowIfNull(start);
        _a = a;
        _b = b;
        _start = start;
        _isRunning = isRunning ?? PlayerInstance.IsRunning;
        _saveReadable = saveReadable ?? (path => IsReadableSave(path));
        Plan = LinkRoute.For(a, b);
    }

    public LinkPlan Plan { get; }

    /// <summary>True between a successful <see cref="Start"/> and the end of the session.</summary>
    public bool IsRunning => _process is { HasExited: false } && _result is null;

    /// <summary>Checks the pair, backs up both saves and starts the link player. Returns null when it started, or the
    /// refusal result (nothing was written).</summary>
    public LinkSessionResult? Start()
    {
        if (_process is not null || _result is not null)
        {
            throw new InvalidOperationException("a link session runs once");
        }

        if (Refusal() is { } why)
        {
            return _result = new LinkSessionResult(LinkOutcome.Refused, why, []);
        }

        foreach (var game in new[] { _a, _b })
        {
            try
            {
                _backups.Add((game, new SaveHistory(LibrarySavePaths.HistoryFolder(game.RomPath)).SnapshotSaveEnd(game.SavePath)));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return _result = new LinkSessionResult(LinkOutcome.Refused, $"{Path.GetFileNameWithoutExtension(game.RomPath)}'s save could not be backed up ({ex.Message}), so the link did not start.", []);
            }
        }

        try
        {
            _process = _start(_a, _b, Plan);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return _result = new LinkSessionResult(LinkOutcome.Refused, "The link player could not start: " + ex.Message, Reports(restore: false));
        }

        return null;
    }

    /// <summary>Waits for the player to end on its own (the player closes its window). Null on timeout.</summary>
    public LinkSessionResult? WaitForEnd(TimeSpan timeout)
    {
        if (_result is not null)
        {
            return _result;
        }

        var process = _process ?? throw new InvalidOperationException("the session was not started");
        return process.WaitForExit(timeout) ? Finish(process.ExitCode, killed: false) : null;
    }

    /// <summary>Ends the session: asks the player to close (it flushes both saves), and kills it after
    /// <paramref name="grace"/> if it has not.</summary>
    public LinkSessionResult Stop(TimeSpan grace)
    {
        if (_result is not null)
        {
            return _result;
        }

        var process = _process ?? throw new InvalidOperationException("the session was not started");
        if (!process.HasExited)
        {
            if (!process.RequestClose() || !process.WaitForExit(grace))
            {
                process.Kill();
                process.WaitForExit(TimeSpan.FromSeconds(10));
                return Finish(-1, killed: true);
            }
        }

        return Finish(process.ExitCode, killed: false);
    }

    /// <summary>Kills the player without asking (what a crash or a power cut looks like to the saves); the saves are then
    /// checked as after any crash. Used by the crash check.</summary>
    public LinkSessionResult Abort()
    {
        if (_result is not null)
        {
            return _result;
        }

        var process = _process ?? throw new InvalidOperationException("the session was not started");
        process.Kill();
        process.WaitForExit(TimeSpan.FromSeconds(10));
        return Finish(-1, killed: true);
    }

    private string? Refusal()
    {
        if (Plan.Refusal is { } why)
        {
            return why;
        }

        if (string.Equals(Path.GetFullPath(_a.RomPath), Path.GetFullPath(_b.RomPath), StringComparison.OrdinalIgnoreCase))
        {
            return "Pick two different games: one save can't be on both ends of the cable.";
        }

        if (LinkRoom.SharesSave(_a.RomPath, _b.RomPath))
        {
            return "These two entries share one save file, so the cable would have one save on both ends. Pick two different games.";
        }

        foreach (var game in new[] { _a, _b })
        {
            if (!File.Exists(game.RomPath))
            {
                return $"{Path.GetFileName(game.RomPath)} is not in the library any more.";
            }

            if (_isRunning(game.RomPath))
            {
                return $"{Path.GetFileNameWithoutExtension(game.RomPath)} is open in a game window. Close it first, so its save isn't written from two places.";
            }

            // A save the game itself would call corrupted is never put on a cable: the session would only bury it (V16-6 L10).
            if (File.Exists(game.SavePath) && !_saveReadable(game.SavePath))
            {
                return $"{Path.GetFileNameWithoutExtension(game.RomPath)}'s save does not read as a valid save (open the game and save again, or restore it from save history), so the link did not start.";
            }
        }

        return null;
    }

    private LinkSessionResult Finish(int exitCode, bool killed)
    {
        _process?.Dispose();
        var ok = !killed && exitCode == 0;
        var saves = Reports(restore: true); // checked after a normal end too: a save that fails its checksum is put back (the bad file stays in history)
        var restored = saves.Any(s => s.Restored);
        var unverified = saves.Any(s => !s.Restored && s.Note.StartsWith("checked (", StringComparison.Ordinal));
        var message = ok
            ? restored ? "The link session ended normally, but a save did not pass its checksum, so it was put back from its backup. The session's version is kept in save history."
              : unverified ? "The link session ended normally. A save could not be verified and no good backup exists to put back; check it in the game."
              : "The link session ended normally; both games saved."
            : (killed ? "The link player was stopped before it could close." : $"The link player stopped unexpectedly (exit code {exitCode}).")
              + (restored ? " A save that failed its checksum was put back from its backup; the version from the session is kept in save history."
                 : unverified ? " A save could not be verified and no good backup exists to put back; check it in the game."
                 : " Both saves are recognised with valid checksums (that is the check; the games can still show a half-finished trade, so look at both Pokémon lists).");
        return _result = new LinkSessionResult(ok ? LinkOutcome.Finished : LinkOutcome.Crashed, message, saves);
    }

    private List<LinkSaveReport> Reports(bool restore)
    {
        var reports = new List<LinkSaveReport>();
        foreach (var (game, backup) in _backups)
        {
            if (!restore)
            {
                reports.Add(new LinkSaveReport(game.RomPath, backup?.FileName, false, backup is null ? "no save before the session" : "backed up"));
                continue;
            }

            var history = new SaveHistory(LibrarySavePaths.HistoryFolder(game.RomPath));
            var backupPath = backup is null ? null : Path.Combine(history.HistoryFolder, backup.FileName);
            if (backup is null || _saveReadable(game.SavePath) || !_saveReadable(backupPath!))
            {
                reports.Add(new LinkSaveReport(game.RomPath, backup?.FileName, false, _saveReadable(game.SavePath) ? "intact" : "checked (no readable backup to put back)"));
                continue;
            }

            try
            {
                history.Restore(game.SavePath, backup);
                reports.Add(new LinkSaveReport(game.RomPath, backup.FileName, true, "unreadable after the crash; backup put back"));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                reports.Add(new LinkSaveReport(game.RomPath, backup.FileName, false, $"unreadable, and the backup could not be put back ({ex.Message}); restore {backup.FileName} from save history"));
            }
        }

        return reports;
    }

    /// <summary>The default save check: PKHeX recognises the file as a save AND its checksums are valid (a game reports a bad checksum
    /// as "file corrupted"; PKHeX alone also accepts those, V16-6 M3).</summary>
    public static bool IsReadableSave(string path) =>
        IsReadableSave(path, bytes => SaveUtil.TryGetSaveFile(bytes, out var found) ? found : null);

    /// <summary>The same check with the save loader supplied (tests build saves PKHeX's detection does not recognise).</summary>
    public static bool IsReadableSave(string path, Func<byte[], SaveFile?> load)
    {
        try
        {
            return File.Exists(path) && load(File.ReadAllBytes(path)) is { ChecksumsValid: true };
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or IndexOutOfRangeException or InvalidOperationException or NullReferenceException)
        {
            return false;
        }
    }

    /// <summary>The link player's command line for a pair (the Player's --link-play verb). The App adds "--show-errors";
    /// checks leave it out so a failure can never wait on a message box.</summary>
    public static IReadOnlyList<string> PlayerArguments(LinkGame a, LinkGame b) => ["--link-play", a.RomPath, b.RomPath];

    /// <summary>In an extra argument for a DS pair, this token becomes "a" or "b", so checks can give each window its own
    /// --script and --out.</summary>
    public const string SideToken = "{side}";

    /// <summary>Task V118-3: one window of a DS pair: a normal --play of that game with its side's local wireless options
    /// (<see cref="LinkRoute.DsSideOptions"/>), then the extra arguments with <see cref="SideToken"/> filled in.
    /// V200-27 (B8): each window names its DS core; with <paramref name="relayPipe"/> (melonDS DS, <see cref="LinkRoute.DsLinkOnNewCore"/>)
    /// it plays with --ds-link a|b on that pipe and the relay side options, else (the fallback) on the legacy core's slot.</summary>
    public static IReadOnlyList<string> DsPlayerArguments(LinkGame game, int side, IEnumerable<string>? extraArgs = null, string? relayPipe = null)
    {
        ArgumentNullException.ThrowIfNull(game);
        var args = new List<string> { "--play", game.RomPath, "--ds-core", relayPipe is null ? "legacy" : "melondsds" };
        foreach (var (key, value) in relayPipe is null ? LinkRoute.DsSideOptions(side) : LinkRoute.DsRelaySideOptions(side))
        {
            args.Add("--core-option");
            args.Add($"{key}={value}");
        }

        var tag = side == 0 ? "a" : "b";
        if (relayPipe is not null)
        {
            args.AddRange(["--ds-link", tag, "--ds-link-pipe", relayPipe]);
        }

        args.AddRange((extraArgs ?? []).Select(x => x.Replace(SideToken, tag, StringComparison.Ordinal)));
        return args;
    }

    /// <summary>Side B of a DS pair starts this long after side A: melonDS seeds its random numbers with time(NULL), and two
    /// windows started in the same second never saw each other in the Union Room (V118-3 runs 1-2; V118-2's 2 s gap did).</summary>
    public static readonly TimeSpan DsSecondWindowDelay = TimeSpan.FromSeconds(2.5);

    /// <summary>Starts the real link player: one --link-play process for a Game Boy or GBA pair; for a DS pair (V118-3) two game
    /// windows, one per game, seen by the session as one <see cref="DsPairProcess"/>.</summary>
    public static ILinkProcess StartPlayer(string playerPath, LinkGame a, LinkGame b, IEnumerable<string>? extraArgs = null)
    {
        if (LinkRoute.For(a, b).Kind != LinkKind.DsLocalWireless)
        {
            return Launch(playerPath, PlayerArguments(a, b).Concat(extraArgs ?? []));
        }

        var extra = extraArgs?.ToArray() ?? [];
        var pipe = LinkRoute.DsLinkUsesRelay() ?DsLinkRelay.PipeName(TempScratch.Instance(), Guid.NewGuid()) : null;
        var first = Launch(playerPath, DsPlayerArguments(a, 0, extra, pipe));
        try
        {
            Thread.Sleep(DsSecondWindowDelay);
            return new DsPairProcess(first, Launch(playerPath, DsPlayerArguments(b, 1, extra, pipe)));
        }
        catch (Exception)
        {
            first.Kill();
            first.Dispose();
            throw;
        }
    }

    private static ProcessLink Launch(string playerPath, IEnumerable<string> args)
    {
        var psi = new ProcessStartInfo(playerPath) { UseShellExecute = false };
        foreach (var arg in args)
        {
            psi.ArgumentList.Add(arg);
        }

        return new ProcessLink(Process.Start(psi) ?? throw new InvalidOperationException("the link player did not start"));
    }

    private sealed class ProcessLink(Process process) : ILinkProcess
    {
        public bool HasExited => process.HasExited;

        public int ExitCode => process.ExitCode;

        public bool WaitForExit(TimeSpan timeout) => process.WaitForExit(timeout);

        /// <summary>CloseMainWindow does nothing before the player has made its window (V16-6 L7), so the request is retried for
        /// about 2 s; a player that still has no window is told apart from a slow one and the caller kills it.</summary>
        public bool RequestClose()
        {
            var deadline = DateTime.UtcNow + WindowWait;
            while (true)
            {
                if (process.HasExited)
                {
                    return true;
                }

                process.Refresh();
                if (process.MainWindowHandle != 0 && process.CloseMainWindow())
                {
                    return true;
                }

                if (DateTime.UtcNow >= deadline)
                {
                    return false;
                }

                Thread.Sleep(100);
            }
        }

        private static readonly TimeSpan WindowWait = TimeSpan.FromSeconds(2);

        public void Kill()
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }
        }

        public void Dispose() => process.Dispose();
    }
}
