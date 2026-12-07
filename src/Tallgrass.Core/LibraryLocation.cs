using System.Security.Cryptography;

namespace Tallgrass.Core;

/// <summary>Task V200-15: where the library folder is, and moving it. A moved library is named by one line in
/// <see cref="PointerFileName"/> in the app data folder (<c>%AppData%\Tallgrass</c>). With no pointer, an existing
/// <c>%AppData%\Tallgrass\Library</c> stays where it is (existing installs are never moved by themselves) and a new install uses
/// <c>%USERPROFILE%\Tallgrass\Library</c>, outside Roaming app data. All functions take their folders as arguments, so tests run on
/// scratch folders only.</summary>
public static class LibraryLocation
{
    public const string PointerFileName = "library-location.txt";

    public const string LibraryFolderName = "Library";

    /// <summary>The library when nothing has moved it: the old Roaming folder if it exists, else the user-profile folder.</summary>
    public static string Unmoved(string appHome, string userProfile, Func<string, bool> dirExists)
    {
        var old = Path.Combine(appHome, LibraryFolderName);
        return dirExists(old) ? old : Path.Combine(userProfile, "Tallgrass", LibraryFolderName);
    }

    /// <summary>The library folder: the pointer's folder when there is one, else <see cref="Unmoved"/>.</summary>
    public static string Resolve(string appHome, string userProfile, Func<string, bool> dirExists) =>
        ReadPointer(appHome) ?? Unmoved(appHome, userProfile, dirExists);

    /// <summary>Where profiles.json and the extra profiles' libraries live. V200-19 G1: wherever profiles already are (the app data
    /// folder first, then the user-profile Tallgrass folder), so a later move of the default library can never hide them; with no
    /// profiles yet, the app data folder when the old Roaming library is there, else the user-profile folder.
    /// Profiles do not follow a library move, on purpose: each extra profile is its own library in its own folder under this root,
    /// and Settings moves only the active default library. Moving them would be a move of several libraries at once (a separate job,
    /// with its own checks); keeping them put means a move never touches a library the player did not pick.</summary>
    public static string ProfilesRoot(string appHome, string userProfile, Func<string, bool> dirExists, Func<string, bool> fileExists)
    {
        var home = Path.Combine(userProfile, "Tallgrass");
        bool HasProfiles(string root) => fileExists(Path.Combine(root, ProfileStore.FileName)) || dirExists(Path.Combine(root, ProfileStore.ProfilesFolder));
        return HasProfiles(appHome) ? appHome
            : HasProfiles(home) ? home
            : dirExists(Path.Combine(appHome, LibraryFolderName)) ? appHome
            : home;
    }

    /// <summary>The file that keeps the previous pointer when a new one replaces it (V200-19 G1: a way back, by hand or by support).</summary>
    public const string PreviousPointerFileName = "library-location.previous.txt";

    /// <summary>True when a folder holds a Tallgrass library: its game list (library.json) or its settings (app-prefs.json, written on
    /// the first start). An empty folder, or someone else's folder at the same path, is not one.</summary>
    public static bool IsLibrary(string folder) =>
        File.Exists(Path.Combine(folder, "library.json")) || File.Exists(Path.Combine(folder, AppPrefsStore.FileName));

    /// <summary>Writes an empty game list into a folder that is not yet a library, so a later start sees a library there.</summary>
    public static void MarkAsLibrary(string folder)
    {
        if (!IsLibrary(folder))
        {
            VersionedJson.Write(Path.Combine(folder, "library.json"), new List<LibraryEntry>());
        }
    }

    /// <summary>V200-19 G1: runs a folder check that can block (a network path whose server is down) for at most
    /// <paramref name="limit"/>; a check that has not answered by then counts as false (not there).</summary>
    public static Func<string, bool> Bounded(Func<string, bool> check, TimeSpan limit) => path =>
    {
        var task = Task.Run(() => check(path));
        return task.Wait(limit) && task.Result;
    };

    /// <summary>The usual start-up bound for <see cref="Bounded"/>.</summary>
    public static readonly TimeSpan StartCheckLimit = TimeSpan.FromSeconds(3);

    /// <summary>The moved library's folder, or null when there is no pointer (or it does not hold a full path).</summary>
    public static string? ReadPointer(string appHome)
    {
        try
        {
            var path = Path.Combine(appHome, PointerFileName);
            if (!File.Exists(path))
            {
                return null;
            }

            var line = File.ReadAllText(path).Trim();
            return line.Length > 0 && Path.IsPathFullyQualified(line) ? line : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>V200-19 F2: the moved library when the pointer names a folder that is not there now (its drive is unplugged or the
    /// folder was renamed), else null. Start-up then shows "library not found" instead of an empty new library. V200-19 G1: also when
    /// the pointer file is there but cannot be read or does not hold a full path, and when the folder is there but holds no library
    /// (<paramref name="isLibrary"/>; another disk with the same drive letter, or a folder emptied by a sync tool). Null
    /// <paramref name="isLibrary"/> uses <see cref="IsLibrary"/>.</summary>
    public static MissingLibraryInfo? MissingMoved(string appHome, Func<string, bool> dirExists, Func<string, bool>? isLibrary = null)
    {
        var path = Path.Combine(appHome, PointerFileName);
        string line;
        try
        {
            if (!File.Exists(path))
            {
                return null;
            }

            line = File.ReadAllText(path).Trim();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new MissingLibraryInfo(path, MissingLibraryKind.PointerUnreadable);
        }

        if (line.Length == 0 || !Path.IsPathFullyQualified(line))
        {
            return new MissingLibraryInfo(path, MissingLibraryKind.PointerUnreadable);
        }

        return !dirExists(line) ? new MissingLibraryInfo(line, MissingLibraryKind.Gone)
            : !(isLibrary ?? IsLibrary)(line) ? new MissingLibraryInfo(line, MissingLibraryKind.NotALibrary)
            : null;
    }

    /// <summary>V200-19 F2: why a folder picked as "my library is here now" cannot be used, or null. A Tallgrass library (it has
    /// library.json) or an empty folder (the player chose to start again there) are fine; any other folder is refused.</summary>
    public static string? ChosenFolderProblem(string? folder)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(folder) || !Path.IsPathFullyQualified(folder) || !Directory.Exists(folder))
            {
                return "That folder cannot be opened. Pick a folder on a connected drive.";
            }

            return IsLibrary(folder) || !Directory.EnumerateFileSystemEntries(folder).Any()
                ? null
                : "That folder is not a Tallgrass library (it has no library.json). Pick the library folder, or an empty folder to start again.";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return "That folder cannot be read. Pick another folder.";
        }
    }

    /// <summary>Writes the pointer through a temporary file, so a crash leaves the old pointer or the new one, never half of one.</summary>
    public static void WritePointer(string appHome, string libraryRoot)
    {
        Directory.CreateDirectory(appHome);
        var path = Path.Combine(appHome, PointerFileName);
        if (ReadPointer(appHome) is { } old && !old.Equals(libraryRoot, StringComparison.OrdinalIgnoreCase))
        {
            File.Copy(path, Path.Combine(appHome, PreviousPointerFileName), overwrite: true); // V200-19 G1: the old place is kept
        }

        var temp = path + ".tmp";
        File.WriteAllText(temp, libraryRoot + Environment.NewLine);
        File.Move(temp, path, overwrite: true);
    }
}

/// <summary>V200-19 G1: why the moved library cannot be opened at start-up.</summary>
public enum MissingLibraryKind
{
    /// <summary>The pointer's folder is not there (drive unplugged, folder renamed, network path not answering).</summary>
    Gone,

    /// <summary>The folder is there but holds no Tallgrass library.</summary>
    NotALibrary,

    /// <summary>The pointer file could not be read or does not hold a full path; <see cref="MissingLibraryInfo.Folder"/> is that file.</summary>
    PointerUnreadable,
}

/// <summary>V200-19 G1: the moved library start-up could not open, and why.</summary>
public sealed record MissingLibraryInfo(string Folder, MissingLibraryKind Kind);

/// <summary>Task V200-15: progress of a library move: bytes and files copied, then checked.</summary>
public sealed record LibraryMoveProgress(string Stage, long DoneBytes, long TotalBytes);

/// <summary>What a library move did. <paramref name="Moved"/> false means the old library is untouched and still in use.</summary>
public sealed record LibraryMoveResult(bool Moved, string Message, bool OldLeftBehind = false);

/// <summary>Task V200-15: moves the library folder: copy everything, check every copied file (length and SHA-256), write the pointer,
/// then remove the old copy. V200-19: files that change during the move are copied again before the pointer moves, and an original
/// is deleted only while it still matches its checked copy (anything newer stays in the old folder). Anything that goes wrong before the pointer is written removes the partial copy and leaves the old
/// library exactly as it was.</summary>
public static class LibraryMove
{
    /// <summary>Head-room kept free on the target drive on top of the library's own size.</summary>
    public const long SpareBytes = 256L * 1024 * 1024;

    private static readonly EnumerationOptions AllFiles = new()
    {
        RecurseSubdirectories = true,
        AttributesToSkip = FileAttributes.ReparsePoint,
        IgnoreInaccessible = false,
    };

    /// <summary>Why the library cannot move from <paramref name="from"/> to <paramref name="to"/>, or null when it can.
    /// <paramref name="freeBytes"/> gives the free space of the drive holding a folder (null = unknown, not checked).</summary>
    public static string? Refusal(string from, string to, Func<string, long?> freeBytes)
    {
        try
        {
            return RefusalCore(from, to, freeBytes);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException
            or System.Security.SecurityException)
        {
            // V200-19 F2: a path Windows cannot use, or a folder that cannot be read, is a refusal, not a crash.
            return "That folder cannot be used (" + ex.Message.TrimEnd('.') + "). Pick another folder.";
        }
    }

    private static string? RefusalCore(string from, string to, Func<string, long?> freeBytes)
    {
        if (string.IsNullOrWhiteSpace(to) || !Path.IsPathFullyQualified(to))
        {
            return "Pick a folder on a drive, such as D:\\Games\\Tallgrass.";
        }

        var source = Path.TrimEndingDirectorySeparator(Path.GetFullPath(from));
        var target = Path.TrimEndingDirectorySeparator(Path.GetFullPath(to));
        if (!Directory.Exists(source))
        {
            return "The library folder is missing, so there is nothing to move.";
        }

        if (target.Equals(source, StringComparison.OrdinalIgnoreCase))
        {
            return "That is already the library folder.";
        }

        if (target.StartsWith(source + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
        {
            return "That folder is inside the library. Pick a folder outside it.";
        }

        if (File.Exists(target))
        {
            return "That is a file, not a folder.";
        }

        if (Directory.Exists(target) && Directory.EnumerateFileSystemEntries(target).Any())
        {
            return "That folder already has files in it. Pick an empty folder or make a new one.";
        }

        var need = SizeOf(source);
        if (freeBytes(target) is { } free && free < need + SpareBytes)
        {
            return $"The library needs {WholeLibraryBackup.Size(need + SpareBytes)} free there; that drive has {WholeLibraryBackup.Size(free)}.";
        }

        return null;
    }

    /// <summary>Total size of every file under a folder (0 when it is missing).</summary>
    public static long SizeOf(string folder) =>
        Directory.Exists(folder) ? Directory.EnumerateFiles(folder, "*", AllFiles).Sum(f => new FileInfo(f).Length) : 0;

    /// <summary>The free space of the drive holding <paramref name="folder"/>, or null when it cannot be read (a network path).</summary>
    public static long? FreeBytes(string folder)
    {
        try
        {
            var root = Path.GetPathRoot(Path.GetFullPath(folder));
            return string.IsNullOrEmpty(root) ? null : new DriveInfo(root).AvailableFreeSpace;
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    public static LibraryMoveResult Move(string from, string to, string appHome, IProgress<LibraryMoveProgress>? progress = null,
        Func<string, long?>? freeBytes = null, CancellationToken cancel = default)
    {
        ArgumentNullException.ThrowIfNull(appHome);
        if (Refusal(from, to, freeBytes ?? FreeBytes) is { } why)
        {
            return new LibraryMoveResult(false, why);
        }

        var source = Path.TrimEndingDirectorySeparator(Path.GetFullPath(from));
        var target = Path.TrimEndingDirectorySeparator(Path.GetFullPath(to));
        var targetExisted = Directory.Exists(target);
        // V200-19 F1: what each file looked like (length, last write) just before it was copied. A file is deleted from the old
        // folder only while it still looks exactly like the copy that was checked.
        var copied = new Dictionary<string, FileStamp>(StringComparer.OrdinalIgnoreCase);
        try
        {
            var files = Directory.EnumerateFiles(source, "*", AllFiles).ToList();
            var total = files.Sum(f => Math.Max(0, FileStamp.Of(f).Length));
            Directory.CreateDirectory(target);
            CopyFolders(source, target);
            CopyAndCheck(source, target, files, copied, progress, total, cancel);

            // Files added, changed or removed while the copy ran (a game dropped in, a settings write) are caught up before the
            // pointer moves; a library that keeps changing is not moved.
            for (var round = 0; ; round++)
            {
                cancel.ThrowIfCancellationRequested();
                var (changed, gone) = Differences(source, copied);
                if (changed.Count == 0 && gone.Count == 0)
                {
                    break;
                }

                if (round == CatchUpRounds)
                {
                    throw new InvalidDataException("files in the library kept changing while it moved; close anything using it and try again");
                }

                foreach (var rel in gone)
                {
                    File.Delete(Path.Combine(target, rel));
                    copied.Remove(rel);
                }

                CopyFolders(source, target);
                CopyAndCheck(source, target, changed, copied, progress, total, cancel);
            }

            progress?.Report(new LibraryMoveProgress("Checking", total, total));
            LibraryLocation.MarkAsLibrary(target); // V200-19 G1: start-up opens a moved folder only when it holds a library
            LibraryLocation.WritePointer(appHome, target);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or OperationCanceledException
            or ArgumentException or NotSupportedException or System.Security.SecurityException)
        {
            RemovePartialCopy(target, targetExisted);
            var reason = ex is OperationCanceledException ? "you stopped it" : ex.Message.TrimEnd('.');
            return new LibraryMoveResult(false, $"The library was not moved ({reason}). It is still in {source} and works as before.");
        }

        progress?.Report(new LibraryMoveProgress("Finishing", copied.Values.Sum(s => s.Length), copied.Values.Sum(s => s.Length)));
        var kept = RemoveCheckedOriginals(source, copied);
        return kept switch
        {
            0 => new LibraryMoveResult(true, $"Moved the library to {target}."),
            < 0 => new LibraryMoveResult(true,
                $"Moved the library to {target}. Some of the old folder {source} could not be removed; delete it after closing Tallgrass.", OldLeftBehind: true),
            _ => new LibraryMoveResult(true,
                $"Moved the library to {target}. {kept} file(s) changed at the last moment, so they were not deleted: they are still in the old folder {source}.",
                OldLeftBehind: true),
        };
    }

    /// <summary>How many times a move copies files that changed during it before it gives up (and moves nothing).</summary>
    public const int CatchUpRounds = 3;

    private readonly record struct FileStamp(long Length, DateTime LastWriteUtc)
    {
        public static FileStamp Of(string path)
        {
            var info = new FileInfo(path);
            return info.Exists ? new FileStamp(info.Length, info.LastWriteTimeUtc) : Missing;
        }

        /// <summary>A file that is gone (a settings temp file renamed away during the move).</summary>
        public static readonly FileStamp Missing = new(-1, default);
    }

    private static void CopyFolders(string source, string target)
    {
        foreach (var dir in Directory.EnumerateDirectories(source, "*", AllFiles))
        {
            Directory.CreateDirectory(Path.Combine(target, Path.GetRelativePath(source, dir)));
        }
    }

    /// <summary>Copies the files (stamping each just before its copy), then checks every copy against its original (length and SHA-256).</summary>
    private static void CopyAndCheck(string source, string target, IReadOnlyList<string> files, Dictionary<string, FileStamp> copied,
        IProgress<LibraryMoveProgress>? progress, long total, CancellationToken cancel)
    {
        long done = 0;
        foreach (var file in files)
        {
            cancel.ThrowIfCancellationRequested();
            progress?.Report(new LibraryMoveProgress("Copying", done, total));
            var rel = Path.GetRelativePath(source, file);
            var stamp = FileStamp.Of(file);
            if (stamp == FileStamp.Missing)
            {
                continue; // gone since the list was taken: nothing to copy
            }

            File.Copy(file, Path.Combine(target, rel), overwrite: true);
            copied[rel] = stamp;
            done += stamp.Length;
        }

        done = 0;
        foreach (var file in files)
        {
            cancel.ThrowIfCancellationRequested();
            progress?.Report(new LibraryMoveProgress("Checking", done, total));
            var rel = Path.GetRelativePath(source, file);
            if (!copied.TryGetValue(rel, out var stamp) || FileStamp.Of(file) != stamp)
            {
                continue; // gone, or changed since its copy: the catch-up pass deals with it
            }

            if (!SameContent(file, Path.Combine(target, rel)))
            {
                throw new InvalidDataException($"the copy of {Path.GetFileName(file)} does not match the original");
            }

            done += stamp.Length;
        }
    }

    /// <summary>Files now in the old folder that are new or no longer look like their checked copy, and copied files now gone.</summary>
    private static (List<string> Changed, List<string> Gone) Differences(string source, Dictionary<string, FileStamp> copied)
    {
        var now = Directory.EnumerateFiles(source, "*", AllFiles).ToList();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var changed = new List<string>();
        foreach (var file in now)
        {
            var rel = Path.GetRelativePath(source, file);
            seen.Add(rel);
            if (!copied.TryGetValue(rel, out var stamp) || stamp != FileStamp.Of(file))
            {
                changed.Add(file);
            }
        }

        return (changed, [.. copied.Keys.Where(rel => !seen.Contains(rel))]);
    }

    /// <summary>Deletes from the old folder only the files that still look exactly like their checked copy, then its empty folders.
    /// Returns how many files were kept because they changed or appeared after the last check (-1 when a delete failed).</summary>
    private static int RemoveCheckedOriginals(string source, Dictionary<string, FileStamp> copied)
    {
        var kept = 0;
        var failed = false;
        try
        {
            foreach (var file in Directory.EnumerateFiles(source, "*", AllFiles).ToList())
            {
                if (copied.TryGetValue(Path.GetRelativePath(source, file), out var stamp) && stamp == FileStamp.Of(file))
                {
                    try
                    {
                        // V200-19 I3: no writer can open the file between this last check and the delete (one already open fails the
                        // open, so the file is kept).
                        using (new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Delete))
                        {
                            if (stamp != FileStamp.Of(file))
                            {
                                kept++;
                                continue;
                            }

                            File.Delete(file);
                        }
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                    {
                        failed = true;
                    }
                }
                else
                {
                    kept++;
                }
            }

            foreach (var dir in Directory.EnumerateDirectories(source, "*", AllFiles).OrderByDescending(d => d.Length).Append(source))
            {
                try
                {
                    if (!Directory.EnumerateFileSystemEntries(dir).Any())
                    {
                        Directory.Delete(dir);
                    }
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    failed = true;
                }
            }

            failed |= Directory.Exists(source);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            failed = true;
        }

        return kept > 0 ? kept : failed ? -1 : 0;
    }

    private static bool SameContent(string a, string b)
    {
        var fa = new FileInfo(a);
        var fb = new FileInfo(b);
        if (!fb.Exists || fa.Length != fb.Length)
        {
            return false;
        }

        using var sa = fa.OpenRead();
        using var sb = fb.OpenRead();
        return SHA256.HashData(sa).AsSpan().SequenceEqual(SHA256.HashData(sb));
    }

    /// <summary>The target was empty (or missing) before the move, so everything in it now is the partial copy.</summary>
    private static void RemovePartialCopy(string target, bool targetExisted)
    {
        try
        {
            if (!Directory.Exists(target))
            {
                return;
            }

            if (targetExisted)
            {
                foreach (var entry in new DirectoryInfo(target).EnumerateFileSystemInfos())
                {
                    if (entry is DirectoryInfo d)
                    {
                        d.Delete(recursive: true);
                    }
                    else
                    {
                        entry.Delete();
                    }
                }
            }
            else
            {
                Directory.Delete(target, recursive: true);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Best effort: the old library is untouched either way.
        }
    }
}
