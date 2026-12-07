namespace Tallgrass.Core;

/// <summary>Task V17-4d4: the Rewind on/off setting, stepped from the pause menu and remembered in player-settings.json. Off until the player turns it on.</summary>
public sealed class RewindSetting(bool on = false)
{
    public bool On { get; private set; } = on;

    public void Toggle() => On = !On;

    public string Label => On ? "On" : "Off";
}

/// <summary>Task V17-4d4: which games can rewind and when the pause menu offers the row. Game Boy, Game Boy Color and Game Boy Advance only
/// (their save states are small; DS and 3DS states are tens of megabytes). Comfort players get the row; Classic players never do, unless
/// the switch is already on, so it can always be switched off.</summary>
public static class RewindSupport
{
    public static bool Supports(GameSystem system) => system is GameSystem.GameBoy or GameSystem.GameBoyColor or GameSystem.GameBoyAdvance;

    public static bool ShowRow(GameSystem system, AppPrefs prefs, bool settingOn) => Supports(system) && (Extras.IsOn(prefs, "rewind") || settingOn); // V200-6: always on
}

/// <summary>
/// Task V17-4d4: a bounded ring of core save states taken every <see cref="IntervalFrames"/> emulated frames. Holding the rewind key
/// steps back through them newest first. The ring holds at most <see cref="MaxBytes"/> bytes in all, so a bigger state keeps fewer
/// snapshots; the oldest are dropped first. Pure model: the player takes and restores the states.
/// </summary>
public sealed class RewindBuffer(long maxBytes = RewindBuffer.DefaultBudget, int intervalFrames = RewindBuffer.DefaultInterval)
{
    /// <summary>96 MB: about 4 minutes of Game Boy and about 80 seconds of Game Boy Advance history at the default interval.</summary>
    public const long DefaultBudget = 96L * 1024 * 1024;

    /// <summary>6 frames: ten snapshots a second at 60 frames a second.</summary>
    public const int DefaultInterval = 6;

    private readonly LinkedList<byte[]> snapshots = new();
    private long bytes;
    private int sinceCapture;

    public long MaxBytes { get; } = maxBytes;

    public int IntervalFrames { get; } = intervalFrames;

    public int Count => snapshots.Count;

    public long Bytes => bytes;

    /// <summary>True when one more emulated frame has passed and it is time to take a snapshot. Call once per forward frame.</summary>
    public bool Tick()
    {
        if (++sinceCapture < IntervalFrames)
        {
            return false;
        }

        sinceCapture = 0;
        return true;
    }

    /// <summary>Keeps a snapshot, dropping the oldest ones while the budget is exceeded (the newest is always kept).</summary>
    public void Add(byte[] state)
    {
        if (state.Length == 0)
        {
            return;
        }

        snapshots.AddLast(state);
        bytes += state.Length;
        while (bytes > MaxBytes && snapshots.Count > 1)
        {
            bytes -= snapshots.First!.Value.Length;
            snapshots.RemoveFirst();
        }
    }

    /// <summary>The snapshot to go back to, or null when there is none. The newest is handed out and dropped, except the last one left,
    /// which stays so holding the key at the start of the history keeps showing the oldest moment instead of nothing.</summary>
    public byte[]? StepBack()
    {
        if (snapshots.Last is not { } last)
        {
            return null;
        }

        var state = last.Value;
        if (snapshots.Count > 1)
        {
            snapshots.RemoveLast();
            bytes -= state.Length;
        }

        sinceCapture = 0;
        return state;
    }

    /// <summary>Task V131-3: the newest <paramref name="count"/> snapshots (fewer if the history is shorter), oldest first, left in the ring. A clip replays them.</summary>
    public IReadOnlyList<byte[]> Recent(int count) => [.. snapshots.Skip(Math.Max(0, snapshots.Count - Math.Max(0, count)))];

    /// <summary>Forgets everything (after a loaded state, a reset or a switch-off, when the old snapshots no longer belong to the game's timeline).</summary>
    public void Clear()
    {
        snapshots.Clear();
        bytes = 0;
        sinceCapture = 0;
    }
}
