using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using Tallgrass.Core;
using Xunit;
using static Tallgrass.App.Tests.MainWindowSupport;

namespace Tallgrass.App.Tests;

/// <summary>V200-13 step 1.9 (look rule 1, plans/V200-12.md): a hero's title capture sits centred-right with even margins (top = bottom =
/// right within 1 px), at the largest whole-number scale that fits 45 % of the hero's width and its height less 2 x 24 DIP, and never
/// touches an edge. V200-11 floated it top-right; on Emerald it touched the hero's top edge.</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed class HeroArtViewTests : HeadlessTestBase
{
    private const double OwnerScale = 1.25;

    [Theory]
    [InlineData(832, 240, 240, 160)] // Home at 1100 x 800 px, a GBA capture (Emerald)
    [InlineData(832, 240, 160, 144)] // the same hero, a Game Boy capture
    [InlineData(1232, 288, 240, 160)] // Home at 1600 x 900 px
    [InlineData(1232, 340, 256, 192)] // the Game page hero, a DS capture
    public void TheSlotPlacesTheCaptureCentredRightAtTheLargestWholeScale(double width, double height, int pixelsWide, int pixelsTall)
    {
        var image = new CrispImage { PixelArt = true, Pixels = new PixelSize(pixelsWide, pixelsTall) };
        var hero = new Size(width, height);
        var art = CaptureSlot.Place(image, hero, double.PositiveInfinity, OwnerScale);
        AssertEvenMargins(art, hero);

        var scale = art.Width * OwnerScale / pixelsWide;
        Assert.Equal(Math.Round(scale), scale, 3);
        var roomWide = width * CaptureSlot.WidthShare * OwnerScale;
        var roomTall = (height - (2 * CaptureSlot.Inset)) * OwnerScale;
        Assert.True(pixelsWide * scale <= roomWide + 0.01 && pixelsTall * scale <= roomTall + 0.01, $"scale {scale} overflows the room");
        Assert.True(pixelsWide * (scale + 1) > roomWide || pixelsTall * (scale + 1) > roomTall, $"scale {scale + 1} would still fit");
    }

    /// <summary>V200-14 step 2.3: a capture is never drawn below 1x. At 1100 px wide on the owner's 125 % screen the Game page's cap left
    /// a DS capture (256 px, 204.8 DIP at 1x) less room than 1x while a GBA one (240 px, 192 DIP) still fit, and the DS art was
    /// smooth-shrunk. The room here is narrower than 1x for both.</summary>
    [Theory]
    [InlineData(256, 192, 200)] // DS: the room the cap left at 1100 wide is under 1x
    [InlineData(240, 160, 180)] // GBA
    [InlineData(256, 192, 0)] // no room at all
    public void ACaptureKeepsOneTimesWhenTheRoomIsNarrower(int pixelsWide, int pixelsTall, double maxArtWidth)
    {
        var image = new CrispImage { PixelArt = true, Pixels = new PixelSize(pixelsWide, pixelsTall) };
        var art = CaptureSlot.Place(image, new Size(880 - 48, 320), maxArtWidth, OwnerScale);
        Assert.Equal(1, image.Scale);
        Assert.Equal(pixelsWide, art.Width * OwnerScale, 3);
        Assert.Equal(pixelsTall, art.Height * OwnerScale, 3);
    }

    private static void AssertEvenMargins(Rect art, Size hero)
    {
        var top = art.Top;
        var bottom = hero.Height - art.Bottom;
        var right = hero.Width - art.Right;
        Assert.True(Math.Abs(top - bottom) * OwnerScale <= 1 && Math.Abs(top - right) * OwnerScale <= 1, $"margins top {top}, bottom {bottom}, right {right}");
        Assert.True(top >= CaptureSlot.Inset - 0.5, $"touches the edge: top margin {top}");
    }

    [Theory]
    [InlineData(880, 640)]
    [InlineData(1280, 720)]
    public async Task EmeraldsCaptureNeverTouchesTheHomeOrGameHerosEdge(double width, double height)
    {
        await Session.Dispatch(() =>
        {
            HeroArt.Clear();
            var library = NewLibraryWithOneRedGame();
            var entry = new LibraryImporter(library).ReadManifest().Single();
            var path = TitlePictureCache.PathFor(library, entry);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, PngWriter.Write(Stripes(240 * 160 * 3), 240, 160)); // a GBA title screen, as Emerald's
            var window = new MainWindow(library, _ => { }) { Width = width, Height = height };
            window.Show();
            HeroArtTests.Settle(window);
            CheckBleed(window.HomeCardsPanel.Children.OfType<Border>().Single(b => b.Classes.Contains("hero")));

            window.SelectCard(0);
            HeroArtTests.Settle(window);
            CheckBleed(window.GameDetails.Children.OfType<Border>().Single(b => b.Name == "GameHero"), titleCap: true);
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    /// <summary>V200-14 step 2.3: a DS capture (Platinum, stacked screens cropped to the top one) on the game page. V200-19 LF D1: it runs
    /// the hero's full height (or the room right of the title) flush right, whole at its own 4:3, on its blur.</summary>
    [Theory]
    [InlineData(1100, 800)]
    [InlineData(880, 640)]
    [InlineData(1280, 720)]
    public async Task PlatinumsCaptureIsNeverDrawnBelowOneTimes(double width, double height)
    {
        await Session.Dispatch(() =>
        {
            HeroArt.Clear();
            var dir = Directory.CreateTempSubdirectory("tallgrass-app-test-pt-").FullName;
            var header = new byte[0x8000];
            System.Text.Encoding.ASCII.GetBytes("POKEMON PL").CopyTo(header, 0x00);
            System.Text.Encoding.ASCII.GetBytes("CPUE").CopyTo(header, 0x0C);
            header[0x15C] = 0x56; header[0x15D] = 0xCF;
            File.WriteAllBytes(Path.Combine(dir, "platinum.nds.src"), header);
            var library = Path.Combine(dir, "library");
            var importer = new LibraryImporter(library);
            importer.Import(Path.Combine(dir, "platinum.nds.src"), _ => false);
            var entry = importer.ReadManifest().Single();
            var path = TitlePictureCache.PathFor(library, entry);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, PngWriter.Write(Stripes(256 * 192 * 3), 256, 192)); // a DS title screen (the top screen)
            var window = new MainWindow(library, _ => { }) { Width = width, Height = height };
            window.Show();
            window.SelectCard(0);
            HeroArtTests.Settle(window);
            CheckBleed(window.GameDetails.Children.OfType<Border>().Single(b => b.Name == "GameHero"), 256.0 / 192.0, titleCap: true);
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    /// <summary>V200-13 item E: the game hero's art cap runs from the grid's and the title column's SizeChanged and sets the title's
    /// MaxWidth, which can resize the column again. Once the page has settled, more layout passes must not run it again (a loop would
    /// keep the dispatcher busy for ever). This ruled the cap out as the High contrast hang; see the next test for the cause.</summary>
    [Theory]
    [InlineData(880, 640, false)]
    [InlineData(880, 576, false)]
    [InlineData(1280, 720, false)]
    [InlineData(880, 640, true)]
    [InlineData(880, 576, true)]
    public async Task TheGameHeroCapSettlesAndDoesNotRunAgainOnLaterLayouts(double width, double height, bool highContrast)
    {
        await Session.Dispatch(() =>
        {
            HeroArt.Clear();
            var library = NewLibraryWithOneRedGame();
            var entry = new LibraryImporter(library).ReadManifest().Single();
            var path = TitlePictureCache.PathFor(library, entry);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, PngWriter.Write(Stripes(240 * 160 * 3), 240, 160));
            var window = new MainWindow(library, _ => { }) { Width = width, Height = height };
            window.Show();
            try
            {
                if (highContrast)
                {
                    Ui.ApplyTheme(Avalonia.Application.Current!, ThemeChoice.HighContrast);
                }

                window.SelectCard(0);
                HeroArtTests.Settle(window);
                for (var i = 0; i < 6; i++)
                {
                    Avalonia.Threading.Dispatcher.UIThread.RunJobs();
                    Avalonia.Headless.AvaloniaHeadlessPlatform.ForceRenderTimerTick();
                }

                var settled = window.GameHeroCapRuns;
                Assert.InRange(settled, 1, 12);
                for (var i = 0; i < 20; i++)
                {
                    Avalonia.Threading.Dispatcher.UIThread.RunJobs();
                    Avalonia.Headless.AvaloniaHeadlessPlatform.ForceRenderTimerTick();
                    window.UpdateLayout();
                }

                Assert.Equal(settled, window.GameHeroCapRuns);
            }
            finally
            {
                Ui.ApplyTheme(Avalonia.Application.Current!, ThemeChoice.Dark);
                window.Close();
            }

            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    /// <summary>V200-13 item E, the High contrast hang: closing a window with a game page open started a hero load (Closed ran
    /// ApplyHeroAccent, which loads the open game's art for the backdrop). Its continuation never ran in the headless session, so
    /// HeroArt.Pending stayed above 0 and every later hero-art wait ran its full 10 s; the High contrast test waits 38 times (over the
    /// 5 min hang limit). Closing must start no load.</summary>
    [Fact]
    public async Task ClosingAWindowWithAGamePageOpenStartsNoHeroLoad()
    {
        await Session.Dispatch(() =>
        {
            HeroArt.Clear();
            var library = NewLibraryWithOneRedGame();
            var entry = new LibraryImporter(library).ReadManifest().Single();
            var path = TitlePictureCache.PathFor(library, entry);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, PngWriter.Write(Stripes(240 * 160 * 3), 240, 160));
            var window = new MainWindow(library, _ => { }) { Width = 880, Height = 640 };
            window.Show();
            window.SelectCard(0);
            HeroArtTests.Settle(window);
            var before = HeroArt.Pending;
            window.Close();
            Assert.Equal(before, HeroArt.Pending);
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    /// <summary>V200-19 LF A1 (look rules 1 and 4): the Home Continue tile's capture runs top to bottom, flush right, whole (its own
    /// aspect), on its blurred copy edge to edge. LF D1: the Game page hero too, where the art may also be held right of the title
    /// (<paramref name="titleCap"/>).</summary>
    private static void CheckBleed(Border hero, double aspect = 240.0 / 160.0, bool titleCap = false)
    {
        var view = Assert.Single(hero.GetVisualDescendants().OfType<HeroArtView>());
        var box = view.ArtBox!;
        Assert.Contains("bleed", box.Classes);
        Assert.True(view.BlurShown, "the blurred copy shows behind the letterbox");
        var at = Avalonia.VisualExtensions.TranslatePoint(box, default, view)!.Value;
        var art = new Rect(at, box.Bounds.Size);
        Assert.True(Math.Abs(view.Bounds.Width - art.Right) <= 0.5, $"flush right: right margin {view.Bounds.Width - art.Right}");
        var full = Math.Abs(art.Height - view.Bounds.Height) <= 0.5;
        var cap = view.Bounds.Width * CaptureSlot.WidthShare;
        var capped = titleCap ? art.Width > 0 && art.Width <= cap + 0.5 : Math.Abs(art.Width - cap) <= 0.5;
        Assert.True(full || capped, $"art {art.Size} in hero {view.Bounds.Size}: neither full height nor at the width cap");
        Assert.NotNull(box.OpacityMask); // the left edge fades into the blur
        Assert.Equal(aspect, art.Width / art.Height, 2); // whole: the capture's own aspect, never cropped
    }
}
