using System.Globalization;
using System.Security.Cryptography;

namespace Tallgrass.Core;

/// <summary>Task V15-8: one file both PCs changed since the last sync. This PC's copy stays in use; the sync folder's copy
/// waits beside it as <see cref="ConflictFile"/> until the player picks one.</summary>
public sealed record SaveSyncConflict
{
    /// <summary>The synced file, relative to the library (forward slashes).</summary>
    public string Rel { get; init; } = "";

    /// <summary>The other PC's copy, relative to the library ("&lt;name&gt;.conflict-&lt;yyyyMMdd-HHmm&gt;").</summary>
    public string ConflictFile { get; init; } = "";

    public string FoundUtc { get; init; } = "";
}

/// <summary>What sync-state.json remembers: the chosen folder, when it last synced, and the SHA-256 both sides agreed on at
/// that sync for every file (the base a later change is measured from).</summary>
public sealed record SaveSyncState
{
    public string? Folder { get; init; }

    public string? LastSyncUtc { get; init; }

    public string? LastResult { get; init; }

    public Dictionary<string, string> Base { get; init; } = [];

    public List<SaveSyncConflict> Conflicts { get; init; } = [];
}

/// <summary>sync-state.json in the library root (one VersionedJson file, like player-settings.json). It is per PC and never synced.</summary>
public sealed class SaveSyncStore(string libraryRoot)
{
    public const string FileName = "sync-state.json";

    public string Path { get; } = System.IO.Path.Combine(libraryRoot, FileName);

    public SaveSyncState Read() =>
        File.Exists(Path) ? ManifestRecovery.ReadOrQuarantine(Path, new SaveSyncState()) ?? new SaveSyncState() : new SaveSyncState();

    public void Write(SaveSyncState state)
    {
        Directory.CreateDirectory(libraryRoot);
        VersionedJson.Write(Path, state);
    }
}

/// <summary>Task V15-8: the Save sync page's text (kept in Core so the verb and the window show the same words).</summary>
public static class SaveSyncPage
{
    /// <summary>LF3-7: the three facts the dialog opens with; everything else sits under <see cref="HowItWorksTitle"/>.</summary>
    public static readonly IReadOnlyList<string> Facts =
    [
        "Keeps your saves in step between PCs through a folder both can see.",
        "Syncs when Tallgrass starts and after each game closes, never while a game is open.",
        "Deleting a save here does not delete it everywhere: the next sync brings it back from the folder.",
    ];

    public const string HowItWorksTitle = "How sync works";

    public static readonly IReadOnlyList<string> HowItWorks =
    [
        "The folder can be OneDrive, a USB stick or a Syncthing folder. Pick the same one on every PC.",
        "Tallgrass copies saves, save history and its own progress files (milestones, Nuzlocke runs, shiny hunts, Journal, Vault) there, never games.",
        "A file changed on one PC only is sent or brought in. A file changed on both is kept twice and you pick which to use.",
        "Before a sync overwrites a local file it copies it to sync-backups first.",
    ];

    public static IReadOnlyList<string> Lines(SaveSyncState state)
    {
        if (state.Folder is null)
        {
            return ["Save sync is off. Choose a folder to turn it on."];
        }

        var lines = new List<string> { "Sync folder: " + state.Folder };
        lines.Add(DateTimeOffset.TryParse(state.LastSyncUtc, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var last)
            ? $"Last sync: {last.ToLocalTime():d MMM yyyy HH:mm}. {state.LastResult}"
            : "Not synced yet." + (state.LastResult is { } r ? " " + r : ""));
        return lines;
    }

    public static string ConflictLine(SaveSyncConflict c) =>
        $"Changed on both PCs: {c.Rel}. This PC's copy is in use; the other PC's copy is kept as {Path.GetFileName(c.ConflictFile)}."
        + (c.Rel.StartsWith(VaultStore.FolderName + "/", StringComparison.OrdinalIgnoreCase)
            ? " Pick the same PC here as for the games' saves, so a Pokémon moved through the Vault is never in two places."
            : "");
}

public enum SaveSyncStatus
{
    Synced,
    Off,
    GameRunning,
    FolderMissing,
    Refused,
    Failed,
    Busy,
}

public sealed record SaveSyncResult(SaveSyncStatus Status, string Message, IReadOnlyList<string> Sent, IReadOnlyList<string> BroughtIn,
    IReadOnlyList<SaveSyncConflict> NewConflicts, string? BackupFolder)
{
    internal static SaveSyncResult Only(SaveSyncStatus status, string message) => new(status, message, [], [], [], null);

    public static SaveSyncResult Failure(string message) => Only(SaveSyncStatus.Failed, message);
}

/// <summary>Task V15-8: mirrors this library's saves and Tallgrass progress files to a folder the player picks (OneDrive, a
/// USB stick, a Syncthing folder) and brings newer ones back. A three-way compare on SHA-256 against the last sync decides
/// each file: changed here only = sent, changed there only = brought in, changed on both = a conflict (both kept, the player
/// picks). Deletions never travel. Never runs while a game is open. Every copy is written to a ".sync-part" file and renamed,
/// and every local file a sync would overwrite is copied to sync-backups\ first (saves also into their save history).</summary>
public static class SaveSync
{
    public const string BackupFolderName = "sync-backups";
    public const int KeepBackups = 5;
    public const string PartSuffix = ".sync-part";
    public const string ConflictMarker = ".conflict-";

    // Saves beside each game (same set LibraryBackup copies, without the save-state folders: those depend on the core build).
    private static readonly string[] SaveExtensions = [".sav", ".rtc", ThreeDsSaveSync.Extension];

    /// <summary>Tallgrass's own progress folders under the library root that travel whole. Game settings are per PC and stay.</summary>
    public static readonly string[] DataFolders = [MilestoneStore.FolderName, NuzlockeStore.FolderName, ShinyHuntStore.FolderName, JournalStore.FolderName, VaultStore.FolderName, TeamStore.FolderName, SoulLinkStore.FolderName];

    private static readonly string[] SkippedFolders = [LibraryBackup.FolderName, HackUpdates.BackupFolderName, BackupFolderName];

    private const string HistoryManifest = "history.json";

    /// <summary>Test hook: runs after a copy's ".sync-part" file is written and before it is renamed into place (per thread,
    /// so parallel tests never see another test's hook).</summary>
    [ThreadStatic]
    internal static Action<string>? BeforeRename;

    /// <summary>Why <paramref name="folder"/> cannot be the sync folder for <paramref name="libraryRoot"/>, or null when it can.</summary>
    public static string? CheckFolder(string libraryRoot, string folder)
    {
        string full, root;
        try
        {
            full = Normalise(folder);
            root = Normalise(libraryRoot);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return $"\"{folder}\" is not a folder path.";
        }

        if (full.StartsWith(root, StringComparison.OrdinalIgnoreCase) || root.StartsWith(full, StringComparison.OrdinalIgnoreCase))
        {
            return "The sync folder must be outside the Tallgrass library (and must not contain it). Pick a folder such as OneDrive\\Tallgrass or a USB stick.";
        }

        return null;
    }

    /// <summary>Points sync at <paramref name="folder"/> (null turns it off). A new folder starts with no shared history, so
    /// the first sync compares contents only. Returns the refusal reason, or null when saved.</summary>
    public static string? SetFolder(string libraryRoot, string? folder)
    {
        var store = new SaveSyncStore(libraryRoot);
        try
        {
            var state = store.Read();
            if (folder is null)
            {
                store.Write(state with { Folder = null, Base = [], Conflicts = [], LastResult = null });
                return null;
            }

            if (CheckFolder(libraryRoot, folder) is { } why)
            {
                return why;
            }

            var full = Path.GetFullPath(folder);
            if (!string.Equals(full, state.Folder, StringComparison.OrdinalIgnoreCase))
            {
                state = state with { Folder = full, Base = [], Conflicts = [], LastSyncUtc = null, LastResult = null };
            }

            Directory.CreateDirectory(full);
            store.Write(state);
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CorruptManifestException or NewerSchemaException)
        {
            return $"Could not change the sync folder ({ex.Message}). Nothing was changed.";
        }
    }

    /// <summary>One two-way sync. <paramref name="gameRunning"/> is asked first: while a game is open its save may be mid-write,
    /// so nothing is touched.</summary>
    public static SaveSyncResult Run(string libraryRoot, Func<bool> gameRunning, DateTimeOffset now)
    {
        using var gate = LibraryGuard.TryEnter(); // review L3: never beside a conflict answer or a Vault move
        if (gate is null)
        {
            return SaveSyncResult.Only(SaveSyncStatus.Busy, LibraryGuard.BusyMessage);
        }

        var store = new SaveSyncStore(libraryRoot);
        var state = store.Read();
        if (state.Folder is not { } folder)
        {
            return SaveSyncResult.Only(SaveSyncStatus.Off, "Save sync is off.");
        }

        if (CheckFolder(libraryRoot, folder) is { } why)
        {
            return SaveSyncResult.Only(SaveSyncStatus.Refused, why);
        }

        if (!Directory.Exists(folder))
        {
            return SaveSyncResult.Only(SaveSyncStatus.FolderMissing, $"The sync folder {folder} is not there (USB stick unplugged?). Nothing was synced.");
        }

        if (gameRunning() || LibraryGuard.AnyLibraryGameOpen(libraryRoot))
        {
            return SaveSyncResult.Only(SaveSyncStatus.GameRunning, "A game is open, so saves were not synced. They sync when it closes.");
        }

        var run = new Pass(libraryRoot, folder, state, now);
        string message;
        var status = SaveSyncStatus.Synced;
        try
        {
            run.SweepParts();
            run.SyncFiles();
            run.SyncHistories();
            message = run.Summary();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            status = SaveSyncStatus.Failed;
            message = $"Sync stopped part way ({ex.Message}). Files already copied are complete; the rest sync next time.";
        }

        try
        {
            store.Write(state with
            {
                LastSyncUtc = status == SaveSyncStatus.Synced ? Stamp(now) : state.LastSyncUtc,
                LastResult = message,
                Base = run.Base,
                Conflicts = run.Conflicts,
            });
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Files are already copied; without the new base the next sync re-compares everything (review L11).
            status = SaveSyncStatus.Failed;
            message += $" Tallgrass could not save its sync notes ({ex.Message}); the next sync checks everything again.";
        }

        return new SaveSyncResult(status, message, run.Sent, run.BroughtIn, run.NewConflicts, run.BackupFolder);
    }

    /// <summary>Settles one conflict. <paramref name="keepMine"/>: this PC's copy is sent to the folder and the other PC's copy
    /// moves into sync-backups. Otherwise the other PC's copy replaces this one, which is backed up first.</summary>
    public static SaveSyncResult Resolve(string libraryRoot, string rel, bool keepMine, Func<bool> gameRunning, DateTimeOffset now)
    {
        using var gate = LibraryGuard.TryEnter();
        if (gate is null)
        {
            return SaveSyncResult.Only(SaveSyncStatus.Busy, LibraryGuard.BusyMessage);
        }

        var store = new SaveSyncStore(libraryRoot);
        var state = store.Read();
        var conflict = state.Conflicts.FirstOrDefault(c => string.Equals(c.Rel, rel, StringComparison.OrdinalIgnoreCase));
        if (conflict is null || state.Folder is not { } folder)
        {
            return SaveSyncResult.Only(SaveSyncStatus.Refused, $"There is no sync conflict for {rel}.");
        }

        if (gameRunning() || LibraryGuard.AnyLibraryGameOpen(libraryRoot))
        {
            return SaveSyncResult.Only(SaveSyncStatus.GameRunning, "A game is open; close it before choosing which save to keep.");
        }

        if (!Directory.Exists(folder))
        {
            return SaveSyncResult.Only(SaveSyncStatus.FolderMissing, $"The sync folder {folder} is not there (USB stick unplugged?).");
        }

        var run = new Pass(libraryRoot, folder, state, now);
        var local = run.Local(conflict.Rel);
        var theirs = run.Local(conflict.ConflictFile);
        string settled;
        try
        {
            if (keepMine)
            {
                run.Backup(conflict.ConflictFile);
                run.BackupRemoteIfChanged(conflict.Rel, theirs);
                settled = CopyAtomic(local, run.Remote(conflict.Rel));
                File.Delete(theirs);
            }
            else
            {
                if (!File.Exists(theirs))
                {
                    return SaveSyncResult.Only(SaveSyncStatus.Refused, $"The other PC's copy {conflict.ConflictFile} is gone; nothing was changed.");
                }

                run.BackupBeforeOverwrite(conflict.Rel);
                settled = CopyAtomic(theirs, local);
                File.Delete(theirs);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return SaveSyncResult.Only(SaveSyncStatus.Failed, $"Could not settle {rel} ({ex.Message}); nothing was lost, try again.");
        }

        run.Base[conflict.Rel] = settled;
        run.Conflicts.Remove(conflict);
        var message = keepMine ? $"Kept this PC's {Path.GetFileName(local)} and sent it to the sync folder." : $"Now using the other PC's {Path.GetFileName(local)}; this PC's copy is in {BackupFolderName}.";
        try
        {
            store.Write(state with { Base = run.Base, Conflicts = run.Conflicts, LastResult = message });
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return SaveSyncResult.Only(SaveSyncStatus.Failed, $"{message} Tallgrass could not save its sync notes ({ex.Message}); the conflict may show again, pick the same answer.");
        }

        return new SaveSyncResult(SaveSyncStatus.Synced, message, keepMine ? [conflict.Rel] : [], keepMine ? [] : [conflict.Rel], [], run.BackupFolder);
    }

    /// <summary>The synced files under <paramref name="root"/> (a library or a sync folder), as library-relative paths with
    /// forward slashes. Save-history folders are listed separately (<see cref="HistoryFolders"/>): they merge instead.</summary>
    public static IReadOnlyList<string> Files(string root)
    {
        var found = new List<string>();
        if (!Directory.Exists(root))
        {
            return found;
        }

        WalkGames(root, root, found);
        foreach (var name in DataFolders)
        {
            var dir = Path.Combine(root, name);
            if (Directory.Exists(dir))
            {
                found.AddRange(Safely(() => Directory.EnumerateFiles(dir, "*", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true }))
                    .Where(f => !IsScratch(f)).Select(f => Rel(root, f)));
            }
        }

        return found;
    }

    /// <summary>Every *.history folder beside a game, relative to <paramref name="root"/>.</summary>
    public static IReadOnlyList<string> HistoryFolders(string root)
    {
        var found = new List<string>();
        if (Directory.Exists(root))
        {
            WalkHistories(root, root, found);
        }

        return found;
    }

    /// <summary>Review L5: a folder that cannot be listed (permissions, a cloud placeholder) is skipped, never fatal to the sync.</summary>
    private static List<string> Safely(Func<IEnumerable<string>> list)
    {
        try
        {
            return [.. list()];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    private static void WalkGames(string root, string dir, List<string> found)
    {
        foreach (var file in Safely(() => Directory.EnumerateFiles(dir)))
        {
            if (SaveExtensions.Contains(Path.GetExtension(file), StringComparer.OrdinalIgnoreCase))
            {
                found.Add(Rel(root, file));
            }
        }

        foreach (var sub in Safely(() => Directory.EnumerateDirectories(dir)))
        {
            if (!IsSpecialFolder(root, dir, sub))
            {
                WalkGames(root, sub, found);
            }
        }
    }

    private static void WalkHistories(string root, string dir, List<string> found)
    {
        foreach (var sub in Safely(() => Directory.EnumerateDirectories(dir)))
        {
            if (Path.GetFileName(sub).EndsWith(".history", StringComparison.OrdinalIgnoreCase))
            {
                found.Add(Rel(root, sub));
            }
            else if (!IsSpecialFolder(root, dir, sub))
            {
                WalkHistories(root, sub, found);
            }
        }
    }

    private static bool IsSpecialFolder(string root, string parent, string sub)
    {
        var name = Path.GetFileName(sub);
        var top = string.Equals(Path.GetFullPath(parent), Path.GetFullPath(root), StringComparison.OrdinalIgnoreCase);
        return name.EndsWith(".history", StringComparison.OrdinalIgnoreCase)
            || name.EndsWith(".states", StringComparison.OrdinalIgnoreCase)
            || (top && (SkippedFolders.Contains(name, StringComparer.OrdinalIgnoreCase) || DataFolders.Contains(name, StringComparer.OrdinalIgnoreCase)
                // Review L5: only the library's own layout (one folder per system); a sync folder shared with other things holds
                // other folders whose .sav files are not ours.
                || !SystemFolders.Contains(name, StringComparer.OrdinalIgnoreCase)));
    }

    private static readonly string[] SystemFolders = [.. Enum.GetNames<GameSystem>().Where(n => n != nameof(GameSystem.Unknown))];

    /// <summary>Half-written or side files that never travel: copy parts, atomic-write temps, conflict copies.</summary>
    private static bool IsScratch(string path)
    {
        var name = Path.GetFileName(path);
        return name.EndsWith(PartSuffix, StringComparison.OrdinalIgnoreCase)
            || name.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase)
            || name.EndsWith(".part", StringComparison.OrdinalIgnoreCase)
            || name.Contains(ConflictMarker, StringComparison.OrdinalIgnoreCase);
    }

    private static string Rel(string root, string path) => Path.GetRelativePath(root, path).Replace('\\', '/');

    /// <summary>Copies <paramref name="source"/> over <paramref name="dest"/> so a crash or pulled USB stick never leaves a
    /// half-written file under the real name: bytes go to "&lt;dest&gt;.sync-part", are flushed, then renamed.</summary>
    /// <summary>Returns the SHA-256 of the bytes that were copied (review L7: hashed on the way through, so a file that changed
    /// between the compare and the copy is recorded as what actually landed, never as a false conflict next time).</summary>
    internal static string CopyAtomic(string source, string dest)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
        var part = dest + PartSuffix;
        try
        {
            string hash;
            using (var input = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (var output = new FileStream(part, FileMode.Create, FileAccess.Write, FileShare.None))
            using (var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256))
            {
                var buffer = new byte[81920];
                int read;
                while ((read = input.Read(buffer, 0, buffer.Length)) > 0)
                {
                    sha.AppendData(buffer, 0, read);
                    output.Write(buffer, 0, read);
                }

                output.Flush(flushToDisk: true);
                hash = Convert.ToHexString(sha.GetHashAndReset());
            }

            BeforeRename?.Invoke(dest);
            File.Move(part, dest, overwrite: true);
            return hash;
        }
        catch
        {
            TryDelete(part);
            throw;
        }
    }

    internal static string Hash(string path)
    {
        using var s = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        return Convert.ToHexString(SHA256.HashData(s));
    }

    internal static bool IsPlainFileName(string? name) =>
        !string.IsNullOrEmpty(name) && name == Path.GetFileName(name) && name is not ("." or "..") && name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0;

    /// <summary>"vault/&lt;id&gt;.pkN": a Pokemon file directly in the Vault folder (not index.json).</summary>
    private static bool IsVaultPokemon(string rel) =>
        rel.StartsWith(VaultStore.FolderName + "/", StringComparison.OrdinalIgnoreCase)
        && rel.IndexOf('/', VaultStore.FolderName.Length + 1) < 0
        && Path.GetExtension(rel).StartsWith(".pk", StringComparison.OrdinalIgnoreCase);

    /// <summary>"journal/&lt;game&gt;.json".</summary>
    private static bool IsJournalFile(string rel) =>
        rel.StartsWith(JournalStore.FolderName + "/", StringComparison.OrdinalIgnoreCase)
        && rel.IndexOf('/', JournalStore.FolderName.Length + 1) < 0
        && rel.EndsWith(".json", StringComparison.OrdinalIgnoreCase);

    /// <summary>Both PCs' sessions, one per start time (the later end wins), oldest first. Title and system from this PC unless empty.</summary>
    internal static JournalGameState MergeJournal(JournalGameState mine, JournalGameState theirs)
    {
        var sessions = new Dictionary<string, JournalSession>(StringComparer.Ordinal);
        foreach (var s in mine.Sessions.Concat(theirs.Sessions))
        {
            if (!sessions.TryGetValue(s.Start, out var have) || (s.EndTime ?? DateTimeOffset.MinValue) > (have.EndTime ?? DateTimeOffset.MinValue))
            {
                sessions[s.Start] = s;
            }
        }

        return new JournalGameState
        {
            GameId = mine.GameId.Length > 0 ? mine.GameId : theirs.GameId,
            Title = mine.Title.Length > 0 ? mine.Title : theirs.Title,
            System = mine.System.Length > 0 ? mine.System : theirs.System,
            Sessions = [.. sessions.Values.OrderBy(s => s.StartTime ?? DateTimeOffset.MinValue).ThenBy(s => s.Start, StringComparer.Ordinal)],
        };
    }

    /// <summary>Every Vault entry from either index, one per Pokemon file, in deposit order. An entry whose file is gone is dropped
    /// the next time the Vault is listed (the file sync carries withdrawals), so the union can never resurrect one.</summary>
    internal static VaultIndex MergeVault(VaultIndex mine, VaultIndex theirs) => new()
    {
        Entries = [.. mine.Entries.Concat(theirs.Entries).Where(e => IsPlainFileName(e.FileName))
            .DistinctBy(e => e.FileName, StringComparer.OrdinalIgnoreCase).OrderBy(e => e.DepositedAt, StringComparer.Ordinal)],
    };

    private static string? HashOrNull(string path) => File.Exists(path) ? Hash(path) : null;

    private static string Stamp(DateTimeOffset t) => t.UtcDateTime.ToString("O", CultureInfo.InvariantCulture);

    private static string Normalise(string dir) =>
        Path.GetFullPath(dir).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }

    /// <summary>One sync or resolve: the two roots, the base being updated, and what happened.</summary>
    private sealed class Pass(string libraryRoot, string folder, SaveSyncState state, DateTimeOffset now)
    {
        public Dictionary<string, string> Base { get; } = new(state.Base, StringComparer.OrdinalIgnoreCase);

        public List<SaveSyncConflict> Conflicts { get; } = [.. state.Conflicts];

        public List<string> Sent { get; } = [];

        public List<string> BroughtIn { get; } = [];

        public List<SaveSyncConflict> NewConflicts { get; } = [];

        public List<string> Merged { get; } = [];

        public string? BackupFolder { get; private set; }

        public string Local(string rel) => Under(libraryRoot, rel);

        public string Remote(string rel) => Under(folder, rel);

        /// <summary>Joins a relative name onto a root and refuses a result outside it (a "..\" in a name read from the sync
        /// folder must never reach a path; review M2).</summary>
        private static string Under(string root, string rel)
        {
            var path = Path.GetFullPath(Path.Combine(root, rel.Replace('/', Path.DirectorySeparatorChar)));
            if (!path.StartsWith(Normalise(root), StringComparison.OrdinalIgnoreCase))
            {
                throw new IOException($"A name points outside the folder: {rel}");
            }

            return path;
        }

        /// <summary>Leftover ".sync-part" files from an interrupted copy: all of ours (no other writer), and the folder's once they
        /// are 10 minutes old (another PC may be mid-copy right now).</summary>
        public void SweepParts()
        {
            Sweep(libraryRoot, TimeSpan.Zero);
            Sweep(folder, TimeSpan.FromMinutes(10));
        }

        private void Sweep(string root, TimeSpan minAge)
        {
            foreach (var part in Safely(() => Directory.EnumerateFiles(root, "*" + PartSuffix, new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true })))
            {
                if (now.UtcDateTime - File.GetLastWriteTimeUtc(part) >= minAge)
                {
                    TryDelete(part);
                }
            }
        }

        public void SyncFiles()
        {
            var pending = Conflicts.Select(c => c.Rel).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var rels = Files(libraryRoot).Concat(Files(folder)).Distinct(StringComparer.OrdinalIgnoreCase).Where(r => !pending.Contains(r))
                .OrderBy(r => r.EndsWith("/index.json", StringComparison.OrdinalIgnoreCase) ? 1 : 0).ThenBy(r => r, StringComparer.Ordinal); // Vault index last: its Pokemon files land first
            foreach (var rel in rels)
            {
                var local = Local(rel);
                var remote = Remote(rel);
                var l = HashOrNull(local);
                var r = HashOrNull(remote);
                Base.TryGetValue(rel, out var b);
                if (l == r)
                {
                    Base[rel] = l!;
                }
                else if (b is not null && IsVaultPokemon(rel) && l is null && r == b)
                {
                    // Withdrawn from the Vault here since the last sync: the other side's copy goes too, or the next List would
                    // bring the Pokemon back while it is also in the save (review M1).
                    File.Delete(remote);
                    Base.Remove(rel);
                }
                else if (b is not null && IsVaultPokemon(rel) && r is null && l == b)
                {
                    BackupBeforeOverwrite(rel); // withdrawn on the other PC
                    File.Delete(local);
                    Base.Remove(rel);
                }
                else if (l is null || (r is not null && l == b))
                {
                    BackupBeforeOverwrite(rel);
                    Base[rel] = CopyAtomic(remote, local);
                    BroughtIn.Add(rel);
                }
                else if (r is null || r == b)
                {
                    Base[rel] = CopyAtomic(local, remote);
                    Sent.Add(rel);
                }
                else if (TryMerge(rel, local, remote) is { } merged)
                {
                    // Review L4: both PCs played; the journal and the Vault index merge instead of waiting for a pick.
                    Base[rel] = merged;
                    Merged.Add(rel);
                }
                else
                {
                    var name = Path.GetFileName(local) + ConflictMarker + now.ToLocalTime().ToString("yyyyMMdd-HHmm", CultureInfo.InvariantCulture);
                    var copy = Path.Combine(Path.GetDirectoryName(local)!, name);
                    for (var i = 1; File.Exists(copy); i++)
                    {
                        copy = Path.Combine(Path.GetDirectoryName(local)!, $"{name}-{i}");
                    }

                    CopyAtomic(remote, copy);
                    var conflict = new SaveSyncConflict { Rel = rel, ConflictFile = SaveSync.Rel(libraryRoot, copy), FoundUtc = Stamp(now) };
                    Conflicts.Add(conflict);
                    NewConflicts.Add(conflict);
                }
            }
        }

        /// <summary>Review L4: a journal file or the Vault index changed on both PCs merges (union) instead of conflicting.
        /// Returns the hash of the merged file now on both sides, or null when the file is not mergeable or unreadable.</summary>
        private string? TryMerge(string rel, string local, string remote)
        {
            try
            {
                if (IsJournalFile(rel))
                {
                    var merged = MergeJournal(VersionedJson.Read(local, new JournalGameState()), VersionedJson.Read(remote, new JournalGameState()));
                    return WriteMerged(rel, local, remote, merged);
                }

                if (rel.Equals(VaultStore.FolderName + "/index.json", StringComparison.OrdinalIgnoreCase))
                {
                    var merged = MergeVault(VersionedJson.Read(local, new VaultIndex()), VersionedJson.Read(remote, new VaultIndex()));
                    return WriteMerged(rel, local, remote, merged);
                }
            }
            catch (Exception ex) when (ex is CorruptManifestException or NewerSchemaException or System.Text.Json.JsonException)
            {
                // a damaged or newer file stays a normal conflict
            }

            return null;
        }

        private string WriteMerged<T>(string rel, string local, string remote, T merged)
        {
            BackupBeforeOverwrite(rel);
            VersionedJson.Write(local, merged);
            return CopyAtomic(local, remote);
        }

        /// <summary>Save histories merge: each side ends with the newest <see cref="SaveHistory.MaxVersions"/> versions of both,
        /// so playing on two PCs never conflicts here. Version files are never rewritten, only added.</summary>
        public void SyncHistories()
        {
            var folders = HistoryFolders(libraryRoot).Concat(HistoryFolders(folder)).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.Ordinal);
            foreach (var rel in folders)
            {
                var localManifest = Local(rel + "/" + HistoryManifest);
                var remoteManifest = Remote(rel + "/" + HistoryManifest);
                List<SaveVersion> mine, theirs;
                try
                {
                    mine = VersionedJson.Read<List<SaveVersion>>(localManifest, []);
                    theirs = VersionedJson.Read<List<SaveVersion>>(remoteManifest, []);
                }
                catch (Exception ex) when (ex is CorruptManifestException or NewerSchemaException)
                {
                    continue; // a damaged or newer history is left alone on both sides; the save files themselves still sync
                }

                var merged = mine.Concat(theirs).Where(v => IsPlainFileName(v.FileName)).DistinctBy(v => v.FileName, StringComparer.OrdinalIgnoreCase)
                    .Where(v => File.Exists(Local(rel + "/" + v.FileName)) || File.Exists(Remote(rel + "/" + v.FileName)))
                    .OrderByDescending(v => v.SavedAtUtc).Take(SaveHistory.MaxVersions).ToList();
                foreach (var version in merged)
                {
                    var fileRel = rel + "/" + version.FileName;
                    if (!File.Exists(Local(fileRel)))
                    {
                        CopyAtomic(Remote(fileRel), Local(fileRel));
                        BroughtIn.Add(fileRel);
                    }
                    else if (!File.Exists(Remote(fileRel)))
                    {
                        CopyAtomic(Local(fileRel), Remote(fileRel));
                        Sent.Add(fileRel);
                    }
                }

                var names = merged.Select(v => v.FileName).ToHashSet(StringComparer.OrdinalIgnoreCase);
                if (!names.SetEquals(mine.Select(v => v.FileName)))
                {
                    VersionedJson.Write(localManifest, merged);
                }

                if (!names.SetEquals(theirs.Select(v => v.FileName)))
                {
                    VersionedJson.Write(remoteManifest, merged);
                }
            }
        }

        /// <summary>Before a local file is replaced: a copy in sync-backups\&lt;time&gt;\, and a save also into its own save history
        /// (the existing save-safety path, so the Restore list shows it).</summary>
        public void BackupBeforeOverwrite(string rel)
        {
            var local = Local(rel);
            if (!File.Exists(local))
            {
                return;
            }

            Backup(rel);
            var ext = Path.GetExtension(local);
            if (ext.Equals(".sav", StringComparison.OrdinalIgnoreCase) || ext.Equals(ThreeDsSaveSync.Extension, StringComparison.OrdinalIgnoreCase))
            {
                new SaveHistory(LibrarySavePaths.HistoryFolder(local)).SnapshotSaveEnd(local);
            }
        }

        /// <summary>Moves or copies one local file into this pass's sync-backups folder (created on first use; the oldest beyond
        /// <see cref="KeepBackups"/> are pruned).</summary>
        public void Backup(string rel)
        {
            CopyToBackup(Local(rel), rel);
        }

        /// <summary>Review L11: keep-mine replaces the sync folder's file; if the other PC changed it again since the conflict was
        /// found (it no longer matches the kept copy), that newest version goes to sync-backups\ first.</summary>
        public void BackupRemoteIfChanged(string rel, string theirsCopy)
        {
            var remote = Remote(rel);
            if (File.Exists(remote) && File.Exists(theirsCopy) && Hash(remote) != Hash(theirsCopy))
            {
                CopyToBackup(remote, "other-pc/" + rel);
            }
        }

        private void CopyToBackup(string source, string rel)
        {
            if (!File.Exists(source))
            {
                return;
            }

            if (BackupFolder is null)
            {
                var root = Path.Combine(libraryRoot, BackupFolderName);
                var stamp = now.ToLocalTime().ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
                var dir = Path.Combine(root, stamp);
                for (var i = 1; Directory.Exists(dir); i++)
                {
                    dir = Path.Combine(root, $"{stamp}-{i}");
                }

                Directory.CreateDirectory(dir);
                BackupFolder = dir;
                foreach (var old in Directory.EnumerateDirectories(root).OrderByDescending(d => Path.GetFileName(d), StringComparer.Ordinal).Skip(KeepBackups))
                {
                    try
                    {
                        Directory.Delete(old, recursive: true);
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                    {
                    }
                }
            }

            var dest = Path.Combine(BackupFolder, rel.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
            File.Copy(source, dest, overwrite: true);
        }

        public string Summary()
        {
            var files = Sent.Count + BroughtIn.Count;
            var text = files == 0 && NewConflicts.Count == 0 && Merged.Count == 0
                ? "Everything was already in step."
                : $"Sent {Sent.Count} file(s), brought in {BroughtIn.Count}." + (Merged.Count > 0 ? $" Merged {Merged.Count} progress file(s) from both PCs." : "");
            if (NewConflicts.Count > 0)
            {
                text += $" {NewConflicts.Count} file(s) changed on both PCs: both copies were kept, pick one in Save sync.";
            }

            return text;
        }
    }
}
