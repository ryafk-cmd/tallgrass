using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V179-2 part 2a (plans/V179-1.md): removing a game takes only its library.json line; every file stays.</summary>
public class LibraryRemovalTests : IDisposable
{
    private readonly string _sourceDir = Directory.CreateTempSubdirectory("tallgrass-src-").FullName;
    private readonly string _libraryDir = Directory.CreateTempSubdirectory("tallgrass-lib-").FullName;

    public void Dispose()
    {
        Directory.Delete(_sourceDir, recursive: true);
        Directory.Delete(_libraryDir, recursive: true);
        GC.SuppressFinalize(this);
    }

    private string ManifestPath => Path.Combine(_libraryDir, "library.json");

    private string WriteGbRom(string fileName, string title)
    {
        var h = new byte[0x8000];
        Encoding.ASCII.GetBytes(title).CopyTo(h, 0x134);
        h[0x104] = 0xCE; h[0x105] = 0xED; h[0x106] = 0x66; h[0x107] = 0x66; // Nintendo logo start
        var path = Path.Combine(_sourceDir, fileName);
        File.WriteAllBytes(path, h);
        return path;
    }

    private LibraryEntry Import(string fileName, string title) =>
        new LibraryImporter(_libraryDir).Import(WriteGbRom(fileName, title), _ => false).Entry!;

    private IReadOnlyList<LibraryEntry> Manifest() => new LibraryImporter(_libraryDir).ReadManifest();

    private static LibraryEntry Entry(string title, string sha, bool hack = false, string? baseSha = null, string? previous = null) =>
        new(GameSystem.GameBoy, title, "", "USA", 1, $"gb/{title}.gb", sha, DateTimeOffset.UnixEpoch, $"{title}.gb", hack, baseSha, null, previous);

    private void WriteManifest(params LibraryEntry[] entries) => new LibraryImporter(_libraryDir).WriteManifest(entries);

    /// <summary>The game file and the files that hang off it: battery save, clock, a save state, history, a cover, a settings file.</summary>
    private List<string> WriteGameFiles(LibraryEntry entry)
    {
        var rom = Path.Combine(_libraryDir, entry.LibraryFileName);
        var files = new List<string>
        {
            rom,
            LibrarySavePaths.BatterySavePath(_libraryDir, entry),
            LibrarySavePaths.RtcStatePath(_libraryDir, entry),
            Path.Combine(LibrarySavePaths.SaveStateFolder(_libraryDir, entry), "1.state"),
            Path.Combine(_libraryDir, ".history", "history.json"),
            Path.Combine(_libraryDir, "Covers", entry.Sha256 + ".png"),
            Path.Combine(_libraryDir, "game-settings", entry.Sha256 + ".json"),
        };
        foreach (var file in files.Skip(1))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file, "data of " + Path.GetFileName(file));
        }

        return files;
    }

    private static string Hash(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));

    [Fact]
    public void RemoveTakesOnlyTheManifestLine()
    {
        var red = Import("red.gb", "POKEMON RED");
        var blue = Import("blue.gb", "POKEMON BLUE");

        var result = LibraryRemoval.Remove(_libraryDir, red);

        Assert.True(result.Ok, result.Message);
        Assert.Equal("red removed from the library. Its files are still on this PC.", result.Message);
        Assert.Equal([blue], Manifest());
        var receipt = Assert.Single(LibraryRemoval.ReadList(_libraryDir));
        Assert.Equal(new RemovedGame(red, 0), Assert.Single(receipt.Games));
    }

    [Fact]
    public void RomAndSavesStayOnDisk()
    {
        var red = Import("red.gb", "POKEMON RED");
        var files = WriteGameFiles(red);
        var before = files.ToDictionary(f => f, Hash);

        Assert.True(LibraryRemoval.Remove(_libraryDir, red).Ok);

        foreach (var (file, hash) in before)
        {
            Assert.True(File.Exists(file), $"{file} is gone");
            Assert.Equal(hash, Hash(file));
        }
    }

    [Fact]
    public void UndoPutsTheLineBackInPlace()
    {
        var red = Import("red.gb", "POKEMON RED");
        var blue = Import("blue.gb", "POKEMON BLUE");
        var yellow = Import("yellow.gb", "POKEMON YELLOW");
        var before = File.ReadAllBytes(ManifestPath);

        var removed = LibraryRemoval.Remove(_libraryDir, blue);
        var undone = LibraryRemoval.Undo(_libraryDir, removed.Receipt!);

        Assert.True(undone.Ok);
        Assert.Equal("blue is back in the library.", undone.Message);
        Assert.Equal([red, blue, yellow], Manifest());
        Assert.Equal(before, File.ReadAllBytes(ManifestPath));
        Assert.Empty(LibraryRemoval.ReadList(_libraryDir));
        Assert.Equal("blue is already in the library.", LibraryRemoval.Undo(_libraryDir, removed.Receipt!).Message);
    }

    [Fact]
    public void BackupIsWrittenBeforeTheManifest()
    {
        var red = Import("red.gb", "POKEMON RED");
        var before = File.ReadAllBytes(ManifestPath);
        var now = new DateTimeOffset(2026, 11, 1, 3, 0, 0, TimeSpan.Zero);
        var stamp = now.ToLocalTime().ToString("yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture);
        // A folder where the copy must go makes the copy fail.
        Directory.CreateDirectory(Path.Combine(_libraryDir, LibraryRemoval.FolderName, $"library-{stamp}.json"));

        var result = LibraryRemoval.Remove(_libraryDir, red, clock: () => now);

        Assert.False(result.Ok);
        Assert.StartsWith("Tallgrass could not copy the game list first, so nothing was removed.", result.Message);
        Assert.Equal(before, File.ReadAllBytes(ManifestPath));
        Assert.Empty(LibraryRemoval.ReadList(_libraryDir));

        var ok = LibraryRemoval.Remove(_libraryDir, red, clock: () => now.AddSeconds(1));
        Assert.True(ok.Ok);
        Assert.Equal(before, File.ReadAllBytes(ok.Receipt!.BackupPath));
    }

    [Fact]
    public void OnlyTheNewestTenManifestCopiesAreKept()
    {
        var red = Import("red.gb", "POKEMON RED");
        var start = new DateTimeOffset(2026, 11, 1, 3, 0, 0, TimeSpan.Zero);
        for (var i = 0; i < 12; i++)
        {
            var removed = LibraryRemoval.Remove(_libraryDir, red, clock: () => start.AddMinutes(i));
            LibraryRemoval.Undo(_libraryDir, removed.Receipt!);
        }

        var copies = Directory.GetFiles(Path.Combine(_libraryDir, LibraryRemoval.FolderName), "library-*.json");
        Assert.Equal(LibraryRemoval.KeepBackups, copies.Length);
    }

    [Fact]
    public void ADiskErrorWritingTheListsIsAResultNotAnException()
    {
        var red = Import("red.gb", "POKEMON RED");
        var before = File.ReadAllBytes(ManifestPath);
        // A folder where removed.json must go makes the record write fail (after the manifest copy).
        Directory.CreateDirectory(Path.Combine(_libraryDir, LibraryRemoval.FolderName, LibraryRemoval.ListFileName));

        var result = LibraryRemoval.Remove(_libraryDir, red);

        Assert.False(result.Ok);
        Assert.StartsWith("Tallgrass could not update the game list, so nothing was removed.", result.Message);
        Assert.Equal(before, File.ReadAllBytes(ManifestPath));
    }

    [Fact]
    public void AStaleCopyThatWillNotDeleteDoesNotFailTheRemoval()
    {
        var red = Import("red.gb", "POKEMON RED");
        var folder = Path.Combine(_libraryDir, LibraryRemoval.FolderName);
        Directory.CreateDirectory(folder);
        var stuck = Path.Combine(folder, "library-00000000-000000-000.json");
        File.WriteAllText(stuck, "[]");
        File.SetAttributes(stuck, FileAttributes.ReadOnly);
        for (var i = 1; i <= LibraryRemoval.KeepBackups; i++)
        {
            File.WriteAllText(Path.Combine(folder, $"library-2026010{i % 10}-000000-00{i}.json"), "[]");
        }

        try
        {
            var result = LibraryRemoval.Remove(_libraryDir, red, clock: () => new DateTimeOffset(2026, 11, 1, 3, 0, 0, TimeSpan.Zero));

            Assert.True(result.Ok);
            Assert.DoesNotContain(Manifest(), e => e.Sha256 == red.Sha256);
            Assert.True(File.Exists(result.Receipt!.BackupPath));
        }
        finally
        {
            File.SetAttributes(stuck, FileAttributes.Normal);
        }
    }

    [Fact]
    public void RunningGameIsRefused()
    {
        var red = Import("red.gb", "POKEMON RED");
        var before = File.ReadAllBytes(ManifestPath);

        var result = LibraryRemoval.Remove(_libraryDir, red, isRunning: e => e.Sha256 == red.Sha256);

        Assert.False(result.Ok);
        Assert.Equal("red is running. Close the game first, then remove it.", result.Message);
        Assert.Equal(before, File.ReadAllBytes(ManifestPath));
        Assert.False(Directory.Exists(Path.Combine(_libraryDir, LibraryRemoval.FolderName)));
    }

    [Fact]
    public void BaseOfAHackIsRefused()
    {
        var red = Entry("Red", "B0");
        var hack = Entry("Red Plus", "H1", hack: true, baseSha: "B0");
        WriteManifest(red, hack);

        var result = LibraryRemoval.Remove(_libraryDir, red);

        Assert.False(result.Ok);
        Assert.Equal("Red Plus is built on Red. Remove Red Plus first.", result.Message);
        Assert.Equal([red, hack], Manifest());
        Assert.True(LibraryRemoval.Remove(_libraryDir, hack).Ok);
        Assert.True(LibraryRemoval.Remove(_libraryDir, red).Ok);
        Assert.Empty(Manifest());
    }

    [Fact]
    public void HackChainGoesAndComesBackTogether()
    {
        var red = Entry("Red", "B0");
        var v1 = Entry("Red Plus 1", "H1", hack: true, baseSha: "B0");
        var blue = Entry("Blue", "B1");
        var v2 = Entry("Red Plus 2", "H2", hack: true, baseSha: "B0", previous: "H1");
        var v3 = Entry("Red Plus 3", "H3", hack: true, baseSha: "B0", previous: "H2");
        WriteManifest(red, v1, blue, v2, v3);

        var result = LibraryRemoval.Remove(_libraryDir, v3);

        Assert.True(result.Ok);
        Assert.EndsWith("Its 2 older versions went too.", result.Message);
        Assert.Equal([red, blue], Manifest());
        var undone = LibraryRemoval.Undo(_libraryDir, result.Receipt!);
        Assert.Equal("Red Plus 3 is back in the library.", undone.Message);
        Assert.Equal([red, v1, blue, v2, v3], Manifest());
    }

    [Fact]
    public void ReimportReusesTheRemovedFile()
    {
        var red = Import("red.gb", "POKEMON RED");
        var files = WriteGameFiles(red);
        LibraryRemoval.Remove(_libraryDir, red);

        var again = new LibraryImporter(_libraryDir).Import(Path.Combine(_sourceDir, "red.gb"), _ => false);

        Assert.Equal(ImportStatus.Imported, again.Status);
        Assert.Equal(red, again.Entry);
        Assert.Equal([red], Manifest());
        Assert.Single(Directory.GetFiles(Path.GetDirectoryName(files[0])!, "*.gb"));
        Assert.Equal(files[1], LibrarySavePaths.BatterySavePath(_libraryDir, again.Entry!));
        Assert.True(File.Exists(files[1]));
        Assert.Empty(LibraryRemoval.ReadList(_libraryDir));
    }

    [Fact]
    public void DamagedRemovedListIsQuarantined()
    {
        var red = Import("red.gb", "POKEMON RED");
        var list = Path.Combine(_libraryDir, LibraryRemoval.FolderName, LibraryRemoval.ListFileName);
        Directory.CreateDirectory(Path.GetDirectoryName(list)!);
        File.WriteAllText(list, "{ not json");

        Assert.Empty(LibraryRemoval.ReadList(_libraryDir));
        Assert.True(File.Exists(list + ".corrupt"));
        Assert.True(LibraryRemoval.Remove(_libraryDir, red).Ok);
        Assert.Single(LibraryRemoval.ReadList(_libraryDir));
    }

    [Fact]
    public void WholeBackupSkipsRemovedRoms()
    {
        var red = Import("red.gb", "POKEMON RED");
        var rom = red.LibraryFileName.Replace('\\', '/');
        LibraryRemoval.Remove(_libraryDir, red);

        Assert.DoesNotContain(rom, WholeLibraryBackup.Plan(_libraryDir, includeRoms: false), StringComparer.OrdinalIgnoreCase);
        Assert.Contains(rom, WholeLibraryBackup.Plan(_libraryDir, includeRoms: true), StringComparer.OrdinalIgnoreCase);
    }

    [Fact]
    public void PinsOfARemovedGameReturnAfterUndo()
    {
        var red = Import("red.gb", "POKEMON RED");
        var pins = new PinStore(_libraryDir);
        Assert.True(pins.Toggle(red));

        var removed = LibraryRemoval.Remove(_libraryDir, red);
        LibraryRemoval.Undo(_libraryDir, removed.Receipt!);

        Assert.True(new PinStore(_libraryDir).IsPinned(red));
    }

    [Fact]
    public void RemoveGameIsACoreGamePageFeature()
    {
        var feature = FeatureCatalogue.Find("remove-game");

        Assert.NotNull(feature);
        Assert.Equal(FeatureHome.GamePage, feature!.Home);
        Assert.Equal(FeatureKind.Core, feature.Kind);
    }
}
