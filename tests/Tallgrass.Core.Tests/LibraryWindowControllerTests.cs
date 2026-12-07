using Xunit;

namespace Tallgrass.Core.Tests;

public class LibraryWindowControllerTests
{
    private static LibraryEntry Entry(string title) =>
        new(GameSystem.GameBoy, title, "", "USA", 1, $"GameBoy/{title}.gb", "hash", DateTimeOffset.UtcNow, title + ".gb");

    [Fact]
    public void ActivateWithNoSelectionIsANoOp()
    {
        var launched = new List<LibraryEntry>();
        var controller = new LibraryWindowController(LibraryShelves.Group([Entry("Pokémon Red Version")]), launched.Add);

        var didLaunch = controller.Activate();

        Assert.False(didLaunch);
        Assert.Empty(launched);
    }

    [Fact]
    public void ActivateLaunchesTheSelectedGameExactlyOnce()
    {
        var launched = new List<LibraryEntry>();
        var red = Entry("Pokémon Red Version");
        var controller = new LibraryWindowController(LibraryShelves.Group([red]), launched.Add);

        controller.Select(red);
        var didLaunch = controller.Activate();

        Assert.True(didLaunch);
        Assert.Single(launched);
        Assert.Same(red, launched[0]);
    }

    [Fact]
    public void ActivatingTwiceLaunchesTwice()
    {
        // Double-click / Enter is repeatable: each activation is its own launch, not deduplicated.
        var launched = new List<LibraryEntry>();
        var red = Entry("Pokémon Red Version");
        var controller = new LibraryWindowController(LibraryShelves.Group([red]), launched.Add);
        controller.Select(red);

        controller.Activate();
        controller.Activate();

        Assert.Equal(2, launched.Count);
    }

    [Fact]
    public void SelectingNullClearsTheSelection()
    {
        var launched = new List<LibraryEntry>();
        var red = Entry("Pokémon Red Version");
        var controller = new LibraryWindowController(LibraryShelves.Group([red]), launched.Add);
        controller.Select(red);

        controller.Select(null);
        var didLaunch = controller.Activate();

        Assert.False(didLaunch);
        Assert.Empty(launched);
    }

    [Fact]
    public void LoadReadsAnEmptyLibraryAsNoShelves()
    {
        var dir = Directory.CreateTempSubdirectory("tallgrass-libwin-").FullName;
        try
        {
            var controller = LibraryWindowController.Load(dir, _ => { });
            Assert.Empty(controller.Shelves);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void LoadGroupsAFreshlyImportedLibraryIntoShelves()
    {
        // The clean-install path task 1.8 cares about: import -> shelf.
        var sourceDir = Directory.CreateTempSubdirectory("tallgrass-libwin-src-").FullName;
        var libraryDir = Directory.CreateTempSubdirectory("tallgrass-libwin-lib-").FullName;
        try
        {
            var rom = Path.Combine(sourceDir, "red.gb");
            var header = new byte[0x8000];
            System.Text.Encoding.ASCII.GetBytes("POKEMON RED").CopyTo(header, 0x134);
            header[0x104] = 0xCE; header[0x105] = 0xED; header[0x106] = 0x66; header[0x107] = 0x66;
            File.WriteAllBytes(rom, header);
            new LibraryImporter(libraryDir).Import(rom, _ => false);

            var controller = LibraryWindowController.Load(libraryDir, _ => { });

            var shelf = Assert.Single(controller.Shelves);
            Assert.Equal(GameSystem.GameBoy, shelf.System);
            // Synthetic header, not a real dump's exact bytes, so it's titled as a hack (task V1-15) - see KnownDumpsTests
            // for the "known dump" naming path with the real hashes.
            Assert.Equal("red", Assert.Single(shelf.Games).Title);
        }
        finally
        {
            Directory.Delete(sourceDir, recursive: true);
            Directory.Delete(libraryDir, recursive: true);
        }
    }
}
