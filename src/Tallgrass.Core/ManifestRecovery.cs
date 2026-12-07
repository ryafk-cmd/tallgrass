namespace Tallgrass.Core;

/// <summary>What is left to offer after a manifest turned out unreadable (task V1-11).</summary>
/// <param name="CorruptCopyPath">Where the damaged file was moved (never deleted), or null if it could not be moved.</param>
/// <param name="BackupManifestPath">The newest complete backup's readable copy of the same manifest, or null when none exists.</param>
/// <param name="BackupLabel">The backup folder's name (the app version it was taken for), or null.</param>
public sealed record RecoveryOffer(string? CorruptCopyPath, string? BackupManifestPath, string? BackupLabel);

/// <summary>Task V1-11: a damaged manifest (library.json, controllers.json, history.json) must never crash the app or be
/// silently overwritten. It is moved aside as <c>&lt;name&gt;.corrupt</c>, the app carries on with an empty list, and the newest
/// readable copy in <c>Library\backups</c> is offered for restore.</summary>
public static class ManifestRecovery
{
    /// <summary>Moves the unreadable <paramref name="manifestPath"/> to a unique .corrupt name and looks for a backup copy.</summary>
    public static RecoveryOffer Quarantine(string libraryRoot, string manifestPath)
    {
        var corrupt = MoveAside(manifestPath);
        string? backupPath = null;
        string? label = null;
        var name = Path.GetRelativePath(libraryRoot, manifestPath);
        if (!name.StartsWith("..", StringComparison.Ordinal))
        {
            foreach (var backup in LibraryBackup.List(libraryRoot))
            {
                var candidate = Path.Combine(backup, name);
                if (File.Exists(Path.Combine(backup, LibraryBackup.CompleteMarker)) && IsReadable(candidate))
                {
                    backupPath = candidate;
                    label = Path.GetFileName(backup);
                    break;
                }
            }
        }

        return new RecoveryOffer(corrupt, backupPath, label);
    }

    /// <summary>Puts a backup's copy of the manifest back. Whatever is at <paramref name="manifestPath"/> now (for example
    /// a list started fresh since) is moved aside first, so nothing is lost.</summary>
    public static void Restore(string manifestPath, string backupManifestPath)
    {
        if (File.Exists(manifestPath))
        {
            MoveAside(manifestPath);
        }

        File.Copy(backupManifestPath, manifestPath, overwrite: false);
    }

    /// <summary>Reads a manifest; when it is damaged, moves it aside and returns <paramref name="fallback"/> instead of
    /// throwing (controllers.json and save histories, where starting empty is harmless).</summary>
    public static T ReadOrQuarantine<T>(string path, T fallback, Action<string>? onQuarantined = null)
    {
        try
        {
            return VersionedJson.Read(path, fallback);
        }
        catch (CorruptManifestException ex)
        {
            var moved = MoveAside(path);
            onQuarantined?.Invoke($"{ex.Message} Moved to {moved}.");
            return fallback;
        }
    }

    private static string? MoveAside(string path)
    {
        try
        {
            var target = path + ".corrupt";
            for (var i = 2; File.Exists(target); i++)
            {
                target = path + ".corrupt" + i;
            }

            File.Move(path, target);
            return target;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static bool IsReadable(string path)
    {
        try
        {
            return VersionedJson.ReadVersion(path) is not null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            return false;
        }
    }
}
