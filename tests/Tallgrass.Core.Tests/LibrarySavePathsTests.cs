using Xunit;

namespace Tallgrass.Core.Tests;

public class LibrarySavePathsTests
{
    private static LibraryEntry MakeEntry(string libraryFileName) => new(
        GameSystem.GameBoy,
        "Pokemon Red Version",
        "POKEMON RED",
        "USA",
        1,
        libraryFileName,
        "deadbeef",
        DateTimeOffset.UtcNow,
        "Pokemon Red.zip");

    [Fact]
    public void BatterySavePathReplacesTheExtensionNextToTheRomFile()
    {
        var entry = MakeEntry(Path.Combine("GameBoy", "Pokemon Red.zip"));

        var savePath = LibrarySavePaths.BatterySavePath(Path.Combine("C:", "Library"), entry);

        Assert.Equal(Path.Combine("C:", "Library", "GameBoy", "Pokemon Red.sav"), savePath);
    }

    [Fact]
    public void RtcStatePathReplacesTheExtensionNextToTheRomFile()
    {
        var entry = MakeEntry(Path.Combine("GameBoyColor", "Pokemon Gold.zip"));

        var rtcPath = LibrarySavePaths.RtcStatePath(Path.Combine("C:", "Library"), entry);

        Assert.Equal(Path.Combine("C:", "Library", "GameBoyColor", "Pokemon Gold.rtc"), rtcPath);
    }

    [Fact]
    public void SaveStateFolderSitsNextToTheRomFileWithAStatesSuffix()
    {
        var entry = MakeEntry(Path.Combine("GameBoy", "Pokemon Red.zip"));

        var folder = LibrarySavePaths.SaveStateFolder(Path.Combine("C:", "Library"), entry);

        Assert.Equal(Path.Combine("C:", "Library", "GameBoy", "Pokemon Red.states"), folder);
    }

    [Fact]
    public void HistoryFolderSitsNextToTheRomFileWithAHistorySuffix()
    {
        var entry = MakeEntry(Path.Combine("GameBoy", "Pokemon Red.zip"));

        var folder = LibrarySavePaths.HistoryFolder(Path.Combine("C:", "Library"), entry);

        Assert.Equal(Path.Combine("C:", "Library", "GameBoy", "Pokemon Red.history"), folder);
    }

    [Fact]
    public void RomPathOnlyOverloadsMatchTheLibraryRootPlusEntryOverloads()
    {
        var entry = MakeEntry(Path.Combine("GameBoy", "Pokemon Red.zip"));
        var libraryRoot = Path.Combine("C:", "Library");
        var romPath = Path.Combine(libraryRoot, entry.LibraryFileName);

        Assert.Equal(LibrarySavePaths.BatterySavePath(libraryRoot, entry), LibrarySavePaths.BatterySavePath(romPath));
        Assert.Equal(LibrarySavePaths.RtcStatePath(libraryRoot, entry), LibrarySavePaths.RtcStatePath(romPath));
        Assert.Equal(LibrarySavePaths.SaveStateFolder(libraryRoot, entry), LibrarySavePaths.SaveStateFolder(romPath));
        Assert.Equal(LibrarySavePaths.HistoryFolder(libraryRoot, entry), LibrarySavePaths.HistoryFolder(romPath));
    }

    [Theory]
    [InlineData(GameSystem.GameBoy, true, true)]
    [InlineData(GameSystem.GameBoyColor, true, true)]
    [InlineData(GameSystem.GameBoy, false, false)]
    [InlineData(GameSystem.GameBoyAdvance, true, false)]
    public void StatesFolderForUsesTheGambatteFolderOnlyForPrinterGameBoyGames(GameSystem system, bool printerOn, bool gambatte)
    {
        var romPath = Path.Combine("C:", "Library", "Game.zip");

        var folder = LibrarySavePaths.StatesFolderFor(romPath, system, printerOn);

        Assert.Equal(LibrarySavePaths.SaveStateFolder(romPath) + (gambatte ? "-gambatte" : ""), folder);
    }

    [Fact]
    public void ResumeFrameReadsTheGambatteFolderWhenThePrinterIsOn()
    {
        var dir = Directory.CreateTempSubdirectory("tg-l3-").FullName;
        try
        {
            var romPath = Path.Combine(dir, "Red.zip");
            var gambatte = LibrarySavePaths.StatesFolderFor(romPath, GameSystem.GameBoy, true);
            Directory.CreateDirectory(gambatte);
            File.WriteAllBytes(SaveStateManager.ThumbnailPath(gambatte, SaveStateManager.AutoSlot), [1, 2, 3]);

            Assert.Equal(new byte[] { 1, 2, 3 }, JourneyCard.ResumeFrame(romPath, GameSystem.GameBoy, true));
            Assert.Null(JourneyCard.ResumeFrame(romPath, GameSystem.GameBoy, false));
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }
}
