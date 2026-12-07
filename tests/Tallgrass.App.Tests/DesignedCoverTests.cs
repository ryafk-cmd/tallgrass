using Avalonia.Controls;
using Avalonia.VisualTree;
using Tallgrass.App.Theme;
using Tallgrass.Core;
using Xunit;
using static Tallgrass.App.Tests.TvViewSupport;
using static Tallgrass.App.Tests.CoverCardViewSupport;

namespace Tallgrass.App.Tests;

/// <summary>Task V200-10: the designed Tallgrass cover replaces letter tiles; black captures are never shown; the player's own art is
/// shown whole with no text on it.</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed class DesignedCoverTests : HeadlessTestBase
{
    [Fact]
    public async Task NoArtGivesTheDesignedCoverAndABlackCaptureIsRejected()
    {
        await Session.Dispatch(() =>
        {
            var root = Directory.CreateTempSubdirectory("tallgrass-designed-").FullName;
            try
            {
                CoverBitmaps.Clear();
                var entry = TvGame(GameSystem.GameBoyAdvance, "Pokémon Emerald Version");
                var view = new CoverCardView(root, CoverCardFor(entry), 0) { Width = 160 };
                var host = new Window { Content = view, Width = 400, Height = 600 };
                host.Show();
                LoadCovers([view]);
                Avalonia.Threading.Dispatcher.UIThread.RunJobs();
                Assert.Equal(CoverPicture.Designed, view.Picture);
                var cover = Assert.Single(view.GetVisualDescendants().OfType<DesignedCover>());
                Assert.Equal("Dragon", cover.Type);
                Assert.False(cover.HasCapture);
                // Brand guardrail (design-brief.md:68,248): tall-grass blade crest uses vector Paths, never Poké Ball circles/bands
                var motif = cover.GetVisualDescendants().OfType<Viewbox>().Single(v => v.Name == "CoverMotif");
                Assert.Empty(motif.GetVisualDescendants().OfType<Avalonia.Controls.Shapes.Ellipse>());
                Assert.Empty(motif.GetVisualDescendants().OfType<Avalonia.Controls.Shapes.Rectangle>());
                Assert.True(motif.GetVisualDescendants().OfType<Avalonia.Controls.Shapes.Path>().Count() >= 4);
                var words = cover.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text).ToList();
                Assert.Contains("GEN 3", words);
                Assert.Contains("POKÉMON", words);
                Assert.Contains("Emerald", words);
                // a one-word title never breaks mid-word on a narrow tile (1100 shots: "HeartGol/d"): one line that shrinks to fit
                var titleText = cover.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "CoverTitle");
                Assert.Equal(Avalonia.Media.TextWrapping.NoWrap, titleText.TextWrapping);
                Assert.IsType<Viewbox>(titleText.Parent);
                Assert.DoesNotContain(view.GetVisualDescendants().OfType<TextBlock>(), t => t.Classes.Contains("coverinitial"));

                // a black title capture is not shown: still the motif
                var title = TitlePictureCache.PathFor(root, entry);
                Directory.CreateDirectory(Path.GetDirectoryName(title)!);
                File.WriteAllBytes(title, PngWriter.Write(new byte[240 * 160 * 3], 240, 160));
                var rejected = CoverBitmaps.BlankRejected;
                LoadCovers([view]);
                Assert.Equal(CoverPicture.Designed, view.Picture);
                Assert.True(CoverBitmaps.BlankRejected > rejected);

                // a real capture goes in the window, whole, with the lettering on the band below it
                File.WriteAllBytes(title, PngWriter.Write(MainWindowSupport.Stripes(240 * 160 * 3), 240, 160));
                LoadCovers([view]);
                Assert.Equal(CoverPicture.Title, view.Picture);
                Assert.True(Assert.Single(view.GetVisualDescendants().OfType<DesignedCover>()).HasCapture);

                // the player's own art: whole, no designed cover, no text over it
                File.WriteAllBytes(CustomCover.PathFor(root, entry), PngWriter.Write(MainWindowSupport.Stripes(200 * 300 * 3), 200, 300));
                LoadCovers([view]);
                Assert.Equal(CoverPicture.Custom, view.Picture);
                Assert.Empty(view.GetVisualDescendants().OfType<DesignedCover>());
                host.Close();
            }
            finally
            {
                Directory.Delete(root, true);
            }

            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task TypeLookEmblemDrawsOriginalGeometricCrestWithZeroPokeBallShapesAcrossThemes()
    {
        await Session.Dispatch(() =>
        {
            string[] allTypes =
            [
                "Normal", "Fighting", "Flying", "Poison", "Ground", "Rock", "Bug", "Ghost", "Steel",
                "Fire", "Water", "Grass", "Electric", "Psychic", "Ice", "Dragon", "Dark", "Fairy",
            ];

            foreach (var theme in new[] { ThemeChoice.Dark, ThemeChoice.Light, ThemeChoice.HighContrast })
            {
                var panel = new StackPanel();
                foreach (var type in allTypes)
                {
                    panel.Children.Add(TypeLook.Emblem(type, SpriteImages.PartyFrontMin));
                }

                var host = new Window { Content = panel, Width = 300, Height = 1800 };
                Ui.ApplyTheme(Avalonia.Application.Current!, theme);
                host.Show();
                host.UpdateLayout();

                foreach (var emblem in panel.Children.OfType<Grid>())
                {
                    Assert.Equal("TypeEmblem", emblem.Name);
                    Assert.Empty(emblem.GetVisualDescendants().OfType<Avalonia.Controls.Shapes.Ellipse>());
                    Assert.Empty(emblem.GetVisualDescendants().OfType<Avalonia.Controls.Shapes.Rectangle>());
                    Assert.Empty(emblem.GetVisualDescendants().OfType<TextBlock>());
                    var paths = emblem.GetVisualDescendants().OfType<Avalonia.Controls.Shapes.Path>().ToList();
                    Assert.Equal(2, paths.Count);
                    Assert.NotNull(paths[0].Stroke);
                    Assert.True(paths[1].Fill is not null || paths[1].Stroke is not null);
                }

                host.Close();
            }

            Ui.ApplyTheme(Avalonia.Application.Current!, ThemeChoice.Dark);
            return Task.CompletedTask;
        }, CancellationToken.None);
    }
}
