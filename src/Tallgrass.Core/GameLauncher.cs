using System.Security.Cryptography;
using System.Text;

namespace Tallgrass.Core;

public enum LaunchOutcome
{
    Started,

    /// <summary>This game already has a player window (ours, or another Tallgrass copy's).</summary>
    AlreadyRunning,

    /// <summary>A second activation right after the first (Enter key-repeat, double-click). Ignored silently.</summary>
    TooSoon,

    /// <summary>The player could not be started.</summary>
    Failed,
}

public sealed record LaunchResult(LaunchOutcome Outcome, string? Error = null);

/// <summary>Guards launching games (task V1-10, review S2): one player per game, key-repeat and double-click ignored, and
/// a failed start reported instead of thrown. The actual process start is injected: <c>start</c> launches the player and
/// returns a poll that says whether it is still running.</summary>
public sealed class GameLauncher(
    Func<LibraryEntry, Func<bool>> start,
    Func<LibraryEntry, bool>? runningElsewhere = null,
    Func<DateTimeOffset>? now = null,
    TimeSpan? debounce = null)
{
    private static readonly TimeSpan DefaultDebounce = TimeSpan.FromSeconds(1.5);

    private readonly Func<DateTimeOffset> _now = now ?? (() => DateTimeOffset.UtcNow);
    private readonly TimeSpan _debounce = debounce ?? DefaultDebounce;
    private readonly Dictionary<string, Func<bool>> _running = [];
    private DateTimeOffset _lastAttempt = DateTimeOffset.MinValue;

    /// <summary>Task V17-4c4: starts a game from one of its save-state slots (the game page's slot buttons); without it, <c>start</c> is used.</summary>
    public Func<LibraryEntry, int, Func<bool>>? StartFromSlot { get; init; }

    /// <summary>Task V133-4: starts a game with extra Player arguments (record or replay input); without it, <c>start</c> is used.</summary>
    public Func<LibraryEntry, IReadOnlyList<string>, Func<bool>>? StartWithArgs { get; init; }

    /// <summary>V115-12b (D-40): true while this game has a player window, ours or another Tallgrass copy's; the game page says "Playing now".</summary>
    public bool IsRunning(LibraryEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        return (_running.TryGetValue(entry.LibraryFileName, out var poll) && poll()) || runningElsewhere?.Invoke(entry) == true;
    }

    public LaunchResult Launch(LibraryEntry entry, int? slot = null, IReadOnlyList<string>? extraArgs = null)
    {
        ArgumentNullException.ThrowIfNull(entry);

        var time = _now();
        if (time - _lastAttempt < _debounce)
        {
            return new LaunchResult(LaunchOutcome.TooSoon);
        }

        _lastAttempt = time;

        if (_running.TryGetValue(entry.LibraryFileName, out var stillRunning))
        {
            if (stillRunning())
            {
                return new LaunchResult(LaunchOutcome.AlreadyRunning);
            }

            _running.Remove(entry.LibraryFileName);
        }

        if (runningElsewhere?.Invoke(entry) == true)
        {
            return new LaunchResult(LaunchOutcome.AlreadyRunning);
        }

        try
        {
            _running[entry.LibraryFileName] = extraArgs is { Count: > 0 } && StartWithArgs is not null ? StartWithArgs(entry, extraArgs)
                : slot is { } s && StartFromSlot is not null ? StartFromSlot(entry, s) : start(entry);
            return new LaunchResult(LaunchOutcome.Started);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return new LaunchResult(LaunchOutcome.Failed, ex.Message);
        }
    }
}

/// <summary>Cross-process "one player per game" marker (task V1-10): the Player holds a named mutex for the ROM it
/// plays; the App (or a second Player) can see it without any process bookkeeping.</summary>
public static class PlayerInstance
{
    public static string MutexName(string romPath)
    {
        var full = Path.GetFullPath(romPath).ToUpperInvariant();
        return "Local\\Tallgrass.Play." + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(full)))[..24];
    }

    /// <summary>Claims the game for this process. Null when another player already has it. Dispose to release.</summary>
    public static IDisposable? TryClaim(string romPath)
    {
        var mutex = new Mutex(false, MutexName(romPath), out var createdNew);
        if (!createdNew)
        {
            mutex.Dispose();
            return null;
        }

        return mutex;
    }

    /// <summary>True when some player process currently holds <paramref name="romPath"/>.</summary>
    public static bool IsRunning(string romPath)
    {
        if (!OperatingSystem.IsWindows())
        {
            return false;
        }

        try
        {
            using var _ = Mutex.OpenExisting(MutexName(romPath));
            return true;
        }
        catch (WaitHandleCannotBeOpenedException)
        {
            return false;
        }
        catch (UnauthorizedAccessException)
        {
            return true;
        }
    }
}
