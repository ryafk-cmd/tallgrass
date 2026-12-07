using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using Xunit;

namespace Tallgrass.Core.Tests;

public class WholeLibraryBackupTests : IDisposable
{
    private readonly string _work = Directory.CreateTempSubdirectory("tallgrass-whole-").FullName;
    private readonly string _library;
    private readonly string _source;
    private readonly string _target;
    private string _gbRom = "";
    private string _gbaRom = "";

    public WholeLibraryBackupTests()
    {
        _library = Path.Combine(_work, "library");
        _source = Path.Combine(_work, "source");
        _target = Path.Combine(_work, "usb");
        Directory.CreateDirectory(_library);
        Directory.CreateDirectory(_source);
        Directory.CreateDirectory(_target);
        BuildLibrary();
    }

    public void Dispose()
    {
        // junction cleanup first so Delete(recursive) never follows it
        foreach (var dir in Directory.EnumerateDirectories(_work, "*", SearchOption.TopDirectoryOnly))
        {
            if (new DirectoryInfo(dir).Attributes.HasFlag(FileAttributes.ReparsePoint))
            {
                Directory.Delete(dir, recursive: false);
            }
        }

        Directory.Delete(_work, recursive: true);
        GC.SuppressFinalize(this);
    }

    /// <summary>Library built through LibraryImporter's real per-system layout (SESSION-PROTOCOL rule), then saves, states, history and JSON beside it.</summary>
    private void BuildLibrary()
    {
        var gb = new byte[0x8000];
        Encoding.ASCII.GetBytes("POKEMON RED").CopyTo(gb, 0x134);
        gb[0x104] = 0xCE; gb[0x105] = 0xED; gb[0x106] = 0x66; gb[0x107] = 0x66;
        var gbPath = Path.Combine(_source, "red.gb");
        File.WriteAllBytes(gbPath, gb);

        var gba = new byte[0x8000];
        Encoding.ASCII.GetBytes("POKEMON EMER").CopyTo(gba, 0xA0);
        Encoding.ASCII.GetBytes("BPEE").CopyTo(gba, 0xAC);
        gba[0xB2] = 0x96;
        var gbaPath = Path.Combine(_source, "emerald.gba");
        File.WriteAllBytes(gbaPath, gba);

        var importer = new LibraryImporter(_library);
        var a = importer.Import(gbPath, _ => false);
        var b = importer.Import(gbaPath, _ => false);
        Assert.NotNull(a.Entry);
        Assert.NotNull(b.Entry);
        _gbRom = a.Entry!.LibraryFileName.Replace('\\', '/');
        _gbaRom = b.Entry!.LibraryFileName.Replace('\\', '/');

        var redBase = Path.Combine(_library, Path.ChangeExtension(_gbRom, null).Replace('/', Path.DirectorySeparatorChar));
        var emBase = Path.Combine(_library, Path.ChangeExtension(_gbaRom, null).Replace('/', Path.DirectorySeparatorChar));
        File.WriteAllBytes(redBase + ".sav", [1, 2, 3, 4, 5]);
        Directory.CreateDirectory(redBase + ".states");
        File.WriteAllBytes(Path.Combine(redBase + ".states", "slot1.state"), [9, 9, 9]);
        Directory.CreateDirectory(redBase + ".history");
        File.WriteAllBytes(Path.Combine(redBase + ".history", "red-1.sav"), [1, 2, 3]);
        File.WriteAllText(Path.Combine(redBase + ".history", "history.json"), "[]");
        File.WriteAllBytes(emBase + ".sav", [7, 7, 7, 7]);

        Directory.CreateDirectory(Path.Combine(_library, VaultStore.FolderName));
        File.WriteAllBytes(Path.Combine(_library, VaultStore.FolderName, "mon.pk3"), [4, 5, 6]);
        File.WriteAllText(Path.Combine(_library, "app-prefs.json"), "{}");

        // update backups and hack backups are not part of a disaster copy
        Directory.CreateDirectory(Path.Combine(_library, LibraryBackup.FolderName, "old"));
        File.WriteAllBytes(Path.Combine(_library, LibraryBackup.FolderName, "old", "x.sav"), [1]);
        Directory.CreateDirectory(Path.Combine(_library, HackUpdates.BackupFolderName, "old"));
        File.WriteAllBytes(Path.Combine(_library, HackUpdates.BackupFolderName, "old", "y.sav"), [1]);
    }

    private static string Hash(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));

    private static Dictionary<string, string> Tree(string root) =>
        Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories)
            .ToDictionary(f => Path.GetRelativePath(root, f).Replace('\\', '/'), Hash, StringComparer.OrdinalIgnoreCase);

    private WholeBackupResult Backup(bool roms = false, Func<bool>? running = null, CancellationToken cancel = default) =>
        WholeLibraryBackup.Create(_library, _target, roms, null, running, cancel: cancel);

    [Fact]
    public void CreatesAFolderWithManifestAndEveryFileMatchingItsHash()
    {
        var r = Backup();

        Assert.True(r.Ok, r.Message);
        Assert.NotNull(r.Folder);
        Assert.StartsWith(WholeLibraryBackup.FolderPrefix, Path.GetFileName(r.Folder!));
        Assert.True(File.Exists(Path.Combine(r.Folder!, ".complete")));
        var check = WholeLibraryBackup.Verify(r.Folder!);
        Assert.True(check.Ok, check.Message);
        Assert.Equal(r.Files, check.Manifest!.Files.Count);
        foreach (var f in check.Manifest.Files)
        {
            Assert.Equal(f.Sha256, Hash(Path.Combine(r.Folder!, f.Path.Replace('/', Path.DirectorySeparatorChar))));
            Assert.Equal(f.Sha256, Hash(Path.Combine(_library, f.Path.Replace('/', Path.DirectorySeparatorChar))));
        }
    }

    [Fact]
    public void LeavesRomsOutByDefaultAndTakesThemWhenAsked()
    {
        var plain = Backup();
        var withRoms = Backup(roms: true);

        var plainPaths = plain.Folder is null ? [] : WholeLibraryBackup.Verify(plain.Folder).Manifest!.Files.Select(f => f.Path).ToList();
        var romPaths = WholeLibraryBackup.Verify(withRoms.Folder!).Manifest!.Files.Select(f => f.Path).ToList();
        Assert.DoesNotContain(_gbRom, plainPaths, StringComparer.OrdinalIgnoreCase);
        Assert.DoesNotContain(_gbaRom, plainPaths, StringComparer.OrdinalIgnoreCase);
        Assert.Contains(_gbRom, romPaths, StringComparer.OrdinalIgnoreCase);
        Assert.Contains(_gbaRom, romPaths, StringComparer.OrdinalIgnoreCase);
        Assert.Contains(plainPaths, p => p.EndsWith(".sav", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(plainPaths, p => p.EndsWith(".state", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(plainPaths, p => p.EndsWith("red-1.sav", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(plainPaths, p => p.EndsWith("mon.pk3", StringComparison.OrdinalIgnoreCase));
        Assert.True(WholeLibraryBackup.EstimateBytes(_library, true) > WholeLibraryBackup.EstimateBytes(_library, false));
        Assert.Equal(romPaths.Count, WholeLibraryBackup.Plan(_library, true).Count);
    }

    [Fact]
    public void SkipsTheUpdateBackupsAndHackBackups()
    {
        var r = Backup(roms: true);

        var paths = WholeLibraryBackup.Verify(r.Folder!).Manifest!.Files.Select(f => f.Path).ToList();
        Assert.DoesNotContain(paths, p => p.StartsWith(LibraryBackup.FolderName + "/", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(paths, p => p.StartsWith(HackUpdates.BackupFolderName + "/", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void CreateNeverChangesTheLibrary()
    {
        var before = Tree(_library);

        Backup(roms: true);

        Assert.Equal(before, Tree(_library));
    }

    [Fact]
    public void RestoreIntoAScratchLibraryMatchesEveryManifestFileByHash()
    {
        var made = Backup(roms: true);
        var scratch = Path.Combine(_work, "scratch-library");
        var manifest = WholeLibraryBackup.Verify(made.Folder!).Manifest!;

        var r = WholeLibraryBackup.Restore(made.Folder!, scratch);

        Assert.True(r.Ok, r.Message);
        Assert.Equal(manifest.Files.Count, r.Files);
        foreach (var f in manifest.Files)
        {
            Assert.Equal(f.Sha256, Hash(Path.Combine(scratch, f.Path.Replace('/', Path.DirectorySeparatorChar))));
        }

        Assert.Equal(manifest.Files.Count, Directory.EnumerateFiles(scratch, "*", SearchOption.AllDirectories).Count());
        // the scratch library opens through the importer's own manifest reader
        Assert.Equal(2, new LibraryImporter(scratch).ReadManifest().Count);
    }

    [Fact]
    public void RestoreIntoTheLiveLibraryPutsOldBytesBackAndKeepsASafetyCopy()
    {
        var made = Backup();
        var sav = Path.Combine(_library, Path.ChangeExtension(_gbRom, ".sav").Replace('/', Path.DirectorySeparatorChar));
        File.WriteAllBytes(sav, [0xAA, 0xBB]);

        var r = WholeLibraryBackup.Restore(made.Folder!, _library);

        Assert.True(r.Ok, r.Message);
        Assert.Equal([1, 2, 3, 4, 5], File.ReadAllBytes(sav));
        var safety = Directory.EnumerateDirectories(Path.Combine(_library, LibraryBackup.FolderName)).Where(d => Path.GetFileName(d).StartsWith("before restore", StringComparison.Ordinal)).ToList();
        var kept = Assert.Single(safety);
        Assert.Contains(Directory.EnumerateFiles(kept, "*.sav", SearchOption.AllDirectories), f => File.ReadAllBytes(f).SequenceEqual(new byte[] { 0xAA, 0xBB }));
    }

    [Fact]
    public void RefusesATargetInsideTheLibraryOrContainingIt()
    {
        var inside = Path.Combine(_library, "usb");
        Directory.CreateDirectory(inside);

        Assert.NotNull(WholeLibraryBackup.Refusal(_library, inside));
        Assert.NotNull(WholeLibraryBackup.Refusal(_library, _library));
        Assert.NotNull(WholeLibraryBackup.Refusal(_library, _work));
        Assert.False(WholeLibraryBackup.Create(_library, inside, false).Ok);
        Assert.False(WholeLibraryBackup.Create(_library, _work, false).Ok);
        Assert.Null(WholeLibraryBackup.Refusal(_library, _target));
        Assert.NotNull(WholeLibraryBackup.Refusal(_library, ""));
    }

    [Theory]
    [InlineData("OneDrive")]
    [InlineData("OneDrive - Contoso")]
    [InlineData("Dropbox")]
    [InlineData("Google Drive")]
    [InlineData("iCloudDrive")]
    public void RefusesCloudSyncFolders(string name)
    {
        var cloud = Path.Combine(_work, name, "backups");
        Directory.CreateDirectory(cloud);

        var why = WholeLibraryBackup.Refusal(_library, cloud);
        var made = WholeLibraryBackup.Create(_library, cloud, false);

        Assert.NotNull(why);
        Assert.Contains("cloud", why!, StringComparison.OrdinalIgnoreCase);
        Assert.False(made.Ok);
        Assert.Empty(Directory.EnumerateDirectories(cloud));
    }

    [Fact]
    public void RefusesAPathThatRunsThroughTheOneDriveEnvironmentFolder()
    {
        var fake = Path.Combine(_work, "SyncHome");
        Directory.CreateDirectory(fake);
        var old = Environment.GetEnvironmentVariable("OneDrive");
        try
        {
            Environment.SetEnvironmentVariable("OneDrive", fake);
            Assert.NotNull(WholeLibraryBackup.Refusal(_library, Path.Combine(fake, "any")));
            Assert.Null(WholeLibraryBackup.Refusal(_library, _target));
        }
        finally
        {
            Environment.SetEnvironmentVariable("OneDrive", old);
        }
    }

    [Fact]
    public void RefusesAJunctionTarget()
    {
        var link = Path.Combine(_work, "junction");
        var psi = new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{link}\" \"{_target}\"") { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
        using (var p = Process.Start(psi)!)
        {
            p.WaitForExit(15000);
        }

        if (!Directory.Exists(link))
        {
            return; // junctions unavailable here (not Windows): nothing to prove
        }

        Assert.NotNull(WholeLibraryBackup.Refusal(_library, link));
        Assert.False(WholeLibraryBackup.Create(_library, link, false).Ok);
        Assert.Empty(Directory.EnumerateDirectories(_target));
    }

    [Fact]
    public void RefusesCreateAndRestoreWhileAGameIsRunning()
    {
        var made = Backup();
        var before = Tree(_library);
        var backupsBefore = Directory.GetDirectories(_target).Length;

        var create = Backup(running: () => true);
        var restore = WholeLibraryBackup.Restore(made.Folder!, _library, null, () => true);

        Assert.False(create.Ok);
        Assert.Contains("Close the game", create.Message);
        Assert.False(restore.Ok);
        Assert.Contains("Close the game", restore.Message);
        Assert.Equal(backupsBefore, Directory.GetDirectories(_target).Length);
        Assert.Equal(before, Tree(_library));
    }

    [Fact]
    public void ACancelledCreateLeavesNoFolder()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var r = Backup(cancel: cts.Token);

        Assert.False(r.Ok);
        Assert.Empty(Directory.EnumerateDirectories(_target));
    }

    [Fact]
    public void ACancelPartWayRemovesTheHalfWrittenFolder()
    {
        using var cts = new CancellationTokenSource();
        var progress = new SyncProgress(p =>
        {
            if (p.Done >= 2)
            {
                cts.Cancel();
            }
        });

        var r = WholeLibraryBackup.Create(_library, _target, false, progress, null, cancel: cts.Token);

        Assert.False(r.Ok);
        Assert.Empty(Directory.EnumerateDirectories(_target));
    }

    [Fact]
    public void ACorruptedBackupFileFailsVerifyAndRestoreLeavesTheLibraryUntouched()
    {
        var made = Backup();
        var victim = Directory.EnumerateFiles(made.Folder!, "*.sav", SearchOption.AllDirectories).First();
        var bytes = File.ReadAllBytes(victim);
        bytes[0] ^= 0xFF;
        File.WriteAllBytes(victim, bytes);
        File.WriteAllBytes(Path.Combine(_library, Path.ChangeExtension(_gbaRom, ".sav").Replace('/', Path.DirectorySeparatorChar)), [0x11]);
        var before = Tree(_library);

        var check = WholeLibraryBackup.Verify(made.Folder!);
        var r = WholeLibraryBackup.Restore(made.Folder!, _library);

        Assert.False(check.Ok);
        Assert.False(r.Ok);
        Assert.Equal(before, Tree(_library));
    }

    [Fact]
    public void ABackupWithoutTheCompleteMarkerIsRefused()
    {
        var made = Backup();
        File.Delete(Path.Combine(made.Folder!, ".complete"));
        var before = Tree(_library);

        var check = WholeLibraryBackup.Verify(made.Folder!);
        var r = WholeLibraryBackup.Restore(made.Folder!, _library);

        Assert.False(check.Ok);
        Assert.False(r.Ok);
        Assert.Equal(before, Tree(_library));
        Assert.False(Assert.Single(WholeLibraryBackup.List(_target)).Complete);
    }

    [Fact]
    public void AManifestPathWithDotDotOrARootIsRefused()
    {
        var made = Backup();
        var manifestPath = Path.Combine(made.Folder!, WholeLibraryBackup.ManifestName);
        var text = File.ReadAllText(manifestPath);
        var first = WholeLibraryBackup.Verify(made.Folder!).Manifest!.Files[0].Path;
        var outside = Path.Combine(_work, "outside.txt");
        var before = Tree(_library);

        foreach (var evil in new[] { "../outside.txt", "..\\outside.txt", "sub/../../outside.txt", outside.Replace("\\", "\\\\") })
        {
            File.WriteAllText(manifestPath, text.Replace($"\"{first}\"", $"\"{evil}\""));
            var r = WholeLibraryBackup.Restore(made.Folder!, _library);
            Assert.False(r.Ok, evil);
            Assert.False(File.Exists(outside));
        }

        Assert.Equal(before, Tree(_library));
    }

    [Fact]
    public void ListShowsBackupsNewestFirstAndNothingForAMissingFolder()
    {
        Assert.Empty(WholeLibraryBackup.List(Path.Combine(_work, "nope")));
        var a = Backup();
        var b = Backup(roms: true);

        var list = WholeLibraryBackup.List(_target);

        Assert.Equal(2, list.Count);
        Assert.All(list, i => Assert.True(i.Complete));
        Assert.Equal(b.Folder, list[0].Folder);
        Assert.True(list[0].RomsIncluded);
        Assert.False(list[1].RomsIncluded);
        Assert.Equal(a.Folder, list[1].Folder);
        Assert.NotEqual(a.Folder, b.Folder); // same minute: the second gets a suffix, never overwrites
    }

    [Fact]
    public void ReportsProgressFromStartToEnd()
    {
        var seen = new List<BackupProgress>();

        var r = WholeLibraryBackup.Create(_library, _target, false, new SyncProgress(seen.Add));

        Assert.True(r.Ok, r.Message);
        Assert.NotEmpty(seen);
        Assert.Equal(seen[^1].Total, seen[^1].Done);
        Assert.True(seen.Zip(seen.Skip(1)).All(p => p.Second.Done >= p.First.Done));
    }

    [Fact]
    public void ManifestWithNullEntryOrNullPathIsRejectedWithoutThrowing()
    {
        var made = Backup();
        var manifestPath = Path.Combine(made.Folder!, WholeLibraryBackup.ManifestName);

        File.WriteAllText(manifestPath, "{\"Version\":1,\"Created\":\"2026-01-01T00:00:00Z\",\"AppVersion\":\"1.0\",\"LibraryName\":\"lib\",\"RomsIncluded\":false,\"Files\":[null]}");
        Assert.False(WholeLibraryBackup.Verify(made.Folder!).Ok);
        Assert.False(WholeLibraryBackup.Restore(made.Folder!, _library).Ok);

        File.WriteAllText(manifestPath, "{\"Version\":1,\"Created\":\"2026-01-01T00:00:00Z\",\"AppVersion\":\"1.0\",\"LibraryName\":\"lib\",\"RomsIncluded\":false,\"Files\":[{\"Path\":null,\"Size\":0,\"Sha256\":\"\"}]}");
        Assert.False(WholeLibraryBackup.Verify(made.Folder!).Ok);
        Assert.False(WholeLibraryBackup.Restore(made.Folder!, _library).Ok);
    }

    private sealed class SyncProgress(Action<BackupProgress> onReport) : IProgress<BackupProgress>
    {
        public void Report(BackupProgress value) => onReport(value);
    }
}
