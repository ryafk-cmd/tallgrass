using Avalonia.Controls;
using Avalonia.VisualTree;
using Tallgrass.Core;
using Xunit;
using static Tallgrass.App.Tests.MainWindowQaPicturesSupport;

namespace Tallgrass.App.Tests;

/// <summary>Task V115-13e (D-25): the four App dialog windows share one template (Border.dialog, an h2 title with an icon, a primary
/// button and a ghost Cancel). Each is shown, checked and written to test-results/visual/dialog-*.png in Dark and Light.</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed partial class MainWindowDialogsTests : HeadlessTestBase
{
    [Fact]
    public async Task EveryDialogWindowUsesTheSharedDialogTemplate()
    {
        var outDir = QaOutDir();
        await Session.Dispatch(() =>
        {
            var imported = new DateTimeOffset(2026, 10, 1, 9, 0, 0, TimeSpan.Zero);
            var games = new[]
            {
                new LibraryEntry(GameSystem.GameBoyColor, "Pokémon Crystal Version", "BYTE", "USA", 2, "c.gbc", "aa", imported, "c.gbc"),
                new LibraryEntry(GameSystem.GameBoyAdvance, "Pokémon Emerald Version", "BPEE", "USA", 3, "e.gba", "bb", imported, "e.gba"),
            };
            var presets = new[] { new RandomizerPreset("Standard", "standard.rnqs"), new RandomizerPreset("Hard mode", "hard.rnqs") };
            var library = QaSampleLibrary(ThemeChoice.Dark);

            (string Name, Func<Window> Make, string Primary)[] dialogs =
            [
                ("save-sync", () => new SaveSyncWindow(library, () => false), "Close"),
                ("save-carry", () => new SaveCarryWindow(SaveVerdict.Unknown, "Crystal Legacy 1.1 is out."), "Copy my save across"),
                ("randomizer", () => new RandomizerWindow(games, presets), "Randomize"),
                ("base-picker", () => new BasePickerWindow("fix.ips", games), "Patch this game"),
                ("apply-anyway", () => new ApplyAnywayWindow("Crystal Plus.bps", "This patch was made for Pokémon Crystal (Rev 1) (CRC32 3358E30A).", "Pokémon Crystal Version"), "Apply anyway"),
                ("bsp-menu", () => new BspMenuWindow("pokeprism.bsp", PrismQuestion, ["Release ROM", "Debug ROM", "GBS file"]), "Release ROM"),
            ];

            foreach (var theme in new[] { ThemeChoice.Dark, ThemeChoice.Light })
            {
                Ui.ApplyTheme(Avalonia.Application.Current!, theme);
                foreach (var (name, make, primary) in dialogs)
                {
                    var window = make();
                    window.Show();
                    var shell = Assert.Single(window.GetVisualDescendants().OfType<Border>(), b => b.Classes.Contains("dialog"));
                    Assert.Equal(24, shell.Padding.Left);
                    var buttons = window.GetVisualDescendants().OfType<Button>().ToList();
                    Assert.Contains(buttons, b => b.Classes.Contains("primary") && Equals(b.Content, primary));
                    Assert.False(window.CanResize);
                    var picture = Path.Combine(outDir, $"dialog-{name}-{theme.ToString().ToLowerInvariant()}.png");
                    SaveQaFrame(window, picture);
                    Assert.True(new FileInfo(picture).Length > 3000, $"{name} looks blank");
                    window.Close();
                }
            }

            Ui.ApplyTheme(Avalonia.Application.Current!, ThemeChoice.Dark);
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public void AGamePickerRowShowsTheRegionOnceEvenWhenTheTitleAlreadyEndsWithIt()
    {
        var imported = new DateTimeOffset(2026, 10, 1, 9, 0, 0, TimeSpan.Zero);
        LibraryEntry Game(string title, string region) => new(GameSystem.GameBoy, title, "", region, 1, "g.gb", "", imported, "g.gb");
        Assert.Equal("Pocket Monsters Green (Japan)", BasePickerWindow.Label(Game("Pocket Monsters Green (Japan)", "Japan")));
        Assert.Equal("Pokémon Crystal Version (USA)", BasePickerWindow.Label(Game("Pokémon Crystal Version", "USA")));
        Assert.Equal("Pokémon Red Version", BasePickerWindow.Label(Game("Pokémon Red Version", "")));
    }

    /// <summary>The real Pokémon Prism 0.95 text before its menu (seen through Player --apply-patch, V183-3).</summary>
    private const string PrismQuestion = "*** Pokémon Prism patch (version 0.95, build 0254) ***\nDetected base: Pokémon Crystal v1.0\nSelect the file you want to build:";

    [Fact]
    public async Task TheBspMenuDialogAsksThePatchsOwnQuestionWithOneButtonPerOption()
    {
        await Session.Dispatch(async () =>
        {
            var owner = new Window();
            owner.Show();

            async Task<int?> Pick(Func<BspMenuWindow, Button> which)
            {
                var dialog = new BspMenuWindow("pokeprism.bsp", PrismQuestion, ["Release ROM", "Debug ROM", "GBS file"]);
                var shown = dialog.ShowDialog<int?>(owner);
                which(dialog).RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
                return await shown;
            }

            var probe = new BspMenuWindow("pokeprism.bsp", PrismQuestion, ["Release ROM", "Debug ROM", "GBS file"]);
            probe.Show();
            Assert.Contains(probe.GetVisualDescendants().OfType<TextBlock>(), t => t.Classes.Contains("h2") && t.Text == "Select the file you want to build:");
            var text = probe.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "BspMenuText");
            Assert.Equal("*** Pokémon Prism patch (version 0.95, build 0254) ***\nDetected base: Pokémon Crystal v1.0", text.Text);
            var options = probe.GetVisualDescendants().OfType<StackPanel>().Single(p => p.Name == "BspMenuOptions").Children.OfType<Button>().ToList();
            Assert.Equal(["Release ROM", "Debug ROM", "GBS file"], options.Select(b => (string)b.Content!));
            Assert.True(options[0].IsDefault);
            Assert.True(probe.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "BspMenuCancelButton").IsCancel);
            probe.Close();

            Button Option(BspMenuWindow w, string label) =>
                w.GetVisualDescendants().OfType<Button>().Single(b => Equals(b.Content, label));
            Assert.Equal(1, await Pick(w => Option(w, "Debug ROM")));
            Assert.Equal(0, await Pick(w => Option(w, "Release ROM")));
            Assert.Null(await Pick(w => w.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "BspMenuCancelButton")));

            // No text at all still gets a heading.
            var bare = new BspMenuWindow("x.bsp", "", ["A"]);
            bare.Show();
            Assert.Contains(bare.GetVisualDescendants().OfType<TextBlock>(), t => t.Classes.Contains("h2") && t.Text == BspMenuWindow.FallbackHeading);
            bare.Close();
            owner.Close();
            return 0; // a value makes this the awaited overload (a plain async lambda is async void)
        }, CancellationToken.None);
    }
}
