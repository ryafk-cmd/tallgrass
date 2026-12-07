using Avalonia.VisualTree;
using Avalonia.Controls;
using Tallgrass.Core;
using Xunit;
using static Tallgrass.App.Tests.VaultViewSupport;
using static Tallgrass.App.Tests.MainWindowQaPicturesSupport;

namespace Tallgrass.App.Tests;

/// <summary>Task V17-4e2: the Collection grid on an input built in code (Charmander shiny in Red, Pikachu in Red's box and in the Vault,
/// Bulbasaur caught-but-gone in Red, Chikorita held in Crystal). Runs on the shared headless session.</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed partial class CollectionGridViewTests : HeadlessTestBase
{
    private static LivingDexInput CollectionInput() => new(
        [
            new DexHolding(4, true, true, "Red", 12, "Hardy", "ASH", "Party slot 1"),
            new DexHolding(25, false, true, "Red", 5, "Jolly", "ASH", "Box 1, slot 2"),
            new DexHolding(25, false, true, "Vault", 7, null, "RED", "Vault"),
            new DexHolding(152, false, true, "Crystal", 8, "Calm", "GOLD", "Party slot 1"),
        ],
        [
            new DexCaught("Red", new HashSet<int> { 1, 4, 25 }, 151),
            new DexCaught("Crystal", new HashSet<int> { 152 }, 251),
        ]);

    [Fact]
    public async Task TheCollectionGridShowsBoxOneAndTheFirstSpeciesDetail()
    {
        await Session.Dispatch(() =>
        {
            var view = new CollectionGridView(CollectionInput());

            Assert.Equal("Box 1", view.BoxName);
            Assert.Equal("#001 to #030", view.BoxRange);
            Assert.Equal(30, view.CellCount);
            Assert.Equal("Bulbasaur", view.CellNames[0]);
            Assert.Equal("3 / 649 caught", view.RingText);
            Assert.False(view.ResetVisible);
            // Bulbasaur: caught in Red, held nowhere.
            Assert.Contains("Bulbasaur was caught in Red, but no save or the Vault holds it now.", view.DetailTexts);
            Assert.Contains("Can be held in", view.DetailTexts);
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task TheCollectionDetailHasMoveToExportAndPkhexButtonsForAHeldPokemonOnly()
    {
        await Session.Dispatch(() =>
        {
            var moved = new List<DexHolding>();
            var view = new CollectionGridView(CollectionInput(), Path.Combine(Path.GetTempPath(), "tallgrass-no-library"), () => "", moved.Add);

            Assert.DoesNotContain("CollectionExport", view.ActionButtons); // #001 Bulbasaur: caught, not held
            view.PickCell(24); // Pikachu: best holding is the Vault copy
            Assert.Equal(["CollectionMoveTo", "CollectionExport", "CollectionPkhex"], view.ActionButtons);

            view.PressAction("CollectionMoveTo");
            Assert.Equal("Vault", Assert.Single(moved).Where);

            view.PressAction("CollectionPkhex"); // no PKHeX.exe path set: the status line says how
            Assert.Equal(CollectionExport.NeedsPathMessage, view.ActionStatus);

            view.PressAction("CollectionExport"); // the test holding carries no data, so the status says why instead of writing
            Assert.Contains("cannot be exported", view.ActionStatus);
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task TheCollectionGridDetailShowsLevelNatureOtAndWhereAPokemonLives()
    {
        await Session.Dispatch(() =>
        {
            var view = new CollectionGridView(CollectionInput());
            view.PickCell(24); // #025 Pikachu: the Vault copy (level 7) outranks Red's box copy (level 5), Red is "also in"

            Assert.Contains("Pikachu", view.DetailTexts);
            Assert.Contains("Lives in", view.DetailTexts);
            Assert.Contains("Vault", view.DetailTexts);
            Assert.Contains("Also in Red", view.DetailTexts);
            view.PickCell(3); // #004 Charmander: Red's party, nature Hardy, OT ASH
            Assert.Contains("Hardy", view.DetailTexts);
            Assert.Contains("ASH", view.DetailTexts);
            Assert.Contains("Party slot 1", view.DetailTexts);
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task TheCollectionGridFiltersByShinyMissingGenerationAndSaveAndResets()
    {
        await Session.Dispatch(() =>
        {
            var view = new CollectionGridView(CollectionInput());

            view.SetSwitches(shiny: true, missing: false);
            Assert.Equal(1, view.CellCount);
            Assert.Equal("Charmander", view.CellNames[0]);
            Assert.True(view.ResetVisible);
            Assert.Contains("★ Shiny", view.DetailTexts);

            view.Reset();
            Assert.Equal(30, view.CellCount);
            Assert.False(view.ResetVisible);

            view.SetSwitches(shiny: false, missing: true);
            Assert.DoesNotContain("Charmander", view.CellNames);
            Assert.Contains("Bulbasaur", view.CellNames);

            view.Reset();
            view.PickGeneration(2, true);
            Assert.Equal("#152 to #181", view.BoxRange);
            Assert.Equal("Chikorita", view.CellNames[0]);

            view.Reset();
            view.PickSave("Crystal");
            Assert.Equal("1 / 251 caught", view.RingText);
            view.NextBox();
            Assert.Equal("Box 2", view.BoxName);
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task TheCollectionGridSaysNothingMatchesWhenTheFiltersLeaveNothing()
    {
        await Session.Dispatch(() =>
        {
            var view = new CollectionGridView(CollectionInput());
            view.PickGeneration(5, true);
            view.SetSwitches(shiny: true, missing: false);

            Assert.Equal(0, view.CellCount);
            Assert.Contains("Pick another generation or save, or reset the filters.", view.DetailTexts);
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task TheCollectionHubOpensTheGridAndClosesItOnLeaving()
    {
        await Session.Dispatch(async () =>
        {
            var (scratch, _, _) = Scratch();
            var counted = new MainWindow(scratch, _ => { });
            counted.Show();
            counted.GoTo(AppPage.Pokemon);
            await counted.HubCountsReady;
            Assert.Equal("Empty: deposit your first Pokémon", counted.NavCount("VaultCount"));
            Assert.Equal("No teams saved yet", counted.NavCount("TeamBuilderCount"));
            Assert.Contains("species", counted.NavCount("LivingDexCount"));
            counted.Close();

            var dir = Directory.CreateTempSubdirectory("tallgrass-collection-window-").FullName;
            var window = new MainWindow(Path.Combine(dir, "library"), _ => { });
            window.Show();
            window.GoTo(AppPage.Pokemon);
            Assert.NotNull(window.CollectionPage);
            await window.CollectionPage!.Ready;
            Assert.Equal(0, window.CollectionPage.CellCount); // an empty library shows the "Nothing to count yet" line instead of a grid

            window.GoTo(AppPage.Home);
            Assert.Null(window.CollectionPage);
            window.Close();
            return 0; // a value makes this the awaited overload (a plain async lambda is async void)
        }, CancellationToken.None);
    }

    /// <summary>LF2-10 (ESC-7 item 2): the populated box grid at 1100 wide in Dark and Light, saved for a look (generation chips, box title and
    /// chevron, "?" plates). The empty-library baseline never draws the grid.</summary>
    [Fact]
    public async Task ThePopulatedBoxGridIsDrawnAt1100InBothLooks()
    {
        await Session.Dispatch(() =>
        {
            foreach (var look in (string[])["dark", "light"])
            {
                var view = new CollectionGridView(CollectionInput());
                var window = new Window { Width = 1100, Height = 800, Content = new ScrollViewer { Content = view, Padding = new Avalonia.Thickness(40) } };
                window.RequestedThemeVariant = look == "dark" ? Avalonia.Styling.ThemeVariant.Dark : Avalonia.Styling.ThemeVariant.Light;
                window.Show();
                var path = QaOutDir() + "/collection-grid-1100-" + look + ".png";
                SaveQaFrame(window, path);
                // V145-6: every species name is drawn whole inside its cell ("Bulbasaur", not "Bulba...") at 1100.
                foreach (var cell in view.GetVisualDescendants().OfType<Button>().Where(b => b.Name?.StartsWith("Cell", StringComparison.Ordinal) == true))
                {
                    var name = cell.GetVisualDescendants().OfType<TextBlock>().First(t => t.Text is { Length: > 3 } && !t.Text.All(char.IsDigit));
                    Assert.Equal(Avalonia.Media.TextTrimming.None, name.TextTrimming);
                    var right = Avalonia.VisualExtensions.TranslatePoint(name, new Avalonia.Point(name.Bounds.Width, 0), cell);
                    Assert.True(right is { } p && p.X <= cell.Bounds.Width - 8, $"{name.Text} runs past its cell ({right?.X:F0} of {cell.Bounds.Width:F0})");
                }
                window.Close();
                Assert.True(new FileInfo(path).Length > 8000);
            }
        }, CancellationToken.None);
    }

    /// <summary>Task V115-S1: the grid with pictures from a real Emerald dump in Ryan's test-games folder (skipped when it is absent):
    /// every cell of box 1 gets a picture (a flat silhouette where the species is missing) and the detail shows the front picture.</summary>
    [Fact]
    public async Task TheCollectionGridShowsPicturesFromAGen3Rom()
    {
        var zip = Directory.GetFiles(Path.Combine(RepoRootDir(), "test-games"), "Pokemon - Emerald*.zip").FirstOrDefault();
        if (zip is null)
        {
            return;
        }

        await Session.Dispatch(() =>
        {
            var dir = Path.Combine(Path.GetTempPath(), "tallgrass-collection-sprites-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            var rom = Path.Combine(dir, "emerald-test.gba");
            using (var archive = System.IO.Compression.ZipFile.OpenRead(zip))
            {
                System.IO.Compression.ZipFileExtensions.ExtractToFile(archive.Entries.First(e => e.Name.EndsWith(".gba", StringComparison.OrdinalIgnoreCase)), rom);
            }

            var sprites = new SpriteImages(new SpriteLibrary(Path.Combine(dir, "cache"), [(rom, "0123456789ABCDEF")]));
            var view = new CollectionGridView(CollectionInput(), sprites: sprites);
            var window = new Window { Width = 1280, Height = 860, Content = new ScrollViewer { Content = view, Padding = new Avalonia.Thickness(24) } };
            window.RequestedThemeVariant = Avalonia.Styling.ThemeVariant.Dark;
            window.Show();
            var missing = QaOutDir() + "/collection-sprites-missing-1280-dark.png";
            SaveQaFrame(window, missing);
            view.PickCell(3); // Charmander: held, shiny
            var held = QaOutDir() + "/collection-sprites-held-1280-dark.png";
            SaveQaFrame(window, held);
            var pictures = view.GetVisualDescendants().OfType<PixelImage>().Count();
            var widths = view.GetVisualDescendants().OfType<PixelImage>().Select(p => p.Width).ToList();
            window.Close();
            try
            {
                Directory.Delete(dir, true);
            }
            catch (IOException)
            {
                // scratch only
            }

            Assert.Equal(31, pictures); // 30 cells plus the detail
            Assert.Equal(128, widths.Max()); // V172-3: the detail's 64 px front at 2x, no longer 1x in an 84 slot
            Assert.Equal(30, widths.Count(w => w == 64)); // the 32 px box icons at 2x
            Assert.True(new FileInfo(missing).Length > 8000);
            Assert.True(new FileInfo(held).Length > 8000);
        }, CancellationToken.None);
    }

    /// <summary>V172-3: a fitted pixel picture rounds its whole multiple down (never outgrows its slot); the default rounds to nearest.</summary>
    [Fact]
    public async Task AFittedPixelImageNeverOutgrowsItsSlot()
    {
        await Session.Dispatch(() =>
        {
            var bitmap = new Avalonia.Media.Imaging.WriteableBitmap(new Avalonia.PixelSize(64, 64), new Avalonia.Vector(96, 96),
                Avalonia.Platform.PixelFormat.Bgra8888, Avalonia.Platform.AlphaFormat.Premul);
            var fitted = new PixelImage(bitmap, 120, fit: true);
            var nearest = new PixelImage(bitmap, 120);
            var window = new Window { Width = 400, Height = 300, Content = new StackPanel { Children = { fitted, nearest } } };
            window.Show();
            var (a, b) = (fitted.Width, nearest.Width);
            window.Close();

            Assert.Equal(64, a);
            Assert.Equal(128, b);
        }, CancellationToken.None);
    }

    /// <summary>V175-RL minor 3: a "room" pixel picture takes the largest whole multiple (up to what it wants) that fits the offered width and falls back to 1x in a narrow one.
    /// The headless window renders at scale 1 only, so a fractional scale (125 %) is not reachable here; it is the same arithmetic with scale in the divisor.</summary>
    [Fact]
    public async Task ARoomPixelImageTakesTheLargestWholeMultipleThatFitsAndFallsBackToOneTimes()
    {
        await Session.Dispatch(() =>
        {
            var bitmap = new Avalonia.Media.Imaging.WriteableBitmap(new Avalonia.PixelSize(32, 32), new Avalonia.Vector(96, 96),
                Avalonia.Platform.PixelFormat.Bgra8888, Avalonia.Platform.AlphaFormat.Premul);
            var widths = new List<double>();
            foreach (var offered in new double[] { 200, 64, 63, 40, 32 })
            {
                var picture = new PixelImage(bitmap, 64, room: true);
                var window = new Window { Width = 400, Height = 300, Content = new Border { Width = offered, Child = picture } };
                window.Show();
                widths.Add(picture.Bounds.Width);
                window.Close();
            }

            Assert.Equal([64.0, 64.0, 32.0, 32.0, 32.0], widths);
        }, CancellationToken.None);
    }

    /// <summary>V200-19 LF5 H3c: siblings in a <see cref="PixelGroup"/> (a Vault party row) share one whole multiple, the largest at which
    /// every one fits the 160 epx slot, and keep the 96 epx least size: alone a 42 px front draws 3x and a 32 px one 4x (128 epx asked);
    /// together both draw 3x (126 and 96). A picture decoded later joins and its siblings are rescaled. Headless renders at scale 1.</summary>
    [Fact]
    public async Task PicturesInAPixelGroupShareTheLargestMultipleAtWhichAllFit()
    {
        await Session.Dispatch(() =>
        {
            static Avalonia.Media.Imaging.WriteableBitmap Front(int w, int h) => new(new Avalonia.PixelSize(w, h), new Avalonia.Vector(96, 96),
                Avalonia.Platform.PixelFormat.Bgra8888, Avalonia.Platform.AlphaFormat.Premul);
            var (tall, small) = (Front(32, 42), Front(30, 32));
            var aloneTall = new PixelImage(tall, SpriteImages.PartyFrontSize, fit: true, min: SpriteImages.PartyFrontMin);
            var aloneSmall = new PixelImage(small, SpriteImages.PartyFrontSize, fit: true, min: SpriteImages.PartyFrontMin);
            var group = new PixelGroup(SpriteImages.PartyFrontSlot);
            var groupSmall = new PixelImage(small, SpriteImages.PartyFrontSize, fit: true, min: SpriteImages.PartyFrontMin, group: group);
            var row = new StackPanel { Orientation = Avalonia.Layout.Orientation.Horizontal, Children = { aloneTall, aloneSmall, groupSmall } };
            var window = new Window { Width = 900, Height = 300, Content = row };
            window.Show();
            var smallBeforeTallJoins = groupSmall.Height; // alone in its group: floor(160 / 32) = 5x
            var groupTall = new PixelImage(tall, SpriteImages.PartyFrontSize, fit: true, min: SpriteImages.PartyFrontMin, group: group);
            row.Children.Add(groupTall); // decoded later
            var sizes = new[] { aloneTall, aloneSmall, groupSmall, groupTall }.Select(p => (p.Width, p.Height)).ToList();
            window.Close();

            Assert.Equal([(96.0, 126.0), (120.0, 128.0), (90.0, 96.0), (96.0, 126.0)], sizes);
            Assert.Equal(160, smallBeforeTallJoins);
            Assert.Equal(2, group.Members.Count);
        }, CancellationToken.None);
    }
}
