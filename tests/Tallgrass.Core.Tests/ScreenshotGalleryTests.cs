using Tallgrass.Core;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V119-6: grouping, entry matching and the guarded Recycle Bin delete of the screenshot gallery.</summary>
public class ScreenshotGalleryTests : IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory("tallgrass-gallery-").FullName;

    public void Dispose()
    {
        Directory.Delete(root, true);
        GC.SuppressFinalize(this);
    }

    private string Make(string title, DateTime when)
    {
        var folder = ScreenshotsFolder.Path(root);
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, ScreenshotsFolder.FileName(title, when));
        File.WriteAllBytes(path, [1]);
        return path;
    }

    [Fact]
    public void MissingFolderIsEmpty() => Assert.Empty(ScreenshotGallery.Load(root));

    [Fact]
    public void GroupsByGameNewestFirstAndTheGroupWithTheNewestPictureFirst()
    {
        Make("Pokemon Red", new DateTime(2026, 10, 1, 9, 0, 0));
        var redNew = Make("Pokemon Red", new DateTime(2026, 10, 3, 9, 0, 0));
        var emerald = Make("Pokemon Emerald", new DateTime(2026, 10, 5, 9, 0, 0));
        Make("Pokemon Red", new DateTime(2026, 10, 2, 9, 0, 0));

        var groups = ScreenshotGallery.Load(root);

        Assert.Equal(["Pokemon Emerald", "Pokemon Red"], groups.Select(g => g.Game));
        Assert.Equal(emerald, groups[0].Pictures[0].Path);
        Assert.Equal(3, groups[1].Pictures.Count);
        Assert.Equal(redNew, groups[1].Pictures[0].Path);
        Assert.True(groups[1].Pictures[0].When > groups[1].Pictures[1].When);
        Assert.Equal("4 pictures · 2 games", ScreenshotGallery.Summary(groups));
        Assert.Equal("1 picture", ScreenshotGallery.Count(1, "picture"));
    }

    [Fact]
    public void AFileWithoutAStampKeepsItsNameAndUsesTheWriteTime()
    {
        var folder = ScreenshotsFolder.Path(root);
        Directory.CreateDirectory(folder);
        File.WriteAllBytes(Path.Combine(folder, "holiday.png"), [1]);
        File.WriteAllText(Path.Combine(folder, "notes.txt"), "x");

        var group = Assert.Single(ScreenshotGallery.Load(root));

        Assert.Equal("holiday", group.Game);
        Assert.Single(group.Pictures);
    }

    [Fact]
    public void EntriesAreFoundByTheCleanedTitle()
    {
        LibraryEntry Entry(string title) => new(GameSystem.GameBoyAdvance, title, "BPRE", "USA", 3, title + ".gba", "x", DateTimeOffset.UnixEpoch, title + ".gba");
        var red = Entry("Pokémon: Red!");
        var other = Entry("Pokemon Blue");

        // the file name keeps letters, digits, space and dash only (é is a letter), so "Pokémon: Red!" is "Pokémon Red"
        Assert.Equal([red], ScreenshotGallery.EntriesFor("Pokémon Red", [red, other]));
        Assert.Empty(ScreenshotGallery.EntriesFor("Pokemon Gold", [red, other]));
    }

    [Fact]
    public void DeleteGoesThroughTheBinAndOnlyForAPictureInTheScreenshotsFolder()
    {
        var picture = Make("Pokemon Red", new DateTime(2026, 10, 1, 9, 0, 0));
        var outside = Path.Combine(root, "other.png");
        File.WriteAllBytes(outside, [1]);
        var binned = new List<string>();

        Assert.False(ScreenshotGallery.Delete(root, outside, p => { binned.Add(p); return true; }));
        Assert.False(ScreenshotGallery.Delete(root, Path.Combine(ScreenshotsFolder.Path(root), "missing.png"), p => { binned.Add(p); return true; }));
        Assert.Empty(binned);

        Assert.False(ScreenshotGallery.Delete(root, picture, _ => false));
        Assert.True(File.Exists(picture));

        Assert.False(ScreenshotGallery.Delete(root, picture, _ => throw new IOException("bin busy")));
        Assert.True(File.Exists(picture));

        Assert.True(ScreenshotGallery.Delete(root, picture, p => { binned.Add(p); File.Delete(p); return true; }));
        Assert.Equal([Path.GetFullPath(picture)], binned);
    }
}
