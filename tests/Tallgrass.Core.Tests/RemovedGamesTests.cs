using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V182-3 part 3a (plans/V182-1.md part 2): the Removed games list, newest first, and Restore through Undo.</summary>
public sealed class RemovedGamesTests : IDisposable
{
    private static readonly TimeSpan Aedt = TimeSpan.FromHours(11);
    private static readonly DateTimeOffset Now = new(2026, 11, 1, 12, 0, 0, Aedt);
    private readonly string _libraryDir = Directory.CreateTempSubdirectory("tallgrass-removed-").FullName;

    public void Dispose()
    {
        Directory.Delete(_libraryDir, recursive: true);
        GC.SuppressFinalize(this);
    }

    private LibraryEntry Game(string title, string sha, bool hack = false, string? baseSha = null, string? previous = null, bool file = true)
    {
        var entry = new LibraryEntry(GameSystem.GameBoy, title, "", "USA", 1, $"GameBoy/{title}.gb", sha, DateTimeOffset.UnixEpoch, $"{title}.gb", hack, baseSha, null, previous);
        if (file)
        {
            var rom = Path.Combine(_libraryDir, entry.LibraryFileName);
            Directory.CreateDirectory(Path.GetDirectoryName(rom)!);
            File.WriteAllText(rom, title);
        }

        return entry;
    }

    private void WriteManifest(params LibraryEntry[] entries) => new LibraryImporter(_libraryDir).WriteManifest(entries);

    private RemovalReceipt Remove(LibraryEntry entry, DateTimeOffset at) => LibraryRemoval.Remove(_libraryDir, entry, clock: () => at).Receipt!;

    [Fact]
    public void NothingRemovedMeansNoRows() => Assert.Empty(RemovedGames.Rows(_libraryDir, Now));

    [Fact]
    public void NewestRemovalComesFirstWithItsTimeAndConsole()
    {
        var red = Game("Red", "A1");
        var blue = Game("Blue", "B2");
        WriteManifest(red, blue);
        Remove(red, Now.AddHours(-3));
        Remove(blue, new DateTimeOffset(2026, 10, 31, 23, 52, 0, TimeSpan.Zero));

        var rows = RemovedGames.Rows(_libraryDir, Now);

        Assert.Equal([blue, red], rows.Select(r => r.Main));
        Assert.Equal("Removed 1 Nov, 10:52", rows[0].WhenLine);
        Assert.Equal("Removed 1 Nov, 09:00", rows[1].WhenLine);
        Assert.Equal("Game Boy", rows[0].ConsoleLabel);
        Assert.All(rows, r => Assert.True(r.CanRestore));
        Assert.All(rows, r => Assert.Null(r.Why));
    }

    [Fact]
    public void AHackChainIsOneRowThatCountsItsOlderVersions()
    {
        var red = Game("Red", "B0");
        var v1 = Game("Red Plus 1", "H1", hack: true, baseSha: "B0");
        var v2 = Game("Red Plus 2", "H2", hack: true, baseSha: "B0", previous: "H1");
        var v3 = Game("Red Plus 3", "H3", hack: true, baseSha: "B0", previous: "H2");
        WriteManifest(red, v1, v2, v3);
        Remove(v3, Now);

        var row = Assert.Single(RemovedGames.Rows(_libraryDir, Now));

        Assert.Equal(v3, row.Main);
        Assert.Equal(2, row.OlderVersions);
        Assert.Equal("+2 older versions", RemovedGames.OlderLine(row.OlderVersions));
        Assert.Equal("+1 older version", RemovedGames.OlderLine(1));
        Assert.Equal("", RemovedGames.OlderLine(0));
    }

    [Fact]
    public void AGoneGameFileCannotBeRestoredAndSaysWhy()
    {
        var red = Game("Red", "A1");
        WriteManifest(red);
        Remove(red, Now);
        File.Delete(Path.Combine(_libraryDir, red.LibraryFileName));

        var row = Assert.Single(RemovedGames.Rows(_libraryDir, Now));

        Assert.False(row.CanRestore);
        Assert.Equal($"{Path.GetFileName(red.LibraryFileName)} is missing from the library folder. Add the game again to bring it back.", row.Why);
    }

    [Fact]
    public void ARemovalListedAgainIsHidden()
    {
        var red = Game("Red", "A1");
        WriteManifest(red);
        Remove(red, Now);
        WriteManifest(red); // listed again by hand, the record still there

        Assert.Single(LibraryRemoval.ReadList(_libraryDir));
        Assert.Empty(RemovedGames.Rows(_libraryDir, Now));
    }

    [Fact]
    public void ARemovedGameAddedAgainThroughTheImporterLeavesNoRow()
    {
        var header = new byte[0x8000];
        System.Text.Encoding.ASCII.GetBytes("POKEMON RED").CopyTo(header, 0x134);
        header[0x104] = 0xCE; header[0x105] = 0xED; header[0x106] = 0x66; header[0x107] = 0x66; // Nintendo logo start
        var source = Path.Combine(_libraryDir, "red-source.gb");
        File.WriteAllBytes(source, header);
        var importer = new LibraryImporter(_libraryDir);
        var red = importer.Import(source, _ => false).Entry!;
        LibraryRemoval.Remove(_libraryDir, red, clock: () => Now);
        Assert.Single(RemovedGames.Rows(_libraryDir, Now));

        var again = importer.Import(source, _ => false);

        Assert.Equal(red.Sha256, again.Entry!.Sha256);
        Assert.Contains(importer.ReadManifest(), e => e.Sha256 == red.Sha256);
        Assert.Empty(RemovedGames.Rows(_libraryDir, Now));
    }

    [Fact]
    public void ADamagedListReadsAsNoRows()
    {
        var list = Path.Combine(_libraryDir, LibraryRemoval.FolderName, LibraryRemoval.ListFileName);
        Directory.CreateDirectory(Path.GetDirectoryName(list)!);
        File.WriteAllText(list, "{ not json");

        Assert.Empty(RemovedGames.Rows(_libraryDir, Now));
    }

    [Fact]
    public void RestorePutsTheGameBackInPlaceAndTheRowGoes()
    {
        var red = Game("Red", "A1");
        var blue = Game("Blue", "B2");
        var gold = Game("Gold", "C3");
        WriteManifest(red, blue, gold);
        Remove(blue, Now);
        var row = Assert.Single(RemovedGames.Rows(_libraryDir, Now));

        var result = LibraryRemoval.Undo(_libraryDir, row.Receipt);

        Assert.Equal("Blue is back in the library.", result.Message);
        Assert.Equal([red, blue, gold], new LibraryImporter(_libraryDir).ReadManifest());
        Assert.Empty(RemovedGames.Rows(_libraryDir, Now));
    }

    [Fact]
    public void RemovedGamesIsACorePlayFeature()
    {
        var feature = FeatureCatalogue.Find("removed-games");

        Assert.NotNull(feature);
        Assert.Equal(FeatureHome.Home, feature!.Home);
        Assert.Equal(FeatureKind.Core, feature.Kind);
    }
}
