namespace Tallgrass.Core;

/// <summary>Task V15-9b (review L2, L3): the two checks every write to saves or to the Vault shares. One process-wide gate so
/// a Save sync, a conflict answer and a Vault move never overlap (re-entrant on one thread: a Vault transfer deposits and
/// withdraws inside itself), and a per-game check that also sees a Player started from another folder.</summary>
public static class LibraryGuard
{
    public const string BusyMessage = "Another Save sync or Vault move is still running. Try again in a moment.";

    private static readonly object Gate = new();

    /// <summary>Test hook: replaces <see cref="PlayerInstance.IsRunning"/> (per thread).</summary>
    [ThreadStatic]
    internal static Func<string, bool>? RomOpenHook;

    /// <summary>How long a caller waits for another sync or move to finish before saying "busy".</summary>
    public static readonly TimeSpan Wait = TimeSpan.FromSeconds(20);

    /// <summary>Test hook: a shorter wait (per thread).</summary>
    [ThreadStatic]
    internal static TimeSpan? WaitHook;

    /// <summary>Takes the gate, waiting up to <see cref="Wait"/> for another holder. Null when it stays busy; dispose to release (same thread).</summary>
    public static IDisposable? TryEnter() => Monitor.TryEnter(Gate, WaitHook ?? Wait) ? new Release() : null;

    /// <summary>True while any Player, from any folder, holds the game at <paramref name="romPath"/>.</summary>
    public static bool RomOpen(string romPath) => (RomOpenHook ?? PlayerInstance.IsRunning)(romPath);

    /// <summary>True while a Player holds the game of any save in the library (the saves' games sit beside them).</summary>
    public static bool AnyLibraryGameOpen(string libraryRoot)
    {
        foreach (var save in SaveSync.Files(libraryRoot))
        {
            var path = Path.Combine(libraryRoot, save.Replace('/', Path.DirectorySeparatorChar));
            var dir = Path.GetDirectoryName(path)!;
            var stem = Path.GetFileNameWithoutExtension(path);
            IEnumerable<string> siblings;
            try
            {
                siblings = Directory.EnumerateFiles(dir, stem + ".*").ToList();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                continue;
            }

            if (siblings.Any(RomOpen))
            {
                return true;
            }
        }

        return false;
    }

    private sealed class Release : IDisposable
    {
        private bool _done;

        public void Dispose()
        {
            if (!_done)
            {
                _done = true;
                Monitor.Exit(Gate);
            }
        }
    }
}
