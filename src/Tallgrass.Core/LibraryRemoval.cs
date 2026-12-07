namespace Tallgrass.Core;

/// <summary>One library entry a removal took out, and where it sat in library.json.</summary>
public sealed record RemovedGame(LibraryEntry Entry, int Index);

/// <summary>Task V179-2: one removal: the entries it took out (a hack with its older versions), when, and the manifest copy made first.</summary>
public sealed record RemovalReceipt(string Id, IReadOnlyList<RemovedGame> Games, DateTimeOffset RemovedAtUtc, string BackupPath);

/// <summary>Outcome of <see cref="LibraryRemoval.Remove"/> or <see cref="LibraryRemoval.Undo"/>; <see cref="Receipt"/> is set when a removal happened.</summary>
public sealed record RemovalResult(bool Ok, string Message, RemovalReceipt? Receipt);

/// <summary>Task V179-2 (plans/V179-1.md): takes a game off the library list and nothing else. Its game file, saves, save states,
/// covers, settings and journal all stay on disk, keyed by the game's path or hash, so <see cref="Undo"/> (or importing the same file
/// again, <see cref="TakeBack"/>) brings every one of them back. library.json is copied and read back before it is rewritten.</summary>
public static class LibraryRemoval
{
    public const string FolderName = "removed-games";
    public const string ListFileName = "removed.json";

    /// <summary>Manifest copies kept in <see cref="FolderName"/>; the oldest go first.</summary>
    public const int KeepBackups = 10;

    private const string ManifestFileName = "library.json";
    private const string BackupPrefix = "library-";

    /// <summary>Takes <paramref name="entry"/> (and, for a hack, its older versions kept for roll back) off the list. Refuses a game that
    /// is running or that a hack in the library is built on, and changes nothing when the manifest copy fails. A disk error while
    /// reading or writing the lists comes back as Ok=false, never as an exception.</summary>
    public static RemovalResult Remove(string libraryRoot, LibraryEntry entry, Func<LibraryEntry, bool>? isRunning = null, Func<DateTimeOffset>? clock = null)
    {
        try
        {
            return StateLock.Run(LibraryImporter.ManifestPathFor(libraryRoot), () => RemoveCore(libraryRoot, entry, isRunning, clock));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new(false, $"Tallgrass could not update the game list, so nothing was removed. {ex.Message}", null);
        }
    }

    private static RemovalResult RemoveCore(string libraryRoot, LibraryEntry entry, Func<LibraryEntry, bool>? isRunning, Func<DateTimeOffset>? clock)
    {
        var importer = new LibraryImporter(libraryRoot);
        var manifest = importer.ReadManifest().ToList();
        var index = manifest.FindIndex(e => Same(e, entry));
        if (index < 0)
        {
            return new(false, $"{entry.Title} is not in the library any more.", null);
        }

        var chain = Chain(manifest, manifest[index]);
        if (isRunning is not null && chain.Any(isRunning))
        {
            return new(false, $"{entry.Title} is running. Close the game first, then remove it.", null);
        }

        var shas = chain.Select(e => e.Sha256).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (manifest.FirstOrDefault(e => e.BaseSha256 is { } b && shas.Contains(b) && !shas.Contains(e.Sha256)) is { } hack)
        {
            return new(false, $"{hack.Title} is built on {entry.Title}. Remove {hack.Title} first.", null);
        }

        var now = (clock ?? (() => DateTimeOffset.UtcNow))();
        string backup;
        try
        {
            backup = BackUpManifest(libraryRoot, now);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new(false, $"Tallgrass could not copy the game list first, so nothing was removed. {ex.Message}", null);
        }

        var games = manifest.Select((e, i) => new RemovedGame(e, i)).Where(g => chain.Contains(g.Entry)).ToList();
        var receipt = new RemovalReceipt(Guid.NewGuid().ToString("N"), games, now, backup);

        // The record goes first: if the manifest write then fails, a record of a game still listed is harmless (TakeBack skips it).
        var list = ReadList(libraryRoot);
        WriteList(libraryRoot, [.. list, receipt]);
        importer.WriteManifest(manifest.Where(e => !chain.Contains(e)).ToList());

        var older = chain.Count - 1;
        var tail = older switch
        {
            0 => "",
            1 => " Its older version went too.",
            _ => $" Its {older} older versions went too.",
        };
        return new(true, $"{entry.Title} removed from the library. Its files are still on this PC.{tail}", receipt);
    }

    /// <summary>Puts a removal's entries back where they were (clamped to the list's length); entries already back are skipped.
    /// A disk error comes back as Ok=false, never as an exception.</summary>
    public static RemovalResult Undo(string libraryRoot, RemovalReceipt receipt)
    {
        try
        {
            return StateLock.Run(LibraryImporter.ManifestPathFor(libraryRoot), () => UndoCore(libraryRoot, receipt));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new(false, $"Tallgrass could not put the game back in the list. {ex.Message}", null);
        }
    }

    private static RemovalResult UndoCore(string libraryRoot, RemovalReceipt receipt)
    {
        var importer = new LibraryImporter(libraryRoot);
        var manifest = importer.ReadManifest().ToList();
        var back = 0;
        foreach (var game in receipt.Games.OrderBy(g => g.Index))
        {
            if (manifest.Any(e => string.Equals(e.Sha256, game.Entry.Sha256, StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }

            manifest.Insert(Math.Clamp(game.Index, 0, manifest.Count), game.Entry);
            back++;
        }

        if (back > 0)
        {
            importer.WriteManifest(manifest);
        }

        var list = ReadList(libraryRoot);
        if (list.Any(r => r.Id == receipt.Id))
        {
            WriteList(libraryRoot, list.Where(r => r.Id != receipt.Id).ToList());
        }

        var title = MainEntry(receipt)?.Title ?? "The game";
        return new(true, back > 0 ? $"{title} is back in the library." : $"{title} is already in the library.", null);
    }

    /// <summary>The game a removal was made for: a plain game, or the newest version of a hack chain (no other entry names it as its
    /// previous version). Null for an empty receipt.</summary>
    public static LibraryEntry? MainEntry(RemovalReceipt receipt) =>
        receipt.Games.Select(g => g.Entry).FirstOrDefault(e => !e.IsHack || !receipt.Games.Any(g => g.Entry.PreviousSha256 == e.Sha256));

    /// <summary>How many older versions of a hack (kept for roll back) a removal of <paramref name="entry"/> takes with it; 0 for a game.</summary>
    public static int OlderVersionCount(IReadOnlyList<LibraryEntry> manifest, LibraryEntry entry) =>
        manifest.FirstOrDefault(e => Same(e, entry)) is { } listed ? Chain(manifest, listed).Count - 1 : 0;

    /// <summary>Every removal still on record, oldest first. A damaged list is moved aside and reads as empty.</summary>
    public static IReadOnlyList<RemovalReceipt> ReadList(string libraryRoot) =>
        ManifestRecovery.ReadOrQuarantine<List<RemovalReceipt>>(ListPath(libraryRoot), []);

    /// <summary>Library-relative game files of every removed game, so a backup without games skips them as it skips listed ones.</summary>
    public static IEnumerable<string> RemovedFiles(string libraryRoot) =>
        ReadList(libraryRoot).SelectMany(r => r.Games).Select(g => g.Entry.LibraryFileName);

    /// <summary>Used by <see cref="LibraryImporter.Import"/>: a removed game with this hash whose file is still in the library and still
    /// matches <paramref name="fileMatches"/>. It leaves the removal record and is returned, so the import lists the same file again
    /// (no second copy) and its saves are found. Null when there is none, or the game is already listed.</summary>
    internal static LibraryEntry? TakeBack(string libraryRoot, string sha256, IReadOnlyList<LibraryEntry> manifest, Func<string, bool> fileMatches)
    {
        if (manifest.Any(e => string.Equals(e.Sha256, sha256, StringComparison.OrdinalIgnoreCase)))
        {
            return null;
        }

        var list = ReadList(libraryRoot).ToList();
        for (var i = list.Count - 1; i >= 0; i--)
        {
            var game = list[i].Games.FirstOrDefault(g => string.Equals(g.Entry.Sha256, sha256, StringComparison.OrdinalIgnoreCase));
            var path = game is null ? null : Path.Combine(libraryRoot, game.Entry.LibraryFileName);
            if (game is null || !File.Exists(path) || !fileMatches(path!))
            {
                continue;
            }

            var rest = list[i].Games.Where(g => g != game).ToList();
            if (rest.Count == 0)
            {
                list.RemoveAt(i);
            }
            else
            {
                list[i] = list[i] with { Games = rest };
            }

            WriteList(libraryRoot, list);
            return game.Entry;
        }

        return null;
    }

    private static string ListPath(string libraryRoot) => Path.Combine(libraryRoot, FolderName, ListFileName);

    private static void WriteList(string libraryRoot, IReadOnlyList<RemovalReceipt> list)
    {
        Directory.CreateDirectory(Path.Combine(libraryRoot, FolderName));
        VersionedJson.Write(ListPath(libraryRoot), list);
    }

    /// <summary>Copies library.json into <see cref="FolderName"/> and reads the copy back; throws (and nothing is removed) when it differs.</summary>
    private static string BackUpManifest(string libraryRoot, DateTimeOffset now)
    {
        var source = Path.Combine(libraryRoot, ManifestFileName);
        var folder = Path.Combine(libraryRoot, FolderName);
        Directory.CreateDirectory(folder);
        var stamp = now.ToLocalTime().ToString("yyyyMMdd-HHmmss-fff", System.Globalization.CultureInfo.InvariantCulture);
        var dest = Path.Combine(folder, $"{BackupPrefix}{stamp}.json");
        File.Copy(source, dest, overwrite: true);
        if (!File.ReadAllBytes(dest).AsSpan().SequenceEqual(File.ReadAllBytes(source)))
        {
            throw new IOException($"The copy of the game list in {FolderName} did not read back the same, so nothing was removed.");
        }

        foreach (var old in Directory.EnumerateFiles(folder, BackupPrefix + "*.json").OrderByDescending(f => f, StringComparer.Ordinal).Skip(KeepBackups))
        {
            // Best effort: the new copy is safe by now, so a stale one that will not delete must not fail the removal.
            try
            {
                File.Delete(old);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
            }
        }

        return dest;
    }

    /// <summary>The entry plus, for a hack, every version linked to it by <see cref="LibraryEntry.PreviousSha256"/> either way.</summary>
    private static List<LibraryEntry> Chain(IReadOnlyList<LibraryEntry> manifest, LibraryEntry entry)
    {
        var chain = new List<LibraryEntry> { entry };
        if (!entry.IsHack)
        {
            return chain;
        }

        for (var grew = true; grew;)
        {
            grew = false;
            foreach (var e in manifest.Where(e => e.IsHack && !chain.Contains(e)))
            {
                if (chain.Any(c => Linked(c, e) || Linked(e, c)))
                {
                    chain.Add(e);
                    grew = true;
                }
            }
        }

        return chain;
    }

    private static bool Linked(LibraryEntry newer, LibraryEntry older) =>
        newer.PreviousSha256 is { } prev && string.Equals(prev, older.Sha256, StringComparison.OrdinalIgnoreCase);

    private static bool Same(LibraryEntry a, LibraryEntry b) =>
        string.Equals(a.Sha256, b.Sha256, StringComparison.OrdinalIgnoreCase)
        && string.Equals(a.LibraryFileName, b.LibraryFileName, StringComparison.OrdinalIgnoreCase);
}
