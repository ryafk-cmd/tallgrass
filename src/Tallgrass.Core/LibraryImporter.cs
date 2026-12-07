using System.Security.Cryptography;
using System.Text.Json.Nodes;

namespace Tallgrass.Core;

/// <summary>Outcome of one <see cref="LibraryImporter.Import"/> call.</summary>
public enum ImportStatus
{
    /// <summary>Copied, verified byte-identical, added to the library manifest.</summary>
    Imported,

    /// <summary>The copy didn't hash-match the source; the bad copy was removed. The original is untouched
    /// and never offered for removal.</summary>
    CorruptedCopy,

    /// <summary>The header didn't match a system Tallgrass recognizes; nothing was copied.</summary>
    Unidentified,

    /// <summary>Only with skipIfAlreadyImported: a game with identical file contents is already in the manifest;
    /// nothing was copied. <see cref="ImportResult.Entry"/> is the existing entry.</summary>
    AlreadyInLibrary,
}

/// <summary>One game in the managed library. <see cref="IsHack"/> (task V1-15) is true whenever the file's whole-file
/// SHA-256 does not match a <see cref="KnownDumps"/> entry: a header title or game code alone can't tell a ROM hack
/// apart from the official game it's built on, since most hacks leave the base's header unchanged.</summary>
public sealed record LibraryEntry(
    GameSystem System,
    string Title,
    string GameCode,
    string Region,
    int Generation,
    string LibraryFileName,
    string Sha256,
    DateTimeOffset ImportedAtUtc,
    string SourceFileName,
    bool IsHack = false,
    string? BaseSha256 = null,
    string? HackId = null,
    string? PreviousSha256 = null);

/// <summary>Task V12-1: what a patched ROM hack is built on. <see cref="Title"/> replaces the file-name title and the base
/// entry lends its region and generation (so filters treat "Pokémon Ambrosia" as a Gen 2 USA game, not an unknown one).
/// <see cref="PreviousSha256"/> (task V12-5) is the hack version this one updates.</summary>
public sealed record HackContext(string Title, LibraryEntry Base, string? HackId = null, string? PreviousSha256 = null);

/// <summary>Result of one import.</summary>
public sealed record ImportResult(ImportStatus Status, LibraryEntry? Entry, bool OriginalRemoved);

/// <summary>Imports a game into the Tallgrass library folder: copy, identify (header + hash), verify the
/// copy, then offer once to remove the original (DECISIONS: import). Nothing outside the library folder is
/// ever deleted without <paramref name="confirmRemoveOriginal"/> returning true for that exact import.</summary>
public class LibraryImporter(string libraryRoot)
{
    private const string ManifestFileName = "library.json";

    public string LibraryRoot { get; } = libraryRoot;

    public ImportResult Import(string sourcePath, Func<LibraryEntry, bool> confirmRemoveOriginal, bool skipIfAlreadyImported = false, HackContext? hack = null)
    {
        ArgumentNullException.ThrowIfNull(sourcePath);
        ArgumentNullException.ThrowIfNull(confirmRemoveOriginal);

        var info = RomInfo.Identify(sourcePath);
        if (info.System == GameSystem.Unknown)
        {
            return new ImportResult(ImportStatus.Unidentified, null, false);
        }

        var systemDir = Path.Combine(LibraryRoot, info.System.ToString());
        Directory.CreateDirectory(systemDir);
        SweepStaleParts(systemDir);

        // Task V13-5b: a zipped 3DS dump is unpacked once here, into the library as a bare .3ds the core plays in place, so
        // playing never has to unpack ~4 GB into a temp folder. One pass hashes the game while it is written.
        var unpack = info.System == GameSystem.Nintendo3DS && sourcePath.EndsWith(".zip", StringComparison.OrdinalIgnoreCase);
        string sourceHash;
        string destPath;
        if (unpack)
        {
            var (part, gameName, hash) = UnpackThreeDsZip(sourcePath, systemDir);
            if (skipIfAlreadyImported
                && ReadManifest().FirstOrDefault(e => string.Equals(e.Sha256, hash, StringComparison.OrdinalIgnoreCase)) is { } already)
            {
                File.Delete(part);
                return new ImportResult(ImportStatus.AlreadyInLibrary, already, false);
            }

            if (TakeBackRemoved(hash) is { } removed)
            {
                File.Delete(part);
                return PutBack(removed, sourcePath, confirmRemoveOriginal);
            }

            sourceHash = hash;
            destPath = Path.Combine(systemDir, UniqueFileName(systemDir, gameName));
            File.Move(part, destPath);
        }
        else
        {
            sourceHash = HashFile(sourcePath);
            if (skipIfAlreadyImported
                && ReadManifest().FirstOrDefault(e => string.Equals(e.Sha256, sourceHash, StringComparison.OrdinalIgnoreCase)) is { } existing)
            {
                return new ImportResult(ImportStatus.AlreadyInLibrary, existing, false);
            }

            if (TakeBackRemoved(sourceHash) is { } removed)
            {
                return PutBack(removed, sourcePath, confirmRemoveOriginal);
            }

            destPath = Path.Combine(systemDir, UniqueFileName(systemDir, Path.GetFileName(sourcePath)));
            if (info.System == GameSystem.Nintendo3DS)
            {
                // Review V13-7 (L1): a multi-GB copy goes to a .part file first, so an interrupted import never leaves a
                // half game under its real name.
                var part = Path.Combine(systemDir, Guid.NewGuid().ToString("N") + ".part");
                try
                {
                    CopyFile(sourcePath, part);
                    File.Move(part, destPath);
                }
                catch
                {
                    File.Delete(part);
                    throw;
                }
            }
            else
            {
                CopyFile(sourcePath, destPath);
            }
        }

        var destHash = HashFile(destPath);

        if (!string.Equals(sourceHash, destHash, StringComparison.OrdinalIgnoreCase))
        {
            File.Delete(destPath);
            return new ImportResult(ImportStatus.CorruptedCopy, null, false);
        }

        // DS and 3DS identity comes from the header catalogue, so their (multi-GB) content is not hashed a second time.
        var contentHash = info.System is GameSystem.NintendoDS or GameSystem.Nintendo3DS ? destHash : RomInfo.ContentSha256(destPath) ?? destHash;
        var (title, region, generation, isHack) = ResolveIdentity(info, contentHash);
        if (hack is not null)
        {
            (title, region, generation, isHack) = (hack.Title, hack.Base.Region, hack.Base.Generation, true);
        }

        var entry = new LibraryEntry(
            info.System,
            title,
            info.GameCode,
            region,
            generation,
            Path.GetRelativePath(LibraryRoot, destPath),
            destHash,
            DateTimeOffset.UtcNow,
            Path.GetFileName(sourcePath),
            isHack,
            hack?.Base.Sha256,
            hack?.HackId,
            hack?.PreviousSha256);

        if (AppendToManifest(entry, skipIfAlreadyImported) is { } raced)
        {
            // Review v1.90 should-fix 5: another import of the same game finished while this one copied; keep its entry.
            if (!string.Equals(raced.LibraryFileName, entry.LibraryFileName, StringComparison.OrdinalIgnoreCase))
            {
                File.Delete(destPath); // only this import's own second copy, never the file the listed entry points at
            }

            return new ImportResult(ImportStatus.AlreadyInLibrary, raced, false);
        }

        var removeOriginal = confirmRemoveOriginal(entry);
        if (removeOriginal)
        {
            File.Delete(sourcePath);
        }

        return new ImportResult(ImportStatus.Imported, entry, removeOriginal);
    }

    /// <summary>All games recorded in this library's manifest (empty if nothing imported yet).</summary>
    public IReadOnlyList<LibraryEntry> ReadManifest()
    {
        var path = Path.Combine(LibraryRoot, ManifestFileName);
        if (!File.Exists(path))
        {
            return [];
        }

        return VersionedJson.Read<List<LibraryEntry>>(path, []);
    }

    /// <summary>Looks a ROM hash up in <see cref="KnownDumps"/>. A test-only seam (overridable) so zip and hash handling can be
    /// tested with synthetic ROMs, whose hashes are of course not real dumps.</summary>
    protected virtual KnownDump? FindKnownDump(string sha256) => KnownDumps.Match(sha256);

    /// <summary>Performs the file copy. A test-only seam (overridable) so a corrupted-copy transfer can be
    /// simulated without faking the hash-verification logic itself.</summary>
    protected virtual void CopyFile(string sourcePath, string destPath) => File.Copy(sourcePath, destPath, overwrite: false);

    /// <summary>Task V179-2: a game removed from the list whose file (same hash) is still in the library, or null.</summary>
    private LibraryEntry? TakeBackRemoved(string sha256) =>
        LibraryRemoval.TakeBack(LibraryRoot, sha256, ReadManifest(), path => string.Equals(HashFile(path), sha256, StringComparison.OrdinalIgnoreCase));

    /// <summary>Task V179-2: lists a removed game's own file again instead of copying a second one, so its saves, states and
    /// settings (all keyed by that file's path) are found. The original is offered for removal as after any verified import,
    /// unless it is that library file itself.</summary>
    private ImportResult PutBack(LibraryEntry removed, string sourcePath, Func<LibraryEntry, bool> confirmRemoveOriginal)
    {
        AppendToManifest(removed);
        var own = string.Equals(Path.GetFullPath(sourcePath), Path.GetFullPath(Path.Combine(LibraryRoot, removed.LibraryFileName)), StringComparison.OrdinalIgnoreCase);
        var removeOriginal = !own && confirmRemoveOriginal(removed);
        if (removeOriginal)
        {
            File.Delete(sourcePath);
        }

        return new ImportResult(ImportStatus.Imported, removed, removeOriginal);
    }

    /// <summary>Task V200-3: the add is read-then-write, so it runs under <see cref="StateLock"/> (two imports at once lose no game).
    /// Review v1.90 should-fix 5: the list is checked again inside the lock. An entry for the same library file is never added
    /// twice, and with <paramref name="skipSameHash"/> neither is a second copy of the same game. Returns the entry already
    /// there (nothing written), or null when <paramref name="entry"/> was added.</summary>
    private LibraryEntry? AppendToManifest(LibraryEntry entry, bool skipSameHash = false) =>
        StateLock.Run(ManifestPathFor(LibraryRoot), () =>
        {
            var list = new List<LibraryEntry>(ReadManifest());
            var there = list.FirstOrDefault(e =>
                string.Equals(e.LibraryFileName, entry.LibraryFileName, StringComparison.OrdinalIgnoreCase)
                || (skipSameHash && string.Equals(e.Sha256, entry.Sha256, StringComparison.OrdinalIgnoreCase)));
            if (there is not null)
            {
                return there;
            }

            list.Add(entry);
            WriteManifest(list);
            return (LibraryEntry?)null;
        });

    /// <summary>The file every change to the game list is locked on (task V200-3).</summary>
    internal static string ManifestPathFor(string libraryRoot) => Path.Combine(libraryRoot, ManifestFileName);

    /// <summary>Replaces the manifest's whole list (task V12-5: a rolled-back hack version leaves it).</summary>
    internal void WriteManifest(IReadOnlyList<LibraryEntry> entries) =>
        VersionedJson.Write(Path.Combine(LibraryRoot, ManifestFileName), entries);

    private static string UniqueFileName(string dir, string fileName)
    {
        var stem = Path.GetFileNameWithoutExtension(fileName);
        var ext = Path.GetExtension(fileName);
        var name = fileName;
        var i = 1;
        while (File.Exists(Path.Combine(dir, name)))
        {
            name = $"{stem} ({i}){ext}";
            i++;
        }

        return name;
    }

    /// <summary>Review V13-7 (M4): an import killed mid-way (window closed, power cut) leaves its multi-GB .part file behind.
    /// Anything of ours older than 10 minutes cannot belong to a running import, so it goes.</summary>
    public static void SweepStaleParts(string systemDir)
    {
        foreach (var file in Directory.EnumerateFiles(systemDir, "*.part"))
        {
            var name = Path.GetFileNameWithoutExtension(file);
            if (name.Length != 32 || !name.All(Uri.IsHexDigit) || DateTime.UtcNow - File.GetLastWriteTimeUtc(file) < TimeSpan.FromMinutes(10))
            {
                continue;
            }

            try
            {
                File.Delete(file);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // Still open somewhere: the next import tries again.
            }
        }
    }

    /// <summary>Extracts the zip's 3DS game (.3ds/.cci/.cxi) beside its final place as a .part file, hashing it as it goes.
    /// Returns the part file, the game's own file name and its SHA-256. Throws InvalidDataException when the zip has no game.</summary>
    private static (string PartPath, string GameName, string Sha256) UnpackThreeDsZip(string zipPath, string targetDir)
    {
        using var zip = System.IO.Compression.ZipFile.OpenRead(zipPath);
        var entry = zip.Entries.FirstOrDefault(e => ThreeDsGameFile.IsGameName(e.Name))
            ?? throw new InvalidDataException("The zip holds no 3DS game.");
        var part = Path.Combine(targetDir, Guid.NewGuid().ToString("N") + ".part");
        try
        {
            ZipLimits.CheckClaimed(entry.Length, ZipLimits.MaxThreeDsBytes, entry.Name);
            using var hasher = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            using (var input = entry.Open())
            using (var output = File.Create(part))
            {
                ZipLimits.CopyBounded(input, output, ZipLimits.MaxThreeDsBytes, entry.Name, (buffer, read) => hasher.AppendData(buffer, 0, read));
            }

            return (part, entry.Name, Convert.ToHexString(hasher.GetHashAndReset()));
        }
        catch
        {
            File.Delete(part);
            throw;
        }
    }

    private static string HashFile(string path)
    {
        using var s = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(s));
    }

    /// <summary>Task V1-15: title, region, generation and hack flag for a freshly-imported file. Gen 4-5/3DS keep the
    /// existing game-code/title catalogue match (out of scope for this task, no hack-naming problem to fix there);
    /// Gen 1-3 (GB/GBC/GBA) trust only an exact whole-file hash match, since a hack's header usually still says
    /// it's the base game. <paramref name="sha256"/> is the ROM's own hash (task D1-11), not the stored file's: a zip's hash
    /// can never match a dump.</summary>
    private (string Title, string Region, int Generation, bool IsHack) ResolveIdentity(RomInfo info, string sha256)
    {
        if (info.System is GameSystem.NintendoDS or GameSystem.Nintendo3DS)
        {
            var catalogue = Catalogue.Match(info);
            var title = catalogue?.Title ?? (info.Title.Length > 0 ? info.Title : Path.GetFileNameWithoutExtension(info.SourceName));
            return (title, catalogue?.Region ?? "", catalogue?.Generation ?? 0, false);
        }

        var known = FindKnownDump(sha256);
        return known is not null
            ? (known.Title, known.Region, known.Generation, false)
            : (LibraryTitles.ForHack(Path.GetFileNameWithoutExtension(info.SourceName)), "", 0, true);
    }

    /// <summary>Schema v2 -> v3 migration step (task V1-15): re-titles every existing Gen 1-3 library entry with the
    /// same exact-hash rule <see cref="ResolveIdentity"/> now uses for a fresh import, so updating alone fixes a
    /// title that was wrong before this version. Safe to run against any manifest's data: entries without a
    /// GB/GBC/GBA "System" value (DS/3DS games, or a different manifest's shape entirely - history.json,
    /// controllers.json) are left untouched.</summary>
    public static JsonNode? MigrateEntryTitles(JsonNode? data) => RetitleEntries(data, null, KnownDumps.Match);

    /// <summary>Schema v3 -> v4 migration step (task D1-11): the v2 -> v3 step matched the stored file's hash, which for a
    /// zip is the zip's, so every zip-imported official dump was re-titled as a hack from its file name. This step reads the
    /// ROM out of each entry's library file under <paramref name="libraryRoot"/> and matches that instead; entries whose file
    /// is missing or unreadable fall back to the recorded hash. Like the v3 step it leaves non-library shapes alone.</summary>
    public static Func<JsonNode?, JsonNode?> RetitleFromRomContent(string libraryRoot, Func<string, KnownDump?>? match = null) =>
        data => RetitleEntries(data, libraryRoot, match ?? KnownDumps.Match);

    private static JsonNode? RetitleEntries(JsonNode? data, string? libraryRoot, Func<string, KnownDump?> match)
    {
        if (data is not JsonArray array)
        {
            return data;
        }

        foreach (var node in array)
        {
            if (node is not JsonObject entry
                || entry["System"] is not JsonValue systemValue
                || !systemValue.TryGetValue<int>(out var system)
                || system is not ((int)GameSystem.GameBoy or (int)GameSystem.GameBoyColor or (int)GameSystem.GameBoyAdvance))
            {
                continue;
            }

            var sha256 = entry["Sha256"]?.GetValue<string>() ?? "";
            var sourceFileName = entry["SourceFileName"]?.GetValue<string>() ?? "";
            if (libraryRoot is not null && entry["LibraryFileName"]?.GetValue<string>() is { Length: > 0 } libraryFile)
            {
                sha256 = ContentHashOrFallback(Path.Combine(libraryRoot, libraryFile), sha256);
            }

            var known = match(sha256);
            if (known is not null)
            {
                entry["Title"] = known.Title;
                entry["Region"] = known.Region;
                entry["Generation"] = known.Generation;
                entry["IsHack"] = false;
            }
            else
            {
                entry["Title"] = libraryRoot is null
                    ? Path.GetFileNameWithoutExtension(sourceFileName)
                    : LibraryTitles.ForHack(Path.GetFileNameWithoutExtension(sourceFileName));
                entry["IsHack"] = true;
            }
        }

        return data;
    }

    private static string ContentHashOrFallback(string path, string fallback)
    {
        try
        {
            return File.Exists(path) ? RomInfo.ContentSha256(path) ?? fallback : fallback;
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            return fallback;
        }
    }
}
