using System.Security.Cryptography;

namespace Tallgrass.Core;

/// <summary>One versioned copy of a save file, kept in a game's save-history folder.</summary>
public sealed record SaveVersion(string FileName, DateTimeOffset SavedAtUtc, string Sha256, long SizeBytes);

/// <summary>Versioned history for one game's save file: every session end keeps a copy (task goal), and any
/// version can be restored later. A restore always backs up whatever is currently live first, so a restore
/// can never overwrite the current save without a backup of it existing in history.</summary>
public sealed class SaveHistory(string historyFolder)
{
    private const string ManifestFileName = "history.json";

    /// <summary>Most versions kept per game; the oldest go first (task V1-11).</summary>
    public const int MaxVersions = 20;

    public string HistoryFolder { get; } = historyFolder;

    /// <summary>Session end: copies the current live save into history. Returns null if there's no live
    /// save yet (nothing to snapshot) — not an error, just nothing happened this session.</summary>
    public SaveVersion? SnapshotSaveEnd(string liveSavePath)
    {
        ArgumentNullException.ThrowIfNull(liveSavePath);
        return File.Exists(liveSavePath) ? CopyIntoHistory(liveSavePath) : null;
    }

    /// <summary>All kept versions, newest first.</summary>
    public IReadOnlyList<SaveVersion> ListVersions()
    {
        var path = Path.Combine(HistoryFolder, ManifestFileName);
        if (!File.Exists(path))
        {
            return [];
        }

        var versions = ManifestRecovery.ReadOrQuarantine<List<SaveVersion>>(path, []);
        return versions.OrderByDescending(v => v.SavedAtUtc).ToList();
    }

    /// <summary>Restores <paramref name="version"/> over the live save. If a save currently exists at
    /// <paramref name="liveSavePath"/>, it is backed up into history first — a restore never discards the
    /// current save without a copy of it existing in history.</summary>
    public SaveVersion Restore(string liveSavePath, SaveVersion version)
    {
        ArgumentNullException.ThrowIfNull(liveSavePath);
        ArgumentNullException.ThrowIfNull(version);

        var versionPath = Path.Combine(HistoryFolder, version.FileName);
        if (!File.Exists(versionPath))
        {
            throw new FileNotFoundException("Save history version not found.", versionPath);
        }

        // Read first: the pre-restore copy below can prune the oldest version, which may be this very one (review v1.14 M1).
        var versionBytes = File.ReadAllBytes(versionPath);

        if (File.Exists(liveSavePath))
        {
            CopyIntoHistory(liveSavePath);
        }

        var liveDir = Path.GetDirectoryName(liveSavePath);
        if (!string.IsNullOrEmpty(liveDir))
        {
            Directory.CreateDirectory(liveDir);
        }

        AtomicFile.WriteAllBytes(liveSavePath, versionBytes); // a crash here leaves the old file, never a truncated one (V16-6 L5)
        return version;
    }

    private SaveVersion CopyIntoHistory(string sourcePath)
    {
        Directory.CreateDirectory(HistoryFolder);
        var hash = HashFile(sourcePath);

        // Nothing changed since the newest kept version: no new copy (task V1-11).
        var existing = ListVersions();
        var newest = existing.Count > 0 ? existing[0] : null;
        if (newest is not null && string.Equals(newest.Sha256, hash, StringComparison.OrdinalIgnoreCase) && File.Exists(Path.Combine(HistoryFolder, newest.FileName)))
        {
            return newest;
        }

        var savedAt = DateTimeOffset.UtcNow;
        var fileName = UniqueFileName($"{savedAt:yyyyMMdd-HHmmss}-{hash[..8]}{Path.GetExtension(sourcePath)}");
        var destPath = Path.Combine(HistoryFolder, fileName);
        File.Copy(sourcePath, destPath, overwrite: false);

        var version = new SaveVersion(fileName, savedAt, hash, new FileInfo(destPath).Length);
        AppendToManifest(version);
        return version;
    }

    private void AppendToManifest(SaveVersion version)
    {
        var versions = new List<SaveVersion>(ListVersions()) { version };
        var path = Path.Combine(HistoryFolder, ManifestFileName);
        var excess = versions.OrderByDescending(v => v.SavedAtUtc).Skip(MaxVersions).ToList();
        VersionedJson.Write(path, versions.Except(excess).ToList());
        foreach (var old in excess)
        {
            try
            {
                File.Delete(Path.Combine(HistoryFolder, old.FileName));
            }
            catch (IOException)
            {
            }
        }
    }

    private string UniqueFileName(string fileName)
    {
        var stem = Path.GetFileNameWithoutExtension(fileName);
        var ext = Path.GetExtension(fileName);
        var name = fileName;
        var i = 1;
        while (File.Exists(Path.Combine(HistoryFolder, name)))
        {
            name = $"{stem}-{i}{ext}";
            i++;
        }

        return name;
    }

    private static string HashFile(string path)
    {
        using var s = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(s));
    }
}
