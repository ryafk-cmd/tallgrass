namespace Tallgrass.Core;

public enum MigrationOutcome
{
    /// <summary>Every manifest was already at the current schema version; nothing was touched.</summary>
    UpToDate,

    /// <summary>Manifests were upgraded (after a backup).</summary>
    Migrated,

    /// <summary>A manifest could not be upgraded; the backup was restored, so the library is as it was.</summary>
    RolledBack,

    /// <summary>A manifest is damaged (empty, cut off, not JSON). Nothing was touched and no backup was taken: the app moves the
    /// file aside and offers a restore (task V1-11).</summary>
    Unreadable,

    /// <summary>A manifest is from a newer Tallgrass. Nothing was touched; this version must not write to the library.</summary>
    NewerThanSupported,
}

public sealed record MigrationResult(MigrationOutcome Outcome, string? BackupFolder, string? Error);

/// <summary>Task V1-7: brings every manifest in a library up to <see cref="VersionedJson.Current"/> at app start, after an
/// update. Order of safety: (1) find out whether anything needs upgrading, touching nothing; (2) back up saves, states
/// and manifests; (3) upgrade each file; (4) if any file fails, restore the backup and report it. Saves themselves
/// (.sav/.rtc/state files) are never rewritten by a migration.</summary>
public static class LibraryMigrator
{
    /// <summary>Every schema-versioned manifest under the library: library.json, controllers.json, player-settings.json and each game's
    /// history.json inside its .history folder.</summary>
    public static IReadOnlyList<string> ManifestPaths(string libraryRoot)
    {
        var paths = new List<string>();
        foreach (var name in new[] { "library.json", "controllers.json", PlayerSettingsStore.FileName })
        {
            var p = Path.Combine(libraryRoot, name);
            if (File.Exists(p))
            {
                paths.Add(p);
            }
        }

        if (Directory.Exists(libraryRoot))
        {
            // Histories live beside their ROM, which the importer puts in per-system folders (GameBoyColor\x.history), so this
            // walks the whole library, skipping the backup folders (their copies are never migrated in place).
            foreach (var dir in Directory.EnumerateDirectories(libraryRoot, "*.history", SearchOption.AllDirectories)
                         .Where(d => !IsInsideBackup(libraryRoot, d)))
            {
                var p = Path.Combine(dir, "history.json");
                if (File.Exists(p))
                {
                    paths.Add(p);
                }
            }
        }

        return paths;
    }

    private static bool IsInsideBackup(string libraryRoot, string dir)
    {
        var relative = Path.GetRelativePath(libraryRoot, dir).Split(Path.DirectorySeparatorChar);
        return relative.Any(part => part.Equals(LibraryBackup.FolderName, StringComparison.OrdinalIgnoreCase)
            || part.Equals(HackUpdates.BackupFolderName, StringComparison.OrdinalIgnoreCase));
    }

    /// <param name="libraryRoot">The managed library folder.</param>
    /// <param name="backupLabel">Folder name for the backup taken first, normally the running app version.</param>
    /// <param name="migrations">Per-version data migrations (see VersionedJson.Read); tests inject one to force a failure.</param>
    public static MigrationResult Migrate(string libraryRoot, string backupLabel, IReadOnlyDictionary<int, Func<System.Text.Json.Nodes.JsonNode?, System.Text.Json.Nodes.JsonNode?>>? migrations = null)
    {
        var manifests = ManifestPaths(libraryRoot);
        var needUpgrade = new List<string>();
        try
        {
            foreach (var path in manifests)
            {
                var version = VersionedJson.ReadVersion(path);
                if (version > VersionedJson.Current)
                {
                    return new MigrationResult(MigrationOutcome.NewerThanSupported, null,
                        new NewerSchemaException(path, version.Value, VersionedJson.Current).Message);
                }

                if (version < VersionedJson.Current)
                {
                    needUpgrade.Add(path);
                }
            }
        }
        catch (CorruptManifestException ex)
        {
            // Not something a schema step can fix; leave it as it is. The app quarantines it and offers a backup.
            return new MigrationResult(MigrationOutcome.Unreadable, null, ex.Message);
        }

        if (needUpgrade.Count == 0)
        {
            return new MigrationResult(MigrationOutcome.UpToDate, null, null);
        }

        var backup = LibraryBackup.Create(libraryRoot, backupLabel);
        try
        {
            foreach (var path in needUpgrade)
            {
                VersionedJson.UpgradeInPlace(path, migrations);
            }

            return new MigrationResult(MigrationOutcome.Migrated, backup, null);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException or InvalidOperationException)
        {
            LibraryBackup.Restore(libraryRoot, backup);
            return new MigrationResult(MigrationOutcome.RolledBack, backup, ex.Message);
        }
    }
}
