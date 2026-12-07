using Tallgrass.Core;

namespace Tallgrass.Player.Sdl;

/// <summary>Task V200-24 (24b): what the Player does when a state is saved or loaded, and the words it shows, kept apart from SDL
/// so the tests drive it with a fake core. The play session acts on the result: comfort, rewind and resume only after a load
/// that worked; a core reset after a failed start load.</summary>
internal static class StateActions
{
    /// <summary>What a load did. <see cref="Loaded"/>: the core now runs the state (comfort and rewind reset, the game resumes).
    /// <see cref="ResetCore"/>: a start load failed, so the game boots from power-on rather than whatever the core holds.</summary>
    internal sealed record LoadOutcome(StateLoadResult Result, string Toast)
    {
        public bool Loaded => Result is StateLoadResult.Loaded or StateLoadResult.OldLoaded or StateLoadResult.DifferentLoaded;

        public bool Failed => Result is StateLoadResult.Failed or StateLoadResult.OldFailed or StateLoadResult.DifferentFailed;

        public bool ResetCore => Failed;
    }

    /// <summary>A menu or F-key save: what the slot held is kept for undo save. Returns the toast.</summary>
    public static string Save(SaveStateManager states, ICoreState core, int slot, string? label)
    {
        states.SaveWithUndo(core, slot, label);
        return $"State saved ({PauseMenu.SlotLabel(slot)})";
    }

    /// <summary>A menu or F-key load (keeps the moment before for undo load).</summary>
    public static LoadOutcome Load(SaveStateManager states, ICoreState core, int slot, string? oldDsCoreStates = null)
    {
        var oldDs = IsOldDsState(oldDsCoreStates, slot);
        var result = states.LoadChecked(core, slot);
        return new LoadOutcome(result, ToastFor(result, slot, oldDs));
    }

    private static bool IsOldDsState(string? oldDsCoreStates, int slot) =>
        oldDsCoreStates is { } folder && StateStamp.Read(folder, slot) is var stamp && (stamp is null || SystemCores.IsLegacyDsCore(stamp.CoreFile));

    private static string ToastFor(StateLoadResult result, int slot, bool oldDs) =>
        oldDs && result is StateLoadResult.Failed or StateLoadResult.OldFailed or StateLoadResult.DifferentFailed
            ? StateWords.DsOldCoreSlotToast
            : StateWords.ForLoad(result, PauseMenu.SlotLabel(slot));

    /// <summary>The start load (Game page slot button, or the quick resume of an old library): no undo is kept. <see cref="StartNotice"/>
    /// says anything the player should know.</summary>
    public static LoadOutcome StartLoad(SaveStateManager states, ICoreState core, int slot, Func<byte[], byte[]>? transform, string? oldDsCoreStates = null)
    {
        var oldDs = IsOldDsState(oldDsCoreStates, slot);
        var result = states.LoadChecked(core, slot, transform, keepUndo: false);
        return new LoadOutcome(result, ToastFor(result, slot, oldDs));
    }

    /// <summary>The start notice for a start load: null when it loaded as made by this build or the slot was empty.</summary>
    public static string? StartNotice(LoadOutcome outcome) =>
        outcome.Result is StateLoadResult.Loaded or StateLoadResult.Empty ? null : outcome.Toast;

    /// <summary>What an undo row did: <see cref="Done"/> when the core or the slot changed (comfort and rewind reset after a load undo;
    /// the slot pictures re-read after a save undo).</summary>
    internal sealed record UndoOutcome(bool Done, string Toast);

    /// <summary>Puts the Undo load / Undo save rows in the pause menu while each is pending (and names a redo as such).</summary>
    public static void ShowUndo(PauseMenu menu, SaveStateManager states) =>
        menu.SetUndo(
            states.CanUndoLoad ? StateWords.UndoLoadRow(states.UndoLoadIsRedo) : null,
            states.PendingUndoSave is { } save ? StateWords.UndoSaveRow(PauseMenu.SlotLabel(save.Slot), save.Redo) : null);

    /// <summary>The Undo load row: back to the moment before the last load, or (pressed again) forward to the load.</summary>
    public static UndoOutcome UndoLoad(SaveStateManager states, ICoreState core)
    {
        if (!states.CanUndoLoad)
        {
            return new UndoOutcome(false, StateWords.NothingToUndo);
        }

        var redo = states.UndoLoadIsRedo;
        return states.UndoLoad(core)
            ? new UndoOutcome(true, redo ? StateWords.LoadRedone : StateWords.LoadUndone)
            : new UndoOutcome(false, StateWords.CouldNotLoad);
    }

    /// <summary>The Undo save row: swaps the slot with what it held before the last save (pressed again: redo).</summary>
    public static UndoOutcome UndoSave(SaveStateManager states)
    {
        if (states.PendingUndoSave is not { } pending)
        {
            return new UndoOutcome(false, StateWords.NothingToUndo);
        }

        try
        {
            return states.UndoSave() is null
                ? new UndoOutcome(false, StateWords.NothingToUndo)
                : new UndoOutcome(true, pending.Redo ? StateWords.SaveRedone : StateWords.SaveUndone);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new UndoOutcome(false, StateWords.SaveNotUndone);
        }
    }

    /// <summary>The start notice for a resume from a state of an older version.</summary>
    public static string OldResumeNotice => StateWords.ForLoad(StateLoadResult.OldLoaded, "Resume point");
}
