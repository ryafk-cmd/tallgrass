using Avalonia.Controls;
using Avalonia.LogicalTree;
using Tallgrass.Core;
using Xunit;
using static Tallgrass.App.Tests.MainWindowComfortSupport;
using static Tallgrass.App.Tests.MainWindowOverridesSupport;
using static Tallgrass.App.Tests.MainWindowNotesSupport;
using static Tallgrass.App.Tests.MainWindowSupport;
using static Tallgrass.App.Tests.MainWindowQaPicturesSupport;

namespace Tallgrass.App.Tests;

/// <summary>Task V120-4: the Game page's "This game's controls and screen" card (plans/V120-1.md section 2).</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed partial class MainWindowOverridesTests : HeadlessTestBase
{
    [Fact]
    public async Task EveryPlayStyleGetsTheCardOnSameAsAllGamesAndAnUnsetCardStoresNothing()
    {
        await Session.Dispatch(() =>
        {
            var (library, romPath) = NewLibraryWithEmerald(hack: false);
            foreach (var style in new[] { PlayStyle.Classic, PlayStyle.Comfortable })
            {
                new AppPrefsStore(library).Choose(style, "");
                var window = new MainWindow(library, _ => { });
                window.Show();
                window.SelectCard(0);
                var panel = OverridesPanel(window)!;
                Assert.Equal("Same as all games", Named<TextBlock>(panel, "OverrideControllerValue").Text);
                Assert.Equal("Set up for this game", (string?)Named<Button>(panel, "OverrideSetupButton").Content);
                var filter = Named<ComboBox>(panel, "OverrideFilterCombo");
                Assert.Equal(0, filter.SelectedIndex);
                Assert.StartsWith("Same as Settings (", (string?)filter.Items[0]);
                Assert.DoesNotContain(panel.GetLogicalDescendants().OfType<ComboBox>(), c => c.Name is "OverrideSmoothingCombo" or "OverrideLayoutCombo");
                window.Close();
            }

            Assert.False(File.Exists(new GameSettingsStore(library).PathFor(romPath)), "looking at the card writes no settings file");
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task ChoosingAFilterSavesItAndPuttingItBackRemovesTheField()
    {
        await Session.Dispatch(() =>
        {
            var (library, romPath) = NewLibraryWithEmerald(hack: false);
            var store = new GameSettingsStore(library);
            var globalBefore = AppPrefsStoreDisplay(library).FilterFor(GameSystem.GameBoyAdvance);
            var window = new MainWindow(library, _ => { });
            window.Show();
            window.SelectCard(0);
            var combo = Named<ComboBox>(OverridesPanel(window)!, "OverrideFilterCombo");

            combo.SelectedIndex = 1 + (int)HandheldFilter.Crt;
            Assert.Equal(HandheldFilter.Crt, store.Read(romPath).FilterOverride);
            Assert.Equal(globalBefore, AppPrefsStoreDisplay(library).FilterFor(GameSystem.GameBoyAdvance));

            combo.SelectedIndex = 0;
            Assert.Null(store.Read(romPath).FilterOverride);
            Assert.DoesNotContain("FilterOverride", File.ReadAllText(store.PathFor(romPath)));
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task AGameBoyGameGetsAScreenColoursRowAndAGameBoyAdvanceGameDoesNot()
    {
        await Session.Dispatch(() =>
        {
            var library = NewLibraryWithOneRedGame();
            var window = new MainWindow(library, _ => { });
            window.Show();
            window.SelectCard(0);
            var palette = Named<ComboBox>(OverridesPanel(window)!, "OverridePaletteCombo");
            Assert.Equal(0, palette.SelectedIndex);
            Assert.StartsWith("Same as Settings (", (string?)palette.Items[0]);
            Assert.Equal("As the game draws it", (string?)palette.Items[1]);
            Assert.Equal(2 + GbPalettes.All.Count - 1, palette.Items.Count - 1);
            window.Close();

            var (emeraldLibrary, _) = NewLibraryWithEmerald(hack: false);
            var gba = new MainWindow(emeraldLibrary, _ => { });
            gba.Show();
            gba.SelectCard(0);
            Assert.DoesNotContain(OverridesPanel(gba)!.GetLogicalDescendants().OfType<ComboBox>(), c => c.Name == "OverridePaletteCombo");
            gba.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task EveryHandheldGameGetsAScreenBorderRowThatSavesAndClears()
    {
        await Session.Dispatch(() =>
        {
            var library = NewLibraryWithOneRedGame();
            var window = new MainWindow(library, _ => { });
            window.Show();
            window.SelectCard(0);
            var border = Named<ComboBox>(OverridesPanel(window)!, "OverrideBorderCombo");
            Assert.Equal(0, border.SelectedIndex);
            Assert.StartsWith("Same as Settings (", (string?)border.Items[0]);
            Assert.Equal("None", (string?)border.Items[1]);
            Assert.Equal(2 + ScreenBorders.All.Count, border.Items.Count);
            var romPath = Path.Combine(library, new LibraryImporter(library).ReadManifest().Single().LibraryFileName);
            var store = new GameSettingsStore(library);
            border.SelectedIndex = 3;
            Assert.Equal(ScreenBorders.All[1].Name, store.Read(romPath).BorderOverride);
            border.SelectedIndex = 1;
            Assert.Equal(ScreenBorders.None, store.Read(romPath).BorderOverride);
            border.SelectedIndex = 0;
            Assert.Null(store.Read(romPath).BorderOverride);
            window.Close();

            var (emeraldLibrary, _) = NewLibraryWithEmerald(hack: false);
            var gba = new MainWindow(emeraldLibrary, _ => { });
            gba.Show();
            gba.SelectCard(0);
            Assert.Contains(OverridesPanel(gba)!.GetLogicalDescendants().OfType<ComboBox>(), c => c.Name == "OverrideBorderCombo");
            gba.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task TurboRowIsForEveryPlayerStartsOffAndHoldToRunNeedsAGbaOrDs()
    {
        await Session.Dispatch(() =>
        {
            var library = NewLibraryWithOneRedGame();
            new AppPrefsStore(library).Choose(PlayStyle.Classic, "");
            var classic = new MainWindow(library, _ => { });
            classic.Show();
            classic.SelectCard(0);
            // V200-6: turbo is always on, so a Classic player gets the row too.
            Assert.NotNull(OverridesPanel(classic)!.GetLogicalDescendants().OfType<ComboBox>().FirstOrDefault(c => c.Name == "OverrideTurboCombo"));
            classic.Close();

            new AppPrefsStore(library).Choose(PlayStyle.Comfortable, "1.26.0");
            var window = new MainWindow(library, _ => { });
            window.Show();
            window.SelectCard(0);
            var panel = OverridesPanel(window)!;
            var turbo = Named<ComboBox>(panel, "OverrideTurboCombo");
            Assert.Equal(0, turbo.SelectedIndex);
            Assert.Equal(["Off", "A", "B", "A and B"], turbo.Items.Cast<string>());
            Assert.Null(panel.GetLogicalDescendants().OfType<ComboBox>().FirstOrDefault(c => c.Name == "OverrideHoldRunCombo")); // Red is a Game Boy game
            var romPath = Path.Combine(library, new LibraryImporter(library).ReadManifest().Single().LibraryFileName);
            var store = new GameSettingsStore(library);
            Assert.False(File.Exists(store.PathFor(romPath)), "looking at the rows writes no settings file");
            turbo.SelectedIndex = 3;
            Assert.Equal(TurboChoice.AAndB, store.Read(romPath).TurboButtons);
            turbo.SelectedIndex = 0;
            Assert.Equal(TurboChoice.Off, store.Read(romPath).TurboButtons);
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task MacroRowIsComfortOnlySavesValidTextAndShowsTheErrorForBadText()
    {
        await Session.Dispatch(() =>
        {
            var library = NewLibraryWithOneRedGame();
            var classic = new MainWindow(library, _ => { });
            classic.Show();
            classic.SelectCard(0);
            Assert.Null(OverridesPanel(classic)!.GetLogicalDescendants().OfType<TextBox>().FirstOrDefault(c => c.Name == "OverrideMacroBox"));
            classic.Close();

            new AppPrefsStore(library).Choose(PlayStyle.Comfortable, "1.29.0");
            var window = new MainWindow(library, _ => { });
            window.Show();
            window.SelectCard(0);
            var panel = OverridesPanel(window)!;
            var box = Named<TextBox>(panel, "OverrideMacroBox");
            var hint = Named<TextBlock>(panel, "OverrideMacroHint");
            var romPath = Path.Combine(library, new LibraryImporter(library).ReadManifest().Single().LibraryFileName);
            var store = new GameSettingsStore(library);
            Assert.Null(store.Read(romPath).MacroText);
            Assert.Contains("Press your macro key (\\ unless changed)", hint.Text); // V140-6: non-breaking so the key is never split from its words; V200-23b: the key can move

            box.Text = "A:4 wait:30 Down+A";
            box.RaiseEvent(new Avalonia.Input.KeyEventArgs { RoutedEvent = Avalonia.Input.InputElement.KeyDownEvent, Key = Avalonia.Input.Key.Enter });
            Assert.Equal("A:4 wait:30 Down+A", store.Read(romPath).MacroText);

            box.Text = "A:4 X:2"; // Red has no X button
            box.RaiseEvent(new Avalonia.Input.KeyEventArgs { RoutedEvent = Avalonia.Input.InputElement.KeyDownEvent, Key = Avalonia.Input.Key.Enter });
            Assert.Contains("not a button this game has", hint.Text);
            Assert.Equal("A:4 wait:30 Down+A", store.Read(romPath).MacroText); // bad text is never stored

            box.Text = "";
            box.RaiseEvent(new Avalonia.Input.KeyEventArgs { RoutedEvent = Avalonia.Input.InputElement.KeyDownEvent, Key = Avalonia.Input.Key.Enter });
            Assert.Null(store.Read(romPath).MacroText);
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    /// <summary>V126-5b pictures of the Game page controls card with the macro row; runs only when TALLGRASS_V126_5B_PICS names the output folder.</summary>
    [Fact]
    public async Task MacroRowPicturesForTheDesignCheck()
    {
        var outDir = Environment.GetEnvironmentVariable("TALLGRASS_V126_5B_PICS");
        if (string.IsNullOrEmpty(outDir))
        {
            return;
        }

        Directory.CreateDirectory(outDir);
        await Session.Dispatch(async () =>
        {
            foreach (var theme in new[] { ThemeChoice.Dark, ThemeChoice.Light })
            {
                var (library, _) = NewLibraryWithEmerald(hack: false);
                new AppPrefsStore(library).Save(AppPrefs.For(PlayStyle.Comfortable, "1.29.0") with { Theme = theme });
                foreach (var (width, height) in new[] { (1100, 2200), (1500, 2200) })
                {
                    var window = new MainWindow(library, _ => { }) { Width = width, Height = height };
                    window.UseVersionForTest("1.29.0");
                    window.FreezeClockForTest("9:41 AM");
                    window.Show();
                    window.SelectCard(0);
                    Named<TextBox>(OverridesPanel(window)!, "OverrideMacroBox").Text = "A:4 wait:30 Down+A:6";
                    SaveQaFrame(window, Path.Combine(outDir, $"macro-comfort-{width}-{theme.ToString().ToLowerInvariant()}.png"));
                    window.Close();
                }
            }

            Ui.ApplyTheme(Avalonia.Application.Current!, ThemeChoice.Dark);
            return 0;
        }, CancellationToken.None);
    }

    /// <summary>V126-5 pictures of the Game page controls card with the turbo rows; runs only when TALLGRASS_V126_5_PICS names the output folder.</summary>
    [Fact]
    public async Task TurboRowsPicturesForTheDesignCheck()
    {
        var outDir = Environment.GetEnvironmentVariable("TALLGRASS_V126_5_PICS");
        if (string.IsNullOrEmpty(outDir))
        {
            return;
        }

        Directory.CreateDirectory(outDir);
        await Session.Dispatch(async () =>
        {
            foreach (var theme in new[] { ThemeChoice.Dark, ThemeChoice.Light })
            {
                var (library, _) = NewLibraryWithEmerald(hack: false);
                new AppPrefsStore(library).Save(AppPrefs.For(PlayStyle.Comfortable, "1.26.0") with { Theme = theme });
                foreach (var (width, height) in new[] { (1100, 2200), (1280, 2200) })
                {
                    var window = new MainWindow(library, _ => { }) { Width = width, Height = height };
                    window.UseVersionForTest("1.26.0");
                    window.FreezeClockForTest("9:41 AM");
                    window.Show();
                    window.SelectCard(0);
                    Named<ComboBox>(OverridesPanel(window)!, "OverrideTurboCombo").SelectedIndex = 3;
                    SaveQaFrame(window, Path.Combine(outDir, $"turbo-comfort-{width}-{theme.ToString().ToLowerInvariant()}.png"));
                    window.Close();
                }
            }

            Ui.ApplyTheme(Avalonia.Application.Current!, ThemeChoice.Dark);
            return 0;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task AccessibleInputRowsStartOffAndSaveBothChoices()
    {
        await Session.Dispatch(() =>
        {
            var library = NewLibraryWithOneRedGame();
            var window = new MainWindow(library, _ => { });
            window.Show();
            window.SelectCard(0);
            var panel = OverridesPanel(window)!;
            var oneHanded = Named<ComboBox>(panel, "OverrideOneHandedCombo");
            var toggle = Named<ComboBox>(panel, "OverrideHoldToggleCombo");
            Assert.Equal(0, oneHanded.SelectedIndex);
            Assert.Equal(0, toggle.SelectedIndex);
            Assert.Equal(["Off", "Left hand", "Right hand"], oneHanded.Items.Cast<string>());
            var romPath = Path.Combine(library, new LibraryImporter(library).ReadManifest().Single().LibraryFileName);
            var store = new GameSettingsStore(library);
            Assert.False(File.Exists(store.PathFor(romPath)), "looking at the rows writes no settings file");

            oneHanded.SelectedIndex = 2;
            toggle.SelectedIndex = 1;
            var saved = store.Read(romPath);
            Assert.Equal(OneHandedSide.Right, saved.OneHandedLayout);
            Assert.True(saved.HoldToToggle);

            oneHanded.SelectedIndex = 0;
            toggle.SelectedIndex = 0;
            var cleared = store.Read(romPath);
            Assert.Null(cleared.OneHandedLayout);
            Assert.False(cleared.HoldToToggle);
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    private static DisplayPrefs AppPrefsStoreDisplay(string library) => new AppPrefsStore(library).Read().Display;

    [Fact]
    public async Task ADsGameGetsSmoothingAndLayoutRowsAndNoFilter()
    {
        await Session.Dispatch(() =>
        {
            var library = NewLibraryWithOneDiamondGame();
            var window = new MainWindow(library, _ => { });
            window.Show();
            window.SelectCard(0);
            var panel = OverridesPanel(window)!;
            Assert.Equal(0, Named<ComboBox>(panel, "OverrideSmoothingCombo").SelectedIndex);
            Assert.Equal("Same as all games", (string?)Named<ComboBox>(panel, "OverrideLayoutCombo").Items[0]);
            Assert.DoesNotContain(panel.GetLogicalDescendants().OfType<ComboBox>(), c => c.Name == "OverrideFilterCombo");
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task ACustomControllerShowsItsValueAndResetBringsBackSameAsAllGames()
    {
        await Session.Dispatch(() =>
        {
            var (library, romPath) = NewLibraryWithEmerald(hack: false);
            var store = new GameSettingsStore(library);
            store.SaveOverrides(romPath, controller: new Dictionary<GamepadButton, JoypadButton> { [GamepadButton.South] = JoypadButton.B });
            var window = new MainWindow(library, _ => { });
            window.Show();
            window.SelectCard(0);
            Assert.Equal("Custom for this game", Named<TextBlock>(OverridesPanel(window)!, "OverrideControllerValue").Text);

            Named<Button>(OverridesPanel(window)!, "OverrideControllerReset").RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            Assert.Null(store.Read(romPath).ControllerOverride);
            Assert.Equal("Same as all games", Named<TextBlock>(OverridesPanel(window)!, "OverrideControllerValue").Text);
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }
}

/// <summary>Helpers of MainWindowOverridesTests that other test classes also use (imported with using static).</summary>
internal static class MainWindowOverridesSupport
{
    internal static StackPanel? OverridesPanel(MainWindow window) =>
        window.GameDetailBlocks.OfType<Border>().Select(b => b.Child).OfType<StackPanel>().SingleOrDefault(p => p.Name == "OverridesPanel");
}
