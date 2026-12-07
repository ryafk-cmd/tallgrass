using System.Security.Cryptography;
using System.Text.Json;
using PKHeX.Core;

namespace Tallgrass.Core;

/// <summary>V200-27 (plans/V200-26.md section 4, plans/V200-27.md section 5): what happened to a DS game's saves on its first
/// launch with the melonDS DS core.</summary>
public enum DsMigrationOutcome
{
    /// <summary>Backups made, the marker written: the game may start.</summary>
    Done,

    /// <summary>The marker already lists this ROM path: nothing was read or written.</summary>
    AlreadyDone,

    /// <summary>Something failed before the marker: the library is untouched and the game must not start.</summary>
    Failed,
}

public sealed record DsMigrationResult(DsMigrationOutcome Outcome, string Detail)
{
    public bool MayStart => Outcome != DsMigrationOutcome.Failed;
}

/// <summary>V200-27: runs once per ROM path before the first melonDS DS load. Takes a lock, copies the library .sav, this ROM's
/// legacy scratch .sav and its old states into the .history folder (hash-checked, never overwriting), adopts a newer scratch
/// copy only under the section 4 step 3 rule, and writes a marker last. Nothing is ever deleted. Any failure leaves the library
/// untouched with no marker, and the Player does not start the game (<see cref="FailedText"/>).</summary>
public static class DsSaveMigration
{
    /// <summary>Decision 10: the one message a player sees when the safety copy could not be made.</summary>
    public const string FailedText = "Tallgrass couldn't make a safety copy of this game's save, so it didn't start it. Nothing was changed.";

    public const string BackupFolderName = "pre-melondsds";
    public const string OldStatesFolderName = "old-ds-core";
    public const string LibraryBackupName = "library.sav";
    private const string LockName = "melondsds-migrate.lock";
    private const string MarkerName = "melondsds-migrated.json";

    /// <summary>Test seam: runs after step 4 (read), 5 (backups) and 6 (adopt); a throw there is a crash at that point.</summary>
    internal static readonly AsyncLocal<Action<int>?> AfterStep = new();

    /// <summary>Test seam: how long to wait for another window's lock (10 s when unset).</summary>
    internal static readonly AsyncLocal<TimeSpan?> LockWait = new();

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public static string MarkerPath(string romPath) => Path.Combine(LibrarySavePaths.HistoryFolder(Path.GetFullPath(romPath)), MarkerName);

    public static string BackupFolder(string romPath) => Path.Combine(LibrarySavePaths.HistoryFolder(Path.GetFullPath(romPath)), BackupFolderName);

    /// <summary>Steps 2-6 of section 5. <paramref name="scratchSavPath"/> is the legacy core's own copy for this ROM (may not exist);
    /// <paramref name="scratchIsWhole"/> replaces the PKHeX checksum check (tests).</summary>
    public static DsMigrationResult Run(string romPath, string? scratchSavPath, string? statesFolder, string coreVersion, Func<byte[], bool>? scratchIsWhole = null)
    {
        var rom = Path.GetFullPath(romPath);
        FileStream? held = null;
        try
        {
            var history = LibrarySavePaths.HistoryFolder(rom);
            Directory.CreateDirectory(history);
            held = TakeLock(Path.Combine(history, LockName), LockWait.Value ?? TimeSpan.FromSeconds(10));
            if (held is null)
            {
                return new(DsMigrationOutcome.Failed, "another Tallgrass window held the save lock");
            }

            var marker = ReadMarker(rom);
            if (marker is not null && marker.Games.Any(g => string.Equals(g.RomPath, rom, StringComparison.OrdinalIgnoreCase)))
            {
                return new(DsMigrationOutcome.AlreadyDone, "marker lists this game");
            }

            // Step 4: read both files whole.
            var libraryPath = LibrarySavePaths.BatterySavePath(rom);
            var library = File.Exists(libraryPath) ? File.ReadAllBytes(libraryPath) : null;
            var scratch = scratchSavPath is not null && File.Exists(scratchSavPath) ? File.ReadAllBytes(scratchSavPath) : null;
            AfterStep.Value?.Invoke(4);

            // Step 5: hash-checked copies before anything else is written.
            var backups = BackupFolder(rom);
            if (library is { Length: > 0 })
            {
                Backup(backups, LibraryBackupName, library);
            }

            if (scratch is { Length: > 0 })
            {
                Backup(backups, "scratch-" + Path.GetFileName(rom) + ".sav", scratch);
            }

            var statesCopied = CopyStates(statesFolder);
            AfterStep.Value?.Invoke(5);

            // Step 6: adopt the scratch copy only when every rule holds.
            var reason = AdoptRefusal(library, scratch, libraryPath, scratchSavPath, scratchIsWhole ?? ChecksumsValid);
            if (reason is null)
            {
                AtomicFile.WriteAllBytes(libraryPath, scratch!);
                if (!SHA256.HashData(File.ReadAllBytes(libraryPath)).AsSpan().SequenceEqual(SHA256.HashData(scratch!)))
                {
                    throw new IOException("the adopted save did not read back equal");
                }

                reason = "adopted the newer scratch copy";
            }

            AfterStep.Value?.Invoke(6);
            marker ??= new Marker();
            marker.Games.Add(new MarkerGame(rom, Hash(library), Hash(scratch), Hash(File.Exists(libraryPath) ? File.ReadAllBytes(libraryPath) : null),
                reason, DateTimeOffset.Now, coreVersion, statesCopied));
            AtomicFile.WriteAllText(MarkerPath(rom), JsonSerializer.Serialize(marker, Json));
            return new(DsMigrationOutcome.Done, reason);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new(DsMigrationOutcome.Failed, ex.Message);
        }
        finally
        {
            held?.Dispose();
        }
    }

    /// <summary>Copies <paramref name="bytes"/> into <paramref name="folder"/> as <paramref name="name"/> (or name-2, -3... when a
    /// different file holds the name). An equal-hash file is reused. The copy is written to a temp name, read back by hash and only
    /// then given its final name, which is never overwritten, so it is safe without the migration lock too.</summary>
    public static string Backup(string folder, string name, byte[] bytes)
    {
        Directory.CreateDirectory(folder);
        var hash = SHA256.HashData(bytes);
        var stem = Path.GetFileNameWithoutExtension(name);
        var ext = Path.GetExtension(name);
        for (var n = 1; n < 1000; n++)
        {
            var final = Path.Combine(folder, n == 1 ? name : $"{stem}-{n}{ext}");
            if (File.Exists(final))
            {
                if (SHA256.HashData(File.ReadAllBytes(final)).AsSpan().SequenceEqual(hash))
                {
                    return final;
                }

                continue;
            }

            var temp = Path.Combine(folder, $"{name}.tmp-{Guid.NewGuid():N}");
            File.WriteAllBytes(temp, bytes);
            if (!SHA256.HashData(File.ReadAllBytes(temp)).AsSpan().SequenceEqual(hash))
            {
                throw new IOException($"the copy of {name} did not read back equal");
            }

            if (AtomicFile.CommitIfAbsent(temp, final))
            {
                return final;
            }

            n--; // another writer took this name meanwhile: look at it again
        }

        throw new IOException($"no free backup name for {name}");
    }

    /// <summary>True once the Resume notice for a refused old-core state was shown for this game (B6).</summary>
    public static bool ResumeNoticeShown(string romPath) => ReadMarker(Path.GetFullPath(romPath))?.ResumeNoticeShown ?? false;

    /// <summary>Records that the Resume notice was shown, so it is shown once per game. A write error only means it may show again.</summary>
    public static void MarkResumeNoticeShown(string romPath)
    {
        var rom = Path.GetFullPath(romPath);
        try
        {
            if (ReadMarker(rom) is { } marker)
            {
                marker.ResumeNoticeShown = true;
                AtomicFile.WriteAllText(MarkerPath(rom), JsonSerializer.Serialize(marker, Json));
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }

    /// <summary>B6: every file directly in the states folder (states, stamps, pictures) is copied into old-ds-core/ by the backup rule.
    /// The live files stay where they are: melonDS DS refuses them and the Player says so.</summary>
    private static int CopyStates(string? statesFolder)
    {
        if (statesFolder is null || !Directory.Exists(statesFolder))
        {
            return 0;
        }

        var target = Path.Combine(statesFolder, OldStatesFolderName);
        var copied = 0;
        foreach (var file in Directory.GetFiles(statesFolder).Order(StringComparer.Ordinal))
        {
            Backup(target, Path.GetFileName(file), File.ReadAllBytes(file));
            copied++;
        }

        return copied;
    }

    private static string? AdoptRefusal(byte[]? library, byte[]? scratch, string libraryPath, string? scratchPath, Func<byte[], bool> isWhole)
    {
        if (scratch is null)
        {
            return "no scratch save";
        }

        if (library is not { Length: > 0 })
        {
            return "library save missing or empty: a scratch copy is never brought back";
        }

        if (scratch.AsSpan().SequenceEqual(library))
        {
            return "scratch equals the library save";
        }

        if (File.GetLastWriteTimeUtc(scratchPath!) <= File.GetLastWriteTimeUtc(libraryPath))
        {
            return "scratch not newer than the library save";
        }

        if (scratch.Length != library.Length)
        {
            return "scratch length differs from the library save";
        }

        return isWhole(scratch) ? null : "scratch checksums not valid";
    }

    private static bool ChecksumsValid(byte[] data) => SaveUtil.TryGetSaveFile((byte[])data.Clone(), out var sav) && sav is { ChecksumsValid: true };

    private static FileStream? TakeLock(string path, TimeSpan wait)
    {
        var until = DateTime.UtcNow + wait;
        while (true)
        {
            try
            {
                return new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            }
            catch (IOException) when (DateTime.UtcNow < until)
            {
                Thread.Sleep(50);
            }
            catch (IOException)
            {
                return null;
            }
        }
    }

    private static Marker? ReadMarker(string rom)
    {
        try
        {
            var path = MarkerPath(rom);
            return File.Exists(path) ? JsonSerializer.Deserialize<Marker>(File.ReadAllText(path)) is { Games: not null } m ? m : null : null;
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return null; // an unparsable marker counts as absent
        }
    }

    private static string? Hash(byte[]? bytes) => bytes is null ? null : Convert.ToHexString(SHA256.HashData(bytes));

    private sealed class Marker
    {
        public List<MarkerGame> Games { get; set; } = [];

        public bool ResumeNoticeShown { get; set; }
    }

    private sealed record MarkerGame(string RomPath, string? LibraryBefore, string? ScratchBefore, string? LibraryAfter, string Reason,
        DateTimeOffset Time, string CoreVersion, int StatesCopied);
}
