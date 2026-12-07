using Avalonia.Controls;
using Avalonia.LogicalTree;
using Tallgrass.Core;
using Xunit;
using static Tallgrass.App.Tests.VaultViewSupport;
using static Tallgrass.App.Tests.MainWindowBreedingSupport;
using static Tallgrass.App.Tests.MainWindowQaPicturesSupport;
using static Tallgrass.App.Tests.TeamBuilderViewSupport;

namespace Tallgrass.App.Tests;

/// <summary>Task V150-4: the team picture (a 1600 x 900 PNG of up to six Pokémon, saved on this PC). Comfort only: Team builder > Team >
/// "Save team picture" and a game page's Options > "Team picture". Runs on the shared headless session.</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed partial class MainWindowTeamPictureTests : HeadlessTestBase
{
    private static readonly int[] TeamPictureWidths = [1100, 1280];

    private static (int Width, int Height) PngSize(byte[] png)
    {
        Assert.Equal([0x89, (byte)'P', (byte)'N', (byte)'G'], png[..4]);
        return ((png[16] << 24) | (png[17] << 16) | (png[18] << 8) | png[19], (png[20] << 24) | (png[21] << 16) | (png[22] << 8) | png[23]);
    }

    /// <summary>Six Hoenn Pokémon with a nickname, a shiny, a long name and one member with no moves (an unreadable pool entry).</summary>
    private static TeamPictureModel SeededTeamPicture(int members = 6) => new("Hoenn champions", "From Pokemon Emerald and Pokemon Ruby",
    new TeamPictureMember[]
    {
        new(254, "Sceptile", "Sceptile", 52, false, ["Grass"], ["Leaf Blade", "Dragon Claw", "Earthquake", "Crunch"]),
        new(282, "Mirabelle", "Gardevoir", 50, true, ["Psychic"], ["Psychic", "Calm Mind", "Thunderbolt", "Hypnosis"]),
        new(376, "Metagross", "Metagross", 55, false, ["Steel", "Psychic"], ["Meteor Mash", "Earthquake", "Psychic", "Explosion"]),
        new(373, "Salamence", "Salamence", 54, false, ["Dragon", "Flying"], ["Dragon Claw", "Fly", "Flamethrower", "Rock Slide"]),
        new(350, "Milotic", "Milotic", 48, false, ["Water"], ["Surf", "Ice Beam", "Recover", "Toxic"]),
        new(25, "Pikachu", "Pikachu", 0, false, [], []),
    }[..members],new DateTimeOffset(2026, 10, 17, 9, 0, 0, TimeSpan.FromHours(11)));

    [Fact]
    public async Task TheTeamPictureIsA1600By900PngAndIsPictured()
    {
        await Session.Dispatch(async () =>
        {
            var (library, _, _) = Scratch();
            var sprites = EmeraldSprites(library);
            var outDir = Directory.CreateDirectory(Path.Combine(RepoRootDir(), "artifacts", "V150-4", "after")).FullName;
            foreach (var (count, tag) in new[] { (6, "six"), (4, "four"), (2, "two") })
            {
                var png = await TeamCardRenderer.RenderAsync(SeededTeamPicture(count), sprites);
                Assert.Equal((TeamCardRenderer.Width, TeamCardRenderer.Height), PngSize(png));
                Assert.True(png.Length > 20000);
                await File.WriteAllBytesAsync(Path.Combine(outDir, $"team-picture-{tag}.png"), png);
            }

            // No sprites at all (no Gen 3 game in the library) still draws every tile, with a disc in place of the sprite.
            Assert.Equal((1600, 900), PngSize(TeamCardRenderer.Render(SeededTeamPicture())));

            // The Team card with its new button row, at 1100 and 1280 wide, Dark and Light (headless renders: the real-window library has no Pokémon).
            var view = new TeamBuilderView(library, new LibraryImporter(library).ReadManifest(), Gen1, sprites: sprites,
                savePicture: (_, name) => Task.FromResult("Saved to C:\\Users\\you\\Pictures\\Tallgrass\\" + name));
            await view.Ready;
            view.AddFromPool(0);
            view.AddFromPool(1);
            await view.SavePictureAsync();
            Assert.Contains(view.AllTexts, t => t.StartsWith("Saved to ", StringComparison.Ordinal));
            foreach (var (look, variant) in new[] { ("dark", Avalonia.Styling.ThemeVariant.Dark), ("light", Avalonia.Styling.ThemeVariant.Light) })
            {
                foreach (var width in TeamPictureWidths)
                {
                    var host = new StackPanel { Margin = new Avalonia.Thickness(24) };
                    host.Children.Add(view);
                    var window = new Window { Width = width, Height = 1400, Content = new ScrollViewer { Content = host } };
                    window.RequestedThemeVariant = variant;
                    window.Show();
                    if (sprites is not null)
                    {
                        await sprites.Idle();
                    }

                    var file = Path.Combine(outDir, $"team-builder-{look}-{width}.png");
                    SaveQaFrame(window, file);
                    host.Children.Clear();
                    window.Close();
                    Assert.True(new FileInfo(file).Length > 8000);
                }
            }

            return 0; // a value makes this the awaited overload (a plain async lambda is async void)
        }, CancellationToken.None);
    }

    [Fact]
    public async Task TheTeamBuilderSavesATeamPictureOnlyWithComfortOn()
    {
        await Session.Dispatch(async () =>
        {
            var (library, _, _) = Scratch();

            // Off (Classic, the default): no button at all.
            var classic = await NewTeamBuilder(library);
            Assert.DoesNotContain(classic.GetLogicalDescendants().OfType<Button>(), b => b.Name == "SaveTeamPicture");

            // On: the button is there, disabled while the team is empty, and saving hands a 1600 x 900 PNG and a file name to the page.
            var saved = new List<(byte[] Png, string Name)>();
            var view = new TeamBuilderView(library, new LibraryImporter(library).ReadManifest(), Gen1,
                savePicture: (png, name) => { saved.Add((png, name)); return Task.FromResult("Saved to " + name); });
            await view.Ready;
            var button = view.GetLogicalDescendants().OfType<Button>().Single(b => b.Name == "SaveTeamPicture");
            Assert.False(button.IsEnabled);
            view.AddFromPool(0);
            view.AddFromPool(1);
            Assert.True(button.IsEnabled);

            await view.SavePictureAsync();
            var (png, name) = Assert.Single(saved);
            Assert.Equal((1600, 900), PngSize(png));
            Assert.EndsWith(".png", name, StringComparison.Ordinal);
            Assert.Contains(view.AllTexts, t => t.StartsWith("Saved to ", StringComparison.Ordinal));
            Assert.True(button.IsEnabled);
            return 0; // a value makes this the awaited overload (a plain async lambda is async void)
        }, CancellationToken.None);
    }

    [Fact]
    public async Task TheGamePageTeamPictureWritesThePartyToThePickedFolderForEveryPlayer()
    {
        await Session.Dispatch(async () =>
        {
            var (library, _, _) = Scratch();
            new AppPrefsStore(library).Choose(PlayStyle.Classic, "");
            var classic = new MainWindow(library, _ => { });
            classic.Show();
            classic.SelectCard(0);
            Assert.Contains("Team picture", classic.GameOptionLabels); // V200-6: always on, for Classic too
            classic.Close();

            new AppPrefsStore(library).Choose(PlayStyle.Comfortable, "");
            var outDir = Path.Combine(Path.GetDirectoryName(library)!, "team-out");
            var revealed = new List<string>();
            var window = new MainWindow(library, _ => { }) { RevealFile = revealed.Add, JourneyCardFolderPicker = () => Task.FromResult<string?>(null) };
            window.Show();
            window.SelectCard(0);
            Assert.Contains("Team picture", window.GameOptionLabels);
            var red = new LibraryImporter(library).ReadManifest().Single(e => e.Title.Contains("RED", StringComparison.OrdinalIgnoreCase));

            // Cancelling the folder writes nothing and says so.
            Assert.Contains("no folder chosen", await window.CreateTeamPictureAsync(red), StringComparison.Ordinal);
            Assert.Empty(revealed);

            // A picked folder gets the party (Charmander, Pidgey) as a 1600 x 900 PNG, shown in Explorer; a second never overwrites the first.
            window.JourneyCardFolderPicker = () => Task.FromResult<string?>(outDir);
            Assert.Contains("Saved to", await window.CreateTeamPictureAsync(red), StringComparison.Ordinal);
            var file = Assert.Single(Directory.GetFiles(outDir, "*.png"));
            Assert.Equal(file, Assert.Single(revealed));
            Assert.Equal((1600, 900), PngSize(await File.ReadAllBytesAsync(file)));
            await window.CreateTeamPictureAsync(red);
            Assert.Equal(2, Directory.GetFiles(outDir, "*.png").Length);

            // The Comfort Team builder carries the button too.
            window.ToggleTeamBuilder();
            await window.TeamBuilderScreen!.Ready;
            Assert.Contains(window.TeamBuilderScreen.GetLogicalDescendants().OfType<Button>(), b => b.Name == "SaveTeamPicture");
            window.Close();
            return 0; // a value makes this the awaited overload (a plain async lambda is async void)
        }, CancellationToken.None);
    }
}
