using System.Security.Cryptography;
using System.Text.Json;

namespace Tallgrass.Core;

/// <summary>Task V114-4: one file in a whole-library backup (path relative to the library, forward slashes).</summary>
public sealed record WholeBackupFile(string Path, long Size, string Sha256);

/// <summary>Task V114-4: manifest.json of a whole-library backup, written after every file and before the .complete marker.</summary>
public sealed record WholeBackupManifest(int Version, DateTimeOffset Created, string AppVersion, string LibraryName, bool RomsIncluded, List<WholeBackupFile> Files);

public sealed record BackupProgress(int Done, int Total, string Current);

public sealed record WholeBackupResult(bool Ok, string Message, string? Folder, int Files, long Bytes);

/// <summary>What a backup folder is: <see cref="Ok"/> only when it is complete and every file matches its manifest hash.</summary>
public sealed record WholeBackupCheck(bool Ok, string Message, WholeBackupManifest? Manifest);

public sealed record WholeBackupInfo(string Folder, string Name, bool Complete, DateTimeOffset? Created, int Files, bool RomsIncluded);

/// <summary>Task V114-4 (design: knowledge/library-care.md (d)): a disaster copy of the whole library to a folder the person picks (a USB stick or
/// a local folder). A plain folder tree plus manifest.json (every file's size and SHA-256) and a .complete marker written last, so it can be
/// checked by eye and by hash. Saves, save states, save history in full, Tallgrass's own JSON and covers always go in; game files (ROMs) only
/// when asked. Cloud-sync folders, a target inside the library and junctions are refused. A restore verifies the whole backup first, keeps
/// a safety copy of saves and settings in the library backups folder, then copies and reads every file back. Never writes into the library on Create.</summary>
public static class WholeLibraryBackup
{
    public const string FolderPrefix = "Tallgrass backup ";

    /// <summary>Task V136-1: the prefix of backups the app makes by itself. Pruning removes only these, so a backup the person made by hand in the same folder is never deleted.</summary>
    public const string AutoFolderPrefix = "Tallgrass auto backup ";

    public const string ManifestName = "manifest.json";
    public const int ManifestVersion = 1;

    private const string Complete = ".complete";
    private static readonly string[] SkippedFolders = [LibraryBackup.FolderName, HackUpdates.BackupFolderName, SaveSync.BackupFolderName];
    private static readonly string[] ScratchExtensions = [".tmp", ".part", ".sync-part", ".restore-part"];
    private static readonly string[] RomExtensions = [.. LibraryImportBatch.PickerExtensions, ".cia", ".3dsx"];
    private static readonly string[] CloudStarts = ["onedrive", "dropbox", "google drive", "googledrive", "icloud", "megasync", "pcloud"];
    private static readonly string[] CloudExact = ["box", "box sync", "mega"];
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    /// <summary>Why <paramref name="target"/> cannot hold a backup of <paramref name="libraryRoot"/>, or null when it can.</summary>
    public static string? Refusal(string libraryRoot, string target)
    {
        if (string.IsNullOrWhiteSpace(target))
        {
            return "Pick a folder for the backup first.";
        }

        string full, root;
        try
        {
            full = Normalise(target);
            root = Normalise(libraryRoot);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return $"\"{target}\" is not a folder path.";
        }

        if (full.StartsWith(root, StringComparison.OrdinalIgnoreCase) || root.StartsWith(full, StringComparison.OrdinalIgnoreCase))
        {
            return "The backup folder must be outside the Tallgrass library (and must not contain it). Pick a USB stick or another folder on this PC.";
        }

        if (CloudFolder(full) is { } cloud)
        {
            return $"\"{cloud}\" looks like a cloud-sync folder. Backups stay local: pick a local folder or a USB stick.";
        }

        for (var dir = full; dir is not null; dir = Path.GetDirectoryName(dir))
        {
            if (Directory.Exists(dir) && new DirectoryInfo(dir).Attributes.HasFlag(FileAttributes.ReparsePoint))
            {
                return "That folder is a shortcut (a junction or symbolic link), so Tallgrass cannot tell where the backup would really go. Pick the real folder.";
            }
        }

        return null;
    }

    /// <summary>The cloud-sync folder name a path runs through (OneDrive, Dropbox, Google Drive, iCloud, Box, MEGA, pCloud), or null.</summary>
    internal static string? CloudFolder(string fullPath)
    {
        foreach (var variable in new[] { "OneDrive", "OneDriveConsumer", "OneDriveCommercial" })
        {
            if (Environment.GetEnvironmentVariable(variable) is { Length: > 3 } od
                && fullPath.StartsWith(Normalise(od), StringComparison.OrdinalIgnoreCase))
            {
                return od;
            }
        }

        foreach (var segment in fullPath.Split([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar], StringSplitOptions.RemoveEmptyEntries))
        {
            var s = segment.Trim().ToLowerInvariant();
            if (CloudExact.Contains(s) || CloudStarts.Any(s.StartsWith))
            {
                return segment;
            }
        }

        return null;
    }

    /// <summary>Library-relative paths a backup would hold (forward slashes). Game files are left out unless <paramref name="includeRoms"/>.</summary>
    public static IReadOnlyList<string> Plan(string libraryRoot, bool includeRoms)
    {
        var roms = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in new LibraryImporter(libraryRoot).ReadManifest())
        {
            roms.Add(entry.LibraryFileName.Replace('\\', '/'));
        }

        // Task V179-2: a game taken off the list keeps its file in the library; it is still a game file, not data.
        foreach (var file in LibraryRemoval.RemovedFiles(libraryRoot))
        {
            roms.Add(file.Replace('\\', '/'));
        }

        var files = new List<string>();
        Walk(libraryRoot, "", files, roms, includeRoms);
        files.Sort(StringComparer.OrdinalIgnoreCase);
        return files;
    }

    private static void Walk(string dir, string rel, List<string> files, HashSet<string> roms, bool includeRoms)
    {
        foreach (var file in Directory.EnumerateFiles(dir))
        {
            var name = Path.GetFileName(file);
            var relPath = rel.Length == 0 ? name : $"{rel}/{name}";
            var ext = Path.GetExtension(name);
            if (ScratchExtensions.Contains(ext, StringComparer.OrdinalIgnoreCase))
            {
                continue;
            }

            var isRom = roms.Contains(relPath) || RomExtensions.Contains(ext, StringComparer.OrdinalIgnoreCase);
            if (isRom && !includeRoms)
            {
                continue;
            }

            files.Add(relPath);
        }

        foreach (var sub in Directory.EnumerateDirectories(dir))
        {
            var name = Path.GetFileName(sub);
            if (SkippedFolders.Contains(name, StringComparer.OrdinalIgnoreCase) || new DirectoryInfo(sub).Attributes.HasFlag(FileAttributes.ReparsePoint))
            {
                continue;
            }

            Walk(sub, rel.Length == 0 ? name : $"{rel}/{name}", files, roms, includeRoms);
        }
    }

    /// <summary>Total size in bytes of what <see cref="Plan"/> lists, so the page can show it before starting.</summary>
    public static long EstimateBytes(string libraryRoot, bool includeRoms) =>
        Plan(libraryRoot, includeRoms).Sum(p => new FileInfo(Path.Combine(libraryRoot, p.Replace('/', Path.DirectorySeparatorChar))).Length);

    /// <summary>Copies the library into a new "Tallgrass backup yyyy-MM-dd HHmm" folder under <paramref name="target"/>, hashing as it copies, then
    /// reads every copied file back. Any failure or cancel removes the half-written folder. Progress counts each file twice (copy, read-back).</summary>
    public static WholeBackupResult Create(string libraryRoot, string target, bool includeRoms, IProgress<BackupProgress>? progress = null,
        Func<bool>? isGameRunning = null, string folderPrefix = FolderPrefix, CancellationToken cancel = default)
    {
        if (Refusal(libraryRoot, target) is { } why)
        {
            return new(false, why, null, 0, 0);
        }

        if (isGameRunning?.Invoke() == true)
        {
            return new(false, "Close the game first: its save must not change while it is being copied.", null, 0, 0);
        }

        if (!Directory.Exists(libraryRoot))
        {
            return new(false, "The library folder does not exist, so there is nothing to back up.", null, 0, 0);
        }

        var plan = Plan(libraryRoot, includeRoms);
        var dest = UniqueFolder(Path.GetFullPath(target), $"{folderPrefix}{DateTime.Now:yyyy-MM-dd HHmm}");
        var total = plan.Count * 2;
        try
        {
            Directory.CreateDirectory(dest);
            var files = new List<WholeBackupFile>();
            long bytes = 0;
            foreach (var rel in plan)
            {
                cancel.ThrowIfCancellationRequested();
                progress?.Report(new(files.Count, total, rel));
                var source = Path.Combine(libraryRoot, rel.Replace('/', Path.DirectorySeparatorChar));
                var copy = Path.Combine(dest, rel.Replace('/', Path.DirectorySeparatorChar));
                Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
                var (size, hash) = CopyHashed(source, copy);
                files.Add(new(rel, size, hash));
                bytes += size;
            }

            var manifest = new WholeBackupManifest(ManifestVersion, DateTimeOffset.UtcNow, AppVersion(), Path.GetFileName(Path.GetFullPath(libraryRoot)), includeRoms, files);
            AtomicFile.WriteAllText(Path.Combine(dest, ManifestName), JsonSerializer.Serialize(manifest, Json));

            var back = CheckFiles(dest, manifest, progress, plan.Count, total, cancel);
            if (back is not null)
            {
                TryDelete(dest);
                return new(false, $"The copy did not read back correctly ({back}), so it was removed. Try again, or try another drive.", null, 0, 0);
            }

            AtomicFile.WriteAllText(Path.Combine(dest, Complete), DateTimeOffset.UtcNow.ToString("O", System.Globalization.CultureInfo.InvariantCulture));
            progress?.Report(new(total, total, ""));
            var romNote = includeRoms ? "" : " Game files were not included.";
            return new(true, $"Backed up {files.Count} files ({Size(bytes)}) to \"{Path.GetFileName(dest)}\" and read them all back.{romNote}", dest, files.Count, bytes);
        }
        catch (OperationCanceledException)
        {
            TryDelete(dest);
            return new(false, "Stopped. The unfinished backup folder was removed.", null, 0, 0);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            TryDelete(dest);
            return new(false, $"The backup could not finish ({ex.Message}). The unfinished folder was removed and the library was not touched.", null, 0, 0);
        }
    }

    /// <summary>Checks a backup folder: complete marker, readable manifest, every listed file present with its size and hash.</summary>
    public static WholeBackupCheck Verify(string backupFolder, IProgress<BackupProgress>? progress = null, CancellationToken cancel = default)
    {
        if (!File.Exists(Path.Combine(backupFolder, Complete)))
        {
            return new(false, "This backup was never finished, so it cannot be used.", null);
        }

        var manifest = ReadManifest(backupFolder);
        if (manifest is null)
        {
            return new(false, "This backup's manifest cannot be read, so it cannot be used.", null);
        }

        var bad = CheckFiles(backupFolder, manifest, progress, 0, manifest.Files.Count, cancel);
        return bad is null
            ? new(true, $"{manifest.Files.Count} files, all matching their recorded hashes.", manifest)
            : new(false, $"This backup is damaged ({bad}), so nothing was restored.", manifest);
    }

    /// <summary>Backups under <paramref name="target"/>, newest first (a folder is listed even when incomplete, flagged so).</summary>
    public static IReadOnlyList<WholeBackupInfo> List(string target)
    {
        if (!Directory.Exists(target))
        {
            return [];
        }

        var list = new List<WholeBackupInfo>();
        foreach (var dir in Directory.EnumerateDirectories(target, FolderPrefix + "*").Concat(Directory.EnumerateDirectories(target, AutoFolderPrefix + "*")))
        {
            var manifest = ReadManifest(dir);
            list.Add(new(dir, Path.GetFileName(dir), File.Exists(Path.Combine(dir, Complete)) && manifest is not null, manifest?.Created, manifest?.Files.Count ?? 0, manifest?.RomsIncluded ?? false));
        }

        return [.. list.OrderByDescending(i => i.Created ?? DateTimeOffset.MinValue).ThenByDescending(i => i.Name, StringComparer.Ordinal)];
    }

    /// <summary>Puts a backup back. Verifies the whole backup first (nothing is touched when it fails), keeps the library as it is now in the
    /// library backups folder, copies each file in (a file the backup does not hold is left alone), then reads every restored file back.</summary>
    public static WholeBackupResult Restore(string backupFolder, string libraryRoot, IProgress<BackupProgress>? progress = null, Func<bool>? isGameRunning = null)
    {
        if (isGameRunning?.Invoke() == true)
        {
            return new(false, "Close the game first: its save must not be changed while it is open.", null, 0, 0);
        }

        var full = Normalise(backupFolder);
        var root = Normalise(libraryRoot);
        if (full.StartsWith(root, StringComparison.OrdinalIgnoreCase) || root.StartsWith(full, StringComparison.OrdinalIgnoreCase))
        {
            return new(false, "A backup cannot be restored from inside the library it goes into.", null, 0, 0);
        }

        var check = Verify(backupFolder);
        if (!check.Ok || check.Manifest is not { } manifest)
        {
            return new(false, check.Message, null, 0, 0);
        }

        string? safety = null;
        try
        {
            if (Directory.Exists(libraryRoot))
            {
                safety = LibraryBackup.Create(libraryRoot, $"before restore {DateTime.Now:yyyy-MM-dd HHmmss}");
            }

            Directory.CreateDirectory(libraryRoot);
            var total = manifest.Files.Count * 2;
            var done = 0;
            long bytes = 0;
            foreach (var f in manifest.Files)
            {
                progress?.Report(new(done++, total, f.Path));
                var from = Path.GetFullPath(Path.Combine(backupFolder, f.Path.Replace('/', Path.DirectorySeparatorChar)));
                var to = Path.GetFullPath(Path.Combine(libraryRoot, f.Path.Replace('/', Path.DirectorySeparatorChar)));
                if (!from.StartsWith(full, StringComparison.OrdinalIgnoreCase) || !to.StartsWith(root, StringComparison.OrdinalIgnoreCase))
                {
                    return new(false, $"The backup manifest contains an unsafe path (\"{f.Path}\"), so nothing more was restored.", null, 0, 0);
                }

                Directory.CreateDirectory(Path.GetDirectoryName(to)!);
                var part = to + ".restore-part";
                File.Copy(from, part, overwrite: true);
                AtomicFile.Commit(part, to);
                bytes += f.Size;
            }

            foreach (var f in manifest.Files)
            {
                progress?.Report(new(done++, total, f.Path));
                var to = Path.GetFullPath(Path.Combine(libraryRoot, f.Path.Replace('/', Path.DirectorySeparatorChar)));
                if (!to.StartsWith(root, StringComparison.OrdinalIgnoreCase)
                    || !string.Equals(HashOf(to), f.Sha256, StringComparison.OrdinalIgnoreCase))
                {
                    return new(false, $"\"{f.Path}\" did not read back correctly after restoring. A safety copy of your saves and settings from before is in the backups folder inside your library (its name starts with 'before restore').", null, 0, 0);
                }
            }

            progress?.Report(new(total, total, ""));
            var kept = safety is null ? "" : " A safety copy of your saves and settings from before is in the backups folder inside your library (its name starts with 'before restore'). It holds no ROMs, and Tallgrass cannot restore from it itself: copy files back by hand if you need them.";
            return new(true, $"Restored {manifest.Files.Count} files ({Size(bytes)}) and read them all back.{kept}", libraryRoot, manifest.Files.Count, bytes);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new(false, $"The restore could not finish ({ex.Message}). Files copied so far are in place; a safety copy of your saves and settings from before is in the backups folder inside your library (its name starts with 'before restore').", null, 0, 0);
        }
    }

    private static WholeBackupManifest? ReadManifest(string folder)
    {
        var path = Path.Combine(folder, ManifestName);
        if (!File.Exists(path))
        {
            return null;
        }

        try
        {
            var m = JsonSerializer.Deserialize<WholeBackupManifest>(File.ReadAllText(path));
            return m is { Files: not null } && m.Version == ManifestVersion
                && m.Files.All(f => f is { Path: not null, Sha256: not null } && IsSafeRelative(f.Path)) ? m : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>A manifest path must stay inside the folder it is joined to (no rooted path, no "..").</summary>
    private static bool IsSafeRelative(string path) =>
        path.Length > 0 && !Path.IsPathRooted(path) && !path.Split('/', '\\').Contains("..");

    /// <summary>Null when every file is present with the listed size and hash, else the first problem in plain words.</summary>
    private static string? CheckFiles(string folder, WholeBackupManifest manifest, IProgress<BackupProgress>? progress, int doneBefore, int total, CancellationToken cancel)
    {
        var done = doneBefore;
        foreach (var f in manifest.Files)
        {
            cancel.ThrowIfCancellationRequested();
            progress?.Report(new(done++, total, f.Path));
            var path = Path.Combine(folder, f.Path.Replace('/', Path.DirectorySeparatorChar));
            if (!File.Exists(path))
            {
                return $"\"{f.Path}\" is missing";
            }

            if (new FileInfo(path).Length != f.Size || !string.Equals(HashOf(path), f.Sha256, StringComparison.OrdinalIgnoreCase))
            {
                return $"\"{f.Path}\" does not match";
            }
        }

        return null;
    }

    private static (long Size, string Hash) CopyHashed(string source, string dest)
    {
        using var input = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var output = new FileStream(dest, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = new byte[1 << 20];
        long size = 0;
        int n;
        while ((n = input.Read(buffer, 0, buffer.Length)) > 0)
        {
            sha.AppendData(buffer, 0, n);
            output.Write(buffer, 0, n);
            size += n;
        }

        output.Flush(flushToDisk: true);
        return (size, Convert.ToHexString(sha.GetHashAndReset()));
    }

    private static string HashOf(string path)
    {
        using var s = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        return Convert.ToHexString(SHA256.HashData(s));
    }

    private static string UniqueFolder(string target, string name)
    {
        var path = Path.Combine(target, name);
        for (var i = 2; Directory.Exists(path); i++)
        {
            path = Path.Combine(target, $"{name} ({i})");
        }

        return path;
    }

    private static string Normalise(string path) =>
        Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;

    private static string AppVersion() => typeof(WholeLibraryBackup).Assembly.GetName().Version?.ToString(3) ?? "unknown";

    public static string Size(long bytes) =>
        bytes >= 1L << 30 ? $"{bytes / (double)(1L << 30):0.#} GB" : bytes >= 1L << 20 ? $"{bytes / (double)(1L << 20):0.#} MB" : $"{Math.Max(1, bytes / 1024)} KB";

    private static void TryDelete(string dir)
    {
        try
        {
            if (Directory.Exists(dir))
            {
                Directory.Delete(dir, recursive: true);
            }
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
