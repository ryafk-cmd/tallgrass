using System.IO.Compression;

namespace Tallgrass.Core;

/// <summary>
/// Keeps a 3DS game's save safe in the library (task V13-4). Azahar never exposes save RAM: the game's save is a folder
/// tree it writes under the core's system dir, <c>&lt;scratch&gt;\Azahar\sdmc\Nintendo 3DS\&lt;id0&gt;\&lt;id1&gt;\</c>, holding
/// <c>title\&lt;high&gt;\&lt;low&gt;\data\00000001\*</c> (Pokemon: one "main" file), <c>data\00000001.metadata</c> (the
/// archive's format record; without the folder the game formats a NEW save) and the game's <c>extdata\</c>. The scratch dir
/// sits in %TEMP% and belongs to one game, so the whole <c>sdmc</c> folder is that game's save.
/// <para>The library keeps it as ONE file next to the game, <c>&lt;game&gt;.3dsave</c>: a zip of the sdmc tree whose bytes
/// depend only on the files' names and contents (sorted entries, fixed timestamps), so SaveHistory's "unchanged, no new
/// copy" check and LibraryBackup's per-file copy work exactly as they do for a .sav. Writes go to a temp file first and
/// replace the pack in one rename, so the library never holds half a save.</para>
/// </summary>
public sealed class ThreeDsSaveSync
{
    public const string Extension = ".3dsave";

    /// <summary>Main save file names PKHeX reads for Gen 6-7 (X/Y, OR/AS, S/M, US/UM all use "main").</summary>
    public const string MainFileName = "main";

    /// <summary>Maximum total uncompressed bytes allowed when extracting a 3DS save pack (zip-bomb guard).</summary>
    public const long MaxUncompressedBytes = 64L * 1024 * 1024;

    /// <summary>Maximum entries allowed in a 3DS save pack.</summary>
    public const int MaxEntries = 1024;

    /// <summary>Maximum size of a single 3DS main save file read into memory.</summary>
    public const int MaxMainSaveBytes = 8 * 1024 * 1024;

    private static readonly DateTimeOffset FixedTime = new(1980, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private readonly string sdmcFolder;
    private readonly string packPath;
    private string? packedFingerprint;
    private string? lastSeenFingerprint;

    /// <param name="systemDirectory">The core's system dir (PlaySession's per-game scratch dir).</param>
    /// <param name="romPath">The game's library file; the pack sits beside it.</param>
    public ThreeDsSaveSync(string systemDirectory, string romPath)
    {
        sdmcFolder = SdmcFolder(systemDirectory);
        packPath = PackPath(romPath);
    }

    /// <summary>The library's save pack for a game file.</summary>
    public static string PackPath(string romPath) => Path.ChangeExtension(romPath, Extension);

    /// <summary>Where Azahar keeps the SD card for a system dir.</summary>
    public static string SdmcFolder(string systemDirectory) => Path.Combine(systemDirectory, "Azahar", "sdmc");

    public string Pack => packPath;

    /// <summary>Before the game loads: the scratch SD card becomes exactly the library's save (or empty when the library
    /// has none, so an old scratch save never comes back to life; same rule as NdsSaveSync.ClearScratchSave). Returns true
    /// when a save was restored.</summary>
    public bool SyncBeforeSession()
    {
        DeleteFolder(sdmcFolder);
        if (!File.Exists(packPath))
        {
            packedFingerprint = Fingerprint(sdmcFolder);
            return false;
        }

        Directory.CreateDirectory(sdmcFolder);
        using (var zip = ZipFile.OpenRead(packPath))
        {
            if (zip.Entries.Count > MaxEntries)
            {
                throw new InvalidDataException($"3DS save pack has too many entries ({zip.Entries.Count}).");
            }

            var root = Path.GetFullPath(sdmcFolder) + Path.DirectorySeparatorChar;
            long totalBytes = 0;
            var buffer = new byte[81920];
            foreach (var entry in zip.Entries)
            {
                var target = Path.GetFullPath(Path.Combine(sdmcFolder, entry.FullName));
                if (!target.StartsWith(root, StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidDataException($"3DS save pack entry escapes the save folder: {entry.FullName}");
                }

                if (entry.FullName.EndsWith('/') || entry.FullName.EndsWith('\\'))
                {
                    Directory.CreateDirectory(target);
                    continue;
                }

                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                using var input = entry.Open();
                using var output = new FileStream(target, FileMode.Create, FileAccess.Write, FileShare.None);
                int read;
                while ((read = input.Read(buffer, 0, buffer.Length)) > 0)
                {
                    totalBytes += read;
                    if (totalBytes > MaxUncompressedBytes)
                    {
                        throw new InvalidDataException($"3DS save pack exceeds the {MaxUncompressedBytes >> 20} MB size limit.");
                    }

                    output.Write(buffer, 0, read);
                }
            }
        }

        packedFingerprint = Fingerprint(sdmcFolder);
        lastSeenFingerprint = packedFingerprint;
        return true;
    }

    /// <summary>Once a second while playing: packs the SD card into the library when it changed AND has stayed unchanged
    /// since the previous tick, so a save the game is still writing is never copied half-done. Returns true on a pack.</summary>
    public bool Tick()
    {
        var now = TryFingerprint(sdmcFolder);
        if (now is null)
        {
            return false; // transient TOCTOU while the core writes: retry next tick
        }

        var settled = now == lastSeenFingerprint;
        lastSeenFingerprint = now;
        if (!settled || now == packedFingerprint)
        {
            return false;
        }

        try
        {
            return PackNow(now);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false; // a locked file: the next tick or the final flush retries
        }
    }

    /// <summary>Session end (the core is no longer running): packs whatever changed. Returns true when the library holds a
    /// pack afterwards (new or unchanged), false when the game never wrote a save.</summary>
    public bool Flush()
    {
        var now = TryFingerprint(sdmcFolder);
        if (now is null || now != packedFingerprint)
        {
            // Review V13-7 (M1): a scanner or a still-landing Azahar write can hold a file for a moment. Retry, and if the
            // pack still cannot be written keep a copy of the card, because the next launch empties it.
            for (var attempt = 1; ; attempt++)
            {
                try
                {
                    var current = Fingerprint(sdmcFolder);
                    if (current != packedFingerprint)
                    {
                        PackNow(current);
                    }

                    break;
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    if (attempt < FlushAttempts)
                    {
                        Thread.Sleep(FlushRetryMs);
                        continue;
                    }

                    Problem = Salvage(e);
                    break;
                }
            }
        }

        return File.Exists(packPath);
    }

    /// <summary>Attempts at the final pack (200 ms apart).</summary>
    private const int FlushAttempts = 5;

    private const int FlushRetryMs = 200;

    /// <summary>Set when the final pack failed: a plain line naming where the unsaved card was copied.</summary>
    public string? Problem { get; private set; }

    private string Salvage(Exception cause)
    {
        var target = sdmcFolder + "-unsaved-" + DateTime.Now.ToString("yyyyMMdd-HHmmss", System.Globalization.CultureInfo.InvariantCulture);
        try
        {
            CopyFolder(sdmcFolder, target);
            return $"Tallgrass could not write your 3DS save to the library ({cause.Message}); your newest progress is kept in {target}";
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return $"Tallgrass could not write your 3DS save to the library ({cause.Message}) or keep a copy ({e.Message}); the previous library save is untouched";
        }
    }

    private static void CopyFolder(string source, string target)
    {
        foreach (var file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
        {
            var dest = Path.Combine(target, Path.GetRelativePath(source, file));
            Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
            using var input = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var output = new FileStream(dest, FileMode.Create, FileAccess.Write, FileShare.None);
            input.CopyTo(output);
        }
    }

    private bool PackNow(string fingerprint)
    {
        var files = Directory.Exists(sdmcFolder)
            ? Directory.EnumerateFiles(sdmcFolder, "*", SearchOption.AllDirectories).ToList()
            : [];
        if (files.Count == 0)
        {
            // Nothing to keep (a game that never saved). Never replace a library save with an empty pack.
            packedFingerprint = fingerprint;
            return false;
        }

        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(packPath))!);
        var tmp = packPath + ".tmp";
        WritePack(sdmcFolder, files, tmp);
        AtomicFile.Commit(tmp, packPath);
        packedFingerprint = fingerprint;
        return true;
    }

    /// <summary>A zip whose bytes depend only on relative paths and contents.</summary>
    internal static void WritePack(string folder, IEnumerable<string> files, string destination)
    {
        using var stream = new FileStream(destination, FileMode.Create, FileAccess.Write, FileShare.None);
        using var zip = new ZipArchive(stream, ZipArchiveMode.Create);
        foreach (var file in files.Select(f => (Full: f, Rel: Path.GetRelativePath(folder, f).Replace('\\', '/'))).OrderBy(f => f.Rel, StringComparer.Ordinal))
        {
            var entry = zip.CreateEntry(file.Rel, CompressionLevel.Optimal);
            entry.LastWriteTime = FixedTime;
            using var input = new FileStream(file.Full, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var output = entry.Open();
            input.CopyTo(output);
        }
    }

    /// <summary>The game's main save file out of a pack (for PKHeX readers), or null when the pack has none.</summary>
    public static byte[]? ReadMainSave(string packPath)
    {
        if (!File.Exists(packPath))
        {
            return null;
        }

        using var zip = ZipFile.OpenRead(packPath);
        var main = zip.Entries
            .Where(e => e.Name == MainFileName && e.FullName.Contains("/data/00000001/", StringComparison.Ordinal))
            .OrderBy(e => e.FullName, StringComparer.Ordinal)
            .FirstOrDefault();
        if (main is null)
        {
            return null;
        }

        using var s = main.Open();
        using var ms = new MemoryStream();
        var buffer = new byte[81920];
        int read;
        while ((read = s.Read(buffer, 0, buffer.Length)) > 0)
        {
            if (ms.Length + read > MaxMainSaveBytes)
            {
                throw new InvalidDataException($"3DS main save exceeds the {MaxMainSaveBytes >> 20} MB size limit.");
            }

            ms.Write(buffer, 0, read);
        }

        return ms.ToArray();
    }

    private static string? TryFingerprint(string folder)
    {
        try
        {
            return Fingerprint(folder);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>Relative path, size and last-write time of every file: cheap, and changes whenever the game writes.</summary>
    private static string Fingerprint(string folder)
    {
        if (!Directory.Exists(folder))
        {
            return "";
        }

        return string.Join('\n', Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)
            .Select(f => new FileInfo(f))
            .OrderBy(f => f.FullName, StringComparer.Ordinal)
            .Select(f => $"{Path.GetRelativePath(folder, f.FullName)}|{f.Length}|{f.LastWriteTimeUtc.Ticks}"));
    }

    private static void DeleteFolder(string folder)
    {
        if (Directory.Exists(folder))
        {
            Directory.Delete(folder, recursive: true);
        }
    }
}
