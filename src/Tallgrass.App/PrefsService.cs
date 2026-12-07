using Tallgrass.Core;

namespace Tallgrass.App;

/// <summary>V200-13 step 1.2: the window's one way to read and change app-prefs.json. <see cref="Current"/> is cached and checked
/// against the file's write time and size on every read, so a write by the Player, a second window or a test is seen; every change
/// goes through <see cref="Update"/> (one locked read-change-write, <see cref="AppPrefsStore.Update"/>) and raises <see cref="Changed"/>
/// once. A file written within <see cref="RacyWindow"/> of the read is not cached ("racily clean", as git's index does): a second
/// write inside one file-time tick with the same size could otherwise keep the same key.</summary>
internal sealed class PrefsService(AppPrefsStore store)
{
    /// <summary>A file this new is read again on the next call, not served from the cache.</summary>
    internal static readonly TimeSpan RacyWindow = TimeSpan.FromSeconds(2);

    private readonly object _gate = new();
    private (DateTime WriteUtc, long Length, AppPrefs Prefs)? _cache;

    /// <summary>The store underneath, for the named steps with their own logic (switch-diet upgrade, Choose, Reset to classic, ...).</summary>
    public AppPrefsStore Store { get; } = store;

    /// <summary>Disk reads made by <see cref="Current"/> (tests).</summary>
    internal int DiskReads { get; private set; }

    /// <summary>Raised once after each change made through this service, with the prefs as written.</summary>
    public event Action<AppPrefs>? Changed;

    /// <summary>The prefs as the player sees them (<see cref="AppPrefsStore.Read"/>), from the cache while the file is unchanged.</summary>
    public AppPrefs Current
    {
        get
        {
            lock (_gate)
            {
                var (writeUtc, length) = Stamp();
                if (_cache is { } hit && hit.WriteUtc == writeUtc && hit.Length == length)
                {
                    return hit.Prefs;
                }

                var prefs = Store.Read();
                DiskReads++;
                // Stamp again: the file may have been replaced while it was read. Cache only an old, unchanged file.
                var after = Stamp();
                _cache = after == (writeUtc, length) && DateTime.UtcNow - writeUtc >= RacyWindow ? (writeUtc, length, prefs) : null;
                return prefs;
            }
        }
    }

    /// <summary>One change: read, change and write under the file lock; raises <see cref="Changed"/> once.</summary>
    public AppPrefs Update(Func<AppPrefs, AppPrefs> change) => Apply(s => s.Update(change));

    /// <summary>A named store step that writes (Choose, MarkSeen, ...): drops the cache and raises <see cref="Changed"/> once.</summary>
    public AppPrefs Apply(Func<AppPrefsStore, AppPrefs> step)
    {
        ArgumentNullException.ThrowIfNull(step);
        AppPrefs prefs;
        lock (_gate)
        {
            prefs = step(Store);
            _cache = null;
        }

        Changed?.Invoke(prefs);
        return prefs;
    }

    private (DateTime WriteUtc, long Length) Stamp()
    {
        var file = new FileInfo(Store.Path);
        return file.Exists ? (file.LastWriteTimeUtc, file.Length) : (DateTime.MinValue, -1);
    }
}
