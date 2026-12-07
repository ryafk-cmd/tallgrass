using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using Avalonia.VisualTree;
using Tallgrass.Core;
using Xunit;
using static Tallgrass.App.Tests.MainWindowSupport;
using static Tallgrass.App.Tests.CoverCardViewSupport;

namespace Tallgrass.App.Tests;

/// <summary>V200-7: the ambient backdrop behind the pages (split out of MainWindowTests). Runs on the shared headless session.</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed class AmbientBackdropTests : HeadlessTestBase
{
    [Fact]
    public async Task AmbientBackdropFollowsTheOpenGameAndClearsOffThePlayPages()
    {
        await Session.Dispatch(async () =>
        {
            var dir = Directory.CreateTempSubdirectory("tallgrass-app-test-ambient-").FullName;
            var sun = Path.Combine(dir, "Pokemon Sun.3ds");
            File.WriteAllBytes(sun, BuildThreeDsImage("CTR-P-BNDA", "Pokémon Sun"));
            var window = new MainWindow(Path.Combine(dir, "library"), new GameLauncher(_ => () => true), logFolder: Path.Combine(dir, "logs"));
            window.Show();
            await window.ImportPathsAsync([sun]);
            var ambient = window.FindControl<AmbientBackdrop>("Ambient")!;
            window.SelectCard(0);
            HeroArtTests.Settle();

            // LF2-3 step 5, V200-11: the game page puts its game on the ambient layer; no capture yet, so no picture (never the icon,
            // and no accent wash any more).
            Assert.Contains("Pokemon Sun", ambient.ShownKey);
            Assert.False(ambient.ShowsPicture);

            var shown = ambient.Child;
            ambient.Invalidate(); // a new picture landed: the old layer stays until the rebuild crossfades from it
            Assert.Null(ambient.ShownKey);
            Assert.Same(shown, ambient.Child);

            // V200-11 (look rule 5): a page with no game keeps the plain ground; the neutral wash is gone.
            window.GoTo(AppPage.Settings);
            HeroArtTests.Settle();
            Assert.Null(ambient.ShownKey);
            Assert.NotSame(shown, ambient.Child);

            // V200-14 step 2.7 (known gap closed): the pages that lived under Tools keep the game's backdrop when opened from its page.
            new AppPrefsStore(Path.Combine(dir, "library")).TurnAllExtrasOn();
            var game = window.GamePageEntry!;
            foreach (var page in new[] { AppPage.LinkRoom, AppPage.SoulLink, AppPage.Prints, AppPage.RunRecipes, AppPage.Pokewalker })
            {
                window.OpenFromGame(game, page);
                HeroArtTests.Settle();
                Assert.Equal(page, window.CurrentPage);
                Assert.Contains("Pokemon Sun", ambient.ShownKey);
                window.GoTo(AppPage.Settings);
                window.GoTo(page); // the same page opened from no game keeps the plain ground
                HeroArtTests.Settle();
                Assert.Null(ambient.ShownKey);
            }

            window.Close();
            return 0; // a value makes this the awaited overload (a plain async lambda is async void)
        }, CancellationToken.None);
    }

    [Fact]
    public async Task PagesWithNoGameKeepThePlainGround()
    {
        // LF5-2 kept a neutral wash under Collection, Tools and Settings; V200-11 (look rule 5) removes every wash: a plain ground.
        await Session.Dispatch(() =>
        {
            var dir = Directory.CreateTempSubdirectory("tallgrass-app-test-ambient-neutral-").FullName;
            var window = new MainWindow(Path.Combine(dir, "library"), new GameLauncher(_ => () => true), logFolder: Path.Combine(dir, "logs"));
            window.Show();
            var ambient = window.FindControl<AmbientBackdrop>("Ambient")!;
            foreach (var page in new[] { AppPage.LivingDex, AppPage.Settings, AppPage.LinkRoom, AppPage.Home })
            {
                window.GoTo(page);
                Avalonia.Threading.Dispatcher.UIThread.RunJobs();
                Assert.Null(ambient.ShownKey);
                Assert.False(ambient.ShowsPicture);
            }

            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task AmbientBackdropShowsTheBlurUnderADarkScrimInDarkOnlyAndNeverTakesInput()
    {
        await Session.Dispatch(() =>
        {
            var ambient = new AmbientBackdrop();
            var window = new Window { Content = ambient, Width = 800, Height = 600, RequestedThemeVariant = Avalonia.Styling.ThemeVariant.Dark };
            window.Show();
            Assert.False(ambient.IsHitTestVisible);
            Assert.Null(ambient.ShownKey);

            using var blur = new WriteableBitmap(new Avalonia.PixelSize(40, 36), new Avalonia.Vector(96, 96), Avalonia.Platform.PixelFormat.Bgra8888);
            ambient.Show("red", blur);

            // V200-11: the small blurred copy stretched over the window (smooth), then the 65 % black scrim; nothing else.
            Assert.Equal("red", ambient.ShownKey);
            Assert.True(ambient.ShowsPicture);
            var layers = Assert.IsType<Grid>(ambient.Child);
            Assert.Equal(2, layers.Children.Count);
            var fill = Assert.IsType<Image>(layers.Children[0]);
            Assert.Same(blur, fill.Source);
            Assert.Equal(Avalonia.Media.Stretch.UniformToFill, fill.Stretch);
            var scrim = Assert.IsType<Border>(layers.Children[1]);
            Assert.Contains("ambientscrim", scrim.Classes);
            var colour = Assert.IsAssignableFrom<Avalonia.Media.ISolidColorBrush>(scrim.Background).Color;
            Assert.Equal(0xE0, colour.A); // V200-19 LF D2: 88 %, so a bright title screen (Platinum) still leaves a dark ground

            var shown = ambient.Child;
            ambient.Show("red", null); // same key: nothing changes
            Assert.Same(shown, ambient.Child);

            ambient.Show("crystal", null); // no picture: the plain ground
            Assert.False(ambient.ShowsPicture);
            Assert.Empty(Assert.IsType<Grid>(ambient.Child).Children);

            // V200-19 LF3 E3: the window's pages lay the art's ground tint straight on the dark ground, with no scrim.
            ambient.Show("platinum", blur, tint: true);
            var tinted = Assert.IsType<Grid>(ambient.Child);
            Assert.Same(blur, Assert.IsType<Image>(Assert.Single(tinted.Children)).Source);
            Assert.True(ambient.ShowsPicture);

            // Light and High contrast keep a plain ground (no blurred art).
            Assert.True(ambient.IsVisible);
            window.RequestedThemeVariant = Avalonia.Styling.ThemeVariant.Light;
            Assert.False(ambient.IsVisible);
            window.RequestedThemeVariant = Tallgrass.App.Theme.TgThemeVariants.HighContrast;
            Assert.False(ambient.IsVisible);
            window.RequestedThemeVariant = Avalonia.Styling.ThemeVariant.Dark;
            Assert.True(ambient.IsVisible);

            ambient.Clear();
            Assert.Null(ambient.ShownKey);
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }
}
