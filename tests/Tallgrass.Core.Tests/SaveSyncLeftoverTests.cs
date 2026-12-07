using System.Security.AccessControl;
using System.Security.Principal;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V15-9b: the v1.5 review's leftovers for Save sync and the Vault (L2 a Player outside this install, L3 one gate,
/// L4 merges, L5 the library's own layout, L6 the page text, L7 hash on copy, L11 reports instead of throwing).</summary>
public class SaveSyncLeftoverTests : IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory("tallgrass-sync-left-").FullName;
    private static readonly DateTimeOffset T0 = new(2026, 10, 1, 23, 0, 0, TimeSpan.FromHours(10));
    private static readonly Func<bool> NoGame = () => false;

    public void Dispose()
    {
        LibraryGuard.RomOpenHook = null;
        SaveSync.BeforeRename = null;
        foreach (var dir in Directory.EnumerateDirectories(root, "*", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true }))
        {
            if (OperatingSystem.IsWindows())
            {
                Undeny(dir);
            }
        }

        Directory.Delete(root, recursive: true);
        GC.SuppressFinalize(this);
    }

    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private static void Undeny(string dir)
    {
        try
        {
            var info = new DirectoryInfo(dir);
            var acl = info.GetAccessControl();
            foreach (FileSystemAccessRule rule in acl.GetAccessRules(true, false, typeof(NTAccount)))
            {
                if (rule.AccessControlType == AccessControlType.Deny)
                {
                    acl.RemoveAccessRule(rule);
                }
            }

            info.SetAccessControl(acl);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or PlatformNotSupportedException)
        {
        }
    }

    private string Folder => Path.Combine(root, "sync");

    private (string Library, string SavePath, string Rom) Pc(string name)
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
        return (library, LibrarySavePaths.BatterySavePath(library, entry), Path.Combine(library, entry.LibraryFileName));
    }

    private static string Rel(string library, string path) => Path.GetRelativePath(library, path).Replace('\\', '/');

    private static SaveSyncResult Sync(string library, DateTimeOffset? at = null) => SaveSync.Run(library, NoGame, at ?? T0);

    [Fact]
    public void APlayerOutsideThisInstallStillStopsSync()
    {
        var (a, save, rom) = Pc("pc-a");
        File.WriteAllBytes(save, [1]);
        LibraryGuard.RomOpenHook = path => string.Equals(path, rom, StringComparison.OrdinalIgnoreCase);

        var result = Sync(a);

        Assert.Equal(SaveSyncStatus.GameRunning, result.Status);
        Assert.Empty(Directory.EnumerateFiles(Folder, "*", SearchOption.AllDirectories));

        LibraryGuard.RomOpenHook = null;
        Assert.Equal(SaveSyncStatus.Synced, Sync(a).Status);
    }

    [Fact]
    public void ASyncAndAConflictAnswerNeverOverlap()
    {
        var (a, save, _) = Pc("pc-a");
        File.WriteAllBytes(save, [1]);
        SaveSyncResult? otherSync = null, otherResolve = null;
        SaveSync.BeforeRename = _ =>
        {
            // runs inside the first Run's copy: another thread asking now is told to wait
            SaveSync.BeforeRename = null;
            var other = new Thread(() => // a real second thread: Task.Wait could run the work inline on this one and re-enter the gate
            {
                LibraryGuard.WaitHook = TimeSpan.FromMilliseconds(100);
                otherSync = Sync(a);
                otherResolve = SaveSync.Resolve(a, "x", true, NoGame, T0);
            });
            other.Start();
            other.Join();
        };

        var first = Sync(a);

        Assert.True(first.Status == SaveSyncStatus.Synced, first.Message);
        Assert.Equal(SaveSyncStatus.Busy, otherSync!.Status);
        Assert.Equal(LibraryGuard.BusyMessage, otherSync.Message);
        Assert.Equal(SaveSyncStatus.Busy, otherResolve!.Status);
        Assert.Equal(SaveSyncStatus.Synced, Sync(a).Status); // the gate is free again
    }

    [Fact]
    public void JournalAndVaultIndexMergeInsteadOfConflicting()
    {
        var (a, _, _) = Pc("pc-a");
        var (b, _, _) = Pc("pc-b");
        var journalA = Path.Combine(a, "journal", "red.json");
        var journalB = Path.Combine(b, "journal", "red.json");
        Directory.CreateDirectory(Path.GetDirectoryName(journalA)!);
        Directory.CreateDirectory(Path.GetDirectoryName(journalB)!);
        VersionedJson.Write(journalA, new JournalGameState { GameId = "red", Title = "Red", Sessions = [new() { Start = "2026-09-01T10:00:00+10:00", End = "2026-09-01T11:00:00+10:00" }] });
        Assert.Equal(SaveSyncStatus.Synced, Sync(a).Status);
        Assert.Equal(SaveSyncStatus.Synced, Sync(b).Status); // b now holds a's journal; both bases agree

        var shared = VersionedJson.Read(journalA, new JournalGameState());
        shared.Sessions[0].End = "2026-09-01T11:30:00+10:00";
        shared.Sessions.Add(new JournalSession { Start = "2026-09-02T10:00:00+10:00", End = "2026-09-02T10:20:00+10:00" });
        VersionedJson.Write(journalA, shared); // PC A: a longer first session plus a second one
        var other = VersionedJson.Read(journalB, new JournalGameState());
        other.Sessions.Add(new JournalSession { Start = "2026-09-03T18:00:00+10:00", End = "2026-09-03T19:00:00+10:00" }); // PC B: a third
        VersionedJson.Write(journalB, other);

        new VaultStore(a).SaveIndex(new VaultIndex { Entries = [new VaultEntry { Id = "aa", FileName = "aa.pk1", DepositedAt = "2026-09-04" }] });
        new VaultStore(b).SaveIndex(new VaultIndex { Entries = [new VaultEntry { Id = "bb", FileName = "bb.pk1", DepositedAt = "2026-09-05" }] });
        Assert.Equal(SaveSyncStatus.Synced, Sync(a).Status);
        var merging = Sync(b);
        Assert.Equal(SaveSyncStatus.Synced, merging.Status);
        Assert.Empty(merging.NewConflicts);
        Assert.Contains("Merged", merging.Message);
        Assert.Equal(SaveSyncStatus.Synced, Sync(a).Status);

        Assert.Empty(new SaveSyncStore(a).Read().Conflicts);
        Assert.Empty(new SaveSyncStore(b).Read().Conflicts);
        foreach (var lib in new[] { a, b })
        {
            var merged = VersionedJson.Read(Path.Combine(lib, "journal", "red.json"), new JournalGameState());
            Assert.Equal(["2026-09-01T10:00:00+10:00", "2026-09-02T10:00:00+10:00", "2026-09-03T18:00:00+10:00"], merged.Sessions.Select(s => s.Start));
            Assert.Equal("2026-09-01T11:30:00+10:00", merged.Sessions[0].End);
            Assert.Equal(["aa.pk1", "bb.pk1"], new VaultStore(lib).ReadIndex().Entries.Select(e => e.FileName));
        }
    }

    [Fact]
    public void AnUnreadableJournalStaysAnOrdinaryConflict()
    {
        var (a, _, _) = Pc("pc-a");
        var (b, _, _) = Pc("pc-b");
        var jA = Path.Combine(a, "journal", "red.json");
        var jB = Path.Combine(b, "journal", "red.json");
        Directory.CreateDirectory(Path.GetDirectoryName(jA)!);
        Directory.CreateDirectory(Path.GetDirectoryName(jB)!);
        VersionedJson.Write(jA, new JournalGameState { GameId = "red" });
        Sync(a);
        Sync(b);
        File.WriteAllText(jA, "not json at all");
        VersionedJson.Write(jB, new JournalGameState { GameId = "red", Title = "b" });
        Sync(a);

        var result = Sync(b);

        Assert.Single(result.NewConflicts);
        Assert.Equal("journal/red.json", result.NewConflicts[0].Rel);
    }

    [Fact]
    public void OnlyTheLibrarysOwnFoldersAreWalkedAndAnInaccessibleOneIsSkipped()
    {
        var (a, save, _) = Pc("pc-a");
        File.WriteAllBytes(save, [1]);
        Directory.CreateDirectory(Path.Combine(Folder, "Documents", "other-app"));
        File.WriteAllBytes(Path.Combine(Folder, "Documents", "other-app", "stranger.sav"), [9]);
        var locked = Path.Combine(Folder, "GameBoy", "locked");
        Directory.CreateDirectory(locked);
        File.WriteAllBytes(Path.Combine(locked, "hidden.sav"), [7]);
        var denied = OperatingSystem.IsWindows() && TryDeny(locked);

        var result = Sync(a);

        Assert.Equal(SaveSyncStatus.Synced, result.Status);
        Assert.False(File.Exists(Path.Combine(a, "Documents", "other-app", "stranger.sav")));
        Assert.DoesNotContain(result.BroughtIn, r => r.Contains("stranger"));
        if (denied)
        {
            Assert.DoesNotContain(result.BroughtIn, r => r.Contains("hidden"));
        }

        Assert.Contains(Rel(a, save), result.Sent);
    }

    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private static bool TryDeny(string dir)
    {
        try
        {
            var info = new DirectoryInfo(dir);
            var acl = info.GetAccessControl();
            acl.AddAccessRule(new FileSystemAccessRule(WindowsIdentity.GetCurrent().User!, FileSystemRights.ListDirectory | FileSystemRights.ReadData, AccessControlType.Deny));
            info.SetAccessControl(acl);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or PlatformNotSupportedException)
        {
            return false;
        }
    }

    [Fact]
    public void ThePageSaysADeletedSaveComesBack()
    {
        Assert.Equal(3, SaveSyncPage.Facts.Count);
        Assert.Contains("brings it back", SaveSyncPage.Facts[2]);
    }

    [Fact]
    public void ACopyReturnsTheHashOfWhatLanded()
    {
        var (_, save, _) = Pc("pc-a");
        File.WriteAllBytes(save, [1, 2, 3]);
        var expected = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData([1, 2, 3]));
        var dest = Path.Combine(Folder, "copy.bin");

        var landed = SaveSync.CopyAtomic(save, dest);

        Assert.Equal(expected, landed);
        Assert.Equal(expected, SaveSync.Hash(dest));
    }

    [Fact]
    public void ABaseRecordsTheCopyNotTheEarlierHash()
    {
        var (a, save, _) = Pc("pc-a");
        File.WriteAllBytes(save, [1]);
        SaveSync.BeforeRename = _ => { SaveSync.BeforeRename = null; File.WriteAllBytes(save, [1, 1]); }; // the save changes mid-copy

        Sync(a);

        var rel = Rel(a, save);
        var remote = Path.Combine(Folder, rel.Replace('/', Path.DirectorySeparatorChar));
        Assert.Equal(SaveSync.Hash(remote), new SaveSyncStore(a).Read().Base[rel]);
    }

    [Fact]
    public void KeepMineBacksUpAnOtherPcFileThatChangedAfterTheConflict()
    {
        var (a, save, _) = Pc("pc-a");
        var (b, saveB, _) = Pc("pc-b");
        File.WriteAllBytes(save, [1]);
        Sync(a);
        Sync(b);
        File.WriteAllBytes(save, [2]);
        File.WriteAllBytes(saveB, [3]);
        Sync(a);
        var conflict = Assert.Single(Sync(b).NewConflicts);
        var remote = Path.Combine(Folder, conflict.Rel.Replace('/', Path.DirectorySeparatorChar));
        File.WriteAllBytes(remote, [4]); // the other PC wrote again after the conflict was found

        var result = SaveSync.Resolve(b, conflict.Rel, keepMine: true, NoGame, T0.AddMinutes(5));

        Assert.Equal(SaveSyncStatus.Synced, result.Status);
        Assert.Equal([3], File.ReadAllBytes(remote));
        Assert.Equal([4], File.ReadAllBytes(Path.Combine(result.BackupFolder!, "other-pc", conflict.Rel.Replace('/', Path.DirectorySeparatorChar))));
    }

    [Fact]
    public void ChangingTheFolderReportsInsteadOfThrowingWhenTheStateCannotBeWritten()
    {
        var (a, _, _) = Pc("pc-a");
        var statePath = new SaveSyncStore(a).Path;
        using var hold = new FileStream(statePath, FileMode.Open, FileAccess.Read, FileShare.None);

        var why = SaveSync.SetFolder(a, Path.Combine(root, "elsewhere"));

        Assert.NotNull(why);
        Assert.Contains("Nothing was changed", why);
    }

    [Fact]
    public void TheFinalStateWriteFailingIsReportedNotThrown()
    {
        var (a, save, _) = Pc("pc-a");
        File.WriteAllBytes(save, [1]);
        var statePath = new SaveSyncStore(a).Path;
        SaveSync.BeforeRename = _ =>
        {
            SaveSync.BeforeRename = null;
            File.Delete(statePath);
            Directory.CreateDirectory(statePath); // the state file can no longer be replaced
        };

        var result = Sync(a);

        Assert.Equal(SaveSyncStatus.Failed, result.Status);
        Assert.Contains("sync notes", result.Message);
        Assert.True(File.Exists(Path.Combine(Folder, Rel(a, save).Replace('/', Path.DirectorySeparatorChar))));
    }
}
