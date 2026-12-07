using Xunit;

namespace Tallgrass.Core.Tests;

public class NdsSaveSyncTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("tallgrass-nds-sync-").FullName;
    private readonly string _libraryRoot;
    private readonly string _saveDirectory;
    private readonly LibraryEntry _entry;
    private const string RomPath = "Pokemon Diamond.nds";

    public NdsSaveSyncTests()
    {
        _libraryRoot = Path.Combine(_root, "library");
        _saveDirectory = Path.Combine(_root, "scratch");
        Directory.CreateDirectory(_libraryRoot);
        Directory.CreateDirectory(_saveDirectory);
        _entry = new LibraryEntry(
            GameSystem.NintendoDS,
            "Pokémon Diamond Version",
            "ADAE",
            "USA",
            4,
            Path.Combine("NintendoDS", "Pokemon Diamond.nds"),
            "deadbeef",
            DateTimeOffset.UtcNow,
            "Pokemon Diamond.nds");
    }

    public void Dispose()
    {
        Directory.Delete(_root, recursive: true);
        GC.SuppressFinalize(this);
    }

    [Fact]
    public void SyncBeforeSessionReturnsFalseWhenTheLibraryHasNoSaveYet()
    {
        Assert.False(NdsSaveSync.SyncBeforeSession(_libraryRoot, _entry, _saveDirectory, RomPath));
        Assert.False(File.Exists(NdsSavePaths.ExpectedPath(_saveDirectory, RomPath)));
    }

    [Fact]
    public void SyncBeforeSessionCopiesTheLibrarySaveToWhereMelonDsWillLookForIt()
    {
        var librarySave = LibrarySavePaths.BatterySavePath(_libraryRoot, _entry);
        Directory.CreateDirectory(Path.GetDirectoryName(librarySave)!);
        File.WriteAllBytes(librarySave, [1, 2, 3]);

        Assert.True(NdsSaveSync.SyncBeforeSession(_libraryRoot, _entry, _saveDirectory, RomPath));

        var expected = NdsSavePaths.ExpectedPath(_saveDirectory, RomPath);
        Assert.Equal(new byte[] { 1, 2, 3 }, File.ReadAllBytes(expected));
    }

    [Fact]
    public void SyncAfterSessionReturnsFalseWhenMelonDsWroteNoSaveFile()
    {
        Assert.False(NdsSaveSync.SyncAfterSession(_saveDirectory, RomPath, _libraryRoot, _entry));
        Assert.False(File.Exists(LibrarySavePaths.BatterySavePath(_libraryRoot, _entry)));
    }

    [Fact]
    public void SyncAfterSessionCopiesMelonDsOwnSaveFileIntoTheLibrary()
    {
        var melonDsSave = NdsSavePaths.ExpectedPath(_saveDirectory, RomPath);
        File.WriteAllBytes(melonDsSave, [4, 5, 6]);

        Assert.True(NdsSaveSync.SyncAfterSession(_saveDirectory, RomPath, _libraryRoot, _entry));

        var librarySave = LibrarySavePaths.BatterySavePath(_libraryRoot, _entry);
        Assert.Equal(new byte[] { 4, 5, 6 }, File.ReadAllBytes(librarySave));
    }

    [Fact]
    public void SyncAfterSessionOverwritesAnOlderLibrarySaveWithTheNewerOne()
    {
        var librarySave = LibrarySavePaths.BatterySavePath(_libraryRoot, _entry);
        Directory.CreateDirectory(Path.GetDirectoryName(librarySave)!);
        File.WriteAllBytes(librarySave, [0, 0, 0]);
        var melonDsSave = NdsSavePaths.ExpectedPath(_saveDirectory, RomPath);
        File.WriteAllBytes(melonDsSave, [9, 9]);

        Assert.True(NdsSaveSync.SyncAfterSession(_saveDirectory, RomPath, _libraryRoot, _entry));

        Assert.Equal(new byte[] { 9, 9 }, File.ReadAllBytes(librarySave));
    }

    [Fact]
    public void RoundTripsThroughBothDirections()
    {
        var librarySave = LibrarySavePaths.BatterySavePath(_libraryRoot, _entry);
        Directory.CreateDirectory(Path.GetDirectoryName(librarySave)!);
        File.WriteAllBytes(librarySave, [7, 7, 7]);

        NdsSaveSync.SyncBeforeSession(_libraryRoot, _entry, _saveDirectory, RomPath);
        // melonDS "plays" and modifies its own save file in place.
        var melonDsSave = NdsSavePaths.ExpectedPath(_saveDirectory, RomPath);
        File.WriteAllBytes(melonDsSave, [8, 8, 8, 8]);
        NdsSaveSync.SyncAfterSession(_saveDirectory, RomPath, _libraryRoot, _entry);

        Assert.Equal(new byte[] { 8, 8, 8, 8 }, File.ReadAllBytes(librarySave));
    }

    [Fact]
    public void NeitherDirectionLeavesATempFileBehind()
    {
        var librarySave = LibrarySavePaths.BatterySavePath(_libraryRoot, _entry);
        Directory.CreateDirectory(Path.GetDirectoryName(librarySave)!);
        File.WriteAllBytes(librarySave, [1]);
        NdsSaveSync.SyncBeforeSession(_libraryRoot, _entry, _saveDirectory, RomPath);

        var melonDsSave = NdsSavePaths.ExpectedPath(_saveDirectory, RomPath);
        Assert.False(File.Exists(melonDsSave + ".tmp"));
        Assert.False(File.Exists(librarySave + ".tmp"));
    }

    // Task D1-4: path-only overloads for a caller (Tallgrass.Player's PlaySession) that has just a ROM path,
    // not a library root/LibraryEntry pair — mirrors LibrarySavePaths.BatterySavePath(romPath)'s own overload.

    [Fact]
    public void PathOnlySyncBeforeSessionReturnsFalseWhenTheLibraryHasNoSaveYet()
    {
        var romPath = Path.Combine(_libraryRoot, RomPath);
        Assert.False(NdsSaveSync.SyncBeforeSession(_saveDirectory, romPath));
        Assert.False(File.Exists(NdsSavePaths.ExpectedPath(_saveDirectory, romPath)));
    }

    [Fact]
    public void ClearScratchSaveRemovesAStaleCopyAndIsHarmlessWhenThereIsNone()
    {
        var romPath = Path.Combine(_libraryRoot, RomPath);
        var stale = NdsSavePaths.ExpectedPath(_saveDirectory, romPath);
        File.WriteAllBytes(stale, [1, 2, 3]);

        NdsSaveSync.ClearScratchSave(_saveDirectory, romPath);
        Assert.False(File.Exists(stale));
        NdsSaveSync.ClearScratchSave(_saveDirectory, romPath);

        // With the library save gone too, nothing is left to resurrect.
        Assert.False(NdsSaveSync.SyncBeforeSession(_saveDirectory, romPath));
        Assert.False(NdsSaveSync.SyncAfterSession(_saveDirectory, romPath));
        Assert.False(File.Exists(LibrarySavePaths.BatterySavePath(romPath)));
    }

    [Fact]
    public void PathOnlySyncRoundTripsThroughBothDirections()
    {
        var romPath = Path.Combine(_libraryRoot, RomPath);
        var librarySave = LibrarySavePaths.BatterySavePath(romPath);
        File.WriteAllBytes(librarySave, [7, 7, 7]);

        Assert.True(NdsSaveSync.SyncBeforeSession(_saveDirectory, romPath));
        var melonDsSave = NdsSavePaths.ExpectedPath(_saveDirectory, romPath);
        Assert.Equal(new byte[] { 7, 7, 7 }, File.ReadAllBytes(melonDsSave));

        // melonDS "plays" and modifies its own save file in place.
        File.WriteAllBytes(melonDsSave, [8, 8, 8, 8]);
        Assert.True(NdsSaveSync.SyncAfterSession(_saveDirectory, romPath));
        Assert.Equal(new byte[] { 8, 8, 8, 8 }, File.ReadAllBytes(librarySave));
    }
}
