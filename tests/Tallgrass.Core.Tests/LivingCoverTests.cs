using Tallgrass.Core;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V119-7: covers that follow the player's newest screenshot of each game.</summary>
public sealed class LivingCoverTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("tallgrass-living-").FullName;

    public void Dispose()
    {
        LivingCover.SetOn(_root, false);
        Directory.Delete(_root, true);
        GC.SuppressFinalize(this);
    }

    private static LibraryEntry Game(string title) =>
        new(GameSystem.GameBoy, title, "", "USA", 1, "g.gb", title.Replace(' ', '-'), DateTimeOffset.UnixEpoch, "g.gb");

    private string Shot(string title, DateTime when)
    {
        var folder = ScreenshotsFolder.Path(_root);
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, ScreenshotsFolder.FileName(title, when));
        File.WriteAllBytes(path, [1]);
        return path;
    }

    [Fact]
    public void OffByDefaultSoTheCaptureStaysTheCover()
    {
        var red = Game("Pokemon Red");
        Shot("Pokemon Red", new DateTime(2026, 10, 3, 9, 0, 0));

        Assert.False(LivingCover.IsOn(_root));
        Assert.Null(LivingCover.Showing(_root, red));
        Assert.Equal(TitlePictureCache.PathFor(_root, red), CustomCover.Chosen(_root, red));
        Assert.False(new AppPrefs().LivingCovers);
    }

    [Fact]
    public void WhenOnTheNewestScreenshotOfThatGameIsTheCoverAndOtherGamesAreUntouched()
    {
        var red = Game("Pokemon Red");
        var emerald = Game("Pokemon Emerald");
        Shot("Pokemon Red", new DateTime(2026, 10, 1, 9, 0, 0));
        var newest = Shot("Pokemon Red", new DateTime(2026, 10, 3, 9, 0, 0));
        LivingCover.SetOn(_root, true);

        Assert.Equal(newest, CustomCover.Chosen(_root, red));
        Assert.Equal(TitlePictureCache.PathFor(_root, emerald), CustomCover.Chosen(_root, emerald));
    }

    [Fact]
    public void ANewerScreenshotTakenLaterIsPickedUpWithoutARestart()
    {
        var red = Game("Pokemon Red");
        LivingCover.SetOn(_root, true);
        Shot("Pokemon Red", new DateTime(2026, 10, 1, 9, 0, 0));
        Assert.NotNull(LivingCover.Newest(_root, red));

        var later = Shot("Pokemon Red", new DateTime(2026, 10, 4, 9, 0, 0));
        // The folder's write time is what tells the cache to list again; make it differ even on a coarse clock.
        Directory.SetLastWriteTimeUtc(ScreenshotsFolder.Path(_root), DateTime.UtcNow.AddMinutes(5));

        Assert.Equal(later, LivingCover.Newest(_root, red));
    }

    [Fact]
    public void ACoverPickedByHandAlwaysWins()
    {
        var red = Game("Pokemon Red");
        Shot("Pokemon Red", new DateTime(2026, 10, 3, 9, 0, 0));
        LivingCover.SetOn(_root, true);
        var path = CustomCover.PathFor(_root, red);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, [1]);

        Assert.Null(LivingCover.Showing(_root, red));
        Assert.Equal(path, CustomCover.Chosen(_root, red));
    }

    [Fact]
    public void NoScreenshotsOrNoFolderFallsBackToTheCapture()
    {
        var red = Game("Pokemon Red");
        LivingCover.SetOn(_root, true);

        Assert.Null(LivingCover.Newest(_root, red));
        Assert.Equal(TitlePictureCache.PathFor(_root, red), CustomCover.Chosen(_root, red));
    }

    [Fact]
    public void ThePrefIsKeptByComfortableAndClearedByClassic()
    {
        var store = new AppPrefsStore(_root);
        store.Update(p => p with { LivingCovers = true });
        Assert.True(store.Read().LivingCovers);

        store.Choose(PlayStyle.Comfortable, "1.19.0");
        Assert.True(store.Read().LivingCovers);
        store.Choose(PlayStyle.Classic, "1.19.0");
        Assert.False(store.Read().LivingCovers);
    }

    [Fact]
    public void ItIsAComfortSwitchInDisplaySettings()
    {
        Assert.Equal(FeatureKind.Comfort, FeatureCatalogue.All.Single(f => f.Id == "living-covers").Kind);
        Assert.Contains(SettingsIndex.All, s => s.Id == "living-covers");
        Assert.Equal("display", SettingsIndex.SectionOf("living-covers").Id);
    }
}
