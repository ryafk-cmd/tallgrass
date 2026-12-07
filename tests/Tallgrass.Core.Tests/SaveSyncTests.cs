using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V15-8: save sync between two PCs, each a library built through LibraryImporter's real layout, sharing one
/// sync folder: new on one side, newer on the other, conflicts and both answers, an interrupted copy, history merge, refusals.</summary>
public class SaveSyncTests : IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory("tallgrass-sync-").FullName;
    private static readonly DateTimeOffset T0 = new(2026, 10, 1, 15, 0, 0, TimeSpan.FromHours(10));
    private static readonly Func<bool> NoGame = () => false;

    public void Dispose()
    {
        SaveSync.BeforeRename = null;
        Directory.Delete(root, recursive: true);
        GC.SuppressFinalize(this);
    }

    private string Folder => Path.Combine(root, "sync");

    /// <summary>A library ("PC") holding Red, imported the way the app does it, with sync pointed at the shared folder.</summary>
    private (string Library, string SavePath) Pc(string name)
    {
        var rom = Path.Combine(root, "roms", "red.gb");
        if (!File.Exists(rom))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(rom)!);
            var header = new byte[0x8000];
            System.Text.Encoding.ASCII.GetBytes("POKEMON RED").CopyTo(header, 0x134);
            header[0x104] = 0xCE; header[0x105] = 0xED; header[0x106] = 0x66; header[0x107] = 0x66;
            File.WriteAllBytes(rom, header);
        }

        var library = Path.Combine(root, name);
        var importer = new LibraryImporter(library);
        importer.Import(rom, _ => false);
        var entry = importer.ReadManifest().Single();
        Assert.Null(SaveSync.SetFolder(library, Folder));
        return (library, LibrarySavePaths.BatterySavePath(library, entry));
    }

    private static string Rel(string library, string path) => Path.GetRelativePath(library, path).Replace('\\', '/');

    private static SaveSyncResult Sync(string library, DateTimeOffset? at = null) => SaveSync.Run(library, NoGame, at ?? T0);

    [Fact]
    public void NewFilesOnOnePcReachTheOtherAndRomsNeverTravel()
    {
        var (a, saveA) = Pc("pc-a");
        var (b, saveB) = Pc("pc-b");
        File.WriteAllBytes(saveA, [1, 2, 3]);
        Directory.CreateDirectory(Path.Combine(a, "milestones"));
        File.WriteAllText(Path.Combine(a, "milestones", "red.json"), "{}");
        Directory.CreateDirectory(Path.Combine(a, "vault"));
        File.WriteAllBytes(Path.Combine(a, "vault", "abc.pk1"), [9]);
        new SaveHistory(LibrarySavePaths.HistoryFolder(saveA)).SnapshotSaveEnd(saveA);

        var first = Sync(a);
        Assert.Equal(SaveSyncStatus.Synced, first.Status);
        Assert.Contains(Rel(a, saveA), first.Sent);
        Assert.Empty(Directory.EnumerateFiles(Folder, "*.gb", SearchOption.AllDirectories));
        Assert.False(File.Exists(Path.Combine(Folder, "library.json")));

        var second = Sync(b);
        Assert.Equal(SaveSyncStatus.Synced, second.Status);
        Assert.Equal([1, 2, 3], File.ReadAllBytes(saveB));
        Assert.Equal("{}", File.ReadAllText(Path.Combine(b, "milestones", "red.json")));
        Assert.Equal([9], File.ReadAllBytes(Path.Combine(b, "vault", "abc.pk1")));
        Assert.Single(new SaveHistory(LibrarySavePaths.HistoryFolder(saveB)).ListVersions());
        Assert.Null(second.BackupFolder); // nothing on B was overwritten

        Assert.Equal("Everything was already in step.", Sync(a).Message);
    }

    [Fact]
    public void ANewerSaveIsBroughtInAndTheOldOneIsBackedUpFirst()
    {
        var (a, saveA) = Pc("pc-a");
        var (b, saveB) = Pc("pc-b");
        File.WriteAllBytes(saveA, [1]);
        Sync(a);
        Sync(b);

        File.WriteAllBytes(saveA, [2]);
        Assert.Contains(Rel(a, saveA), Sync(a, T0.AddHours(1)).Sent);
        var pull = Sync(b, T0.AddHours(2));

        Assert.Contains(Rel(b, saveB), pull.BroughtIn);
        Assert.Equal([2], File.ReadAllBytes(saveB));
        Assert.NotNull(pull.BackupFolder);
        Assert.Equal([1], File.ReadAllBytes(Path.Combine(pull.BackupFolder!, Path.GetRelativePath(b, saveB))));
        var history = new SaveHistory(LibrarySavePaths.HistoryFolder(saveB));
        Assert.Contains(history.ListVersions(), v => File.ReadAllBytes(Path.Combine(history.HistoryFolder, v.FileName)).SequenceEqual(new byte[] { 1 }));
        Assert.Empty(pull.NewConflicts);
    }

    [Fact]
    public void BothChangedKeepsBothAndUseTheirsSwapsAfterABackup()
    {
        var (a, saveA) = Pc("pc-a");
        var (b, saveB) = Pc("pc-b");
        File.WriteAllBytes(saveA, [1]);
        Sync(a);
        Sync(b);
        File.WriteAllBytes(saveA, [2]);
        File.WriteAllBytes(saveB, [3]);
        Sync(a);

        var clash = Sync(b);
        var conflict = Assert.Single(clash.NewConflicts);
        Assert.Equal(Rel(b, saveB), conflict.Rel);
        Assert.Contains(".conflict-", conflict.ConflictFile);
        Assert.Equal([3], File.ReadAllBytes(saveB));                                   // this PC's copy stays in use
        Assert.Equal([2], File.ReadAllBytes(Path.Combine(b, conflict.ConflictFile))); // the other PC's copy kept beside it
        Assert.Equal([2], File.ReadAllBytes(Path.Combine(Folder, conflict.Rel)));     // the folder is not overwritten
        Assert.Single(new SaveSyncStore(b).Read().Conflicts);

        var again = Sync(b, T0.AddMinutes(5));                                          // an open conflict is left alone
        Assert.Empty(again.NewConflicts);
        Assert.Equal([3], File.ReadAllBytes(saveB));

        var resolved = SaveSync.Resolve(b, conflict.Rel, keepMine: false, NoGame, T0.AddMinutes(10));
        Assert.Equal(SaveSyncStatus.Synced, resolved.Status);
        Assert.Equal([2], File.ReadAllBytes(saveB));
        Assert.False(File.Exists(Path.Combine(b, conflict.ConflictFile)));
        Assert.Equal([3], File.ReadAllBytes(Path.Combine(resolved.BackupFolder!, Path.GetRelativePath(b, saveB))));
        Assert.Empty(new SaveSyncStore(b).Read().Conflicts);
        var after = Sync(b, T0.AddMinutes(15));   // only the history version of B's old save still travels
        Assert.Empty(after.NewConflicts);
        Assert.Empty(after.BroughtIn);
        Assert.All(after.Sent, s => Assert.Contains(".history/", s));
        Assert.Equal([2], File.ReadAllBytes(saveB));
    }

    [Fact]
    public void KeepMineSendsThisPcsSaveAndTheOtherPcThenBringsItIn()
    {
        var (a, saveA) = Pc("pc-a");
        var (b, saveB) = Pc("pc-b");
        File.WriteAllBytes(saveA, [1]);
        Sync(a);
        Sync(b);
        File.WriteAllBytes(saveA, [2]);
        File.WriteAllBytes(saveB, [3]);
        Sync(a);
        var conflict = Assert.Single(Sync(b).NewConflicts);

        var resolved = SaveSync.Resolve(b, conflict.Rel, keepMine: true, NoGame, T0.AddMinutes(10));
        Assert.Equal([3], File.ReadAllBytes(Path.Combine(Folder, conflict.Rel)));
        Assert.False(File.Exists(Path.Combine(b, conflict.ConflictFile)));
        Assert.Equal([2], File.ReadAllBytes(Path.Combine(resolved.BackupFolder!, conflict.ConflictFile.Replace('/', Path.DirectorySeparatorChar))));

        var pc = Sync(a, T0.AddMinutes(20));                                            // A never changed since: it takes B's
        Assert.Contains(Rel(a, saveA), pc.BroughtIn);
        Assert.Equal([3], File.ReadAllBytes(saveA));
    }

    [Fact]
    public void AnInterruptedCopyLeavesNoHalfWrittenFileAndTheNextSyncFinishes()
    {
        var (a, saveA) = Pc("pc-a");
        var (b, saveB) = Pc("pc-b");
        File.WriteAllBytes(saveA, [1]);
        Sync(a);
        Sync(b);
        File.WriteAllBytes(saveA, [2, 2, 2, 2]);
        Sync(a);

        SaveSync.BeforeRename = _ => throw new IOException("USB stick pulled");
        var cut = Sync(b, T0.AddHours(1));
        SaveSync.BeforeRename = null;

        Assert.Equal(SaveSyncStatus.Failed, cut.Status);
        Assert.Equal([1], File.ReadAllBytes(saveB));
        Assert.Empty(Directory.EnumerateFiles(b, "*" + SaveSync.PartSuffix, SearchOption.AllDirectories));

        // A part file left by a crash is never taken for a save and is swept.
        var stale = saveB + SaveSync.PartSuffix;
        File.WriteAllBytes(stale, [7]);
        var next = Sync(b, T0.AddHours(2));
        Assert.Equal(SaveSyncStatus.Synced, next.Status);
        Assert.Equal([2, 2, 2, 2], File.ReadAllBytes(saveB));
        Assert.False(File.Exists(stale));
    }

    [Fact]
    public void SaveHistoriesMergeInsteadOfConflicting()
    {
        var (a, saveA) = Pc("pc-a");
        var (b, saveB) = Pc("pc-b");
        File.WriteAllBytes(saveA, [1]);
        new SaveHistory(LibrarySavePaths.HistoryFolder(saveA)).SnapshotSaveEnd(saveA);
        Sync(a);
        Sync(b);

        File.WriteAllBytes(saveA, [2]);
        new SaveHistory(LibrarySavePaths.HistoryFolder(saveA)).SnapshotSaveEnd(saveA);
        Sync(a);
        Sync(b);
        Thread.Sleep(1100); // version names carry the second
        File.WriteAllBytes(saveB, [3]);
        new SaveHistory(LibrarySavePaths.HistoryFolder(saveB)).SnapshotSaveEnd(saveB);

        var r = Sync(b, T0.AddHours(1));
        Assert.Empty(r.NewConflicts);
        Sync(a, T0.AddHours(2));
        var hashesA = new SaveHistory(LibrarySavePaths.HistoryFolder(saveA)).ListVersions().Select(v => v.Sha256).ToHashSet();
        var hashesB = new SaveHistory(LibrarySavePaths.HistoryFolder(saveB)).ListVersions().Select(v => v.Sha256).ToHashSet();
        Assert.Equal(3, hashesA.Count);
        Assert.True(hashesA.SetEquals(hashesB));
        Assert.Equal([3], File.ReadAllBytes(saveA));
    }

    [Fact]
    public void AVaultPokemonWithdrawnOnOnePcIsGoneOnBothAndNeverComesBack()
    {
        var (a, _) = Pc("pc-a");
        var (b, _) = Pc("pc-b");
        Directory.CreateDirectory(Path.Combine(a, "vault"));
        var fileA = Path.Combine(a, "vault", "abcd1234.pk2");
        File.WriteAllBytes(fileA, [9, 9]);
        Sync(a);
        Sync(b);
        var fileB = Path.Combine(b, "vault", "abcd1234.pk2");
        Assert.True(File.Exists(fileB));

        File.Delete(fileA); // a withdraw
        Sync(a, T0.AddHours(1));
        Assert.False(File.Exists(fileA));
        Assert.False(File.Exists(Path.Combine(Folder, "vault", "abcd1234.pk2")));
        Sync(b, T0.AddHours(2));
        Assert.False(File.Exists(fileB));
        Sync(a, T0.AddHours(3));
        Assert.False(File.Exists(fileA));
    }

    [Fact]
    public void ANameWithDotDotInARemoteHistoryNeverLeavesTheFolders()
    {
        var (a, saveA) = Pc("pc-a");
        var (b, _) = Pc("pc-b");
        File.WriteAllBytes(saveA, [1]);
        new SaveHistory(LibrarySavePaths.HistoryFolder(saveA)).SnapshotSaveEnd(saveA);
        Sync(a);
        var manifest = Directory.EnumerateFiles(Folder, "history.json", SearchOption.AllDirectories).Single();
        var text = System.Text.RegularExpressions.Regex.Replace(File.ReadAllText(manifest), "(\"fileName\"\\s*:\\s*)\"[^\"]*\"", "$1\"../../../escape.bin\"", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        Assert.Contains("escape.bin", text);
        File.WriteAllText(manifest, text);
        File.WriteAllBytes(Path.Combine(root, "escape.bin"), [7]);

        var r = Sync(b, T0.AddHours(1));
        Assert.NotEqual(SaveSyncStatus.Failed, r.Status);
        Assert.DoesNotContain("escape", string.Concat(r.Sent.Concat(r.BroughtIn)));
        Assert.DoesNotContain("escape", File.ReadAllText(manifest));
        Assert.Equal([7], File.ReadAllBytes(Path.Combine(root, "escape.bin")));
    }

    [Fact]
    public void NothingIsTouchedWhileAGameRunsOrWhenOffOrUnplugged()
    {
        var (a, saveA) = Pc("pc-a");
        File.WriteAllBytes(saveA, [1]);

        Assert.Equal(SaveSyncStatus.GameRunning, SaveSync.Run(a, () => true, T0).Status);
        Assert.Empty(Directory.EnumerateFiles(Folder, "*", SearchOption.AllDirectories));

        Directory.Delete(Folder);
        Assert.Equal(SaveSyncStatus.FolderMissing, Sync(a).Status);
        Assert.False(Directory.Exists(Folder));

        Assert.Null(SaveSync.SetFolder(a, null));
        Assert.Equal(SaveSyncStatus.Off, Sync(a).Status);
    }

    [Fact]
    public void AFolderInsideOrAroundTheLibraryIsRefused()
    {
        var (a, _) = Pc("pc-a");
        Assert.NotNull(SaveSync.SetFolder(a, Path.Combine(a, "sync")));
        Assert.NotNull(SaveSync.SetFolder(a, a));
        Assert.NotNull(SaveSync.SetFolder(a, root));
        Assert.Equal(Path.GetFullPath(Folder), new SaveSyncStore(a).Read().Folder);
    }

    [Fact]
    public void LibraryBackupKeepsTheSyncStateButNotTheSyncBackups()
    {
        var (a, saveA) = Pc("pc-a");
        Directory.CreateDirectory(Path.Combine(a, SaveSync.BackupFolderName, "x"));
        File.WriteAllBytes(Path.Combine(a, SaveSync.BackupFolderName, "x", "old.sav"), [1]);
        File.WriteAllBytes(saveA, [2]);

        var backup = LibraryBackup.Create(a, "1.5.0");
        Assert.True(File.Exists(Path.Combine(backup, SaveSyncStore.FileName)));
        Assert.False(Directory.Exists(Path.Combine(backup, SaveSync.BackupFolderName)));
    }
}
