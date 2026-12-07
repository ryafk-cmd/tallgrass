namespace Tallgrass.Core;

/// <summary>Task V1-7: a restorable copy of everything an update could put at risk: battery saves (.sav), clock state
/// (.rtc), save-state folders (.states), save-history folders (.history, which hold history.json) and the manifests
/// library.json, controllers.json and player-settings.json. Copies land in <c>Library\backups\&lt;version&gt;\</c>, keeping the same relative
/// layout; ROM copies and covers are not backed up because no update or migration rewrites them.</summary>
public static class LibraryBackup
{
    public const string FolderName = "backups";
    public const int KeepCount = 3;

    // Task V13-4: a 3DS game's whole save (Azahar's SD card files) is one .3dsave pack beside the game.
    private static readonly string[] SaveExtensions = [".sav", ".rtc", ThreeDsSaveSync.Extension];
    private static readonly string[] ManifestFiles = ["library.json", "controllers.json", PlayerSettingsStore.FileName, SaveSyncStore.FileName];

    /// <summary>Backs up into <c>backups\&lt;label&gt;</c> (replacing an earlier backup with the same label, so a retry
    /// after a failure starts clean), then prunes to the newest <see cref="KeepCount"/>. Returns the backup folder.
    /// Any failure throws and removes the half-written folder: the caller must not go on to apply the update.</summary>
    public static string Create(string libraryRoot, string label)
    {
        var dest = Path.Combine(libraryRoot, FolderName, Sanitize(label));
        if (Directory.Exists(dest))
        {
            Directory.Delete(dest, recursive: true);
        }

        try
        {
            Directory.CreateDirectory(dest);
            foreach (var name in ManifestFiles)
            {
                var file = Path.Combine(libraryRoot, name);
                if (File.Exists(file))
                {
                    File.Copy(file, Path.Combine(dest, name), overwrite: true);
                }
            }

            BackUpSaves(libraryRoot, dest);

            // Marker written last: a backup without it was interrupted and is never used for a restore.
            File.WriteAllText(Path.Combine(dest, CompleteMarker), DateTimeOffset.UtcNow.ToString("O", System.Globalization.CultureInfo.InvariantCulture));
        }
        catch
        {
            TryDelete(dest);
            throw;
        }

        Prune(libraryRoot);
        return dest;
    }

    /// <summary>Copies every backed-up file back over the library (files created after the backup are left alone).
    /// Refuses an incomplete backup.</summary>
    public static void Restore(string libraryRoot, string backupFolder)
    {
        if (!File.Exists(Path.Combine(backupFolder, CompleteMarker)))
        {
            throw new InvalidOperationException($"Backup {backupFolder} is incomplete and cannot be restored.");
        }

        foreach (var file in Directory.EnumerateFiles(backupFolder, "*", SearchOption.AllDirectories))
        {
            var rel = Path.GetRelativePath(backupFolder, file);
            if (rel == CompleteMarker)
            {
                continue;
            }

            var target = Path.Combine(libraryRoot, rel);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target, overwrite: true);
        }
    }

    /// <summary>Backup folders, newest first.</summary>
    public static IReadOnlyList<string> List(string libraryRoot)
    {
        var root = Path.Combine(libraryRoot, FolderName);
        return !Directory.Exists(root)
            ? []
            : Directory.EnumerateDirectories(root).OrderByDescending(d => Directory.GetLastWriteTimeUtc(d)).ThenByDescending(d => d, StringComparer.Ordinal).ToList();
    }

    internal const string CompleteMarker = ".complete";

    /// <summary>Saves, clock files, state folders and history manifests in <paramref name="dir"/> and every folder under it.
    /// Games live in one folder per system (GameBoy\, GameBoyAdvance\ ...) with their saves beside them, so the walk goes
    /// down; backup folders themselves are skipped.</summary>
    private static void BackUpSaves(string dir, string dest)
    {
        foreach (var file in Directory.EnumerateFiles(dir))
        {
            if (SaveExtensions.Contains(Path.GetExtension(file), StringComparer.OrdinalIgnoreCase))
            {
                Directory.CreateDirectory(dest);
                File.Copy(file, Path.Combine(dest, Path.GetFileName(file)), overwrite: true);
            }
        }

        foreach (var sub in Directory.EnumerateDirectories(dir))
        {
            var name = Path.GetFileName(sub);
            if (name.EndsWith(".history", StringComparison.OrdinalIgnoreCase))
            {
                // Only the manifest: the version files are never rewritten by an update or migration, and copying
                // them into every backup would multiply the history (task V1-11).
                var manifest = Path.Combine(sub, "history.json");
                if (File.Exists(manifest))
                {
                    Directory.CreateDirectory(Path.Combine(dest, name));
                    File.Copy(manifest, Path.Combine(dest, name, "history.json"), overwrite: true);
                }
            }
            else if (name.EndsWith(".states", StringComparison.OrdinalIgnoreCase)
                || TallgrassDataFolders.Contains(name, StringComparer.OrdinalIgnoreCase))
            {
                // Tasks V14-5 and V14-5b: milestones, Nuzlocke runs and shiny hunts are progress a player would hate to
                // lose; small JSON files, copied whole. V15-4: the Vault's Pokemon files and index too.
                CopyDirectory(sub, Path.Combine(dest, name));
            }
            else if (!SkippedFolders.Contains(name, StringComparer.OrdinalIgnoreCase))
            {
                BackUpSaves(sub, Path.Combine(dest, name));
            }
        }
    }

    /// <summary>Per-game JSON folders Tallgrass itself writes under the library (add any new one here).</summary>
    public static readonly string[] TallgrassDataFolders = [MilestoneStore.FolderName, NuzlockeStore.FolderName, ShinyHuntStore.FolderName, GameSettingsStore.FolderName, JournalStore.FolderName, VaultStore.FolderName, PokewalkerStore.FolderName, SplitsStore.FolderName, ChallengeStore.FolderName, TeamStore.FolderName, SoulLinkStore.FolderName, GameNotesStore.FolderName, GameCheatsStore.FolderName, BattleRecapStore.FolderName, MemoryWatchStore.FolderName, BreedingGoal.FolderName, LibraryRemoval.FolderName];

    private static readonly string[] SkippedFolders = [FolderName, HackUpdates.BackupFolderName, SaveSync.BackupFolderName];

    private static void Prune(string libraryRoot)
    {
        foreach (var old in List(libraryRoot).Skip(KeepCount))
        {
            TryDelete(old);
        }
    }

    private static string Sanitize(string label)
    {
        var bad = Path.GetInvalidFileNameChars();
        var clean = new string(label.Select(c => bad.Contains(c) ? '_' : c).ToArray()).Trim();
        return clean.Length == 0 ? "unversioned" : clean;
    }

    private static void CopyDirectory(string source, string dest)
    {
        Directory.CreateDirectory(dest);
        foreach (var file in Directory.EnumerateFiles(source))
        {
            File.Copy(file, Path.Combine(dest, Path.GetFileName(file)), overwrite: true);
        }

        foreach (var dir in Directory.EnumerateDirectories(source))
        {
            CopyDirectory(dir, Path.Combine(dest, Path.GetFileName(dir)));
        }
    }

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
