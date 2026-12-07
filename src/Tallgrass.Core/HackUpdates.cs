using System.Globalization;
using System.Security.Cryptography;

namespace Tallgrass.Core;

public enum HackUpdateStatus
{
    /// <summary>The new version is in the library; the old one is kept beside it (hidden) for roll back.</summary>
    Updated,

    /// <summary>The patch gives exactly the version already installed; nothing changed.</summary>
    SameVersion,

    /// <summary>The patch gives a version the library already holds (an older one kept for roll back); nothing changed.</summary>
    AlreadyInLibrary,

    /// <summary>The tile is not a patched hack linked to a base game (an official game, or a hack added as a ready-made ROM).</summary>
    NotAPatchedHack,

    /// <summary>The base game the hack was built on is no longer in the library.</summary>
    BaseMissing,

    /// <summary>The base game's file no longer matches the copy the hack was built on.</summary>
    BaseChanged,

    /// <summary>The catalogue knows the patch as a different hack.</summary>
    DifferentHack,

    /// <summary>The patch was made for another base game.</summary>
    WrongBase,

    /// <summary>Not a valid IPS, UPS or BPS patch, or it failed while being applied.</summary>
    BadPatch,

    /// <summary>The save could not be backed up, so nothing else was done.</summary>
    BackupFailed,
}

public enum SaveVerdict
{
    /// <summary>The author says saves from the old version work on the new one.</summary>
    Compatible,

    /// <summary>The author lists the versions whose saves work, and the old version is not one of them.</summary>
    Incompatible,

    /// <summary>Nobody has said; the save may or may not work.</summary>
    Unknown,
}

public sealed record HackUpdateResult(
    HackUpdateStatus Status,
    LibraryEntry? Entry,
    SaveVerdict Verdict,
    bool SaveCarried,
    string? BackupFolder,
    string Message);

public enum RollBackStatus
{
    RolledBack,
    NothingToRollBack,
    Failed,
}

public sealed record RollBackResult(RollBackStatus Status, LibraryEntry? Restored, string? KeptFolder, string Message);

/// <summary>Task V12-5: "Update" on a hack tile. A newer patch is applied to the same verified base the hack was built on; the
/// new version joins the library beside the old one (<see cref="LibraryEntry.PreviousSha256"/> links them and the shelves show
/// only the newest), the old version's save is backed up to <c>hack-backups\</c> before anything else, and it is copied to the
/// new version when the author says saves carry over (or the user agrees when that is not known). The old version's own files
/// are never changed, so <see cref="RollBack"/> is one step: the newer version's files move to <c>hack-backups\</c> and the old
/// tile is back as it was.</summary>
public static class HackUpdates
{
    public const string BackupFolderName = "hack-backups";

    private static readonly string[] SaveFileExtensions = [".sav", ".rtc"];

    /// <summary>Hack versions a newer version has replaced: kept for roll back, not shown on the shelves.</summary>
    public static IReadOnlyList<LibraryEntry> Current(IEnumerable<LibraryEntry> entries)
    {
        var all = entries.ToList();
        var replaced = all.Where(e => e.PreviousSha256 is not null).Select(e => e.PreviousSha256!).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return all.Where(e => !e.IsHack || !replaced.Contains(e.Sha256)).ToList();
    }

    /// <summary>The version <paramref name="entry"/> replaced, if it is still in the library.</summary>
    public static LibraryEntry? Previous(LibraryEntry entry, IEnumerable<LibraryEntry> manifest) =>
        entry.PreviousSha256 is { } prev
            ? manifest.FirstOrDefault(e => e.IsHack && string.Equals(e.Sha256, prev, StringComparison.OrdinalIgnoreCase))
            : null;

    /// <summary>Whether a save from <paramref name="from"/> works on <paramref name="to"/>, as far as the catalogue says.</summary>
    public static SaveVerdict Verdict(HackRecord? from, HackRecord? to)
    {
        if (from?.UsableVersion is not { } old || to is null || to.SavesFromList.Count == 0 || !SameHack(from, to))
        {
            return SaveVerdict.Unknown;
        }

        return to.SavesFromList.Any(v => SameVersion(v, old)) ? SaveVerdict.Compatible : SaveVerdict.Incompatible;
    }

    public static HackUpdateResult Update(
        string libraryRoot,
        LibraryEntry current,
        string patchPath,
        Func<SaveVerdict, string, bool>? carryUnsureSave = null,
        HackCatalogue? catalogue = null,
        Func<DateTimeOffset>? clock = null)
    {
        ArgumentNullException.ThrowIfNull(libraryRoot);
        ArgumentNullException.ThrowIfNull(current);
        ArgumentNullException.ThrowIfNull(patchPath);
        catalogue ??= HackCatalogue.ForLibrary(libraryRoot);
        var now = (clock ?? (() => DateTimeOffset.Now))();
        var patchName = Path.GetFileName(patchPath);

        HackUpdateResult Fail(HackUpdateStatus status, string message) =>
            new(status, null, SaveVerdict.Unknown, false, null, message);

        var importer = new LibraryImporter(libraryRoot);
        var manifest = importer.ReadManifest();
        if (!current.IsHack || current.BaseSha256 is null)
        {
            return Fail(HackUpdateStatus.NotAPatchedHack,
                $"{current.Title} was not made from a patch in Tallgrass, so it has no base game to update from. Use \"Add a ROM hack\" instead.");
        }

        var baseEntry = manifest.FirstOrDefault(e => !e.IsHack && string.Equals(e.Sha256, current.BaseSha256, StringComparison.OrdinalIgnoreCase));
        var basePath = baseEntry is null ? null : Path.Combine(libraryRoot, baseEntry.LibraryFileName);
        if (baseEntry is null || !File.Exists(basePath))
        {
            return Fail(HackUpdateStatus.BaseMissing, baseEntry is null
                ? $"The game {current.Title} was built on is no longer in your library. Add that original game again, then update."
                : $"The file for {baseEntry.Title}, the game {current.Title} was built on, is missing from the library folder. Put it back there under the name {baseEntry.LibraryFileName}, then update.");
        }

        // The verified base: the very file the hack was built from, byte for byte.
        if (!string.Equals(HashFile(basePath!), baseEntry.Sha256, StringComparison.OrdinalIgnoreCase)
            || RomInfo.ReadRom(basePath!) is not { } baseRom)
        {
            return Fail(HackUpdateStatus.BaseChanged,
                $"The file for {baseEntry.Title} has changed since {current.Title} was made from it, so it cannot be trusted as the base. Put the original file back in the library folder under the name {baseEntry.LibraryFileName}, then update.");
        }

        byte[] patch;
        PatchInfo info;
        try
        {
            patch = RomPatcher.ReadPatchFile(patchPath);
            info = RomPatcher.Inspect(patch);
        }
        catch (PatchException ex)
        {
            return Fail(HackUpdateStatus.BadPatch, $"{patchName}: {ex.Message}");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return Fail(HackUpdateStatus.BadPatch, $"{patchName} could not be read ({ex.Message}). Nothing was changed.");
        }

        var oldRecord = RecordFor(current, catalogue);
        var oldHack = oldRecord ?? catalogue.FindById(current.HackId); // any version of the same hack names it
        var newRecord = catalogue.FindByPatch(patch);
        if (oldHack is not null && newRecord is not null && !SameHack(oldHack, newRecord))
        {
            return Fail(HackUpdateStatus.DifferentHack,
                $"{patchName} is {newRecord.DisplayTitle}, not a new version of {LibraryTitles.ForHack(oldHack.Name)}. Use \"Add a ROM hack\" to add it as a game of its own.");
        }

        var baseCrc = RomHashes.Crc32(baseRom.Bytes);
        // IPS and xdelta carry no base checksum (an xdelta names only the least it reads from), so the catalogue names it.
        var carriesNoCrc = info.Format is PatchFormat.Ips or PatchFormat.Vcdiff;
        var wantCrc = carriesNoCrc ? newRecord?.BaseGame.Crc : info.SourceCrc32;
        if ((wantCrc is { } want && want != baseCrc)
            || (info.Format == PatchFormat.Vcdiff && info.SourceSize > baseRom.Bytes.Length)
            || (!carriesNoCrc && info.SourceSize != baseRom.Bytes.Length))
        {
            var needs = newRecord?.BaseGame.FriendlyName ?? (wantCrc is { } c ? catalogue.NameForBaseCrc(c) : null);
            return Fail(HackUpdateStatus.WrongBase,
                $"{patchName} was made for {needs ?? "a different game"}, but {current.Title} is built on {HackCatalogue.FriendlyGameName(baseEntry.Title)}. "
                + "Use \"Add a ROM hack\" if it is a different hack.");
        }

        byte[] patched;
        try
        {
            patched = RomPatcher.Apply(patch, baseRom.Bytes);
        }
        catch (PatchException ex)
        {
            return Fail(HackUpdateStatus.BadPatch, $"{patchName}: {ex.Message}");
        }
        var newSha = Convert.ToHexString(SHA256.HashData(patched));
        if (string.Equals(newSha, current.Sha256, StringComparison.OrdinalIgnoreCase))
        {
            return Fail(HackUpdateStatus.SameVersion, $"{current.Title} is already this version; nothing changed.");
        }

        if (manifest.FirstOrDefault(e => string.Equals(e.Sha256, newSha, StringComparison.OrdinalIgnoreCase)) is { } existing)
        {
            return Fail(HackUpdateStatus.AlreadyInLibrary,
                $"That version ({existing.Title}) is already in your library. To go back to an older version, use \"Roll back\".");
        }

        // Back up first: nothing below runs unless the old version's save is safe in hack-backups\.
        var oldRom = Path.Combine(libraryRoot, current.LibraryFileName);
        string? backup;
        try
        {
            backup = BackUpSaves(libraryRoot, oldRom, "before update", now);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return Fail(HackUpdateStatus.BackupFailed, $"Could not back up the save of {current.Title} ({ex.Message}), so nothing was changed.");
        }

        var stem = Path.GetFileNameWithoutExtension(patchName);
        var title = newRecord?.DisplayTitle ?? LibraryTitles.ForPatch(stem);
        var scratch = Directory.CreateTempSubdirectory("tallgrass-hack-update-").FullName;
        LibraryEntry entry;
        try
        {
            var romPath = Path.Combine(scratch, stem + Path.GetExtension(baseRom.Name));
            AtomicFile.WriteAllBytes(romPath, patched);
            var imported = importer.Import(romPath, _ => false, skipIfAlreadyImported: true,
                hack: new HackContext(title, baseEntry, newRecord?.Id ?? current.HackId, current.Sha256));
            if (imported.Status != ImportStatus.Imported)
            {
                return Fail(HackUpdateStatus.BadPatch, $"{patchName}: the new version could not be added.");
            }

            entry = imported.Entry!;
        }
        finally
        {
            TryDeleteScratch(scratch);
        }

        var verdict = Verdict(oldRecord, newRecord);
        var newRom = Path.Combine(libraryRoot, entry.LibraryFileName);
        var hasSave = SaveFileState.HasProgress(LibrarySavePaths.BatterySavePath(oldRom));
        var versions = $"{current.Title} to {entry.Title}";
        var why = verdict == SaveVerdict.Incompatible
            ? $"The author says saves from {current.Title} do not work on {entry.Title}."
            : $"It is not known whether saves from {current.Title} work on {entry.Title}.";

        var carry = hasSave && (verdict == SaveVerdict.Compatible || (carryUnsureSave?.Invoke(verdict, why) ?? false));
        if (carry)
        {
            try
            {
                foreach (var ext in SaveFileExtensions)
                {
                    var from = Path.ChangeExtension(oldRom, ext);
                    if (File.Exists(from))
                    {
                        File.Copy(from, Path.ChangeExtension(newRom, ext), overwrite: true);
                    }
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // The new version is already shelved; the old save was only copied from, so nothing is lost.
                return new HackUpdateResult(HackUpdateStatus.Updated, entry, verdict, false, backup,
                    $"Updated {versions}, but the save could not be copied across ({ex.Message}). It is still with the old version (and a backup is kept); roll back to keep playing it.");
            }
        }

        var hasStates = SaveItems(oldRom).Any(p => p.EndsWith(".states", StringComparison.OrdinalIgnoreCase));

        var message = !hasSave
            ? $"Updated {versions}. The old version is kept; right-click the tile to roll back."
                + (hasStates ? " Its save states stay with the old version; the new one starts fresh." : "")
            : carry
                ? $"Updated {versions}. Your save came across (a backup is kept); right-click the tile to roll back."
                : $"Updated {versions}. {why} Your save stays with the old version (and a backup is kept), so {entry.Title} starts fresh; roll back to keep playing it.";
        return new HackUpdateResult(HackUpdateStatus.Updated, entry, verdict, carry, backup, message);
    }

    private static void TryDeleteScratch(string dir)
    {
        try
        {
            Directory.Delete(dir, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }

    /// <summary>Makes the version <paramref name="entry"/> replaced the current one again. The newer version's ROM, save, states
    /// and history move to <c>hack-backups\</c> (nothing is deleted) and it leaves the library list.</summary>
    public static RollBackResult RollBack(string libraryRoot, LibraryEntry entry, Func<DateTimeOffset>? clock = null)
    {
        ArgumentNullException.ThrowIfNull(libraryRoot);
        ArgumentNullException.ThrowIfNull(entry);
        return StateLock.Run(LibraryImporter.ManifestPathFor(libraryRoot), () => RollBackLocked(libraryRoot, entry, clock));
    }

    private static RollBackResult RollBackLocked(string libraryRoot, LibraryEntry entry, Func<DateTimeOffset>? clock)
    {
        var now = (clock ?? (() => DateTimeOffset.Now))();
        var importer = new LibraryImporter(libraryRoot);
        var manifest = importer.ReadManifest();
        var previous = Previous(entry, manifest);
        if (previous is null || !manifest.Any(e => string.Equals(e.Sha256, entry.Sha256, StringComparison.OrdinalIgnoreCase)))
        {
            return new RollBackResult(RollBackStatus.NothingToRollBack, null, null, $"{entry.Title} has no earlier version to go back to.");
        }

        var rom = Path.Combine(libraryRoot, entry.LibraryFileName);
        string kept;
        try
        {
            kept = MoveAside(libraryRoot, rom, "rolled back", now);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new RollBackResult(RollBackStatus.Failed, null, null, $"Could not roll back {entry.Title}: {ex.Message}");
        }

        importer.WriteManifest(manifest.Where(e => !string.Equals(e.Sha256, entry.Sha256, StringComparison.OrdinalIgnoreCase)).ToList());
        return new RollBackResult(RollBackStatus.RolledBack, previous, kept,
            $"Rolled back to {previous.Title}. {entry.Title} and its save are kept in {BackupFolderName}.");
    }

    /// <summary>Copies a game's .sav, .rtc, save states and save history into a new <c>hack-backups\</c> folder. Null when the
    /// game has none of them (nothing to protect).</summary>
    internal static string? BackUpSaves(string libraryRoot, string romPath, string why, DateTimeOffset now)
    {
        var items = SaveItems(romPath).ToList();
        if (items.Count == 0)
        {
            return null;
        }

        var dest = NewFolder(libraryRoot, romPath, why, now);
        try
        {
            foreach (var item in items)
            {
                var target = Path.Combine(dest, Path.GetFileName(item));
                if (Directory.Exists(item))
                {
                    CopyDirectory(item, target);
                }
                else
                {
                    File.Copy(item, target);
                }
            }
        }
        catch
        {
            Directory.Delete(dest, recursive: true);
            throw;
        }

        return dest;
    }

    private static string MoveAside(string libraryRoot, string romPath, string why, DateTimeOffset now)
    {
        var dest = NewFolder(libraryRoot, romPath, why, now);
        foreach (var item in SaveItems(romPath).Prepend(romPath).Where(p => File.Exists(p) || Directory.Exists(p)))
        {
            var target = Path.Combine(dest, Path.GetFileName(item));
            if (Directory.Exists(item))
            {
                Directory.Move(item, target);
            }
            else
            {
                File.Move(item, target);
            }
        }

        return dest;
    }

    private static IEnumerable<string> SaveItems(string romPath)
    {
        foreach (var path in new[]
                 {
                     LibrarySavePaths.BatterySavePath(romPath), LibrarySavePaths.RtcStatePath(romPath),
                     LibrarySavePaths.SaveStateFolder(romPath), LibrarySavePaths.HistoryFolder(romPath),
                 })
        {
            if (File.Exists(path) || Directory.Exists(path))
            {
                yield return path;
            }
        }
    }

    private static string NewFolder(string libraryRoot, string romPath, string why, DateTimeOffset now)
    {
        var name = $"{now.ToString("yyyy-MM-dd HHmmss", CultureInfo.InvariantCulture)} {Path.GetFileNameWithoutExtension(romPath)} ({why})";
        var dest = Path.Combine(libraryRoot, BackupFolderName, name);
        for (var i = 2; Directory.Exists(dest); i++)
        {
            dest = Path.Combine(libraryRoot, BackupFolderName, $"{name} {i}");
        }

        Directory.CreateDirectory(dest);
        return dest;
    }

    private static void CopyDirectory(string source, string dest)
    {
        Directory.CreateDirectory(dest);
        foreach (var file in Directory.EnumerateFiles(source))
        {
            File.Copy(file, Path.Combine(dest, Path.GetFileName(file)));
        }

        foreach (var dir in Directory.EnumerateDirectories(source))
        {
            CopyDirectory(dir, Path.Combine(dest, Path.GetFileName(dir)));
        }
    }

    /// <summary>The catalogue record of exactly this installed version: same id and the record's own title. A version the
    /// catalogue does not list keeps its hack's id (for author and tags) but has no record, so nothing is assumed about it.</summary>
    internal static HackRecord? RecordFor(LibraryEntry entry, HackCatalogue catalogue) =>
        catalogue.Records.FirstOrDefault(r => string.Equals(r.Id, entry.HackId, StringComparison.OrdinalIgnoreCase) && r.DisplayTitle == entry.Title);

    private static bool SameHack(HackRecord a, HackRecord b) =>
        string.Equals(a.Id, b.Id, StringComparison.OrdinalIgnoreCase) || string.Equals(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);

    private static bool SameVersion(string a, string b) =>
        string.Equals(a.Trim().TrimStart('v', 'V'), b.Trim().TrimStart('v', 'V'), StringComparison.OrdinalIgnoreCase);

    private static string HashFile(string path)
    {
        using var s = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(s));
    }
}
