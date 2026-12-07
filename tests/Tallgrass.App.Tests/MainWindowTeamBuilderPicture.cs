using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.VisualTree;
using Tallgrass.Core;
using Xunit;
using static Tallgrass.App.Tests.VaultViewSupport;
using static Tallgrass.App.Tests.TeamBuilderViewSupport;
using static Tallgrass.App.Tests.MainWindowQaPicturesSupport;
using static Tallgrass.App.Tests.MainWindowProfilesPictureSupport;

namespace Tallgrass.App.Tests;

/// <summary>Task LF3-1b: pictures of the Team builder with a filled pool and a two-Pokemon team (the real-window run has no Pokemon in its
/// library, so it only shows the empty state). Written to test-results/visual/lf3-1b-team-builder-*.png (copied into artifacts/LF3-1b/after by
/// hand); nothing is compared. Headless renders, not real-window captures. Runs on the shared headless session.
/// V144-5: rows carry box icons read from the Emerald dump in test-games when it is there (as AFilledVaultPageShowsBoxIconsFromAGen3Rom).</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed partial class MainWindowTeamBuilderPictureTests : HeadlessTestBase
{
    [Fact]
    public async Task TheTeamBuilderIsPicturedWithAPoolAndATeam()
    {
        await Session.Dispatch(async () =>
        {
            var (library, _, _) = Scratch();
            SpriteImages? sprites = null;
            var zip = Directory.GetFiles(Path.Combine(RepoRootDir(), "test-games"), "Pokemon - Emerald*.zip").FirstOrDefault();
            if (zip is not null)
            {
                var rom = Path.Combine(library, "emerald-test.gba");
                using (var archive = System.IO.Compression.ZipFile.OpenRead(zip))
                {
                    System.IO.Compression.ZipFileExtensions.ExtractToFile(archive.Entries.First(e => e.Name.EndsWith(".gba", StringComparison.OrdinalIgnoreCase)), rom);
                }

                sprites = new SpriteImages(new SpriteLibrary(Path.Combine(Path.GetDirectoryName(library)!, "sprite-cache"), [(rom, "0123456789ABCDEF")]));
            }

            var view = await NewTeamBuilder(library, sprites);
            view.AddFromPool(0);
            view.AddFromPool(1);
            var outDir = QaOutDir();
            foreach (var (look, variant) in new[] { ("dark", Avalonia.Styling.ThemeVariant.Dark), ("light", Avalonia.Styling.ThemeVariant.Light) })
            {
                foreach (var width in ProfilePictureWidths)
                {
                    var host = new StackPanel { Margin = new Avalonia.Thickness(24) };
                    host.Children.Add(view);
                    var window = new Window { Width = width, Height = 1400, Content = new ScrollViewer { Content = host } };
                    window.RequestedThemeVariant = variant;
                    window.Show();
                    if (sprites is not null)
                    {
                        await sprites.Idle(); // V144-1: icons load off the UI thread
                        window.UpdateLayout(); // V200-19 LF B1: the filled front slots measure on the next pass
                        Assert.NotEmpty(view.GetVisualDescendants().OfType<PixelImage>());
                        // V200-19 LF B1 (look rule 11): pool and team rows draw the front picture at a whole-number scale, at least 96 epx.
                        var rowIcons = view.GetVisualDescendants().OfType<ListBox>().SelectMany(l => l.GetVisualDescendants().OfType<PixelImage>())
                            .Where(p => p.IsEffectivelyVisible && p.Bounds.Width > 0)
                            .Select(p => (W: p.Bounds.Width, H: p.Bounds.Height, Px: p.Source is Avalonia.Media.Imaging.Bitmap b ? b.PixelSize : default)).ToList(); // one row is not laid out yet
                        Assert.NotEmpty(rowIcons);
                        // LF D5: the front is trimmed to the Pokemon's own pixels, so the whole-number scale is of its own size, not of a 64 px frame.
                        Assert.All(rowIcons, r => Assert.True(Math.Max(r.W, r.H) >= SpriteImages.PartyFrontMin && r.Px.Width > 0 && r.W % r.Px.Width == 0 && r.W / r.Px.Width == r.H / r.Px.Height,
                            $"row picture {r.W}x{r.H} epx of {r.Px.Width}x{r.Px.Height} px"));
                    }

                    var file = Path.Combine(outDir, $"lf3-1b-team-builder-{look}-{width}.png");
                    SaveQaFrame(window, file);
                    host.Children.Clear();
                    window.Close();
                    Assert.True(new FileInfo(file).Length > 8000);
                }
            }
            return 0; // a value makes this Dispatch<Task<int>>: awaited (a plain async lambda binds to Dispatch(Action) = async void, never awaited)
        }, CancellationToken.None);
    }
}
