namespace Tallgrass.Core;

/// <summary>Task OPS-3: decides whether a running Tallgrass.Player blocks an update. Only a Player that runs from inside
/// the install folder counts: another copy (the Hack Studio's studio/player, a dev build) cannot be damaged by
/// the swap, so it must not hold the update back.</summary>
public static class PlayerProcessCheck
{
    /// <summary>True when any of <paramref name="playerExePaths"/> is inside <paramref name="installDir"/>. A null or
    /// unreadable path counts as inside: if we cannot tell whose game it is, the safe answer is "later".</summary>
    public static bool AnyInsideInstall(IEnumerable<string?> playerExePaths, string installDir)
    {
        var root = Normalise(installDir);
        foreach (var path in playerExePaths)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                return true;
            }

            string full;
            try
            {
                full = Path.GetFullPath(path);
            }
            catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
            {
                return true;
            }

            if (full.StartsWith(root, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Task V15-6: true while a Tallgrass.Player from this install is alive (a game is open, so its save must not be
    /// edited by the Vault or an update). Same rule as <see cref="AnyInsideInstall"/>: other folders' Players are ignored.</summary>
    public static bool AnyPlayerRunningFromInstall()
    {
        var players = System.Diagnostics.Process.GetProcessesByName("Tallgrass.Player")
            .Where(p => !IsBackground(p.Id)).ToList();
        try
        {
            var paths = players.Select(p =>
            {
                try
                {
                    return p.MainModule?.FileName;
                }
                catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or NotSupportedException)
                {
                    return null; // exited meanwhile or access denied: unknown counts as "inside"
                }
            }).ToList();
            return AnyInsideInstall(paths, AppContext.BaseDirectory);
        }
        finally
        {
            foreach (var p in players)
            {
                p.Dispose();
            }
        }
    }

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<int, byte> BackgroundPids = new();

    /// <summary>Review M1 (V17-7): a Player the App itself started for a title picture (`--title-shot`) is not "a game is open";
    /// it never touches a save, so it must not block sync, the Vault, Pokewalker or an update. The runner registers its PID here.</summary>
    public static void MarkBackground(int pid) => BackgroundPids[pid] = 0;

    public static void UnmarkBackground(int pid) => BackgroundPids.TryRemove(pid, out _);

    public static bool IsBackground(int pid) => BackgroundPids.ContainsKey(pid);

    /// <summary>Same as <see cref="AnyInsideInstall(IEnumerable{string?}, string)"/> but skips the PIDs marked as background Players.</summary>
    public static bool AnyForegroundInsideInstall(IEnumerable<(int Pid, string? Path)> players, string installDir) =>
        AnyInsideInstall(players.Where(p => !IsBackground(p.Pid)).Select(p => p.Path), installDir);

    private static string Normalise(string dir) =>
        Path.GetFullPath(dir).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
}
