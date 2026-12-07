using Avalonia.Controls;
using Avalonia.LogicalTree;
using Tallgrass.Core;
using Xunit;
using static Tallgrass.App.Tests.MainWindowComfortSupport;
using static Tallgrass.App.Tests.MainWindowNotesSupport;
using static Tallgrass.App.Tests.MainWindowQaPicturesSupport;

namespace Tallgrass.App.Tests;

/// <summary>Task V125-7: the Game page's "Game performance" card.</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed partial class MainWindowPerformanceTests : HeadlessTestBase
{
    private static StackPanel? PerformancePanel(MainWindow window) =>
        window.GameDetailBlocks.OfType<Border>().Select(b => b.Child).OfType<StackPanel>().SingleOrDefault(p => p.Name == "PerformancePanel");

    private static void WriteLastSession(string logs, string gameFile, long frames, long dropped)
    {
        Directory.CreateDirectory(logs);
        File.WriteAllText(Path.Combine(logs, LastSession.ReportFileName), $"game: {gameFile}\nran {frames} frames\n");
        File.WriteAllText(Path.Combine(logs, LastSession.DropLogFileName), $"2026-10-11T03:00:00.0000000+00:00 frame 3000: dropped {dropped}\n");
    }

    [Fact]
    public async Task PerformanceCardIsForEveryPlayerAndFrameSkipSavesPerGame()
    {
        await Session.Dispatch(() =>
        {
            var (library, romPath) = NewLibraryWithEmerald(hack: false);
            new AppPrefsStore(library).Choose(PlayStyle.Classic, "");
            var classic = new MainWindow(library, _ => { });
            classic.Show();
            classic.SelectCard(0);
            Assert.NotNull(PerformancePanel(classic)); // V200-6: always on, for Classic too
            classic.Close();

            new AppPrefsStore(library).Choose(PlayStyle.Comfortable, "");
            var window = new MainWindow(library, _ => { }, logFolder: Path.Combine(library, "logs"));
            window.Show();
            window.SelectCard(0);
            var panel = PerformancePanel(window)!;
            Assert.DoesNotContain(panel.GetLogicalDescendants().OfType<ComboBox>(), c => c.Name == "PerfResolutionCombo");
            var skip = Named<ComboBox>(panel, "PerfFrameSkipCombo");
            Assert.Equal(0, skip.SelectedIndex);
            Assert.False(File.Exists(new GameSettingsStore(library).PathFor(romPath)), "looking at the card writes no settings file");

            skip.SelectedIndex = 1;
            Assert.True(new GameSettingsStore(library).Read(romPath).Performance.FrameSkip);
            skip.SelectedIndex = 0;
            Assert.False(new GameSettingsStore(library).Read(romPath).Performance.FrameSkip);
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task Quality3dsRowShowsBalancedInClassicSavesAndLeavesOtherSystemsAlone()
    {
        await Session.Dispatch(() =>
        {
            // V183-5: the row is in Settings > Display for every style, Balanced by default, and a choice is saved.
            var (library, romPath) = NewLibraryWithEmerald(hack: false);
            var store = new AppPrefsStore(library);
            store.Choose(PlayStyle.Classic, "");
            var settings = new MainWindow(library, _ => { });
            settings.Show();
            settings.GoTo(AppPage.Settings);
            settings.OpenSettingsSectionForTest("display");
            Assert.Contains("quality-3ds", settings.VisibleSettingIds);
            var combo = settings.FindControl<ComboBox>("Quality3dsCombo")!;
            Assert.Equal(["Performance", "Balanced", "Quality"], combo.ItemsSource!.Cast<string>());
            Assert.Equal(1, combo.SelectedIndex);
            Assert.DoesNotContain("Quality3ds", File.ReadAllText(store.Path), StringComparison.Ordinal);
            combo.SelectedIndex = 2;
            Assert.Equal(ThreeDsQuality.Quality, store.Read().Display.Quality3ds);
            combo.SelectedIndex = 0;
            Assert.Equal(ThreeDsQuality.Performance, store.Read().Display.Quality3ds);
            settings.Close();

            // The preset is for 3DS only: a GBA game's frame skip stays off and looking at its card writes nothing.
            store.Choose(PlayStyle.Comfortable, "");
            Assert.Equal(ThreeDsQuality.Performance, store.Read().Display.Quality3ds);
            var window = new MainWindow(library, _ => { }, logFolder: Path.Combine(library, "logs"));
            window.Show();
            window.SelectCard(0);
            Assert.Equal(0, Named<ComboBox>(PerformancePanel(window)!, "PerfFrameSkipCombo").SelectedIndex);
            Assert.False(File.Exists(new GameSettingsStore(library).PathFor(romPath)));
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task SuggestionAppliesAndUndoesAndOnlyShowsForTheGamesOwnLastSession()
    {
        await Session.Dispatch(() =>
        {
            var (library, romPath) = NewLibraryWithEmerald(hack: false);
            new AppPrefsStore(library).Choose(PlayStyle.Comfortable, "");
            var logs = Path.Combine(library, "logs");

            // Another game's session: no suggestion.
            WriteLastSession(logs, "other.gba", 6000, 600);
            var other = new MainWindow(library, _ => { }, logFolder: logs);
            other.Show();
            other.SelectCard(0);
            var otherPanel = PerformancePanel(other)!;
            Assert.StartsWith("No play session of this game", Named<TextBlock>(otherPanel, "PerfAdviceText").Text);
            Assert.DoesNotContain(otherPanel.GetLogicalDescendants().OfType<Button>(), b => b.Name == "PerfApplyButton");
            other.Close();

            // This game dropped 10 % of 6000 frames: suggest frame skip, Apply turns it on and saves, Undo puts it back.
            WriteLastSession(logs, "emerald.gba", 6000, 600);
            var window = new MainWindow(library, _ => { }, logFolder: logs);
            window.Show();
            window.SelectCard(0);
            var panel = PerformancePanel(window)!;
            Assert.Contains("frame skip", Named<TextBlock>(panel, "PerfAdviceText").Text, StringComparison.OrdinalIgnoreCase);
            var apply = Named<Button>(panel, "PerfApplyButton");
            var undo = Named<Button>(panel, "PerfUndoButton");
            Assert.False(undo.IsVisible);
            apply.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            Assert.True(new GameSettingsStore(library).Read(romPath).Performance.FrameSkip);
            Assert.True(undo.IsVisible);
            Assert.False(apply.IsVisible);
            undo.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            Assert.False(new GameSettingsStore(library).Read(romPath).Performance.FrameSkip);
            window.Close();

            // Settings changed after that session: say play again.
            File.SetLastWriteTimeUtc(Path.Combine(logs, LastSession.ReportFileName), DateTime.UtcNow.AddHours(-1));
            var again = new MainWindow(library, _ => { }, logFolder: logs);
            again.Show();
            again.SelectCard(0);
            Assert.StartsWith("You changed these settings", Named<TextBlock>(PerformancePanel(again)!, "PerfAdviceText").Text);
            again.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }
}

public sealed partial class MainWindowPerformanceTests
{
    /// <summary>V125-7 pictures of the card on a 3DS game with a suggestion showing; runs only when TALLGRASS_V125_7_PICS names the output folder.</summary>
    [Fact]
    public async Task PerformanceCardPicturesForTheDesignCheck()
    {
        var outDir = Environment.GetEnvironmentVariable("TALLGRASS_V125_7_PICS");
        if (string.IsNullOrEmpty(outDir))
        {
            return;
        }

        Directory.CreateDirectory(outDir);
        await Session.Dispatch(() =>
        {
            foreach (var theme in new[] { ThemeChoice.Dark, ThemeChoice.Light })
            {
                var library = Path.Combine(Directory.CreateTempSubdirectory("tallgrass-v1257-").FullName, "library");
                Directory.CreateDirectory(Path.Combine(library, "Nintendo3DS"));
                var relative = Path.Combine("Nintendo3DS", "sun.3ds");
                File.WriteAllBytes(Path.Combine(library, relative), new byte[0x8000]);
                var entry = new LibraryEntry(GameSystem.Nintendo3DS, "Pokémon Sun", "SUN", "USA", 7, relative, "AB", new DateTimeOffset(2026, 10, 1, 9, 0, 0, TimeSpan.Zero), "sun.3ds");
                VersionedJson.Write(Path.Combine(library, "library.json"), new List<LibraryEntry> { entry });
                new AppPrefsStore(library).Save(AppPrefs.For(PlayStyle.Comfortable, "1.7.0") with { Theme = theme });
                var romPath = Path.Combine(library, relative);
                var store = new GameSettingsStore(library);
                store.SavePerformance(romPath, new PerformanceSettings(2, false));
                var logs = Path.Combine(library, "logs");
                WriteLastSession(logs, "sun.3ds", 6000, 600);
                File.SetLastWriteTimeUtc(store.PathFor(romPath), DateTime.UtcNow.AddHours(-2));
                foreach (var (width, height) in new[] { (1100, 1700), (1280, 1700) })
                {
                    var window = new MainWindow(library, _ => { }, logFolder: logs) { Width = width, Height = height };
                    window.UseVersionForTest("1.7.0");
                    window.FreezeClockForTest("9:41 AM");
                    window.Show();
                    window.SelectCard(0);
                    SaveQaFrame(window, Path.Combine(outDir, $"game-perf-{width}-{theme.ToString().ToLowerInvariant()}.png"));
                    window.Close();
                }
            }

            Ui.ApplyTheme(Avalonia.Application.Current!, ThemeChoice.Dark);
            return Task.CompletedTask;
        }, CancellationToken.None);
    }
}
