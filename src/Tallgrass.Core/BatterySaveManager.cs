namespace Tallgrass.Core;

/// <summary>
/// Persists a game's battery save (SRAM) to its file in the library save folder (task 1.4): loads it back
/// into the core when a game starts, then flushes to disk on exit (FlushNow / Dispose) and whenever the
/// in-memory save RAM has been different from what's on disk for at least FlushInterval (default 2s, task V1-11: a hard crash loses at most a couple of seconds of in-game saving;
/// call Tick periodically, e.g. once a second, from the player loop). The write itself goes through a
/// temp file + rename so a flush can never leave a half-written .sav on disk.
///
/// RTC (the Gen 2/3 real-time clock) is a follow-up, not built here: pinning down how the pinned mGBA/GBA
/// core build actually exposes RTC state needs a real core and a real GBC/GBA dump, neither of which
/// exists in the cloud sandbox — the task's own goal explicitly allows doing the save part first and
/// leaving RTC as its last step when no dump is available yet.
/// </summary>
public sealed class BatterySaveManager : IDisposable
{
    public static readonly TimeSpan DefaultFlushInterval = TimeSpan.FromSeconds(2);

    private readonly ISaveRamCore _core;
    private readonly string _savePath;
    private readonly TimeSpan _flushInterval;
    private readonly Func<DateTimeOffset> _now;
    private readonly bool _quietFlush;
    private bool _waitingForStart;
    private byte[]? _lastFlushed;
    private byte[]? _lastSeen;
    private DateTimeOffset? _dirtySince;

    /// <param name="quietFlush">V200-27 (melonDS DS only): the wait restarts whenever the buffer changed since the last Tick, so a
    /// flush lands after FlushInterval of quiet (the legacy core's own 2 s rule), never in the middle of a multi-write save.</param>
    /// <param name="waitForStart">V200-27 (melonDS DS only): Tick and FlushNow do nothing until <see cref="StartFrom"/> sets the
    /// baseline, so a session that stops before the save was put in the core can never write a .sav.</param>
    public BatterySaveManager(ISaveRamCore core, string savePath, TimeSpan? flushInterval = null, Func<DateTimeOffset>? clock = null, bool quietFlush = false, bool waitForStart = false)
    {
        _core = core;
        _savePath = savePath;
        _flushInterval = flushInterval ?? DefaultFlushInterval;
        _now = clock ?? (() => DateTimeOffset.UtcNow);
        _quietFlush = quietFlush;
        _waitingForStart = waitForStart;
    }

    /// <summary>V200-27: the bytes the core's save RAM holds at the start (DsSaveRam's prepared buffer, a 0xFF-filled one when there
    /// is no save) count as already on disk, so only a real game write is ever flushed.</summary>
    public void StartFrom(byte[] baseline)
    {
        _lastFlushed = baseline;
        _lastSeen = baseline;
        _dirtySince = null;
        _waitingForStart = false;
    }

    /// <summary>V200-27: the last write error a TryTick or TryFlushNow caught (null after a good write).</summary>
    public string? LastError { get; private set; }

    /// <summary>V200-27: Tick that never throws on a disk error (<see cref="LastError"/> says why); the buffer stays dirty and the
    /// next call retries. Returns whether it flushed.</summary>
    public bool TryTick() => Try(Tick);

    /// <summary>V200-27: FlushNow that never throws on a disk error (<see cref="LastError"/> says why). Returns whether it flushed.</summary>
    public bool TryFlushNow() => Try(FlushNow);

    private bool Try(Func<bool> write)
    {
        try
        {
            var flushed = write();
            LastError = null;
            return flushed;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            LastError = ex.Message;
            return false;
        }
    }

    /// <summary>Loads an existing save from disk into the core, if one exists. Call once right after the
    /// game loads, before the first frame runs. Returns false if there was nothing to load.</summary>
    public bool LoadIfPresent()
    {
        if (!File.Exists(_savePath))
        {
            return false;
        }

        var bytes = File.ReadAllBytes(_savePath);
        _core.SetSaveRam(bytes);
        _lastFlushed = bytes;
        return true;
    }

    /// <summary>Call periodically. Flushes to disk once the save RAM has differed from what's on disk for
    /// at least FlushInterval; returns whether it actually flushed.</summary>
    public bool Tick()
    {
        if (_waitingForStart)
        {
            return false;
        }

        var current = _core.GetSaveRam();
        if (current.Length == 0 || IsUnchanged(current))
        {
            _dirtySince = null;
            _lastSeen = current;
            return false;
        }

        var now = _now();
        if (_quietFlush && !SequenceEqualOrBothEmpty(current, _lastSeen))
        {
            _dirtySince = now;
        }

        _lastSeen = current;
        _dirtySince ??= now;
        if (now - _dirtySince.Value < _flushInterval)
        {
            return false;
        }

        Flush(current);
        return true;
    }

    /// <summary>Unconditional flush — call on exit regardless of how long the change has been pending.
    /// Returns whether it actually flushed (nothing to do if the save RAM matches what's on disk).</summary>
    public bool FlushNow()
    {
        if (_waitingForStart)
        {
            return false;
        }

        var current = _core.GetSaveRam();
        if (current.Length == 0 || IsUnchanged(current))
        {
            return false;
        }

        Flush(current);
        return true;
    }

    /// <summary>V200-27: a disk error here is caught (all systems): it used to throw after the session had already ended.</summary>
    public void Dispose() => _ = TryFlushNow();

    private bool IsUnchanged(byte[] current) => SequenceEqualOrBothEmpty(current, _lastFlushed);

    private void Flush(byte[] data)
    {
        if (data.Length == 0)
        {
            // Never overwrite a real save with an empty one (e.g. the core reporting no save RAM yet).
            return;
        }

        AtomicFile.WriteAllBytes(_savePath, data);
        _lastFlushed = data;
        _dirtySince = null;
    }

    private static bool SequenceEqualOrBothEmpty(byte[]? a, byte[]? b)
    {
        if (a is null || a.Length == 0)
        {
            return b is null || b.Length == 0;
        }

        return b is not null && a.AsSpan().SequenceEqual(b);
    }
}
