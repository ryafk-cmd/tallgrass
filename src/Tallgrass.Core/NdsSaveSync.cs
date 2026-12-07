namespace Tallgrass.Core;

/// <summary>Keeps a DS game's save in sync between the library (LibrarySavePaths.BatterySavePath, same
/// convention every other system's save lives at) and the file melonDS itself reads/writes directly
/// (NdsSavePaths.ExpectedPath) — task 2.7, resolving the Blockers entry task 2.5 found: melonDS never
/// exposes RETRO_MEMORY_SAVE_RAM, so BatterySaveManager's GetSaveRam/SetSaveRam push-bytes-through-the-core
/// model (task 1.4) does nothing for a melonDS-backed game. This is a file-to-file copy in each direction
/// instead: SyncBeforeSession copies the library's existing save to where melonDS will look for it (right
/// before LoadGame, mirroring BatterySaveManager.LoadIfPresent's timing); SyncAfterSession copies whatever
/// melonDS wrote back into the library (right after the session ends, mirroring FlushNow/Dispose's timing).
/// Both use the same temp-file-then-rename pattern as BatterySaveManager/RtcManager, so a copy can never
/// leave a half-written file on either side, and neither direction ever overwrites its destination with
/// nothing when the source doesn't exist.</summary>
public static class NdsSaveSync
{
    /// <summary>Copies the library's existing save (if any) into the save directory under melonDS's own
    /// expected filename for romPath, so melonDS loads it itself at startup. Returns false if the library
    /// has no save yet for this entry — nothing to copy, not an error.</summary>
    public static bool SyncBeforeSession(string libraryRoot, LibraryEntry entry, string saveDirectory, string romPath)
    {
        var source = LibrarySavePaths.BatterySavePath(libraryRoot, entry);
        return CopyIfSourceExists(source, NdsSavePaths.ExpectedPath(saveDirectory, romPath));
    }

    /// <summary>Copies whatever save file melonDS wrote (if any) into the library's own battery-save path
    /// for this entry, so it's found the same way GB/GBA saves already are (SaveSummaryReader, SaveHistory,
    /// etc.). Returns false if melonDS produced no save file this session — a save-less game, or a session
    /// that never actually wrote one.</summary>
    public static bool SyncAfterSession(string saveDirectory, string romPath, string libraryRoot, LibraryEntry entry)
    {
        var source = NdsSavePaths.ExpectedPath(saveDirectory, romPath);
        return CopyIfSourceExists(source, LibrarySavePaths.BatterySavePath(libraryRoot, entry));
    }

    /// <summary>Path-only overload (task D1-4), for a caller — Tallgrass.Player's PlaySession — that only has
    /// a ROM path, not a library root/LibraryEntry pair, mirroring LibrarySavePaths.BatterySavePath(romPath)'s
    /// own path-only overload used for GB/GBC/GBA.</summary>
    public static bool SyncBeforeSession(string saveDirectory, string romPath) =>
        CopyIfSourceExists(LibrarySavePaths.BatterySavePath(romPath), NdsSavePaths.ExpectedPath(saveDirectory, romPath));

    /// <summary>Path-only overload (task D1-4); see SyncBeforeSession's path-only overload.</summary>
    public static bool SyncAfterSession(string saveDirectory, string romPath) =>
        CopyIfSourceExists(NdsSavePaths.ExpectedPath(saveDirectory, romPath), LibrarySavePaths.BatterySavePath(romPath));

    /// <summary>Deletes melonDS's scratch copy of a save (review D1-8, M1): when the library holds no save for the
    /// game, an old scratch file from an earlier session must not be loaded and copied back into the library.</summary>
    public static void ClearScratchSave(string saveDirectory, string romPath)
    {
        var path = NdsSavePaths.ExpectedPath(saveDirectory, romPath);
        if (File.Exists(path))
        {
            File.Delete(path);
        }
    }

    private static bool CopyIfSourceExists(string source, string destination)
    {
        if (!File.Exists(source))
        {
            return false;
        }

        // Review D1-8 (L1): the play loop mirrors the save every second; skip the 512 KB copy when nothing changed
        // (File.Copy keeps the source's last-write time, so an unchanged pair has the same size and time).
        var from = new FileInfo(source);
        var to = new FileInfo(destination);
        if (to.Exists && to.Length == from.Length && to.LastWriteTimeUtc == from.LastWriteTimeUtc)
        {
            return true;
        }

        var dir = Path.GetDirectoryName(destination);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }

        var tmpPath = destination + ".tmp";
        File.Copy(source, tmpPath, overwrite: true);
        AtomicFile.Commit(tmpPath, destination);
        return true;
    }
}
