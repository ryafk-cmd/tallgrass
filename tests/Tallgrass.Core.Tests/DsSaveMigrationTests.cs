using System.Security.Cryptography;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>V200-27 B5 (plans/V200-27.md section 5, tests 1-7, 17-23, 28): the first-launch migration of a DS game's saves to
/// melonDS DS. Synthetic bytes in a temp library; never a real save.</summary>
public class DsSaveMigrationTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("tallgrass-dsmig-").FullName;
    private readonly string _rom;
    private readonly string _sav;
    private readonly string _scratch;

    public DsSaveMigrationTests()
    {
        _rom = Path.Combine(_root, "lib", "X.nds");
        _sav = Path.Combine(_root, "lib", "X.sav");
        _scratch = Path.Combine(_root, "scratch", "X.sav");
        Directory.CreateDirectory(Path.GetDirectoryName(_rom)!);
        Directory.CreateDirectory(Path.GetDirectoryName(_scratch)!);
        File.WriteAllBytes(_rom, [1]);
    }

    public void Dispose()
    {
        DsSaveMigration.AfterStep.Value = null;
        AtomicFile.BeforeReplace.Value = null;
        DsSaveMigration.LockWait.Value = null;
        Directory.Delete(_root, recursive: true);
        GC.SuppressFinalize(this);
    }

    private static byte[] Bytes(byte fill, int length = 64) => Enumerable.Repeat(fill, length).ToArray();

    private static string Hash(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));

    private static void Write(string path, byte[] bytes, DateTime utc)
    {
        File.WriteAllBytes(path, bytes);
        File.SetLastWriteTimeUtc(path, utc);
    }

    private static readonly DateTime Old = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime Newer = new(2026, 2, 1, 0, 0, 0, DateTimeKind.Utc);

    private DsMigrationResult Run(string? rom = null, string? scratch = null, Func<byte[], bool>? whole = null) =>
        DsSaveMigration.Run(rom ?? _rom, scratch ?? _scratch, LibrarySavePaths.SaveStateFolder(rom ?? _rom), "test 1.0", whole ?? (_ => true));

    private string Backups => DsSaveMigration.BackupFolder(_rom);

    private string[] FinalBackups() => Directory.Exists(Backups)
        ? Directory.GetFiles(Backups).Where(f => !f.Contains(".tmp-", StringComparison.Ordinal)).Select(f => Path.GetFileName(f)).Order().ToArray()
        : [];

    [Fact]
    public void BackupBeforeAnyWrite()
    {
        Write(_sav, Bytes(1), Old);
        Write(_scratch, Bytes(2), Newer);
        var mtimeBefore = File.GetLastWriteTimeUtc(_sav);
        string? libraryHashAtWrite = null;
        AtomicFile.BeforeReplace.Value = path =>
        {
            if (string.Equals(path, _sav, StringComparison.OrdinalIgnoreCase))
            {
                // the instant before the library changes: both backups exist and match their sources
                Assert.Equal(Convert.ToHexString(SHA256.HashData(Bytes(1))), Hash(Path.Combine(Backups, "library.sav")));
                Assert.Equal(Hash(_scratch), Hash(Path.Combine(Backups, "scratch-X.nds.sav")));
                Assert.Equal(mtimeBefore, File.GetLastWriteTimeUtc(_sav));
                libraryHashAtWrite = Hash(_sav);
            }
        };

        Assert.Equal(DsMigrationOutcome.Done, Run().Outcome);
        Assert.NotNull(libraryHashAtWrite);
    }

    [Fact]
    public void SecondRunDoesNothing()
    {
        Write(_sav, Bytes(1), Old);
        Assert.Equal(DsMigrationOutcome.Done, Run().Outcome);
        var hash = Hash(_sav);
        var marker = File.ReadAllText(DsSaveMigration.MarkerPath(_rom));

        Assert.Equal(DsMigrationOutcome.AlreadyDone, Run().Outcome);
        Assert.Equal(hash, Hash(_sav));
        Assert.Equal(["library.sav"], FinalBackups());
        Assert.Equal(marker, File.ReadAllText(DsSaveMigration.MarkerPath(_rom)));
    }

    [Fact]
    public void NewerScratchAdopted()
    {
        Write(_sav, Bytes(1), Old);
        Write(_scratch, Bytes(2), Newer);

        var result = Run();

        Assert.Equal(DsMigrationOutcome.Done, result.Outcome);
        Assert.Equal(Bytes(2), File.ReadAllBytes(_sav));
        Assert.Equal(Bytes(1), File.ReadAllBytes(Path.Combine(Backups, "library.sav")));
        Assert.Contains("adopted", File.ReadAllText(DsSaveMigration.MarkerPath(_rom)), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void OlderOrEqualScratchIgnored(bool equalBytes)
    {
        Write(_sav, Bytes(1), Newer);
        Write(_scratch, equalBytes ? Bytes(1) : Bytes(2), equalBytes ? Newer.AddDays(1) : Old);
        var hash = Hash(_sav);

        Assert.Equal(DsMigrationOutcome.Done, Run().Outcome);
        Assert.Equal(hash, Hash(_sav));
    }

    [Fact]
    public void CrashMidRunResumes()
    {
        Write(_sav, Bytes(1), Old);
        Write(_scratch, Bytes(2), Newer);
        DsSaveMigration.AfterStep.Value = step =>
        {
            if (step == 5)
            {
                throw new InvalidOperationException("killed after the backups");
            }
        };

        Assert.Throws<InvalidOperationException>(() => Run());
        Assert.False(File.Exists(DsSaveMigration.MarkerPath(_rom)));
        Assert.Equal(Bytes(1), File.ReadAllBytes(_sav));

        DsSaveMigration.AfterStep.Value = null;
        Assert.Equal(DsMigrationOutcome.Done, Run().Outcome);
        Assert.Equal(["library.sav", "scratch-X.nds.sav"], FinalBackups());
        Assert.Equal(Bytes(2), File.ReadAllBytes(_sav));
    }

    [Fact]
    public void BackupFailureStops()
    {
        Write(_sav, Bytes(1), Old);
        var hash = Hash(_sav);
        AtomicFile.BeforeReplace.Value = _ => throw new IOException("disk full");

        var result = Run();

        Assert.Equal(DsMigrationOutcome.Failed, result.Outcome);
        Assert.False(result.MayStart);
        Assert.Equal(hash, Hash(_sav));
        Assert.False(File.Exists(DsSaveMigration.MarkerPath(_rom)));
        Assert.Empty(FinalBackups());
    }

    [Fact]
    public void NothingDeleted()
    {
        Write(_sav, Bytes(1), Old);
        Write(_scratch, Bytes(2), Newer);
        var states = LibrarySavePaths.SaveStateFolder(_rom);
        Directory.CreateDirectory(states);
        File.WriteAllBytes(Path.Combine(states, "auto.state"), Bytes(7));
        var scratchHash = Hash(_scratch);

        Run();
        Run();

        Assert.True(File.Exists(_rom));
        Assert.True(File.Exists(_sav));
        Assert.True(File.Exists(Path.Combine(states, "auto.state")));
        Assert.Equal(scratchHash, Hash(_scratch));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void NoLibrarySaveNeverAdopts(bool zeroBytes)
    {
        if (zeroBytes)
        {
            Write(_sav, [], Old);
        }

        Write(_scratch, Bytes(2), Newer);

        Assert.Equal(DsMigrationOutcome.Done, Run().Outcome);
        Assert.Equal(zeroBytes, File.Exists(_sav));
        if (zeroBytes)
        {
            Assert.Empty(File.ReadAllBytes(_sav));
        }

        Assert.Contains("never brought back", File.ReadAllText(DsSaveMigration.MarkerPath(_rom)), StringComparison.Ordinal);
    }

    [Fact]
    public void TornScratchNotAdopted()
    {
        Write(_sav, Bytes(1), Old);
        Write(_scratch, Bytes(2, 40), Newer);
        Assert.Equal(DsMigrationOutcome.Done, Run().Outcome);
        Assert.Equal(Bytes(1), File.ReadAllBytes(_sav));
        Assert.Contains("length differs", File.ReadAllText(DsSaveMigration.MarkerPath(_rom)), StringComparison.Ordinal);

        // equal length, newer, but not a save PKHeX reads with valid checksums (the real check, no test override)
        var rom2 = Path.Combine(_root, "lib", "Y.nds");
        var sav2 = Path.Combine(_root, "lib", "Y.sav");
        var scratch2 = Path.Combine(_root, "scratch", "Y.sav");
        Write(sav2, Bytes(1, 524288), Old);
        Write(scratch2, Bytes(3, 524288), Newer);
        Assert.Equal(DsMigrationOutcome.Done, DsSaveMigration.Run(rom2, scratch2, null, "test").Outcome);
        Assert.Equal(Bytes(1, 524288), File.ReadAllBytes(sav2));
        Assert.Contains("checksums", File.ReadAllText(DsSaveMigration.MarkerPath(rom2)), StringComparison.Ordinal);
    }

    [Fact]
    public void CrashAfterStep3()
    {
        Write(_sav, Bytes(1), Old);
        Write(_scratch, Bytes(2), Newer);
        DsSaveMigration.AfterStep.Value = step =>
        {
            if (step == 6)
            {
                throw new InvalidOperationException("killed after the adopt");
            }
        };

        Assert.Throws<InvalidOperationException>(() => Run());
        Assert.Equal(Bytes(2), File.ReadAllBytes(_sav));
        Assert.False(File.Exists(DsSaveMigration.MarkerPath(_rom)));

        DsSaveMigration.AfterStep.Value = null;
        Assert.Equal(DsMigrationOutcome.Done, Run().Outcome);
        Assert.Equal(Bytes(2), File.ReadAllBytes(_sav));
        Assert.Equal(Bytes(1), File.ReadAllBytes(Path.Combine(Backups, "library.sav")));
    }

    [Fact]
    public void InterruptedStep3()
    {
        Write(_sav, Bytes(1), Old);
        Write(_scratch, Bytes(2), Newer);
        AtomicFile.BeforeReplace.Value = path =>
        {
            if (string.Equals(path, _sav, StringComparison.OrdinalIgnoreCase))
            {
                throw new IOException("power cut before the rename");
            }
        };

        Assert.Equal(DsMigrationOutcome.Failed, Run().Outcome);
        Assert.Equal(Bytes(1), File.ReadAllBytes(_sav));
        Assert.False(File.Exists(DsSaveMigration.MarkerPath(_rom)));

        AtomicFile.BeforeReplace.Value = null;
        Assert.Equal(DsMigrationOutcome.Done, Run().Outcome);
        Assert.Equal(Bytes(2), File.ReadAllBytes(_sav));
        Assert.Equal(["library.sav", "scratch-X.nds.sav"], FinalBackups());
    }

    [Fact]
    public void TornMarkerIsAbsent()
    {
        Write(_sav, Bytes(1), Old);
        Run();
        var marker = DsSaveMigration.MarkerPath(_rom);
        File.WriteAllText(marker, File.ReadAllText(marker)[..10]);

        Assert.Equal(DsMigrationOutcome.Done, Run().Outcome);
        Assert.Equal(DsMigrationOutcome.AlreadyDone, Run().Outcome);
        Assert.Equal(["library.sav"], FinalBackups());
    }

    [Fact]
    public void TwoPlayersOneMigration()
    {
        Write(_sav, Bytes(1), Old);
        Write(_scratch, Bytes(2), Newer);
        var results = new DsMigrationResult[2];
        Parallel.For(0, 2, i => results[i] = DsSaveMigration.Run(_rom, _scratch, null, "test", _ => true));

        Assert.Equal(1, results.Count(r => r.Outcome == DsMigrationOutcome.Done));
        Assert.Equal(1, results.Count(r => r.Outcome == DsMigrationOutcome.AlreadyDone));
        Assert.Equal(["library.sav", "scratch-X.nds.sav"], FinalBackups());
    }

    [Fact]
    public void SameNameTwoFolders()
    {
        var romB = Path.Combine(_root, "other", "X.nds");
        Directory.CreateDirectory(Path.GetDirectoryName(romB)!);
        File.WriteAllBytes(romB, [1]);
        var savB = Path.ChangeExtension(romB, ".sav");
        var scratchB = Path.Combine(_root, "scratch2", "X.sav");
        Directory.CreateDirectory(Path.GetDirectoryName(scratchB)!);
        Write(_sav, Bytes(1), Old);
        Write(savB, Bytes(5), Old);
        Write(_scratch, Bytes(2), Newer);
        Write(scratchB, Bytes(6), Old.AddDays(-1));
        var hashB = Hash(savB);

        Run();

        Assert.Equal(hashB, Hash(savB));
        Assert.False(Directory.Exists(LibrarySavePaths.HistoryFolder(romB)));
        Assert.Equal(DsMigrationOutcome.Done, DsSaveMigration.Run(romB, scratchB, null, "test", _ => true).Outcome);
        Assert.Equal(Bytes(2), File.ReadAllBytes(_sav));
        Assert.Equal(hashB, Hash(savB));
        Assert.Equal(Bytes(5), File.ReadAllBytes(Path.Combine(DsSaveMigration.BackupFolder(romB), "library.sav")));
    }

    [Fact]
    public void NdsAndZipShareSave()
    {
        var zip = Path.ChangeExtension(_rom, ".zip");
        File.WriteAllBytes(zip, [2]);
        var zipScratch = Path.Combine(_root, "scratchzip", "X.sav");
        Directory.CreateDirectory(Path.GetDirectoryName(zipScratch)!);
        Write(_sav, Bytes(1), Old);
        Write(zipScratch, Bytes(1), Old);

        Assert.Equal(DsMigrationOutcome.Done, Run().Outcome);
        Assert.Equal(DsMigrationOutcome.Done, Run(zip, zipScratch).Outcome);
        Assert.Equal(DsMigrationOutcome.AlreadyDone, Run(zip, zipScratch).Outcome);
        Assert.Equal(DsMigrationOutcome.AlreadyDone, Run().Outcome);

        Assert.Equal(["library.sav", "scratch-X.zip.sav"], FinalBackups());
        var marker = File.ReadAllText(DsSaveMigration.MarkerPath(_rom));
        Assert.Contains("X.nds", marker, StringComparison.Ordinal);
        Assert.Contains("X.zip", marker, StringComparison.Ordinal);
    }

    [Fact]
    public void LockReleasedBeforeLoad()
    {
        Write(_sav, Bytes(1), Old);
        Assert.Equal(DsMigrationOutcome.Done, Run().Outcome);

        // the session of run 1 is open (the lock is not held by it): run 2 for the zip finishes at once
        var zip = Path.ChangeExtension(_rom, ".zip");
        var clock = System.Diagnostics.Stopwatch.StartNew();
        Assert.Equal(DsMigrationOutcome.Done, Run(zip).Outcome);
        Assert.Equal(DsMigrationOutcome.AlreadyDone, Run(zip).Outcome);
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(1), clock.Elapsed.ToString());

        // a lock someone holds past the wait = Failed, nothing written
        DsSaveMigration.LockWait.Value = TimeSpan.FromMilliseconds(300);
        var other = Path.Combine(_root, "lib", "Z.nds");
        Write(Path.ChangeExtension(other, ".sav"), Bytes(4), Old);
        Directory.CreateDirectory(LibrarySavePaths.HistoryFolder(other));
        using (new FileStream(Path.Combine(LibrarySavePaths.HistoryFolder(other), "melondsds-migrate.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None))
        {
            var held = DsSaveMigration.Run(other, null, null, "test");
            Assert.Equal(DsMigrationOutcome.Failed, held.Outcome);
            Assert.False(File.Exists(DsSaveMigration.MarkerPath(other)));
            Assert.False(Directory.Exists(DsSaveMigration.BackupFolder(other)));
        }
    }

    [Fact]
    public void BackupNameIsCollisionSafe()
    {
        var folder = Path.Combine(_root, "b");
        var first = DsSaveMigration.Backup(folder, "library.sav", Bytes(1));
        var again = DsSaveMigration.Backup(folder, "library.sav", Bytes(1));
        var other = DsSaveMigration.Backup(folder, "library.sav", Bytes(2));

        Assert.Equal(first, again);
        Assert.EndsWith("library-2.sav", other, StringComparison.Ordinal);
        Assert.Equal(Bytes(1), File.ReadAllBytes(first));
        Assert.Equal(Bytes(2), File.ReadAllBytes(other));
    }

    [Fact]
    public void OldStatesCopiedNeverDeleted()
    {
        // B6 (decision 7): every old state is copied into old-ds-core/, hash-checked; the live files stay.
        Write(_sav, Bytes(1), Old);
        var states = LibrarySavePaths.SaveStateFolder(_rom);
        Directory.CreateDirectory(states);
        File.WriteAllBytes(Path.Combine(states, "auto.state"), Bytes(7, 1000));
        File.WriteAllBytes(Path.Combine(states, "slot2.state"), Bytes(8, 1000));
        File.WriteAllBytes(Path.Combine(states, "slot2.stamp"), Bytes(9, 10));

        Assert.Equal(DsMigrationOutcome.Done, Run().Outcome);

        var old = Path.Combine(states, DsSaveMigration.OldStatesFolderName);
        foreach (var name in new[] { "auto.state", "slot2.state", "slot2.stamp" })
        {
            Assert.Equal(Hash(Path.Combine(states, name)), Hash(Path.Combine(old, name)));
        }

        Assert.Contains("\"StatesCopied\": 3", File.ReadAllText(DsSaveMigration.MarkerPath(_rom)), StringComparison.Ordinal);
    }

    [Fact]
    public void StatesCopyIsOnce()
    {
        Write(_sav, Bytes(1), Old);
        var states = LibrarySavePaths.SaveStateFolder(_rom);
        Directory.CreateDirectory(states);
        File.WriteAllBytes(Path.Combine(states, "auto.state"), Bytes(7, 1000));
        Run();

        // a new-core state written after the migration is never copied as an old one
        File.WriteAllBytes(Path.Combine(states, "auto.state"), Bytes(6, 1000));
        Assert.Equal(DsMigrationOutcome.AlreadyDone, Run().Outcome);

        var old = Path.Combine(states, DsSaveMigration.OldStatesFolderName);
        Assert.Equal(["auto.state"], Directory.GetFiles(old).Select(f => Path.GetFileName(f)).ToArray());
        Assert.Equal(Bytes(7, 1000), File.ReadAllBytes(Path.Combine(old, "auto.state")));
        Assert.False(DsSaveMigration.ResumeNoticeShown(_rom));
        DsSaveMigration.MarkResumeNoticeShown(_rom);
        Assert.True(DsSaveMigration.ResumeNoticeShown(_rom));
        Assert.Equal(DsMigrationOutcome.AlreadyDone, Run().Outcome);
    }
}
