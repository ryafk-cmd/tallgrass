using Avalonia.Controls;
using Avalonia.Media.Imaging;
using Avalonia.VisualTree;
using Tallgrass.Core;
using Xunit;
using static Tallgrass.App.Tests.MainWindowSupport;

namespace Tallgrass.App.Tests;

/// <summary>Task V200-11 (plans/V200-11.md): the hero picture and its blurred copy, found and decoded off the UI thread, and how the
/// Game page hero draws it (look rules 1, 5, 7). Test art is made by code.</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed class HeroArtTests : HeadlessTestBase
{
    /// <summary>Lets hero loads (worker thread, then the UI continuation) land: pumps the dispatcher until none is pending.</summary>
    internal static void Settle(MainWindow? window = null)
    {
        var until = DateTime.UtcNow.AddSeconds(10);
        do
        {
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            window?.UpdateLayout();
            if (HeroArt.Pending == 0 && TvView.PendingCovers == 0) // V200-17: Big Picture covers load off the UI thread too
            {
                break;
            }

            Thread.Sleep(5);
        }
        while (DateTime.UtcNow < until);

        for (var i = 0; i < 3; i++)
        {
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            window?.UpdateLayout();
        }
    }

    private static byte[] Png(int w, int h, bool black = false) =>
        PngWriter.Write(black ? new byte[w * h * 3] : Stripes(w * h * 3), (uint)w, (uint)h);

    private static void WriteFile(string path, byte[] bytes)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, bytes);
    }

    [Fact]
    public async Task HeroArtWinsThenTheCoverThenAUsableCaptureAndABlackCaptureIsNeverShown()
    {
        await Session.Dispatch(() =>
        {
            HeroArt.Clear();
            var library = NewLibraryWithOneRedGame();
            var entry = new LibraryImporter(library).ReadManifest().Single();
            WriteFile(TitlePictureCache.PathFor(library, entry), Png(160, 144, black: true));
            Assert.Equal(HeroArtKind.None, HeroArt.Resolve(library, entry).Kind);

            WriteFile(TitlePictureCache.PathFor(library, entry), Png(160, 144));
            File.SetLastWriteTimeUtc(TitlePictureCache.PathFor(library, entry), DateTime.UtcNow.AddSeconds(5));
            var capture = HeroArt.Resolve(library, entry);
            Assert.Equal(HeroArtKind.Capture, capture.Kind);
            Assert.True(capture.PixelArt);
            Assert.Equal(new Avalonia.PixelSize(160, 144), capture.Pixels);

            WriteFile(CustomCover.PathFor(library, entry), Png(400, 600));
            Assert.Equal(HeroArtKind.Cover, HeroArt.Resolve(library, entry).Kind);
            WriteFile(CustomArt.HeroPathFor(library, entry), Png(960, 400));
            var hero = HeroArt.Resolve(library, entry);
            Assert.Equal(HeroArtKind.Hero, hero.Kind);
            Assert.False(hero.PixelArt);
            Assert.Same(hero, HeroArt.Last(library, entry));
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task TheBlurIsSmallAndMadeOncePerPicture()
    {
        await Session.Dispatch(() =>
        {
            HeroArt.Clear();
            var library = NewLibraryWithOneRedGame();
            var entry = new LibraryImporter(library).ReadManifest().Single();
            WriteFile(TitlePictureCache.PathFor(library, entry), Png(160, 144));
            var blurs = HeroArt.Blurs;
            var first = HeroArt.Resolve(library, entry);
            var again = HeroArt.Resolve(library, entry);
            Assert.Same(first, again);
            Assert.Equal(blurs + 1, HeroArt.Blurs);
            Assert.Equal(HeroArt.BlurWidth, first.Blur!.PixelSize.Width);
            Assert.Equal(36, first.Blur.PixelSize.Height);
            // V200-19 LF3 E3: the page ground's tint layer is made with it, the same size, premultiplied.
            Assert.Equal(first.Blur.PixelSize, first.Ground!.PixelSize);
            Assert.Equal(Avalonia.Platform.AlphaFormat.Premul, first.Ground.AlphaFormat);
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task TheGamePageHeroDecodesOffTheUiThreadAndDrawsACaptureWholeAtFullHeightOnItsBlur()
    {
        await Session.Dispatch(() =>
        {
            HeroArt.Clear();
            var library = NewLibraryWithOneRedGame();
            var entry = new LibraryImporter(library).ReadManifest().Single();
            WriteFile(TitlePictureCache.PathFor(library, entry), Png(160, 144));
            var uiDecodes = HeroArt.UiThreadDecodes;
            var window = new MainWindow(library, _ => { }) { Width = 1100, Height = 800 };
            window.Show();
            window.SelectCard(0);
            Settle(window);

            Assert.Equal(uiDecodes, HeroArt.UiThreadDecodes); // V200-4 leftover closed: nothing decoded on the UI thread
            var hero = window.GameDetails.Children.OfType<Border>().Single(b => b.Name == "GameHero");
            var view = Assert.Single(hero.GetVisualDescendants().OfType<HeroArtView>());
            Assert.Equal(HeroArtKind.Capture, view.Shown!.Kind);
            Assert.True(view.BlurShown);
            // V200-19 LF D1 (look rule 1): the capture runs the hero's full height flush right (whole, its own aspect, drawn smooth), its
            // left edge fading into the blurred copy: one picture edge to edge, no inset.
            var image = Assert.Single(hero.GetVisualDescendants().OfType<CrispImage>());
            Assert.Contains("bleed", view.ArtBox!.Classes);
            Assert.NotNull(view.ArtBox.OpacityMask);
            Assert.Equal(Avalonia.Media.Imaging.BitmapInterpolationMode.HighQuality, Avalonia.Media.RenderOptions.GetBitmapInterpolationMode(image));
            Assert.Equal(160.0 / 144.0, image.Bounds.Width / image.Bounds.Height, 2);
            Assert.True(Math.Abs(view.Bounds.Height - image.Bounds.Height) <= 0.5 || image.Bounds.Width <= (view.Bounds.Width * CaptureSlot.WidthShare) + 0.5,
                $"art {image.Bounds.Size} in hero {view.Bounds.Size}");

            // The title sits bottom-left in display type on the 0-85 % scrim, Play at least 56 px tall.
            var title = hero.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Text == entry.Title);
            Assert.Contains("display", title.Classes);
            var play = window.GameContinueButton!;
            Assert.True(play.Bounds.Height >= 56, $"Play {play.Bounds.Height}");
            var scrim = hero.GetVisualDescendants().OfType<Border>().First(b => b.Classes.Contains("scrim"));
            var stops = Assert.IsType<Avalonia.Media.LinearGradientBrush>(scrim.Background).GradientStops;
            Assert.Equal(0, stops.Single(s => s.Offset == 0.5).Color.A); // clear over the upper half
            Assert.Equal(0xD9, stops.Single(s => s.Offset == 1).Color.A); // 85 %
            // V200-19 LF D3: an even ramp over the lower half: no stop climbs more than 25 % of black per eighth of the height.
            var lower = stops.Where(s => s.Offset >= 0.5).OrderBy(s => s.Offset).ToList();
            for (var i = 1; i < lower.Count; i++)
            {
                Assert.True((lower[i].Color.A - lower[i - 1].Color.A) / ((lower[i].Offset - lower[i - 1].Offset) * 8) <= 0x40 + 0.5,
                    $"step at {lower[i].Offset}");
            }

            // The title and Play are the hero's lowest lines; the facts row sits under the hero, not under Play.
            Assert.DoesNotContain(hero.GetVisualDescendants().OfType<Control>(), c => c.Name == "GameStats");
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task ThePlayersHeroArtFillsTheHeroAndHighContrastShowsNoBlur()
    {
        await Session.Dispatch(() =>
        {
            HeroArt.Clear();
            var library = NewLibraryWithOneRedGame();
            var entry = new LibraryImporter(library).ReadManifest().Single();
            WriteFile(CustomArt.HeroPathFor(library, entry), Png(960, 400));
            WriteFile(TitlePictureCache.PathFor(library, entry), Png(160, 144));
            var window = new MainWindow(library, _ => { }) { Width = 1100, Height = 800 };
            window.Show();
            window.SelectCard(0);
            Settle(window);

            var hero = window.GameDetails.Children.OfType<Border>().Single(b => b.Name == "GameHero");
            var image = Assert.Single(hero.GetVisualDescendants().OfType<CrispImage>());
            Assert.Contains("full", image.Classes);
            var view = Assert.Single(hero.GetVisualDescendants().OfType<HeroArtView>());
            Assert.Equal(view.Bounds.Width, image.Bounds.Width, 1);
            Assert.Equal(view.Bounds.Height, image.Bounds.Height, 1);
            window.Close();

            // High contrast: a capture with no blur behind it.
            File.Delete(CustomArt.HeroPathFor(library, entry));
            var contrast = new MainWindow(library, _ => { }) { Width = 1100, Height = 800 };
            contrast.Show();
            Ui.ApplyTheme(Avalonia.Application.Current!, ThemeChoice.HighContrast);
            contrast.SelectCard(0);
            Settle(contrast);
            var shown = Assert.Single(contrast.GameDetails.GetVisualDescendants().OfType<HeroArtView>());
            Assert.Equal(HeroArtKind.Capture, shown.Shown!.Kind);
            Assert.False(shown.BlurShown);
            contrast.Close();
            Ui.ApplyTheme(Avalonia.Application.Current!, ThemeChoice.Dark);
            return Task.CompletedTask;
        }, CancellationToken.None);
    }
}
