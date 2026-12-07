using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using Tallgrass.Core;
using Xunit;
using static Tallgrass.App.Tests.MainWindowSupport;

namespace Tallgrass.App.Tests;

/// <summary>Task V115-8 (d): the game page's Change cover / Reset cover row.</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed partial class MainWindowCoverTests : HeadlessTestBase
{
    private static IEnumerable<string> CoverRowButtons(MainWindow window) =>
        window.GameDetailBlocks.OfType<Border>().Select(b => b.Child).OfType<StackPanel>().Where(p => p.Name == "CoverPanel").SelectMany(p => p.Children.OfType<Panel>()).SelectMany(p => p.Children.OfType<Button>()).Select(b => b.Content?.ToString() ?? "");

    [Fact]
    public async Task ChangeCoverStoresThePickedPictureAndResetBringsTheCaptureBack()
    {
        await Session.Dispatch(() =>
        {
            var libraryDir = NewLibraryWithOneRedGame();
            var entry = new LibraryImporter(libraryDir).ReadManifest().Single();
            var window = new MainWindow(libraryDir, _ => { });
            window.Show();
            window.SelectCard(0);
            Assert.Contains("Change cover", CoverRowButtons(window));
            Assert.DoesNotContain("Reset cover", CoverRowButtons(window));

            var pick = Path.Combine(libraryDir, "pick.png");
            File.WriteAllBytes(pick, PngWriter.Write(new byte[64 * 96 * 3], 64, 96));
            Assert.True(window.SetCover(entry, pick));
            Assert.Contains("Reset cover", CoverRowButtons(window)); // V115 review M1: the page rebuilds after a pick
            Assert.True(CustomCover.Exists(libraryDir, entry));

            // V115 review S1: an oversize picture is shrunk instead of refused.
            var big = Path.Combine(libraryDir, "big.png");
            File.WriteAllBytes(big, PngWriter.Write(new byte[2560 * 1000 * 3], 2560, 1000));
            Assert.True(window.SetCover(entry, big));
            using (var stored = new Avalonia.Media.Imaging.Bitmap(CustomCover.PathFor(libraryDir, entry)))
            {
                Assert.Equal(1280, stored.PixelSize.Width);
            }
            Assert.Equal(CustomCover.PathFor(libraryDir, entry), CustomCover.Chosen(libraryDir, entry));

            File.WriteAllText(Path.Combine(libraryDir, "notes.png"), "not a picture");
            Assert.False(window.SetCover(entry, Path.Combine(libraryDir, "notes.png")));
            Assert.True(CustomCover.Exists(libraryDir, entry), "a bad pick leaves the old cover");

            window.SelectCard(0);
            window.ResetCover(entry);
            Assert.False(CustomCover.Exists(libraryDir, entry));
            Assert.Equal(TitlePictureCache.PathFor(libraryDir, entry), CustomCover.Chosen(libraryDir, entry));
            window.Close();
        }, CancellationToken.None);
    }

    [Fact]
    public async Task NarrowGameHeroKeepsTheTitleArtClearOfTheTitle()
    {
        await Session.Dispatch(() =>
        {
            // V149-6: at 1100 the full-height title art ran under "Pokemon Emerald Version"; the art now shrinks to the room right of
            // the title column, so no text is printed over the game's own logo.
            var libraryDir = NewLibraryWithOneRedGame();
            var entry = new LibraryImporter(libraryDir).ReadManifest().Single();
            Directory.CreateDirectory(Path.GetDirectoryName(TitlePictureCache.PathFor(libraryDir, entry))!);
            File.WriteAllBytes(TitlePictureCache.PathFor(libraryDir, entry), PngWriter.Write(MainWindowSupport.Stripes(240 * 160 * 3), 240, 160));
            var window = new MainWindow(libraryDir, _ => { });
            window.Width = 880;
            window.Height = 800;
            window.Show();
            window.SelectCard(0);
            HeroArtTests.Settle(window);

            var hero = window.GameDetails.Children.OfType<Border>().Single(b => b.Name == "GameHero");
            var art = Assert.Single(hero.GetVisualDescendants().OfType<Image>(), i => i.Classes.Contains("heroart"));
            var title = hero.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Text == entry.Title);
            var artLeft = art.TranslatePoint(new Avalonia.Point(0, 0), hero)!.Value.X;
            var titleRight = title.TranslatePoint(new Avalonia.Point(title.Bounds.Width, 0), hero)!.Value.X;
            Assert.True(art.Bounds.Width > 0, "the art still shows");
            Assert.True(artLeft >= titleRight + 24, $"art left {artLeft} vs title right {titleRight}");
            var box = Assert.IsType<Border>(art.Parent);
            // V200-19 LF D1 (look rule 1): the art is flush right (45 % of the width at most) and centred top to bottom, capped or not.
            var slot = Assert.IsType<CaptureSlot>(box.Parent);
            var at = box.TranslatePoint(default, slot)!.Value;
            Assert.True(Math.Abs(at.Y - (slot.Bounds.Height - at.Y - box.Bounds.Height)) <= 1 && Math.Abs(slot.Bounds.Width - at.X - box.Bounds.Width) <= 1,
                $"margins: top {at.Y}, art {box.Bounds}, slot {slot.Bounds}");
            window.Close();
        }, CancellationToken.None);
    }

    [Fact]
    public async Task GameHeroArtCapClearsAStatusLineShownLater()
    {
        await Session.Dispatch(() =>
        {
            // V150-1 (1.49 review minor 3): the cap measured only the chips, title and buttons, so a long status line shown after an
            // action could run under the title art. It now counts the status and facts lines and re-checks when the status appears.
            var libraryDir = NewLibraryWithOneRedGame();
            var entry = new LibraryImporter(libraryDir).ReadManifest().Single();
            Directory.CreateDirectory(Path.GetDirectoryName(TitlePictureCache.PathFor(libraryDir, entry))!);
            File.WriteAllBytes(TitlePictureCache.PathFor(libraryDir, entry), PngWriter.Write(MainWindowSupport.Stripes(240 * 160 * 3), 240, 160));
            var window = new MainWindow(libraryDir, _ => { });
            window.Width = 1400;
            window.Height = 800;
            window.Show();
            window.SelectCard(0);
            void Settle() => HeroArtTests.Settle(window);

            Settle();
            var hero = window.GameDetails.Children.OfType<Border>().Single(b => b.Name == "GameHero");
            var art = Assert.Single(hero.GetVisualDescendants().OfType<Image>(), i => i.Classes.Contains("heroart"));
            var widthBefore = art.Bounds.Width;
            var status = hero.GetVisualDescendants().OfType<TextBlock>()
                .First(t => !t.IsVisible && t.Classes.Contains("small") && t.TextWrapping == Avalonia.Media.TextWrapping.Wrap);
            status.Text = "Saved to slot 3 just now. The game kept running in the background while the library was open, so this "
                + "save holds the newest progress from the last session.";
            status.IsVisible = true;
            Settle();

            var statusTopRight = status.TranslatePoint(new Avalonia.Point(status.Bounds.Width, 0), hero)!.Value;
            var artLeft = art.TranslatePoint(new Avalonia.Point(0, 0), hero)!.Value.X;
            var artBottom = art.TranslatePoint(new Avalonia.Point(0, art.Bounds.Height), hero)!.Value.Y;
            // V200-11: a capture is drawn at a whole-number scale, so it may already end above the status line (no shrink needed).
            Assert.True(art.Bounds.Width <= widthBefore, $"art grew: {widthBefore} -> {art.Bounds.Width}");
            Assert.True(art.Bounds.Width > 0, "the art still shows");
            Assert.True(artLeft >= statusTopRight.X + 24 || artBottom <= statusTopRight.Y + 1,
                $"art left {artLeft}, bottom {artBottom} vs status right {statusTopRight.X}, top {statusTopRight.Y}; art {art.Bounds} box {((Border)art.Parent!).Bounds} max {((Border)art.Parent!).MaxWidth} hero {hero.Bounds} before {widthBefore}");
            window.Close();
        }, CancellationToken.None);
    }

    [Fact]
    public async Task ChangeCoverIsOnTheTilesMenuAndTheGamePage()
    {
        // V200-10 (Delta board target 2): changing a cover is reachable from the tile itself, and the Game page offers a folder match.
        await Session.Dispatch(() =>
        {
            var libraryDir = NewLibraryWithOneRedGame();
            var window = new MainWindow(libraryDir, _ => { });
            window.Show();
            var card = window.CoverGrid!.CardViews[0];
            card.EnsureContent();
            var menu = card.ContextMenu!.Items.OfType<MenuItem>().Select(i => i.Name).ToList();
            Assert.Contains("CardChangeCoverItem", menu);
            Assert.Contains("CardMatchArtItem", menu);
            Assert.Contains("CardResetCoverItem", menu);
            window.SelectCard(0);
            Assert.Contains("Change cover", CoverRowButtons(window));
            Assert.Contains("Match art from a folder", CoverRowButtons(window));
            window.Close();
        }, CancellationToken.None);
    }
}
