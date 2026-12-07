using PKHeX.Core;

namespace Tallgrass.Core;

/// <summary>Task V114-2: what a save health check found. <see cref="Line"/> is the plain-English sentence for the page.</summary>
public enum SaveHealthState
{
    Ok,
    ChecksumBad,
    WrongSize,
    Unreadable,

    /// <summary>The file is all zeros or all 0xFF: a game that has not saved yet. Not a problem.</summary>
    Blank,
}

/// <summary>One save's result. <see cref="CanRepair"/> is true only for a Gen 1-5 save whose checksum does not match.</summary>
public sealed record SaveHealthReport(string Path, SaveHealthState State, string Line, bool CanRepair)
{
    public bool IsProblem => State is SaveHealthState.ChecksumBad or SaveHealthState.WrongSize or SaveHealthState.Unreadable;
}

public sealed record SaveRepairResult(bool Ok, string Message, SaveVersion? Backup);

/// <summary>Task V114-2 (design: knowledge/library-care.md (a)): read-only health checks for a game's save and an optional
/// checksum repair. Gen 1-5 saves (.sav) are checked through PKHeX's checksum code; a 3DS .3dsave is only checked to open as
/// a pack with a main save inside (Tallgrass cannot check a 3DS save's contents). <see cref="Check"/> and <see cref="Scan"/>
/// never write. <see cref="Repair"/> fixes the checksum number only: it backs the file up into the game's save history
/// first, writes atomically, reads the file back and puts the original back if the read-back is not healthy.</summary>
public static class SaveHealth
{
    private static readonly long[] KnownSizes = [0x8000, 0x10000, 0x20000, 0x40000, 0x80000, 0x100000];

    /// <summary>Checks one save file. <paramref name="loadSave"/> lets a test pin the PKHeX loader (default: SaveUtil detection).</summary>
    public static SaveHealthReport Check(string savePath, Func<byte[], SaveFile?>? loadSave = null)
    {
        byte[] bytes;
        try
        {
            bytes = File.ReadAllBytes(savePath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new(savePath, SaveHealthState.Unreadable, "The save file could not be opened (another program may be using it).", false);
        }

        if (string.Equals(Path.GetExtension(savePath), ThreeDsSaveSync.Extension, StringComparison.OrdinalIgnoreCase))
        {
            return CheckPack(savePath);
        }

        if (bytes.Length == 0)
        {
            return new(savePath, SaveHealthState.Unreadable, "The save file is empty.", false);
        }

        if (IsBlank(bytes))
        {
            return new(savePath, SaveHealthState.Blank, "No save data yet: the game has not saved here.", false);
        }

        SaveFile? sav;
        try
        {
            sav = loadSave is not null ? loadSave((byte[])bytes.Clone()) : SaveUtil.TryGetSaveFile((byte[])bytes.Clone(), out var found) ? found : null;
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or IndexOutOfRangeException)
        {
            sav = null;
        }

        if (sav is null)
        {
            return Array.IndexOf(KnownSizes, (long)bytes.Length) < 0
                ? new(savePath, SaveHealthState.WrongSize, "The file is the wrong size for a Pokémon save, so the game would not accept it.", false)
                : new(savePath, SaveHealthState.Unreadable, "Tallgrass could not read this file as a Pokémon save.", false);
        }

        bool valid;
        try
        {
            valid = sav.ChecksumsValid;
        }
        catch (ArgumentOutOfRangeException)
        {
            return new(savePath, SaveHealthState.Unreadable, "The save's data is damaged in a way Tallgrass cannot read.", false);
        }

        return valid
            ? new(savePath, SaveHealthState.Ok, "The save looks healthy.", false)
            : new(savePath, SaveHealthState.ChecksumBad, "The save's checksum does not match, so the game may refuse it or show a damaged-save message."
                + (sav is SAV3 or SAV4 or SAV5 ? " " + TwoCopiesNote : ""), IsRepairable(sav));
    }

    /// <summary>Checks every game's save in the library. Games with no save file yet are left out. Read-only. <paramref name="loadSave"/> pins the PKHeX loader for tests.</summary>
    public static IReadOnlyList<SaveHealthReport> Scan(string libraryRoot, Func<byte[], SaveFile?>? loadSave = null)
    {
        var reports = new List<SaveHealthReport>();
        foreach (var entry in new LibraryImporter(libraryRoot).ReadManifest())
        {
            var rom = Path.Combine(libraryRoot, entry.LibraryFileName);
            var save = entry.System == GameSystem.Nintendo3DS ? ThreeDsSaveSync.PackPath(rom) : LibrarySavePaths.BatterySavePath(rom);
            if (File.Exists(save))
            {
                reports.Add(Check(save, loadSave));
            }
        }

        return reports;
    }

    /// <summary>Repairs a bad checksum on a Gen 1-5 save. <paramref name="history"/> receives the backup first. A running game
    /// is refused when <paramref name="isGameRunning"/> says so. This fixes the number the game checks, not the contents.</summary>
    public static SaveRepairResult Repair(string savePath, SaveHistory history, Func<bool>? isGameRunning = null, Func<byte[], SaveFile?>? loadSave = null)
    {
        ArgumentNullException.ThrowIfNull(history);
        if (isGameRunning?.Invoke() == true)
        {
            return new(false, "Close the game first: its save must not be changed while it is open.", null);
        }

        var before = Check(savePath, loadSave);
        if (before.State != SaveHealthState.ChecksumBad)
        {
            return new(false, before.State == SaveHealthState.Ok ? "Nothing to repair: the checksum is fine." : "This save cannot be repaired by Tallgrass: " + before.Line, null);
        }

        if (!before.CanRepair)
        {
            return new(false, "Tallgrass can only repair the checksum of a Game Boy, GBA or DS save.", null);
        }

        var original = File.ReadAllBytes(savePath);
        SaveFile? sav = loadSave is not null ? loadSave((byte[])original.Clone()) : SaveUtil.TryGetSaveFile((byte[])original.Clone(), out var found) ? found : null;
        if (sav is null)
        {
            return new(false, "Tallgrass could not read this file as a Pokémon save.", null);
        }

        byte[] fixedBytes;
        try
        {
            fixedBytes = sav.Write(BinaryExportSetting.None).ToArray();
        }
        catch (ArgumentOutOfRangeException)
        {
            return new(false, "The save's data is damaged in a way Tallgrass cannot repair.", null);
        }

        if (fixedBytes.Length != original.Length)
        {
            return new(false, "Repairing would change the size of the file, so nothing was changed.", null);
        }

        var backup = history.SnapshotSaveEnd(savePath);
        if (backup is null)
        {
            return new(false, "The backup could not be made, so nothing was changed.", null);
        }

        try
        {
            AtomicFile.WriteAllBytes(savePath, fixedBytes);
            var after = Check(savePath, loadSave);
            if (after.State == SaveHealthState.Ok)
            {
                return new(true, "The checksum was repaired. The old file is kept in the save history.", backup);
            }

            AtomicFile.WriteAllBytes(savePath, original);
            return new(false, "The repair did not read back as healthy, so the original save was put back.", backup);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            try
            {
                AtomicFile.WriteAllBytes(savePath, original);
            }
            catch (Exception inner) when (inner is IOException or UnauthorizedAccessException)
            {
                return new(false, $"The repair failed and the original could not be put back ({inner.Message}); restore the newest version from the save history.", backup);
            }

            return new(false, $"The repair failed ({ex.Message}); the original save was put back.", backup);
        }
    }

    private static SaveHealthReport CheckPack(string packPath)
    {
        try
        {
            var main = ThreeDsSaveSync.ReadMainSave(packPath);
            return main is { Length: > 0 }
                ? new(packPath, SaveHealthState.Ok, "The 3DS save file opens. Tallgrass cannot check the save's contents for 3DS games.", false)
                : new(packPath, SaveHealthState.Unreadable, "The 3DS save file opens but has no main save inside.", false);
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            return new(packPath, SaveHealthState.Unreadable, "The 3DS save file is damaged and cannot be opened.", false);
        }
    }

    /// <summary>Gen 3-5 games keep two copies of the save and fall back to the older one when the newest is bad; a repaired checksum stops that fallback (V114-10 S3).</summary>
    public const string TwoCopiesNote = "This game keeps two copies of its save and may fall back to the older one by itself; a repair can stop that, so try Restore this backup first.";

    private static bool IsRepairable(SaveFile sav) => sav is SAV1 or SAV2 or SAV3 or SAV4 or SAV5;

    private static bool IsBlank(byte[] bytes) => bytes.AsSpan().IndexOfAnyExcept((byte)0x00) < 0 || bytes.AsSpan().IndexOfAnyExcept((byte)0xFF) < 0;
}
