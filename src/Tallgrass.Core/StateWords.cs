namespace Tallgrass.Core;

/// <summary>Task V200-24 (A6): the plain words the Player shows for loading and undoing states (audit 06 change 7). A state that is there but
/// cannot be loaded is never called missing: "No saved state" is only for an empty slot.</summary>
public static class StateWords
{
    public const string CouldNotLoad = "State could not be loaded";
    // 24b review: every toast stays within 38 characters, the in-game toast's room at the narrowest view (304 px of SDL's 8 px font,
    // PlaySession.Render.cs DrawOverlays); "Older version" matches the Game page badge.
    public const string OlderVersionNotLoaded = "Older version: not loaded, copy kept";
    public const string DifferentVersionNotLoaded = "Other version: not loaded, copy kept";
    public const string LoadUndone = "Load undone";
    public const string SaveUndone = "Save undone";
    public const string NothingToUndo = "Nothing to undo";

    // Task V200-24 (24b): pressing an undo row again redoes; a swap the disk refuses changes nothing.
    public const string LoadRedone = "Load redone";
    public const string SaveRedone = "Save redone";
    public const string SaveNotUndone = "Save could not be undone";

    // V200-27 (B6, plans/V200-26.md section 5): a DS state made by the legacy melonDS core cannot load on melonDS DS. The full words
    // go in the play report; the toast keeps to 38 characters (the rule above), so it says the short form.
    public const string DsOldCoreResume = "This game was paused with the old DS emulator, so it can't pick up from that point. It started from your last in-game save instead. The old pause point is kept in the game's states folder.";
    public const string DsOldCoreSlot = "This state was made by the old DS emulator and can't be loaded. Your in-game save is safe. A copy is kept.";
    public const string DsOldCoreResumeToast = "Old DS pause point kept; from save";
    public const string DsOldCoreSlotToast = "Old DS state: not loaded, copy kept";

    /// <summary>The pause menu's undo rows (shown only while one is pending).</summary>
    public static string UndoLoadRow(bool redo) => redo ? "Redo load" : "Undo load";

    public static string UndoSaveRow(string slotLabel, bool redo) => $"{(redo ? "Redo" : "Undo")} save ({slotLabel})";

    public static string NoSavedState(string slotLabel) => $"No saved state in {slotLabel}";

    /// <summary>The toast for a <see cref="SaveStateManager.LoadChecked"/> result; <paramref name="slotLabel"/> is the slot's name ("Slot 2").</summary>
    public static string ForLoad(StateLoadResult result, string slotLabel) => result switch
    {
        StateLoadResult.Empty => NoSavedState(slotLabel),
        StateLoadResult.Loaded => $"State loaded ({slotLabel})",
        StateLoadResult.OldLoaded => "Older version: loaded, copy kept",
        StateLoadResult.OldFailed => OlderVersionNotLoaded,
        StateLoadResult.DifferentLoaded => "Other version: loaded, copy kept",
        StateLoadResult.DifferentFailed => DifferentVersionNotLoaded,
        _ => CouldNotLoad,
    };
}
