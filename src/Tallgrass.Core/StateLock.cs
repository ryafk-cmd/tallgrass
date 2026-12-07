using System.Security.Cryptography;
using System.Text;

namespace Tallgrass.Core;

/// <summary>Task V200-3: one lock for "read the file, change it, write it back", shared by the App and the Player (two processes).
/// Without it two writers each read the old file and the second write drops the first one's change. The lock is a named OS mutex
/// keyed by the file's full path, so it works across processes and threads, needs no file beside the player's data, and is released
/// by the OS if the holder is killed. The same thread may take it again (nested stores). Never hold it across a window or a prompt.</summary>
public static class StateLock
{
    /// <summary>How long a writer waits for another writer before giving up with a plain sentence (a normal hold is a few milliseconds).</summary>
    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(15);

    public static T Run<T>(string path, Func<T> action)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(action);
        using var mutex = new Mutex(false, NameFor(path));
        var held = false;
        try
        {
            try
            {
                held = mutex.WaitOne(Timeout);
            }
            catch (AbandonedMutexException)
            {
                held = true; // the last holder was killed mid-write; the file itself is whole (AtomicFile), so carry on
            }

            if (!held)
            {
                throw new IOException($"{System.IO.Path.GetFileName(path)} is being changed by another Tallgrass window and did not become free in {Timeout.TotalSeconds:0} seconds, so nothing was saved. Try again.");
            }

            return action();
        }
        finally
        {
            if (held)
            {
                mutex.ReleaseMutex();
            }
        }
    }

    public static void Run(string path, Action action) => Run(path, () =>
    {
        action();
        return 0;
    });

    internal static string NameFor(string path)
    {
        var full = System.IO.Path.GetFullPath(path).ToUpperInvariant();
        return "Local\\Tallgrass-" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(full)))[..32];
    }
}
