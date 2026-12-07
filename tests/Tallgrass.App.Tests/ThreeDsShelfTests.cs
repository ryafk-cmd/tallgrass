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

/// <summary>V200-7: 3DS games on their own shelf and hero (split out of MainWindowTests). Runs on the shared headless session.</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed class ThreeDsShelfTests : HeadlessTestBase
{
    [Fact]
    public async Task ThreeDsGamesShowOnTheirOwnShelfWithTheirIconAndGenerationChipsAndLaunch()
    {
        await Session.Dispatch(async () =>
        {
            var dir = Directory.CreateTempSubdirectory("tallgrass-app-test-3ds-").FullName;
            var libraryDir = Path.Combine(dir, "library");
            var red = WriteRedRom(dir, "red.gb");
            var sun = Path.Combine(dir, "Pokemon Sun.3ds");
            File.WriteAllBytes(sun, BuildThreeDsImage("CTR-P-BNDA", "Pokémon Sun"));
            var xy = Path.Combine(dir, "Pokemon X.3ds");
            File.WriteAllBytes(xy, BuildThreeDsImage("CTR-P-EKJA", "Pokémon X"));

            var starts = new List<LibraryEntry>();
            var window = new MainWindow(libraryDir, new GameLauncher(e => { starts.Add(e); return () => true; }), logFolder: Path.Combine(dir, "logs"));
            window.Show();
            try
            {
                await window.ImportPathsAsync([red, sun, xy]);

                Assert.Equal(2, window.Shelves.Count);
                var shelf = window.Shelves.Single(s => s.System == GameSystem.Nintendo3DS);
                Assert.Equal(2, shelf.Games.Count);
                // V122-8: the shelves are one cover grid now (no per-system header text block); the 3DS games are two of its cards.
                Assert.Equal(2, window.CoverGrid!.CardViews.Count(v => v.Card.Entry.System == GameSystem.Nintendo3DS));
                Assert.Contains("Nintendo 3DS", window.ChipLabels);
                Assert.Contains("Gen 6", window.ChipLabels);
                Assert.Contains("Gen 7", window.ChipLabels);

                var iconCards = window.CoverGrid!.CardViews.Where(v => v.Card.Entry.System == GameSystem.Nintendo3DS).ToList();
                Assert.NotEmpty(iconCards);
                LoadCovers(iconCards);
                // V200-10: a 3DS game with no capture gets the designed Tallgrass cover, never its 48 px icon blown up.
                Assert.All(iconCards, v => Assert.Equal(CoverPicture.Designed, v.Picture));
                Avalonia.Threading.Dispatcher.UIThread.RunJobs();
                Assert.All(iconCards, v =>
                {
                    Assert.Empty(v.GetVisualDescendants().OfType<SystemArtCard>());
                    Assert.Single(v.GetVisualDescendants().OfType<Theme.DesignedCover>());
                });

                window.ClickChip("Gen 7");
                var sunEntry = Assert.Single(Assert.Single(window.Shelves).Games);
                Assert.Equal("Pokémon Sun", sunEntry.Title);
                Assert.True(window.Activate(sunEntry));
                Assert.Equal("Pokémon Sun", Assert.Single(starts).Title);
            }
            finally
            {
                window.Close();
            }
            return 0; // a value makes this the awaited overload (a plain async lambda is async void)
        }, CancellationToken.None);
    }

    [Fact]
    public async Task ThreeDsGameHeroWithNoPictureShowsSystemArtNeverAStretchedIcon()
    {
        await Session.Dispatch(async () =>
        {
            var dir = Directory.CreateTempSubdirectory("tallgrass-app-test-3ds-hero-").FullName;
            var sun = Path.Combine(dir, "Pokemon Sun.3ds");
            File.WriteAllBytes(sun, BuildThreeDsImage("CTR-P-BNDA", "Pokémon Sun"));
            var window = new MainWindow(Path.Combine(dir, "library"), new GameLauncher(_ => () => true), logFolder: Path.Combine(dir, "logs"));
            window.Show();
            await window.ImportPathsAsync([sun]);
            window.SelectCard(0);
            HeroArtTests.Settle(window);

            // LF2-3: the old hero drew the 48-px SMDH icon (x5 + border) UniformToFill over 420 px; now a hero picture is only ever a real
            // capture, and a game with none gets the system art card with the native icon at a whole scale, right of the title column.
            var hero = window.FindControl<StackPanel>("GameDetails")!.Children.OfType<Border>().Single(b => b.Name == "GameHero");
            Assert.DoesNotContain(hero.GetVisualDescendants().OfType<Image>(), i => i.Classes.Contains("heroart"));
            var art = Assert.Single(hero.GetVisualDescendants().OfType<SystemArtCard>());
            var icon = Assert.Single(art.Children.OfType<Image>(), i => i.Name == "SystemArtIcon");
            Assert.Equal(48, ((Bitmap)icon.Source!).PixelSize.Width);
            Assert.Equal(Avalonia.Layout.HorizontalAlignment.Right, icon.HorizontalAlignment);
            Assert.True(art.IconScale >= 2, $"icon scale {art.IconScale} in a 420-px hero");
            Assert.Equal(48 * art.IconScale, icon.Width * window.RenderScaling, 3);
            window.Close();
            return 0; // a value makes this the awaited overload (a plain async lambda is async void)
        }, CancellationToken.None);
    }
}
