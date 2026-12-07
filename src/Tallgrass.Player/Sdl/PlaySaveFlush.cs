using Tallgrass.Core;

namespace Tallgrass.Player.Sdl;

/// <summary>V200-29c seam 3: the save-on-quit steps, as PlaySession fills them (each one is the statement it ran inline before).</summary>
internal sealed class SaveFlushSteps
{
    /// <summary>Review D1-8 (H1): legacy melonDS writes its chip only from retro_run, 2 s after the game's last write.</summary>
    public required Action WaitLegacyDsChip { get; init; }

    public required Func<bool> SyncLegacyDs { get; init; }

    public required Func<bool> FlushMelonDs { get; init; }

    public required Func<bool> FlushThreeDs { get; init; }

    public required Func<bool> FlushBattery { get; init; }

    public required Action NoteComfort { get; init; }

    public required Action SaveSplits { get; init; }

    public required Action CheatsOff { get; init; }

    public required Action StorePlayLimit { get; init; }

    public required Action EndJournal { get; init; }

    public required Action NoteClock { get; init; }

    public required Func<bool> FlushRtc { get; init; }

    public required Func<bool> SaveResumeState { get; init; }

    public required Func<SaveVersion?> SnapshotHistory { get; init; }
}

/// <summary>What the "save on quit" report line prints.</summary>
internal sealed record SaveFlushResult(bool BatteryFlushed, bool RtcFlushed, bool AutoStateSaved, SaveVersion? HistorySnapshot);

/// <summary>V200-29c seam 3: the save-on-quit ORDER and conditions (Task V1-3). Battery/RTC first so the history snapshot copies
/// the freshest bytes, then the quick auto-state so quitting always leaves an exact "resume where you left off". A step that
/// throws stops the later ones, as the inline code did.</summary>
internal static class PlaySaveFlush
{
    internal static SaveFlushResult Run(SaveFlushSteps steps, GameSystem system, bool legacyDs, bool keepsResumeState)
    {
        if (legacyDs)
        {
            steps.WaitLegacyDsChip();
        }

        var batteryFlushed = system switch
        {
            GameSystem.NintendoDS when legacyDs => steps.SyncLegacyDs(),
            GameSystem.NintendoDS => steps.FlushMelonDs(),
            GameSystem.Nintendo3DS => steps.FlushThreeDs(),
            _ => steps.FlushBattery(),
        };
        steps.NoteComfort();
        steps.SaveSplits();
        steps.CheatsOff();
        steps.StorePlayLimit();
        steps.EndJournal();
        steps.NoteClock();
        var rtcFlushed = steps.FlushRtc();
        var autoStateSaved = keepsResumeState && steps.SaveResumeState(); // V200-27 (B8): a DS link session keeps no resume state
        var historySnapshot = steps.SnapshotHistory();
        return new SaveFlushResult(batteryFlushed, rtcFlushed, autoStateSaved, historySnapshot);
    }
}
