namespace Tallgrass.Core;

/// <summary>
/// Quick save/load (a dedicated slot, meant for F5/F9 once the player window exists — task 1.1) plus 4
/// numbered slots per game, each with a state file and a PNG thumbnail, in a game-specific folder (task
/// 1.5). Save/Load go through ICoreState, so the real round trip (loading a state must reproduce an
/// identical frame hash) is proven against a real libretro core — a Windows check, since there's no core
/// or ROM in the cloud sandbox. Here it's proven against a fake: the manager never corrupts or
/// cross-contaminates what a core gave it.
/// </summary>
public sealed class SaveStateManager
{
    /// <summary>Numbered slots per game: 4 until V200-24, 10 since (the F-keys still reach slots 1-4; 5-10 through the menu and the Game page).</summary>
    public const int SlotCount = 10;
    public const int QuickSlot = -1;

    /// <summary>The "resume where you left off" state the player writes on quit and loads on start. Kept apart from
    /// <see cref="QuickSlot"/> so quitting never overwrites a state the player saved with F5 (task V1-11).</summary>
    public const int AutoSlot = -2;

    private readonly string _folder;
    private readonly StateStamp? _current;
    private byte[]? _undoLoad;

    public SaveStateManager(string folder)
        : this(folder, null)
    {
    }

    /// <summary>Task V200-24 (A2): with <paramref name="current"/>, every state written gets that stamp beside it, and
    /// <see cref="LoadChecked"/> treats a state with no stamp or another core's stamp as from an older version. Without it
    /// (the old constructor) states are written unstamped and nothing is judged old.</summary>
    public SaveStateManager(string folder, StateStamp? current)
    {
        _folder = folder;
        _current = current;
        Directory.CreateDirectory(folder);
    }

    /// <param name="label">V126-3: an optional name (see <see cref="StateLabel"/>) kept beside the state; null clears any old name, so a
    /// slot never shows a name from an earlier state.</param>
    public SaveStateSlot Save(ICoreState core, int slot, string? label = null)
    {
        ValidateSlot(slot);
        var saved = Write(core.Serialize(), core.CaptureThumbnailPng(), slot);
        WriteLabel(slot, label);
        // V200-24 (24b): a save ends the pending undo load; a plain save to the slot the undo save belongs to ends that one too
        // (its kept state would no longer be the one just replaced).
        _undoLoad = null;
        if (PendingUndoSave is { } pending && pending.Slot == slot)
        {
            try
            {
                ClearUndoSave();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // the state is saved; a leftover undo can still be pressed and puts back what it kept
            }
        }

        return saved;
    }

    /// <summary>V126-3: the name saved with a slot's state, or null (older states, Gen 1/2 games and unreadable moments have none).</summary>
    public string? LabelOf(int slot)
    {
        ValidateSlot(slot);
        return ReadLabel(_folder, slot);
    }

    /// <summary>V126-3: a slot's name read from <paramref name="folder"/> without an instance or any folder creation (for the Game page).</summary>
    public static string? ReadLabel(string folder, int slot)
    {
        ValidateSlot(slot);
        return ReadLabelFile(Path.Combine(folder, SlotName(slot) + ".label"));
    }

    internal static string? ReadLabelFile(string path)
    {
        try
        {
            return File.Exists(path) && File.ReadAllText(path).Trim() is { Length: > 0 } text ? text : null;
        }
        catch (IOException)
        {
            return null;
        }
    }

    private void WriteLabel(int slot, string? label)
    {
        var path = Path.Combine(_folder, SlotName(slot) + ".label");
        try
        {
            if (string.IsNullOrWhiteSpace(label))
            {
                File.Delete(path);
            }
            else
            {
                AtomicFile.WriteAllText(path, label.Trim());
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // a name is a nicety: never fail the state save over it
        }
    }

    private SaveStateSlot Write(byte[] state, byte[] thumbnail, int slot)
    {
        // V19-1: each file goes through a temp file and a rename, so a power cut mid-write leaves the old state, never half a new one.
        // V200-24: the stamp goes first and is written last, so a cut in between leaves an unstamped state (judged old: a copy is kept).
        File.Delete(StampPath(slot));
        AtomicFile.WriteAllBytes(StatePath(slot), state);
        AtomicFile.WriteAllBytes(ThumbnailPath(slot), thumbnail);
        var savedAt = DateTimeOffset.Now;
        AtomicFile.WriteAllText(MetaPath(slot), savedAt.ToString("O"));
        _current?.WriteFile(StampPath(slot));
        return new SaveStateSlot(slot, savedAt, ThumbnailPath(slot));
    }

    /// <summary>Task V19-1: the resume state written when a game closes. Unlike <see cref="Save"/> it never throws and never replaces a good
    /// resume state with nothing: a core that gives no bytes (or a disk that refuses the write) leaves the previous one in place.
    /// Task V19-6 (M1): <paramref name="savePath"/> is the game's save file as it is at this moment; its hash goes beside the state so a
    /// later start can tell the state is older than the save (a state embeds save RAM and would roll the newer save back).</summary>
    public bool SaveResume(ICoreState core, string? savePath = null)
    {
        try
        {
            var state = core.Serialize();
            if (state.Length == 0)
            {
                return false;
            }

            // Write "stale" first and the real hash last: a write failure or power cut between the two leaves
            // a "stale" signature (never matching a real hash or "none") so IsResumeCurrent refuses the state.
            AtomicFile.WriteAllText(SignaturePath(), "stale");
            Write(state, core.CaptureThumbnailPng(), AutoSlot);
            if (savePath is not null)
            {
                AtomicFile.WriteAllText(SignaturePath(), SaveSignature(savePath));
            }
            else
            {
                File.Delete(SignaturePath());
            }

            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>Task V19-1: loads the resume state if there is one. A file the core refuses, or that cannot be read, is moved aside
    /// (auto.state.bad) so the next start is a normal boot rather than the same failure again. Task V19-6 (M1): with
    /// <paramref name="savePath"/>, a state whose recorded save hash differs from the save now (or has none) is stale: it is deleted
    /// and the start is a normal boot from the save.</summary>
    public ResumeResult LoadResume(ICoreState core, Func<byte[], byte[]>? transform = null, string? savePath = null)
    {
        if (!HasSlot(AutoSlot))
        {
            return ResumeResult.None;
        }

        if (savePath is not null && !IsResumeCurrent(_folder, savePath))
        {
            MoveResumeAside();
            return ResumeResult.Stale;
        }

        // V200-24 (A2): a resume state from an older version gets its kept copy first, so neither the .bad move below nor the next
        // quit's resume save loses it. A copy that fails does not stop the resume (a refused state is still moved aside, not deleted).
        var old = IsOld(AutoSlot);
        if (old)
        {
            _ = KeepOldCopy(AutoSlot);
        }

        bool ok;
        try
        {
            ok = Load(core, AutoSlot, transform);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException)
        {
            ok = false;
        }

        if (ok)
        {
            return old ? ResumeResult.OldResumed : ResumeResult.Resumed;
        }

        try
        {
            File.Move(StatePath(AutoSlot), StatePath(AutoSlot) + ".bad", overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Could not move it aside: the caller still boots normally this time.
        }

        return ResumeResult.Corrupt;
    }

    /// <summary>True when a game's state folder holds a resume state, without creating the folder (the library's Continue card asks).</summary>
    public static bool HasResumeState(string folder) => File.Exists(Path.Combine(folder, SlotName(AutoSlot) + ".state"));

    /// <summary>Task V19-6 (M1): true when the folder holds a resume state not known to be out of date: its recorded save hash matches
    /// the save now. Task V17-7c2 (M2): a state with no signature file (every state 1.6 wrote) counts as current, so an upgrade keeps
    /// the player's Continue point; only a signature that differs makes it stale.</summary>
    public static bool IsResumeCurrent(string folder, string savePath)
    {
        if (!HasResumeState(folder))
        {
            return false;
        }

        try
        {
            var sig = Path.Combine(folder, SlotName(AutoSlot) + ".sig");
            return !File.Exists(sig) || File.ReadAllText(sig).Trim() == SaveSignature(savePath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>SHA-256 of the save file, or "none" when there is no save yet.</summary>
    private static string SaveSignature(string savePath)
    {
        if (!File.Exists(savePath))
        {
            return "none";
        }

        using var stream = new FileStream(savePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(stream));
    }

    /// <summary>Task V17-7c2 (M2): a stale resume state is kept as auto.state.stale (the last one wins) instead of being deleted,
    /// so progress that was only in the state can still be recovered by hand; its picture, time and signature go.</summary>
    private void MoveResumeAside()
    {
        try
        {
            File.Move(StatePath(AutoSlot), StatePath(AutoSlot) + ".stale", overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Could not move it: the plain delete below keeps the next start a normal boot.
        }

        foreach (var path in new[] { StatePath(AutoSlot), ThumbnailPath(AutoSlot), MetaPath(AutoSlot), SignaturePath() })
        {
            try
            {
                File.Delete(path);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // A file that cannot be deleted is moved aside by the next failed load; the caller boots normally either way.
            }
        }
    }

    private string SignaturePath() => Path.Combine(_folder, SlotName(AutoSlot) + ".sig");

    /// <param name="transform">Task V14-6: an optional rewrite of the state bytes before the core reads them (the game clock shift).</param>
    public bool Load(ICoreState core, int slot, Func<byte[], byte[]>? transform = null)
    {
        ValidateSlot(slot);
        var path = StatePath(slot);
        if (!File.Exists(path))
        {
            return false;
        }

        var bytes = File.ReadAllBytes(path);
        return core.Unserialize(transform is null ? bytes : transform(bytes));
    }

    /// <summary>Task V200-24 (A2): loads a slot and says what happened, never throwing for a bad state and never deleting one. A state
    /// from an older version (<see cref="IsOld"/>) is first copied to <c>&lt;slot&gt;.state.old</c> (with its stamp and picture); if
    /// that copy cannot be made the state is not tried at all (Failed, slot untouched).</summary>
    /// <param name="keepUndo">Task V200-24 (A3): first keep what the core is running now in memory, so <see cref="UndoLoad"/> can go back
    /// to it. Only a load that works replaces the kept moment; false (the start-up load) keeps none.</param>
    public StateLoadResult LoadChecked(ICoreState core, int slot, Func<byte[], byte[]>? transform = null, bool keepUndo = true)
    {
        ValidateSlot(slot);
        if (!File.Exists(StatePath(slot)))
        {
            return StateLoadResult.Empty;
        }

        var old = IsOld(slot);
        if (old && !KeepOldCopy(slot))
        {
            return StateLoadResult.Failed;
        }

        bool ok;
        byte[]? before = null;
        try
        {
            var bytes = File.ReadAllBytes(StatePath(slot));
            // V200-24 (24b, challenge B3): the moment before is always kept, so a refused or throwing load puts the core back
            // as it was instead of leaving it half-loaded; keepUndo only decides whether it becomes the undo.
            before = Snapshot(core);
            ok = core.Unserialize(transform is null ? bytes : transform(bytes));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException)
        {
            ok = false;
        }

        if (!ok && before is not null)
        {
            PutBack(core, before);
        }

        if (ok && keepUndo)
        {
            _undoLoad = before;
            UndoLoadIsRedo = false;
        }

        var older = old && StateStamp.IsShownOlder(StateStamp.Read(_folder, slot), _current!);
        return (old, ok, older) switch
        {
            (false, true, _) => StateLoadResult.Loaded,
            (false, false, _) => StateLoadResult.Failed,
            (true, true, true) => StateLoadResult.OldLoaded,
            (true, false, true) => StateLoadResult.OldFailed,
            (true, true, false) => StateLoadResult.DifferentLoaded,
            (true, false, false) => StateLoadResult.DifferentFailed,
        };
    }

    /// <summary>Task V200-24 (A2): true when the slot holds a state from an older version: no stamp, or another core's stamp, than
    /// the one this manager was made with. Always false without a current stamp (the old constructor).</summary>
    public bool IsOld(int slot)
    {
        ValidateSlot(slot);
        return _current is not null && File.Exists(StatePath(slot)) && StateStamp.IsOlder(StateStamp.Read(_folder, slot), _current);
    }

    /// <summary>Task V200-24 (A3): true when the last working <see cref="LoadChecked"/> kept the moment before it (in memory, one level).</summary>
    public bool CanUndoLoad => _undoLoad is not null;

    /// <summary>Task V200-24 (24b): true when pressing undo load again would redo the load (the last <see cref="UndoLoad"/> worked).</summary>
    public bool UndoLoadIsRedo { get; private set; }

    /// <summary>Task V200-24 (A3, 24b toggle): puts the core back to the moment before the last load (one level); the moment it
    /// leaves becomes the pending one, so a second call redoes the load (challenge B2). False when there is nothing to undo, the
    /// core's moment cannot be taken, or the core refuses the bytes: then the core is put back as it was and the undo stays
    /// pending (challenge 2 B1).</summary>
    public bool UndoLoad(ICoreState core)
    {
        var bytes = _undoLoad;
        if (bytes is null)
        {
            return false;
        }

        var now = Snapshot(core);
        if (now is null)
        {
            return false;
        }

        bool ok;
        try
        {
            ok = core.Unserialize(bytes);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        {
            ok = false;
        }

        if (!ok)
        {
            PutBack(core, now);
            return false;
        }

        _undoLoad = now;
        UndoLoadIsRedo = !UndoLoadIsRedo;
        return true;
    }

    /// <summary>Puts a snapshot back after a failed load; a core that refuses or throws is left as it is (nothing more can be done).</summary>
    private static void PutBack(ICoreState core, byte[] before)
    {
        try
        {
            _ = core.Unserialize(before);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        {
            // the core refused its own moment: the caller resets it (start loads) or the toast says the load failed
        }
    }

    private static byte[]? Snapshot(ICoreState core)
    {
        try
        {
            return core.Serialize() is { Length: > 0 } bytes ? bytes : null;
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        {
            return null; // no undo this time; the load itself still goes ahead
        }
    }

    /// <summary>Task V200-24 (A3): <see cref="Save"/>, but what the slot held (state, picture, time, name, stamp; or nothing) is moved to
    /// <c>undo-save.*</c> first, so <see cref="UndoSave"/> can bring it back. One level on disk: the next SaveWithUndo replaces it. The
    /// core is read before any file changes. The old files are copied (never moved) and the marker is written only once every copy is
    /// whole, so a failed copy leaves the slot untouched; a write that fails puts the old set back file by file and rethrows the
    /// original error. If a file cannot be put back, the whole old set stays in <c>undo-save.*</c> for <see cref="UndoSave"/>.</summary>
    public SaveStateSlot SaveWithUndo(ICoreState core, int slot, string? label = null)
    {
        ValidateSlot(slot);
        var state = core.Serialize();
        var thumbnail = core.CaptureThumbnailPng();

        ClearUndoSave();
        var wasEmpty = !File.Exists(StatePath(slot));
        try
        {
            CopyFiles(SlotFiles(slot), UndoFiles());
            AtomicFile.WriteAllText(UndoSlotPath(), slot.ToString(System.Globalization.CultureInfo.InvariantCulture) + (wasEmpty ? " " + EmptyMark : ""));
        }
        catch
        {
            ClearUndoSave();
            throw;
        }

        try
        {
            var saved = Write(state, thumbnail, slot);
            WriteLabel(slot, label);
            _undoLoad = null; // V200-24 (24b): a save ends the pending undo load
            return saved;
        }
        catch
        {
            // Review follow-up 3/4: the rollback never throws over the original error. Each file is put back on its own, so a picture
            // another program holds (never replaced: it still has the old bytes) does not stop the state going back. Only a slot known
            // to hold the whole old set drops the undo; otherwise the undo stays for UndoSave.
            if (RestoreFiles(UndoFiles(), SlotFiles(slot)))
            {
                try
                {
                    ClearUndoSave();
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    // a leftover undo puts back the same old set: harmless
                }
            }

            throw;
        }
    }

    /// <summary>The rollback of <see cref="SaveWithUndo"/>: makes the targets the source set file by file (state last), carrying on past
    /// a file that cannot be written or a temp file that cannot be deleted. A target that already holds the source bytes is left as it
    /// is. True when every target now matches its source (or both are missing).</summary>
    private static bool RestoreFiles(string[] from, string[] to)
    {
        var whole = true;
        for (var i = from.Length - 1; i >= 0; i--)
        {
            try
            {
                File.Delete(to[i] + ".tmp");
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // a leftover temp file is harmless: the next write overwrites it
            }

            try
            {
                if (!File.Exists(from[i]))
                {
                    File.Delete(to[i]);
                }
                else if (!File.Exists(to[i]) || !File.ReadAllBytes(to[i]).AsSpan().SequenceEqual(File.ReadAllBytes(from[i])))
                {
                    File.Copy(from[i], to[i], overwrite: true);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                whole = false;
            }
        }

        return whole;
    }

    /// <summary>Task V200-24 (A3): true when a <see cref="SaveWithUndo"/> can be undone (kept on disk until the next one or the undo).</summary>
    public bool CanUndoSave => File.Exists(UndoSlotPath());

    /// <summary>Task V200-24 (24b): the pending undo save for the pause menu's row: its slot, and whether pressing it redoes (the last
    /// <see cref="UndoSave"/> swapped the newer state into the undo). Null when there is none or the marker is unreadable.</summary>
    public (int Slot, bool Redo)? PendingUndoSave
    {
        get
        {
            try
            {
                return ReadUndoMarker() is { } m ? (m.Slot, m.Redo) : null;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return null;
            }
        }
    }

    private (int Slot, bool Empty, bool Redo)? ReadUndoMarker()
    {
        if (!CanUndoSave)
        {
            return null;
        }

        var marker = File.ReadAllText(UndoSlotPath()).Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var flags = marker.Skip(1).ToList();
        if (marker.Length is 0 or > 3 || flags.Any(f => f is not (EmptyMark or RedoMark)) || flags.Distinct().Count() != flags.Count
            || !int.TryParse(marker[0], System.Globalization.NumberStyles.AllowLeadingSign, System.Globalization.CultureInfo.InvariantCulture, out var slot)
            || !IsValidSlot(slot))
        {
            return null;
        }

        return (slot, flags.Contains(EmptyMark), flags.Contains(RedoMark));
    }

    /// <summary>Task V200-24 (A3, 24b swap): swaps the slot with what it held before the last <see cref="SaveWithUndo"/>; a slot that was
    /// empty is empty again. The newer set is kept in <c>undo-save.*</c>, so a second call redoes (never a loss, challenge B1). Returns
    /// the slot, or null when there is nothing to undo. The slot is not touched until the kept state is known to be there and readable:
    /// a marker whose kept state is gone is cleared and counts as nothing to undo. A step that fails puts the slot and the undo back as
    /// they were and rethrows (IOException or UnauthorizedAccessException); orphan <c>undo-swap.*</c> files from a crash are ignored by
    /// every read and deleted at the start of the next swap.</summary>
    public int? UndoSave()
    {
        var read = ReadUndoMarker();
        if (read is not { } m)
        {
            if (CanUndoSave)
            {
                ClearUndoSave();
            }

            return null;
        }

        var slot = m.Slot;
        if (!m.Empty)
        {
            if (!File.Exists(UndoFiles()[0]))
            {
                ClearUndoSave(); // the kept state is gone: nothing to undo, and the slot stays as it is
                return null;
            }

            using (File.OpenRead(UndoFiles()[0]))
            {
                // readable: an IOException here leaves the slot and the undo as they are
            }
        }

        ClearFiles(SwapFiles());
        var slotWasEmpty = !File.Exists(StatePath(slot));
        var step = 0;
        try
        {
            CopyFiles(SlotFiles(slot), SwapFiles());
            step = 1;
            CopyFiles(UndoFiles(), SlotFiles(slot), deleteMissing: true);
            step = 2;
            CopyFiles(SwapFiles(), UndoFiles(), deleteMissing: true);
            step = 3;
            AtomicFile.WriteAllText(UndoSlotPath(), slot.ToString(System.Globalization.CultureInfo.InvariantCulture)
                + (slotWasEmpty ? " " + EmptyMark : "") + (m.Redo ? "" : " " + RedoMark));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Put back what each finished step changed: after step 2 the slot holds the old undo set, so the undo comes back from it.
            var whole = true;
            if (step >= 2)
            {
                whole &= RestoreFiles(SlotFiles(slot), UndoFiles());
            }

            if (step >= 1)
            {
                whole &= RestoreFiles(SwapFiles(), SlotFiles(slot));
            }

            if (whole)
            {
                TryClearFiles(SwapFiles());
            }

            throw;
        }

        TryClearFiles(SwapFiles());
        return slot;
    }

    private const string UndoSwapName = "undo-swap";

    private string[] SwapFiles() => [.. SlotFileExtensions.Select(ext => Path.Combine(_folder, UndoSwapName + ext))];

    /// <summary>The marker's last word after an <see cref="UndoSave"/>: pressing it again redoes.</summary>
    private const string RedoMark = "redo";

    private static void ClearFiles(string[] paths)
    {
        foreach (var path in paths)
        {
            File.Delete(path);
        }
    }

    private static void TryClearFiles(string[] paths)
    {
        try
        {
            ClearFiles(paths);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // a leftover swap set is ignored by every read and deleted at the start of the next swap
        }
    }

    private const string UndoSaveName = "undo-save";

    private static readonly string[] SlotFileExtensions = [".state", ".png", ".meta", ".label", StateStamp.Extension];

    private string[] SlotFiles(int slot) => [.. SlotFileExtensions.Select(ext => Path.Combine(_folder, SlotName(slot) + ext))];

    private string[] UndoFiles() => [.. SlotFileExtensions.Select(ext => Path.Combine(_folder, UndoSaveName + ext))];

    private string UndoSlotPath() => Path.Combine(_folder, UndoSaveName + ".slot");

    /// <summary>The marker's second word when the slot had no state before the save (undo empties it again).</summary>
    private const string EmptyMark = "empty";

    /// <summary>Copies each file that exists; with <paramref name="deleteMissing"/> a target whose source is missing is deleted, so the
    /// targets end up as exactly the source set. The state (first) is copied last.</summary>
    private static void CopyFiles(string[] from, string[] to, bool deleteMissing = false)
    {
        for (var i = from.Length - 1; i >= 0; i--)
        {
            if (File.Exists(from[i]))
            {
                File.Copy(from[i], to[i], overwrite: true);
            }
            else if (deleteMissing)
            {
                File.Delete(to[i]);
            }
        }
    }

    private void ClearUndoSave()
    {
        foreach (var path in UndoFiles())
        {
            File.Delete(path);
        }

        File.Delete(UndoSlotPath());
    }

    /// <summary>Copies an old state to <c>.state.old</c> (stamp and picture to <c>.stamp.old</c>, <c>.png.old</c>), the state last so a
    /// whole <c>.state.old</c> means the copy is complete. Done once: a copy already holding these exact bytes is kept as it is. A kept
    /// copy is never replaced: another old state gets the next free number (<c>.state.2.old</c>, <c>.png.2.old</c>, ...). False when the
    /// copy could not be made.</summary>
    private bool KeepOldCopy(int slot)
    {
        var copy = StatePath(slot) + OldSuffix;
        try
        {
            var bytes = File.ReadAllBytes(StatePath(slot));
            var suffix = OldSuffix;
            for (var n = 2; File.Exists(copy); n++)
            {
                if (new FileInfo(copy).Length == bytes.Length && File.ReadAllBytes(copy).AsSpan().SequenceEqual(bytes))
                {
                    return true;
                }

                suffix = "." + n.ToString(System.Globalization.CultureInfo.InvariantCulture) + OldSuffix;
                copy = StatePath(slot) + suffix;
            }

            foreach (var side in new[] { StampPath(slot), ThumbnailPath(slot) })
            {
                if (File.Exists(side))
                {
                    File.Copy(side, side + suffix, overwrite: true);
                }
                else
                {
                    File.Delete(side + suffix);
                }
            }

            AtomicFile.WriteAllBytes(copy, bytes);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            try
            {
                File.Delete(copy + ".tmp");
            }
            catch (Exception cleanup) when (cleanup is IOException or UnauthorizedAccessException)
            {
                // a leftover temp file is harmless: the next copy overwrites it
            }

            return false;
        }
    }

    /// <summary>The suffix of the copy kept of a state from an older version (slot0.state.old, slot0.png.old, slot0.stamp.old; a later different one slot0.state.2.old and so on).</summary>
    public const string OldSuffix = ".old";

    public bool HasSlot(int slot)
    {
        ValidateSlot(slot);
        return File.Exists(StatePath(slot));
    }

    public byte[]? ReadThumbnail(int slot)
    {
        ValidateSlot(slot);
        var path = ThumbnailPath(slot);
        return File.Exists(path) ? File.ReadAllBytes(path) : null;
    }

    public DateTimeOffset? SavedAt(int slot)
    {
        ValidateSlot(slot);
        var path = MetaPath(slot);
        return File.Exists(path)
            ? DateTimeOffset.Parse(File.ReadAllText(path), System.Globalization.CultureInfo.InvariantCulture)
            : null;
    }

    private static bool IsValidSlot(int slot) => slot is QuickSlot or AutoSlot || (slot >= 0 && slot < SlotCount);

    private static void ValidateSlot(int slot)
    {
        if (!IsValidSlot(slot))
        {
            throw new ArgumentOutOfRangeException(nameof(slot), $"slot must be 0..{SlotCount - 1}, QuickSlot ({QuickSlot}) or AutoSlot ({AutoSlot})");
        }
    }

    internal static string SlotName(int slot) => slot switch { QuickSlot => "quick", AutoSlot => "auto", _ => $"slot{slot}" };

    private string StatePath(int slot) => Path.Combine(_folder, SlotName(slot) + ".state");

    private string ThumbnailPath(int slot) => ThumbnailPath(_folder, slot);

    /// <summary>Where a slot's thumbnail would live under <paramref name="folder"/>, without needing an
    /// instance (so callers that only want to check/read it, e.g. a library tile, don't have to create the
    /// state folder as a side effect the way the constructor does).</summary>
    public static string ThumbnailPath(string folder, int slot)
    {
        ValidateSlot(slot);
        return Path.Combine(folder, SlotName(slot) + ".png");
    }

    private string MetaPath(int slot) => Path.Combine(_folder, SlotName(slot) + ".meta");

    private string StampPath(int slot) => StateStamp.PathFor(_folder, slot);
}

/// <summary>OldResumed (V200-24, 24b): resumed from a state of an older version (<see cref="SaveStateManager.IsOld"/>); a copy was kept.</summary>
public enum ResumeResult { None, Resumed, Corrupt, Stale, OldResumed }

/// <summary>Task V200-24 (A2): what <see cref="SaveStateManager.LoadChecked"/> did. Failed is never Empty: a state that is there but
/// cannot be loaded is reported as such. Old* = the state was from an older version and a copy of it was kept. Different* (review
/// follow-up 3) = from another core or version that cannot be shown to be older (a newer build, say); a copy was kept all the same.</summary>
public enum StateLoadResult { Empty, Loaded, Failed, OldLoaded, OldFailed, DifferentLoaded, DifferentFailed }

public sealed record SaveStateSlot(int Slot, DateTimeOffset SavedAt, string ThumbnailPath);
