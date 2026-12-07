using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Tallgrass.Core;
using Xunit;
using static Tallgrass.App.Tests.MainWindowQaPicturesSupport;

namespace Tallgrass.App.Tests;

/// <summary>Task V115-QA1 (check C1 of research_notes/ui-research/07-design-qa.md): themed headless pictures of the real
/// MainWindow screens, the base for the layout, contrast, state and visual-regression checks (QA-2..QA-5).
/// Pictures need a shown window: a detached control tree has no TopLevel, so no styles or Fluent templates apply and
/// Buttons/ComboBoxes come out invisible (the old "headless app has no Fluent theme" note).</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed partial class MainWindowQaPicturesTests : HeadlessTestBase
{
    [Fact]
    [Trait("Suite", "QaVisual")]
    public async Task QaPicturesRenderEveryScreenThemedAtBothWidthsInDarkAndLight()
    {
        var outDir = QaOutDir();
        var written = new List<string>();
        await Session.Dispatch(() => ForEachQaScreen((picture, window, width, height) =>
        {
            var path = Path.Combine(outDir, picture + ".png");
            var frame = SaveQaFrame(window, path);
            Assert.Equal(new Avalonia.PixelSize(width, height), frame);
            written.Add(path);
        }), CancellationToken.None);
        await Session.Dispatch(() => ForEachHighContrastQaScreen((picture, window) =>
        {
            var path = Path.Combine(outDir, picture + ".png");
            SaveQaFrame(window, path);
            written.Add(path);
        }), CancellationToken.None);

        Assert.Equal(QaScreens.Length * QaSizes.Length * 2 + QaHighContrastScreens.Length, written.Count);
        // Fluent controls really drew: a themed picture is far from one flat colour (a blank or unstyled frame is a few hundred bytes).
        Assert.All(written, p => Assert.True(new FileInfo(p).Length > 8000, $"{Path.GetFileName(p)} looks blank"));
    }

}

/// <summary>Helpers of MainWindowQaPicturesTests that other test classes also use (imported with using static).</summary>
internal static class MainWindowQaPicturesSupport
{
    /// <summary>V200 S0: the QA screens' own profile store, one "Default" profile in a temp folder (set as ProfileStoreOverride), so
    /// the pictures and baselines never follow the machine's real profiles (LibraryPaths.Profiles is the real store, or null under
    /// TALLGRASS_LIBRARY, as in a track worktree, which hid the profile chip). Nothing writes to it.</summary>
    internal static ProfileStore QaProfiles => QaProfileStore.Value;

    private static readonly Lazy<ProfileStore> QaProfileStore = new(() => ProfilesViewSupport.NewProfileStore().Store);

    private static readonly System.Reflection.MethodInfo RefreshProfileChip =
        typeof(MainWindow).GetMethod("RefreshProfileChip", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
        ?? throw new MissingMethodException(nameof(MainWindow), "RefreshProfileChip");

    /// <summary>Gives a new QA window <see cref="QaProfiles"/>. The constructor drew the chip before the override was set (the
    /// XAML initial "T" until a page change), so the chip is drawn again here, as a real run draws it from the start.</summary>
    internal static MainWindow WithQaProfiles(this MainWindow window)
    {
        window.ProfileStoreOverride = QaProfiles;
        RefreshProfileChip.Invoke(window, null);
        return window;
    }

    /// <summary>The QA widths of 07-design-qa.md C1 (LF2-2 added 1280 and 1920).</summary>
    internal static readonly (int Width, int Height)[] QaSizes = [(1100, 720), (1280, 800), (1500, 900), (1920, 1080)];

    /// <summary>Every C1 screen: its picture name, whether the library has answered the first-run question, and how to reach it.</summary>
    internal static readonly (string Name, bool Answered, Action<MainWindow> Open)[] QaScreens =
    [
        ("first-run", false, _ => { }),
        ("home", true, _ => { }),
        ("library-search", true, w => w.FindControl<TextBox>("SearchBox")!.Text = "Crystal"),
        ("game", true, w => w.SelectCard(0)),
        ("game-connect", true, w => { w.SelectCard(0); w.SelectGameTab(GameTab.Connect); }), // V200-14 step 2.3: the Game hub's Connect tab
        ("pokemon", true, w => w.GoTo(AppPage.Pokemon)),
        ("vault", true, w => w.GoTo(AppPage.Vault)),
        ("event-gallery", true, w => w.GoTo(AppPage.EventGallery)),
        ("transfer", true, w => w.GoTo(AppPage.Transfer)),
        // V200-14 step 2.7: the Tools page is gone; the Link Room and Soul Link open from a game page, Library care from Settings.
        ("game-linkroom", true, w => { w.SelectCard(0); w.OpenFromGame(w.GamePageEntry!, AppPage.LinkRoom); }),
        ("game-soullink", true, w => { w.SelectCard(0); w.OpenFromGame(w.GamePageEntry!, AppPage.SoulLink); w.SoulLinkPage!.SetOn(true); }),
        ("settings-librarycare", true, w => w.GoTo(AppPage.LibraryCare)),
        ("settings-play", true, w => { w.GoTo(AppPage.Settings); w.OpenSettingsSectionForTest("play"); }),
        ("settings-controls", true, w => { w.GoTo(AppPage.Settings); w.OpenSettingsSectionForTest("controls"); }),
        ("settings-display", true, w => { w.GoTo(AppPage.Settings); w.OpenSettingsSectionForTest("display"); }),
        ("settings-library", true, w => { w.GoTo(AppPage.Settings); w.OpenSettingsSectionForTest("library"); }),
        ("settings-advanced", true, w => { w.GoTo(AppPage.Settings); w.OpenSettingsSectionForTest("advanced"); }),
        ("settings-about", true, w => { w.GoTo(AppPage.Settings); w.OpenSettingsSectionForTest("about"); }),
        ("tv", true, w => w.OpenTv()),
        // V200-17 step 3: the pad folder browser on fixed places (never the machine's own folders), the first place picked.
        ("tv-addgames", true, w =>
        {
            w.PadBrowserPlaces = [new FolderRow("Desktop", @"C:\Users\Player\Desktop"), new FolderRow("Documents", @"C:\Users\Player\Documents"),
                new FolderRow("Downloads", @"C:\Users\Player\Downloads"), new FolderRow("Games (D:)", @"D:\")];
            w.OpenTv();
            w.OpenPadBrowser();
        }),
    ];

    /// <summary>TGU-12 (editor audit 16 Oct): the key screens that also keep a HighContrast baseline, at 1100 wide only.</summary>
    /// <summary>V200-15: the library path the Settings Library folder row shows in QA pictures.</summary>
    internal const string QaLibraryFolderShown = @"C:\Users\Player\Tallgrass\Library";

    internal static readonly string[] QaHighContrastScreens =
    [
        "first-run", "home", "library-search", "game", "game-connect", "pokemon", "vault", "event-gallery", "game-linkroom",
        "settings-play", "settings-display", "settings-about", "tv",
    ];

    /// <summary>Opens every QA screen at both widths in Dark and Light and calls <paramref name="each"/> with the picture name
    /// (<c>screen-width-theme</c>) while the window is shown; restores Dark afterwards. Must run on the UI thread.</summary>
    internal static void ForEachQaScreen(Action<string, MainWindow, int, int> each)
    {
        using var today = PinQaToday();
        foreach (var theme in new[] { ThemeChoice.Dark, ThemeChoice.Light })
        {
            foreach (var (name, answered, open) in QaScreens)
            {
                var library = QaSampleLibrary(answered ? theme : null);
                foreach (var (width, height) in QaSizes)
                {
                    var window = new MainWindow(library, _ => { }) { Width = width, Height = height }.WithQaProfiles();
                    window.UseVersionForTest("1.7.0");
                    window.FreezeClockForTest("9:41 AM");
                    window.LibraryFolderShownOverride = QaLibraryFolderShown; // V200-15: the library is a random temp folder
                    window.Show();
                    if (!answered)
                    {
                        // The first-run screen has no prefs file yet; the look still follows the theme under test.
                        Ui.ApplyTheme(Avalonia.Application.Current!, theme);
                    }

                    open(window);
                    each($"{name}-{width}-{theme.ToString().ToLowerInvariant()}", window, width, height);
                    window.Close();
                }
            }
        }

        Ui.ApplyTheme(Avalonia.Application.Current!, ThemeChoice.Dark); // the app default, for the tests that follow
    }

    /// <summary>Opens each <see cref="QaHighContrastScreens"/> screen at 1100 in HighContrast and calls <paramref name="each"/> with
    /// the picture name (<c>screen-1100-highcontrast</c>) while the window is shown; restores Dark afterwards. UI thread only.</summary>
    internal static void ForEachHighContrastQaScreen(Action<string, MainWindow> each)
    {
        using var today = PinQaToday();
        var (width, height) = QaSizes[0];
        foreach (var (name, answered, open) in QaScreens.Where(s => QaHighContrastScreens.Contains(s.Name)))
        {
            var window = new MainWindow(QaSampleLibrary(answered ? ThemeChoice.HighContrast : null), _ => { }) { Width = width, Height = height }.WithQaProfiles();
            window.UseVersionForTest("1.7.0");
            window.FreezeClockForTest("9:41 AM");
            window.LibraryFolderShownOverride = QaLibraryFolderShown;
            window.Show();
            Ui.ApplyTheme(Avalonia.Application.Current!, ThemeChoice.HighContrast);
            open(window);
            each($"{name}-{width}-highcontrast", window);
            window.Close();
        }

        Ui.ApplyTheme(Avalonia.Application.Current!, ThemeChoice.Dark);
    }

    /// <summary>V200-6: the Home "Today" card is always on now (Classic too) and names today's weekday event, so the QA screens pin
    /// the day (a Wednesday) or every baseline would change with the calendar. Disposing restores the real clock.</summary>
    internal static IDisposable PinQaToday()
    {
        var before = MainWindow.TodayNow;
        MainWindow.TodayNow = () => new DateTime(2026, 11, 11, 12, 0, 0);
        return new QaTodayPin(before);
    }

    internal sealed class QaTodayPin(Func<DateTime> before) : IDisposable
    {
        public void Dispose() => MainWindow.TodayNow = before;
    }

    /// <summary>A fixed five-game library (GB, GBC, GBA, DS and a GBC hack) with fixed dates, so every run draws the same screens.
    /// <paramref name="theme"/> null is a new install instead (V200-16): an empty library with no prefs file, so the window opens on the
    /// first run's welcome screen.</summary>
    internal static string QaSampleLibrary(ThemeChoice? theme)
    {
        var libraryDir = Path.Combine(Directory.CreateTempSubdirectory("tallgrass-qa-").FullName, "library");
        if (theme is null)
        {
            Directory.CreateDirectory(libraryDir);
            return libraryDir;
        }

        var imported = new DateTimeOffset(2026, 10, 1, 9, 0, 0, TimeSpan.Zero);
        var games = new (GameSystem System, string Title, string Code, int Gen, string File, bool Hack)[]
        {
            (GameSystem.GameBoy, "Pokémon Red Version", "POKEMON RED", 1, "red.gb", false),
            (GameSystem.GameBoyColor, "Pokémon Crystal Version", "BYTE", 2, "crystal.gbc", false),
            (GameSystem.GameBoyAdvance, "Pokémon Emerald Version", "BPEE", 3, "emerald.gba", false),
            (GameSystem.NintendoDS, "Pokémon Platinum Version", "CPUE", 4, "platinum.nds", false),
            (GameSystem.GameBoyColor, "Pokémon Crystal Legacy", "BYTE", 2, "crystal-legacy.gbc", true),
        };
        var entries = new List<LibraryEntry>();
        for (var i = 0; i < games.Length; i++)
        {
            var g = games[i];
            var relative = Path.Combine(g.System.ToString(), g.File);
            Directory.CreateDirectory(Path.Combine(libraryDir, g.System.ToString()));
            File.WriteAllBytes(Path.Combine(libraryDir, relative), new byte[0x8000]);
            var sha = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(g.File)));
            entries.Add(new LibraryEntry(g.System, g.Title, g.Code, "USA", g.Gen, relative, sha, imported.AddMinutes(i), g.File, IsHack: g.Hack));
        }

        VersionedJson.Write(Path.Combine(libraryDir, "library.json"), entries);
        new AppPrefsStore(libraryDir).Save(AppPrefs.For(PlayStyle.Classic, "1.7.0") with { Theme = theme.Value });
        return libraryDir;
    }

    /// <summary>Lets background loads (covers, journal) land, renders one frame and writes it as a PNG; returns its pixel size.</summary>
    internal static Avalonia.PixelSize SaveQaFrame(TopLevel top, string path)
    {
        var frame = CaptureQaFrame(top);
        using var file = File.Create(path);
        frame.Save(file, new PngBitmapEncoderOptions());
        return frame.PixelSize;
    }

    /// <summary>Lets background loads land and style transitions finish, then renders one frame.</summary>
    internal static Bitmap CaptureQaFrame(TopLevel top)
    {
        HeroArtTests.Settle(); // V200-11: hero art and the page background load off the UI thread
        for (var i = 0; i < 6; i++)
        {
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            Thread.Sleep(20);
        }

        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        return top.CaptureRenderedFrame() ?? throw new InvalidOperationException("no rendered frame");
    }

    /// <summary>test-results/visual/ under the repo root (07-design-qa.md C1 output).</summary>
    internal static string QaOutDir()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "Tallgrass.sln")))
            {
                return Directory.CreateDirectory(Path.Combine(dir.FullName, "test-results", "visual")).FullName;
            }
        }

        throw new DirectoryNotFoundException("repo root (Tallgrass.sln) not found");
    }
}
