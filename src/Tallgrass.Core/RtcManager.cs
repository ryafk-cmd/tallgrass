namespace Tallgrass.Core;

/// <summary>
/// Persists a GBC MBC3+RTC cartridge's real-time-clock registers (task 1.4's deferred RTC half, for
/// Gold/Silver/Crystal) to their own file in the library save folder — the other half of BatterySaveManager,
/// same flush-on-dirty-timer/flush-on-exit shape, but a separate file and a separate core memory id
/// (RETRO_MEMORY_RTC, not RETRO_MEMORY_SAVE_RAM), so a plain .sav stays exactly the size PKHeX.Core's own
/// save-type detection expects, with no RTC bytes appended to confuse it.
///
/// Real mechanism, confirmed live by reading the pinned mGBA core's actual libretro.c source
/// (github.com/libretro/mgba, not guessed — findings-inbox.md): retro_get_memory_data/size(RETRO_MEMORY_RTC)
/// returns the MBC3's RTC register buffer (struct GBMBCRTCSaveBuffer) only for a GB_MBC3_RTC cartridge — any
/// other GB/GBC mapper (no RTC chip) reports size 0, and every path returns 0/NULL for GBA entirely.
///
/// GBA (Ruby/Sapphire/Emerald) needs NO equivalent manager: mGBA's GBA hardware RTC reads the host's real
/// wall-clock time directly rather than storing an explicit offset (confirmed via the still-open upstream
/// feature request mgba-emu/mgba#2431 asking for exactly this, unresolved as of this research) — this is
/// already exactly the brief's "follows your PC clock" behavior, with nothing for Tallgrass to persist.
/// </summary>
public sealed class RtcManager : IDisposable
{
    public static readonly TimeSpan DefaultFlushInterval = TimeSpan.FromSeconds(30);

    private readonly IRtcCore _core;
    private readonly string _rtcPath;
    private readonly TimeSpan _flushInterval;
    private readonly Func<DateTimeOffset> _now;
    private byte[]? _lastFlushed;
    private DateTimeOffset? _dirtySince;

    public RtcManager(IRtcCore core, string rtcPath, TimeSpan? flushInterval = null, Func<DateTimeOffset>? clock = null)
    {
        _core = core;
        _rtcPath = rtcPath;
        _flushInterval = flushInterval ?? DefaultFlushInterval;
        _now = clock ?? (() => DateTimeOffset.UtcNow);
    }

    /// <summary>Loads existing RTC state from disk into the core, if any. Call once right after the game
    /// loads (same moment BatterySaveManager.LoadIfPresent does), before the first frame runs. Returns false
    /// if there was nothing to load — including a cartridge with no RTC chip, where the core reports zero
    /// bytes and there's nothing to write into it.</summary>
    public bool LoadIfPresent()
    {
        if (!File.Exists(_rtcPath))
        {
            return false;
        }

        var bytes = File.ReadAllBytes(_rtcPath);
        var shifted = GameClock.ShiftBuffer(bytes, Shift);
        ShiftApplied = !ReferenceEquals(shifted, bytes);
        _core.SetRtcState(shifted);
        _lastFlushed = shifted;
        if (ShiftApplied)
        {
            // The file carries the shifted clock from now on, so a crash before quit cannot apply the shift twice.
            Flush(shifted);
        }

        return true;
    }

    /// <summary>Task V14-6: how far to move the game's clock at load (the change in the per-game clock offset); zero leaves the file as it was.</summary>
    public TimeSpan Shift { get; init; }

    /// <summary>True once <see cref="LoadIfPresent"/> really moved the clock in a saved .rtc file.</summary>
    public bool ShiftApplied { get; private set; }

    /// <summary>Call periodically. Flushes to disk once the RTC state has differed from what's on disk for
    /// at least FlushInterval; returns whether it actually flushed. A no-op every tick for a cartridge with
    /// no RTC chip (GetRtcState returns empty).</summary>
    public bool Tick()
    {
        var current = _core.GetRtcState();
        if (current.Length == 0 || IsUnchanged(current))
        {
            _dirtySince = null;
            return false;
        }

        var now = _now();
        _dirtySince ??= now;
        if (now - _dirtySince.Value < _flushInterval)
        {
            return false;
        }

        Flush(current);
        return true;
    }

    /// <summary>Unconditional flush — call on exit regardless of how long the change has been pending.
    /// Returns whether it actually flushed.</summary>
    public bool FlushNow()
    {
        var current = _core.GetRtcState();
        if (current.Length == 0 || IsUnchanged(current))
        {
            return false;
        }

        Flush(current);
        return true;
    }

    public void Dispose() => FlushNow();

    private bool IsUnchanged(byte[] current) => SequenceEqualOrBothEmpty(current, _lastFlushed);

    private void Flush(byte[] data)
    {
        if (data.Length == 0)
        {
            return;
        }

        var dir = Path.GetDirectoryName(_rtcPath);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }

        var tmpPath = _rtcPath + ".tmp";
        File.WriteAllBytes(tmpPath, data);
        AtomicFile.Commit(tmpPath, _rtcPath);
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
