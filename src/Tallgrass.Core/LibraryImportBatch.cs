namespace Tallgrass.Core;

/// <summary>Task V200-15: what happened to one file of an "Add games" or "Add folder" action. <paramref name="Reason"/> is null
/// when the file was added, else one plain-English reason it was skipped (e.g. "already in your library").</summary>
public sealed record ImportFileResult(string Path, string? Reason, LibraryEntry? Entry = null)
{
    public bool Added => Reason is null;
}

/// <summary>Task V200-15: progress of an import: <paramref name="Done"/> of <paramref name="Total"/> files looked at; <paramref name="Name"/>
/// is the file being looked at now. V200-16: <paramref name="Added"/> is how many games were added so far (the first run's live count).</summary>
public sealed record ImportProgress(int Done, int Total, string Name, int Added = 0);

/// <summary>What one "Add games" action did (task V1-10): counts per outcome plus the entries added.</summary>
public sealed record ImportSummary(
    IReadOnlyList<LibraryEntry> Imported,
    int AlreadyThere,
    int NotSupported,
    int Failed,
    IReadOnlyList<string>? PatchProblems = null,
    IReadOnlyList<string>? PatchWarnings = null,
    int Encrypted = 0,
    IReadOnlyList<ImportFileResult>? Files = null,
    int NotReached = 0,
    IReadOnlyList<string>? FolderProblems = null,
    int LeftOut = 0,
    bool StoppedWhileLooking = false,
    IReadOnlyList<string>? LeftOutFiles = null)
{
    /// <summary>V200-19 G3: the left-out files (not game types, never opened) by path, at most
    /// <see cref="LibraryImportBatch.MaxListedLeftOut"/>; <see cref="LeftOut"/> counts them all.</summary>
    public IReadOnlyList<string> LeftOutFiles { get; } = LeftOutFiles ?? [];

    /// <summary>V200-19 F3: one plain line per picked folder that was not searched (a whole drive, too many files).</summary>
    public IReadOnlyList<string> FolderProblems { get; } = FolderProblems ?? [];


    /// <summary>Plain-English reasons a patch was not applied (task V12-1); each names its patch file.</summary>
    public IReadOnlyList<string> PatchProblems { get; } = PatchProblems ?? [];

    /// <summary>Task V183-2: one line per hack added with "Apply anyway"; it was made for a different version.</summary>
    public IReadOnlyList<string> PatchWarnings { get; } = PatchWarnings ?? [];

    /// <summary>Task V200-15: one result per file looked at, in order (folders are expanded to their files).</summary>
    public IReadOnlyList<ImportFileResult> Files { get; } = Files ?? [];

    /// <summary>Task V200-15: the files that were skipped, each with its reason.</summary>
    public IReadOnlyList<ImportFileResult> Skipped => [.. Files.Where(f => !f.Added)];

    public int Total => Imported.Count + AlreadyThere + NotSupported + Failed + Encrypted + PatchProblems.Count + FolderProblems.Count;

    /// <summary>One plain-English line for the status bar, e.g. "Added 2 games. 1 was already in your library."</summary>
    public string Describe()
    {
        if (Total == 0)
        {
            return StoppedWhileLooking ? "Stopped while looking in the folder. Nothing was added."
                : NotReached > 0 ? $"Stopped. Nothing was added; {NotReached} files were not looked at."
                : LeftOut > 0 ? (LeftOut == 1 ? "No games found: the 1 file there is not a game." : $"No games found: the {LeftOut} files there are not games.")
                : "Nothing to add.";
        }

        var parts = new List<string>();
        if (Imported.Count > 0)
        {
            parts.Add(Imported.Count == 1 ? $"Added {Imported[0].Title}." : $"Added {Imported.Count} games.");
        }

        if (AlreadyThere > 0)
        {
            parts.Add(AlreadyThere == 1 ? "1 was already in your library." : $"{AlreadyThere} were already in your library.");
        }

        if (NotSupported > 0)
        {
            parts.Add(NotSupported == 1 ? "1 file is not a supported game (Game Boy, Game Boy Color, Game Boy Advance, Nintendo DS or Nintendo 3DS)."
                : $"{NotSupported} files are not supported games (Game Boy, Game Boy Color, Game Boy Advance, Nintendo DS or Nintendo 3DS).");
        }

        if (Encrypted > 0)
        {
            parts.Add(Encrypted == 1 ? "1 3DS game is an encrypted dump; Tallgrass plays decrypted dumps only."
                : $"{Encrypted} 3DS games are encrypted dumps; Tallgrass plays decrypted dumps only.");
        }

        if (Failed > 0)
        {
            parts.Add(Failed == 1 ? "1 file could not be copied." : $"{Failed} files could not be copied.");
        }

        parts.AddRange(PatchWarnings);
        parts.AddRange(PatchProblems);
        parts.AddRange(FolderProblems);
        if (NotReached > 0)
        {
            parts.Add(NotReached == 1 ? "Stopped before the last file." : $"Stopped before the last {NotReached} files.");
        }

        return string.Join(' ', parts);
    }
}

/// <summary>Imports a set of picked or dropped files into the library (task V1-10; DS added D1-6). The caller's
/// originals are never removed: the UI has no "delete original" prompt. 3DS games (v1.3) import like any other.</summary>
public static class LibraryImportBatch
{
    public static readonly string[] PickerExtensions = [".gb", ".gbc", ".gba", ".nds", ".3ds", ".cci", ".cxi", ".zip"];

    /// <summary>True when any of the files is over 512 MB (a 3DS dump), which the status line warns is slow (task V13-5b).</summary>
    public static bool HasBigGame(IEnumerable<string> paths) =>
        paths.Any(p => File.Exists(p) && new FileInfo(p).Length > 512L * 1024 * 1024);

    /// <summary>Games and ROM-hack patches together: what the "Add games" picker offers (task V12-1).</summary>
    public static readonly string[] PickerExtensionsWithPatches = [.. PickerExtensions, .. HackPatching.PatchExtensions];

    /// <param name="chooseBase">Called when an IPS patch fits more than one game in the library; returns the one to patch
    /// (null = none chosen). May be called from a worker thread.</param>
    /// <param name="applyAnyway">Task V183-2 (Comfort only): asked when a patch's base checksum matches no game; true applies
    /// it to the offered game anyway. Null (Classic) keeps the refusal. May be called from a worker thread.</param>
    /// <param name="bspMenu">Task V183-3d: answers a BSP patch's own menu question (the patch's file name, the script's text so
    /// far, the options); returns the option index, or null to cancel (nothing added). Null refuses such a patch. May be called
    /// from a worker thread.</param>
    /// <summary>Task V200-15: the reasons a file is skipped, one plain sentence fragment each (shown after the file's name).</summary>
    public static class Reasons
    {
        public const string NotAGame = "not a game file";
        public const string Missing = "no longer there";
        public const string Cia = "a 3DS install file (.cia); Tallgrass plays .3ds, .cci or .cxi dumps";
        public const string OtherArchive = "a .7z or .rar archive; Tallgrass opens .zip only, so unpack it first";
        public const string ZipWithoutGame = "a .zip with no game inside";
        public const string NotRecognised = "not a recognised Game Boy, DS or 3DS game";
        public const string Already = "already in your library";
        public const string Encrypted = "an encrypted 3DS dump; Tallgrass plays decrypted dumps only";
        public const string Unreadable = "could not be read";
        public const string CopyFailed = "could not be copied into the library";
        public const string OwnLibrary = "Tallgrass's own library folder";
        public const string WholeDrive = "a whole drive; pick the folder your games are in";
        public const string TooManyFiles = "too many files to search; pick a smaller folder";
    }

    /// <summary>V200-19 F3: the file types a folder search looks at: games, patches, and the near-misses that get their own reason
    /// (.cia, .7z, .rar). Anything else in a picked folder is never opened; it is only counted.</summary>
    public static readonly string[] FolderExtensions = [.. PickerExtensionsWithPatches, ".cia", ".7z", ".rar"];

    /// <summary>V200-19 F3: a picked folder is searched this many folder levels deep at most.</summary>
    public const int MaxFolderDepth = 8;

    /// <summary>V200-19 F3: a picked folder with more possible games than this is not searched (nothing in it is added).</summary>
    public const int MaxFolderGames = 5000;

    /// <summary>V200-19 F3: a picked folder holding more files than this in all is not searched (a home or drive folder).</summary>
    public const int MaxFolderFiles = 50_000;

    /// <summary>V200-19 F3: what a folder search found: the files to look at, the files left out unopened (not game types, or empty),
    /// and one line per picked folder that was not searched, with the path and reason for the report.</summary>
    public sealed record FolderScan(IReadOnlyList<string> Files, int LeftOut, IReadOnlyList<ImportFileResult> Refused,
        IReadOnlyList<string>? LeftOutFiles = null)
    {
        /// <summary>V200-19 G3: the first <see cref="MaxListedLeftOut"/> files left out, by path, for the skipped-files report.</summary>
        public IReadOnlyList<string> LeftOutFiles { get; } = LeftOutFiles ?? [];
    }

    /// <summary>V200-19 G3: at most this many left-out (not game type) files are named in the report; the rest are only counted.</summary>
    public const int MaxListedLeftOut = 500;

    /// <summary>True for a drive's own root (C:\, D:\, \\server\share\).</summary>
    public static bool IsDriveRoot(string folder)
    {
        var full = Path.GetFullPath(folder);
        return string.Equals(Path.TrimEndingDirectorySeparator(full), Path.TrimEndingDirectorySeparator(Path.GetPathRoot(full) ?? ""), StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Task V200-15: the files to look at for these picked or dropped paths. A folder adds its game-type files under it
    /// (sub-folders too, up to <see cref="MaxFolderDepth"/> levels, in name order); hidden and system files and linked folders
    /// (junctions, symlinks) are not followed, so a loop cannot happen. A folder that is, or is inside, <paramref name="libraryRoot"/>
    /// is not opened (its games are already in the library); it comes back as one path the import skips with
    /// <see cref="Reasons.OwnLibrary"/>. V200-19: files of other types are counted, not opened; a whole drive or a folder over
    /// <see cref="MaxFolderGames"/> / <see cref="MaxFolderFiles"/> is refused whole; Stop is checked at every folder and file.</summary>
    public static FolderScan Expand(string libraryRoot, IEnumerable<string> paths, CancellationToken cancel = default) =>
        Expand(libraryRoot, paths, null, MaxFolderGames, MaxFolderFiles, cancel);

    /// <param name="opening">Test seam: called with each folder just before it is opened.</param>
    /// <param name="maxGames">Test seam for <see cref="MaxFolderGames"/>.</param>
    /// <param name="maxFiles">Test seam for <see cref="MaxFolderFiles"/>.</param>
    internal static FolderScan Expand(string libraryRoot, IEnumerable<string> paths, Action<string>? opening, int maxGames, int maxFiles,
        CancellationToken cancel)
    {
        var library = Path.TrimEndingDirectorySeparator(Path.GetFullPath(libraryRoot));
        var options = new EnumerationOptions
        {
            RecurseSubdirectories = false,
            IgnoreInaccessible = true,
            AttributesToSkip = FileAttributes.Hidden | FileAttributes.System | FileAttributes.ReparsePoint,
        };
        var files = new List<string>();
        var refused = new List<ImportFileResult>();
        var leftOut = 0;
        var leftOutFiles = new List<string>();
        foreach (var path in paths)
        {
            cancel.ThrowIfCancellationRequested();
            if (!Directory.Exists(path))
            {
                files.Add(path);
                continue;
            }

            var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
            if (IsInside(full, library))
            {
                files.Add(full);
                continue;
            }

            if (IsDriveRoot(full) || IsDriveRoot(LinkTarget(full)))
            {
                refused.Add(new ImportFileResult(full, Reasons.WholeDrive));
                continue;
            }

            // A library inside the picked folder is left out the same way: its files are already in the library.
            var found = new List<string>();
            var notGameNames = new List<string>();
            int seen = 0, notGames = 0;
            var tooMany = false;
            var folders = new Stack<(string Dir, int Depth)>([(full, 0)]);
            while (folders.Count > 0 && !tooMany)
            {
                cancel.ThrowIfCancellationRequested();
                var (dir, depth) = folders.Pop();
                if (IsInside(dir, library))
                {
                    continue;
                }

                opening?.Invoke(dir);
                cancel.ThrowIfCancellationRequested();
                try
                {
                    foreach (var file in new DirectoryInfo(dir).EnumerateFiles("*", options))
                    {
                        cancel.ThrowIfCancellationRequested();
                        if (++seen > maxFiles)
                        {
                            tooMany = true;
                            break;
                        }

                        if (file.Length > 0 && FolderExtensions.Contains(file.Extension.ToLowerInvariant()))
                        {
                            found.Add(file.FullName);
                            tooMany = found.Count > maxGames;
                        }
                        else
                        {
                            notGames++;
                            if (leftOutFiles.Count + notGameNames.Count < MaxListedLeftOut)
                            {
                                notGameNames.Add(file.FullName); // named only, never opened
                            }
                        }

                        if (tooMany)
                        {
                            break;
                        }
                    }

                    if (depth < MaxFolderDepth)
                    {
                        foreach (var sub in Directory.EnumerateDirectories(dir, "*", options))
                        {
                            cancel.ThrowIfCancellationRequested();
                            folders.Push((sub, depth + 1));
                        }
                    }
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
                {
                    // A folder that cannot be read is passed over, as IgnoreInaccessible does for its entries.
                }
            }

            if (tooMany)
            {
                refused.Add(new ImportFileResult(full, Reasons.TooManyFiles));
                continue;
            }

            files.AddRange(found.Order(StringComparer.OrdinalIgnoreCase));
            leftOut += notGames;
            leftOutFiles.AddRange(notGameNames.Order(StringComparer.OrdinalIgnoreCase));
            if (IsInside(library, full) && Directory.Exists(library))
            {
                files.Add(library);
            }
        }

        return new FolderScan([.. files.Distinct(StringComparer.OrdinalIgnoreCase)], leftOut, refused, leftOutFiles);
    }

    /// <summary>V200-19 G2: where a picked junction or symlink folder really points (itself when it is a plain folder), so a link to
    /// a drive root is refused as a whole drive.</summary>
    private static string LinkTarget(string folder)
    {
        try
        {
            return new DirectoryInfo(folder).ResolveLinkTarget(returnFinalTarget: true)?.FullName ?? folder;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            return folder;
        }
    }

    private static bool IsInside(string path, string folder) =>
        path.Equals(folder, StringComparison.OrdinalIgnoreCase)
        || path.StartsWith(folder + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

    /// <summary>The reason a file Tallgrass did not identify as a playable game is skipped.</summary>
    private static string NotPlayableReason(string path, RomInfo info)
    {
        var ext = Path.GetExtension(path).ToLowerInvariant();
        return ext switch
        {
            ".cia" => Reasons.Cia,
            ".7z" or ".rar" => Reasons.OtherArchive,
            ".zip" => Reasons.ZipWithoutGame,
            _ when info.System != GameSystem.Unknown => Reasons.NotRecognised,
            _ when PickerExtensions.Contains(ext) => Reasons.NotRecognised,
            _ => Reasons.NotAGame,
        };
    }

    public static ImportSummary Run(string libraryRoot, IEnumerable<string> paths, Action<string>? onError = null,
        Func<string, IReadOnlyList<LibraryEntry>, LibraryEntry?>? chooseBase = null, Func<PatchMismatch, bool>? applyAnyway = null,
        Func<string, string, IReadOnlyList<string>, int?>? bspMenu = null, IProgress<ImportProgress>? progress = null,
        CancellationToken cancel = default)
    {
        ArgumentNullException.ThrowIfNull(libraryRoot);
        ArgumentNullException.ThrowIfNull(paths);

        var importer = new LibraryImporter(libraryRoot);
        var imported = new List<LibraryEntry>();
        var patchProblems = new List<string>();
        var patchWarnings = new List<string>();
        var files = new List<ImportFileResult>();
        int already = 0, unsupported = 0, failed = 0, encrypted = 0;
        var library = Path.TrimEndingDirectorySeparator(Path.GetFullPath(libraryRoot));
        FolderScan scan;
        try
        {
            scan = Expand(libraryRoot, paths.Distinct(StringComparer.OrdinalIgnoreCase), cancel);
        }
        catch (OperationCanceledException)
        {
            return new ImportSummary(imported, 0, 0, 0, StoppedWhileLooking: true);
        }

        var todo = scan.Files;
        var leftOut = scan.LeftOut;
        files.AddRange(scan.Refused);
        List<string> folderProblems = [.. scan.Refused.Select(r => r.Reason == Reasons.WholeDrive
            ? $"{r.Path} is a whole drive, so it was not searched. Pick the folder your games are in."
            : $"{Path.GetFileName(r.Path)} has too many files to search (over {MaxFolderGames:N0} possible games or {MaxFolderFiles:N0} files in all), so nothing in it was added. Pick a smaller folder.")];

        ImportSummary Summary(int notReached = 0) =>
            new(imported, already, unsupported, failed, patchProblems, patchWarnings, encrypted, files, notReached, folderProblems, leftOut,
                LeftOutFiles: scan.LeftOutFiles);

        void Skip(string path, string reason) => files.Add(new ImportFileResult(path, reason));

        for (var i = 0; i < todo.Count; i++)
        {
            var path = todo[i];
            if (cancel.IsCancellationRequested)
            {
                return Summary(todo.Count - i);
            }

            progress?.Report(new ImportProgress(i, todo.Count, Path.GetFileName(path), imported.Count));
            try
            {
                if (Directory.Exists(path))
                {
                    // Only the library folder itself comes back from Expand as a folder.
                    Skip(path, path.Equals(library, StringComparison.OrdinalIgnoreCase) || IsInside(path, library) ? Reasons.OwnLibrary : Reasons.NotAGame);
                    unsupported++;
                    continue;
                }

                if (!File.Exists(path))
                {
                    Skip(path, Reasons.Missing);
                    unsupported++;
                    continue;
                }

                if (HackPatching.IsPatchFile(path))
                {
                    var patched = HackPatching.Apply(libraryRoot, path, chooseBase, applyAnyway: applyAnyway,
                        bspMenu: bspMenu is null ? null : (text, options) => bspMenu(Path.GetFileName(path), text, options));
                    switch (patched.Status)
                    {
                        case HackPatchStatus.Patched:
                            imported.Add(patched.Entry!);
                            files.Add(new ImportFileResult(path, null, patched.Entry));
                            if (patched.Warning is { } warning)
                            {
                                patchWarnings.Add(warning);
                                onError?.Invoke($"patch applied anyway on a checksum mismatch: {Path.GetFileName(path)}: {warning}");
                            }

                            break;
                        case HackPatchStatus.AlreadyInLibrary:
                            already++;
                            Skip(path, Reasons.Already);
                            break;
                        default:
                            patchProblems.Add(patched.Message);
                            Skip(path, patched.Message);
                            break;
                    }

                    continue;
                }

                // Reject systems Tallgrass cannot play before anything is copied into the library. A bare 3DS .cia is one of
                // them: the Azahar core is only handed .3ds/.cci/.cxi (or a zip of one).
                RomInfo info;
                try
                {
                    info = RomInfo.Identify(path);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
                {
                    // A locked, unreadable or damaged file (or zip) is skipped with its own reason (counted with the failures, as before).
                    failed++;
                    Skip(path, Reasons.Unreadable);
                    onError?.Invoke($"import could not read {path}: {ex.Message}");
                    continue;
                }

                if (info.System is not (GameSystem.GameBoy or GameSystem.GameBoyColor or GameSystem.GameBoyAdvance or GameSystem.NintendoDS or GameSystem.Nintendo3DS)
                    || (info.System == GameSystem.Nintendo3DS && (path.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) ? !ThreeDsGameFile.ZipHoldsGame(path) : !ThreeDsGameFile.IsGameName(path))))
                {
                    unsupported++;
                    Skip(path, NotPlayableReason(path, info));
                    continue;
                }

                // V200-15: the Player's encryption check (PlaySession) runs here too, before a multi-GB copy. It reads headers only.
                if (info.System == GameSystem.Nintendo3DS && ThreeDsCrypto.Inspect(path).State == ThreeDsCryptoState.Encrypted)
                {
                    encrypted++;
                    Skip(path, Reasons.Encrypted);
                    continue;
                }

                var result = importer.Import(path, _ => false, skipIfAlreadyImported: true);
                switch (result.Status)
                {
                    case ImportStatus.Imported:
                        imported.Add(result.Entry!);
                        files.Add(new ImportFileResult(path, null, result.Entry));
                        break;
                    case ImportStatus.AlreadyInLibrary:
                        already++;
                        Skip(path, Reasons.Already);
                        break;
                    case ImportStatus.Unidentified:
                        unsupported++;
                        Skip(path, Reasons.NotRecognised);
                        break;
                    default:
                        failed++;
                        Skip(path, Reasons.CopyFailed);
                        break;
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or InvalidOperationException
                or ArgumentException or NotSupportedException or System.Security.SecurityException)
            {
                // V200-19 G2: a path or answer the file's own step cannot use skips that file; the games already copied keep their
                // summary and shelf reload.
                failed++;
                Skip(path, Reasons.CopyFailed);
                onError?.Invoke($"import failed for {path}: {ex.Message}");
            }
        }

        progress?.Report(new ImportProgress(todo.Count, todo.Count, "", imported.Count));
        return Summary();
    }
}
