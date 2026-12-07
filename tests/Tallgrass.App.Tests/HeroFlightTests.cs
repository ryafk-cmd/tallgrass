using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Tallgrass.App.Theme;
using Tallgrass.Core;
using Xunit;
using static Tallgrass.App.Tests.MainWindowSupport;

namespace Tallgrass.App.Tests;

/// <summary>V200-18 B2 (look rule 13): a picked cover flies into the Game page hero over the Hero token (280 ms); the art box waits
/// transparent and shows when the ghost lands; motion off, or an open with no tile on screen, is a cut.</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed class HeroFlightTests : HeadlessTestBase
{
    /// <summary>One Red game whose title capture is on disk, so the Game page hero has an art box to land in.</summary>
    private static string LibraryWithArt()
    {
        HeroArt.Clear();
        var library = NewLibraryWithOneRedGame();
        var entry = new LibraryImporter(library).ReadManifest().Single();
        var path = TitlePictureCache.PathFor(library, entry);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, PngWriter.Write(Stripes(160 * 144 * 3), 160, 144));
        return library;
    }

    private static int GhostsOn(MainWindow window) =>
        OverlayLayer.GetOverlayLayer(window)?.Children.Count(c => ReferenceEquals(c, HeroFlight.Ghost)) ?? 0;

    [Fact]
    public async Task APickedCoverFliesOnceIntoTheHeroAndTheArtBoxShowsWhenItLands()
    {
        await Session.Dispatch(async () =>
        {
            var pageFade = PageFade.Enabled;
            try
            {
                PageFade.Enabled = true;
                var window = new MainWindow(LibraryWithArt(), _ => { }) { Width = 1100, Height = 800 };
                window.Show();
                HeroArtTests.Settle(window);
                var before = HeroFlight.Started;
                window.SelectCard(0);
                // B3 capture: the art box once showed for a frame before the ghost took off; it is hidden as soon as it exists.
                Assert.True(window.GameHub._gameArt?.ArtBox is not { } early || early.Opacity == 0);
                // Awaiting (not RunJobs) hands the dispatcher back to its loop, which is what fires its timers.
                for (var i = 0; i < 250 && HeroFlight.Ghost is null && !HeroFlight.Completed.IsCompleted; i++)
                {
                    await Task.Delay(20);
                }

                Assert.Equal(before + 1, HeroFlight.Started);
                Assert.Equal(1, GhostsOn(window));
                var box = window.GameHub._gameArt?.ArtBox;
                Assert.NotNull(box);
                Assert.Equal(0, box.Opacity);
                Assert.True(window.TryFindResource(HeroFlight.Token, window.ActualThemeVariant, out var token));
                Assert.Equal(TimeSpan.FromMilliseconds(280), token);
                // C1: the ghost is the landing size from its first frame (no per-frame resize); C2: the wide art blends in over the last third.
                var ghost = Assert.IsType<Panel>(HeroFlight.Ghost);
                Assert.Equal(box.Bounds.Size, new Avalonia.Size(ghost.Width, ghost.Height));
                var art = Assert.IsType<Image>(ghost.Children[^1]);
                var blend = Assert.IsType<Avalonia.Animation.DoubleTransition>(Assert.Single(art.Transitions!));
                Assert.Equal(TimeSpan.FromMilliseconds(280) - blend.Duration, blend.Delay);
                Assert.InRange(blend.Duration.TotalMilliseconds, 80, 100);

                await Task.WhenAny(HeroFlight.Completed, Task.Delay(5000));
                Assert.True(HeroFlight.Completed.IsCompleted);
                Assert.Null(HeroFlight.Ghost);
                Assert.Equal(0, OverlayLayer.GetOverlayLayer(window)!.Children.Count(c => c is Image));
                Assert.Equal(1, window.GameHub._gameArt!.ArtBox!.Opacity);

                // Re-showing the open page (a refresh, Back from a sub-page) is not a pick from the library: no second flight.
                window.ShowGameDetails(window.GameHub._gameHero!.Entry);
                Avalonia.Threading.Dispatcher.UIThread.RunJobs();
                Assert.Equal(before + 1, HeroFlight.Started);
                window.Close();
            }
            finally
            {
                PageFade.Enabled = pageFade;
            }

            // V200-19 LF4 G1: a value makes this Dispatch<Task<int>>, which awaits the lambda. Without it the test ended at its first await
            // and left PageFade on for the tests after it (HighContrastTests caught pages mid-fade at 4.2:1).
            return 0;
        }, CancellationToken.None);
    }

    /// <summary>B6: `--scene hero` picks the hero scene (anything else is the card walk), and its budget counts flights and late frames.</summary>
    [Fact]
    public void TheFrameCheckReadsTheHeroSceneAndHoldsItsBudget()
    {
        Assert.Equal("hero", FrameCheck.SceneArg(["--frame-check", "12", "16", "out.txt", "--scene", "hero"]));
        Assert.Equal("cards", FrameCheck.SceneArg(["--frame-check", "40"]));
        Assert.Equal("cards", FrameCheck.SceneArg(["--frame-check", "40", "--scene"]));
        Assert.Equal("cards", FrameCheck.SceneArg(["--frame-check", "40", "--scene", "wobble"]));

        var smooth = Enumerable.Repeat(16.6, 400).ToList();
        Assert.Contains("PASSED", FrameCheck.SummariseFlights(12, 22, 1.25, smooth, 3, out var pass), StringComparison.Ordinal);
        Assert.True(pass);
        FrameCheck.SummariseFlights(12, 19, 1.25, smooth, 3, out pass); // too few flights
        Assert.False(pass);
        var hitchy = smooth.Concat(Enumerable.Repeat(40.0, 9)).ToList(); // 9 of 409 frames over 33 ms: 2.2 %
        Assert.Contains("late>33ms=9", FrameCheck.SummariseFlights(12, 22, 1.25, hitchy, 3, out pass), StringComparison.Ordinal);
        Assert.False(pass);
    }

    /// <summary>C1: the ghost keeps its landing size; one uniform scale about the shared point puts the cover exactly on the tile at the
    /// start, and the cover keeps its shape inside the wide art box. Same-size tile and fit: a plain translate.</summary>
    [Fact]
    public void OneScaleCarriesTheCoverFromItsTileIntoTheArtBoxWithoutChangingItsShape()
    {
        var from = new Avalonia.Rect(40, 400, 120, 160);
        var to = new Avalonia.Rect(500, 60, 320, 180);
        var fit = HeroFlight.FitInside(from.Size, to);
        Assert.Equal(from.Width / from.Height, fit.Width / fit.Height, 6);
        Assert.True(to.Contains(fit) && Math.Abs(fit.Height - to.Height) < 1e-9, $"fit {fit}");

        var (start, end, origin) = HeroFlight.PathOf(from, fit, to);
        Assert.Equal("scale(1)", end);
        var m = Avalonia.Media.Transformation.TransformOperations.Parse(start).Value;
        Avalonia.Point Shown(Avalonia.Point local) => (local - origin.Point).Transform(m) + origin.Point + to.TopLeft;
        var topLeft = Shown(fit.TopLeft - to.TopLeft);
        var bottomRight = Shown(fit.BottomRight - to.TopLeft);
        Assert.Equal(from.TopLeft.X, topLeft.X, 6);
        Assert.Equal(from.TopLeft.Y, topLeft.Y, 6);
        Assert.Equal(from.BottomRight.X, bottomRight.X, 6);
        Assert.Equal(from.BottomRight.Y, bottomRight.Y, 6);

        var same = HeroFlight.PathOf(new Avalonia.Rect(10, 20, fit.Width, fit.Height), fit, to);
        Assert.StartsWith("translate(", same.Start, StringComparison.Ordinal);
    }

    private static readonly bool[] ReduceCases = [true, false];

    [Fact]
    public async Task ReduceMotionOrWindowsAnimationsOffMakeTheMoveACut()
    {
        await Session.Dispatch(() =>
        {
            var pageFade = PageFade.Enabled;
            try
            {
                foreach (var reduce in ReduceCases)
                {
                    PageFade.Enabled = reduce; // Windows animations on with Reduce motion, or Windows animations off
                    var library = LibraryWithArt();
                    if (reduce)
                    {
                        new AppPrefsStore(library).Update(p => p with { ReduceMotion = true });
                    }

                    var window = new MainWindow(library, _ => { }) { Width = 1100, Height = 800 };
                    window.Show();
                    HeroArtTests.Settle(window);
                    var before = HeroFlight.Started;
                    window.SelectCard(0);
                    HeroArtTests.Settle(window);
                    Assert.Equal(before, HeroFlight.Started);
                    Assert.Null(HeroFlight.Ghost);
                    Assert.Equal(1, window.GameHub._gameArt?.ArtBox?.Opacity);
                    window.Close();
                }
            }
            finally
            {
                PageFade.Enabled = pageFade;
                PageFade.ReduceMotion = false;
                Ui.ApplyReduceMotion(Avalonia.Application.Current!, false);
            }

            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task AnOpenWithNoTileOnScreenIsACut()
    {
        await Session.Dispatch(() =>
        {
            var pageFade = PageFade.Enabled;
            try
            {
                PageFade.Enabled = true;
                var window = new MainWindow(LibraryWithArt(), _ => { }) { Width = 1100, Height = 800 };
                window.Show();
                HeroArtTests.Settle(window);
                var before = HeroFlight.Started;
                // Quick jump, a pad open or a refresh: the window opens the page without a cover pick.
                window.ShowGameDetails(window.AllEntries().Single(), bringIntoView: true);
                HeroArtTests.Settle(window);
                Assert.Equal(before, HeroFlight.Started);
                Assert.Null(HeroFlight.Take(null));
                window.Close();
            }
            finally
            {
                PageFade.Enabled = pageFade;
            }

            return Task.CompletedTask;
        }, CancellationToken.None);
    }
}
