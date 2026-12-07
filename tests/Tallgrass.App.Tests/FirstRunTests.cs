using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Tallgrass.Core;
using Xunit;

namespace Tallgrass.App.Tests;

/// <summary>Task V200-16: the first run in three screens (welcome, "Where are your games?" with a live count, controller check). Scratch
/// temp folders and synthetic game files only.</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed class FirstRunTests : HeadlessTestBase
{
    private static void WriteGb(string path, string title)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var h = new byte[0x8000];
        System.Text.Encoding.ASCII.GetBytes(title).CopyTo(h, 0x134);
        h[0x104] = 0xCE; h[0x105] = 0xED; h[0x106] = 0x66; h[0x107] = 0x66;
        File.WriteAllBytes(path, h);
    }

    /// <summary>Three Game Boy games (one in a sub-folder) and one file that is not a game.</summary>
    private static string GamesFolder(string dir)
    {
        var source = Path.Combine(dir, "my games");
        WriteGb(Path.Combine(source, "Pokemon Red.gb"), "POKEMON RED");
        WriteGb(Path.Combine(source, "Pokemon Blue.gb"), "POKEMON BLUE");
        WriteGb(Path.Combine(source, "old", "Pokemon Yellow.gb"), "POKEMON YELLOW");
        File.WriteAllText(Path.Combine(source, "notes.gba"), "not a game"); // V200-19: a game-type name, so it is looked at and skipped
        return source;
    }

    private static (string Dir, MainWindow Window) NewInstall()
    {
        var dir = Directory.CreateTempSubdirectory("tallgrass-v200-16-").FullName;
        var window = new MainWindow(Path.Combine(dir, "library"), _ => { }, migration: null, logFolder: Path.Combine(dir, "logs"));
        window.Show();
        return (dir, window);
    }

    private static void Press(FirstRunView view, string name) =>
        view.GetLogicalDescendants().OfType<Button>().Single(b => b.Name == name && b.IsVisible).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    private static List<string> Texts(FirstRunView view) =>
        [.. view.GetLogicalDescendants().OfType<TextBlock>().Select(t => t.Text ?? "").Concat(view.GetLogicalDescendants().OfType<Button>().Select(b => b.Content as string ?? ""))];

    [Fact]
    public async Task ANewInstallWalksWelcomeGamesControllerInOrderAndEndsOnHome()
    {
        await Session.Dispatch(() =>
        {
            var (dir, window) = NewInstall();
            var view = Assert.IsType<FirstRunView>(window.FirstRun);
            Assert.True(window.FindControl<ContentControl>("FirstRunHost")!.IsVisible);
            Assert.Equal(1, view.Step);
            Assert.Contains("Welcome to Tallgrass", Texts(view));

            Press(view, "FirstRunStartButton");
            Assert.Equal(2, view.Step);
            Assert.Contains("Where are your games?", Texts(view));
            Assert.Equal(0, view.GamesFound);
            // Nothing added yet: Choose a folder is the one primary; Next appears with the first game.
            var buttons = view.GetLogicalDescendants().OfType<Button>().Where(b => b.IsVisible).ToList();
            Assert.Equal("FirstRunChooseButton", Assert.Single(buttons, b => b.Classes.Contains("primary")).Name);
            Assert.DoesNotContain(buttons, b => b.Name == "FirstRunNextButton");

            view.Next();
            Assert.Equal(3, view.Step);
            Assert.Contains("Controller check", Texts(view));

            Press(view, "FirstRunDoneButton");
            Assert.Null(window.FirstRun);
            Assert.False(window.FindControl<ContentControl>("FirstRunHost")!.IsVisible);
            Assert.Equal(AppPage.Home, window.CurrentPage);
            var prefs = new AppPrefsStore(Path.Combine(dir, "library")).ReadRaw();
            Assert.False(prefs.FirstRunPending);
            Assert.False(prefs.TourPending); // the first run replaces the Home tour
            Assert.DoesNotContain(window.HomeCardLines, l => l.StartsWith("Step 1 of 3", StringComparison.Ordinal));
            window.Close();

            // Never again on this library.
            var again = new MainWindow(Path.Combine(dir, "library"), _ => { }, migration: null, logFolder: Path.Combine(dir, "logs"));
            again.Show();
            Assert.Null(again.FirstRun);
            again.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task EveryScreenCanBeSkippedAndASkipNeverComesBack()
    {
        await Session.Dispatch(() =>
        {
            for (var screen = 1; screen <= 2; screen++)
            {
                var (dir, window) = NewInstall();
                var view = window.FirstRun!;
                for (var i = 1; i < screen; i++)
                {
                    view.Next();
                }

                Assert.Equal(screen, view.Step);
                Press(view, "FirstRunSkipButton");
                Assert.Null(window.FirstRun);
                Assert.Equal(AppPage.Home, window.CurrentPage);
                Assert.Contains(window.GetLogicalDescendants().OfType<Button>(), b => b.Name == "EmptyAddGamesButton" && b.IsEffectivelyVisible && b.IsEffectivelyEnabled); // Home still offers Add games
                window.Close();
                Assert.False(new AppPrefsStore(Path.Combine(dir, "library")).ReadRaw().FirstRunPending);
            }

            // Screen 3 never blocks: its one action ends the first run with no controller and no games.
            var (_, last) = NewInstall();
            last.FirstRun!.Next();
            last.FirstRun!.Next();
            Press(last.FirstRun!, "FirstRunDoneButton");
            Assert.Null(last.FirstRun);
            last.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task ChoosingAFolderCountsTheGamesLiveAndExplainsTheSkips()
    {
        await Session.Dispatch(async () =>
        {
            var (dir, window) = NewInstall();
            var source = GamesFolder(dir);
            var counts = new List<int>();
            ImportSummary? shown = null;
            window.AddFolderPicker = () => Task.FromResult<string?>(source);
            window.ImportProgressSeen = _ => counts.Add(window.FirstRun!.GamesFound);
            window.ImportReportShower = s => shown = s;
            var view = window.FirstRun!;
            view.Next();

            Press(view, "FirstRunChooseButton");
            for (var i = 0; i < 200 && window.LastImport is null; i++)
            {
                await Task.Delay(25);
            }

            // The count rose while the import ran (0, then 1, 2 ... as each game went in), and ends on the library's count.
            Assert.Equal(3, window.LastImport!.Imported.Count);
            Assert.Equal(0, counts[0]);
            Assert.True(counts.SequenceEqual(counts.Order()), string.Join(",", counts));
            Assert.True(counts.Distinct().Count() >= 3, string.Join(",", counts));
            Assert.Equal(3, view.GamesFound);
            Assert.Contains("3", Texts(view));
            Assert.Contains("games found", Texts(view));

            // The one skip is said in plain words on the screen (the existing per-file reason).
            Assert.Contains(Texts(view), t => t.StartsWith("notes.gba was not added: ", StringComparison.Ordinal));

            // Next is now the one primary; choosing another folder stays as a plain button.
            var primary = Assert.Single(view.GetLogicalDescendants().OfType<Button>(), b => b.IsVisible && b.Classes.Contains("primary"));
            Assert.Equal("FirstRunNextButton", primary.Name);
            Assert.Equal("Choose another folder", view.GetLogicalDescendants().OfType<Button>().Single(b => b.Name == "FirstRunChooseButton").Content);

            // A second folder with two skips offers the existing skipped-files report.
            var more = Path.Combine(dir, "more");
            Directory.CreateDirectory(more);
            File.WriteAllText(Path.Combine(more, "a.gb"), "x");
            File.WriteAllText(Path.Combine(more, "b.gb"), "y");
            await window.ImportPathsAsync([more]);
            Assert.Contains("2 files were skipped.", Texts(view));
            Press(view, "FirstRunSkippedButton");
            Assert.Same(window.LastImport, shown);

            // It ends on a filled library.
            Press(view, "FirstRunNextButton");
            Press(view, "FirstRunDoneButton");
            Assert.Null(window.FirstRun);
            Assert.Equal(3, window.CoverGrid!.CardViews.Count);
            window.Close();
            return 0;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task TheControllerCheckSaysNoPadPlainlyAndFollowsAPadPluggedIn()
    {
        await Session.Dispatch(() =>
        {
            var (_, window) = NewInstall();
            var pad = new NamedPad();
            window.StartGamepad(pad);
            var view = window.FirstRun!;
            view.Next();
            view.Next();
            Assert.Equal("No controller found", view.PadTitle);
            Assert.Contains(Texts(view), t => t.Contains("the keyboard works everywhere", StringComparison.Ordinal));

            pad.Names.Add("Xbox Wireless Controller");
            window.GamepadTick(TimeSpan.FromMilliseconds(50));
            Assert.Equal("Found Xbox Wireless Controller", view.PadTitle);

            pad.Names.Clear();
            window.GamepadTick(TimeSpan.FromMilliseconds(100));
            Assert.Equal("No controller found", view.PadTitle);
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task ExistingInstallsNeverSeeTheFirstRun()
    {
        await Session.Dispatch(() =>
        {
            // A library with games and no prefs file (a 1.x install that never answered): no first run.
            var withGames = new MainWindow(MainWindowSupport.NewLibraryWithOneRedGame(), _ => { });
            withGames.Show();
            Assert.Null(withGames.FirstRun);
            withGames.Close();

            // An empty library that already has a prefs file (someone who removed every game): no first run.
            var dir = Directory.CreateTempSubdirectory("tallgrass-v200-16-old-").FullName;
            var library = Path.Combine(dir, "library");
            new AppPrefsStore(library).Save(AppPrefs.For(PlayStyle.Comfortable, "1.7.0") with { SwitchDiet = 1 });
            var empty = new MainWindow(library, _ => { });
            empty.Show();
            Assert.Null(empty.FirstRun);
            Assert.False(new AppPrefsStore(library).ReadRaw().FirstRunPending);
            empty.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task NoScreenHoldsASettingsControlOrSettingsText()
    {
        await Session.Dispatch(() =>
        {
            var (_, window) = NewInstall();
            var view = window.FirstRun!;
            for (var screen = 1; screen <= FirstRunView.StepCount; screen++)
            {
                Assert.Equal(screen, view.Step);
                Assert.DoesNotContain(view.GetLogicalDescendants(), c => c is ToggleSwitch or CheckBox or ComboBox or RadioButton or Slider or TextBox or ToggleButton);
                Assert.DoesNotContain(Texts(view), t => t.Contains("Settings", StringComparison.OrdinalIgnoreCase) || t.Contains("Classic", StringComparison.Ordinal)
                    || t.Contains("Comfort", StringComparison.Ordinal) || t.Contains("How do you like to play", StringComparison.Ordinal));
                // One primary action per screen.
                Assert.Single(view.GetLogicalDescendants().OfType<Button>(), b => b.IsVisible && b.Classes.Contains("primary"));
                if (screen < FirstRunView.StepCount)
                {
                    view.Next();
                }
            }

            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    /// <summary>Step 4 pictures: the three screens (screen 2 before and after a scratch folder is added) and the filled library they end on,
    /// 1100 x 800, Dark and Light. Saves PNGs to artifacts/V200-16/headless only when TALLGRASS_SHOTS=1 (headless render: a real window
    /// cannot be driven through the OS folder picker without taking focus); otherwise it just draws them.</summary>
    [Fact]
    public async Task TheThreeScreensAndTheFilledLibraryDrawInBothThemes()
    {
        var save = Environment.GetEnvironmentVariable("TALLGRASS_SHOTS") == "1";
        var outDir = Path.Combine(Path.GetDirectoryName(MainWindowQaPicturesSupport.QaOutDir())!, "..", "artifacts", "V200-16", "headless");
        if (save)
        {
            Directory.CreateDirectory(outDir);
        }

        await Session.Dispatch(async () =>
        {
            foreach (var theme in new[] { ThemeChoice.Dark, ThemeChoice.Light })
            {
                var suffix = theme.ToString().ToLowerInvariant();
                var dir = Directory.CreateTempSubdirectory("tallgrass-v200-16-shot-").FullName;
                var window = new MainWindow(Path.Combine(dir, "library"), _ => { }, migration: null, logFolder: Path.Combine(dir, "logs")) { Width = 1100, Height = 800 };
                window.FreezeClockForTest("9:41 AM");
                window.Show();
                Ui.ApplyTheme(Avalonia.Application.Current!, theme); // a new install has no prefs: the look under test
                var view = window.FirstRun!;
                void Shot(string name)
                {
                    var size = MainWindowQaPicturesSupport.SaveQaFrame(window, save ? Path.Combine(outDir, $"{name}-1100-{suffix}.png") : Path.GetTempFileName());
                    Assert.Equal(1100, size.Width);
                }

                Shot("1-welcome");
                view.Next();
                Shot("2-games-empty");
                window.AddFolderPicker = () => Task.FromResult<string?>(GamesFolder(dir));
                Press(view, "FirstRunChooseButton");
                for (var i = 0; i < 200 && window.LastImport is null; i++)
                {
                    await Task.Delay(25);
                }

                Shot("2-games-found");
                view.Next();
                Shot("3-controller-none");
                Press(view, "FirstRunDoneButton");
                Assert.Equal(3, window.CoverGrid!.CardViews.Count);
                Shot("4-filled-library");
                window.Close();
            }

            Ui.ApplyTheme(Avalonia.Application.Current!, ThemeChoice.Dark);
            return 0;
        }, CancellationToken.None);
    }

    private sealed class NamedPad : IGamepadSource
    {
        public List<string> Names { get; } = [];

        public IReadOnlySet<GamepadButton> Poll() => new HashSet<GamepadButton>();

        public IReadOnlyList<string> PadNames => Names;
    }
}
