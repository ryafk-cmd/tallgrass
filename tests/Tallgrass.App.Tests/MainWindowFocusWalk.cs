using System.Globalization;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using Avalonia.VisualTree;
using Tallgrass.Core;
using Xunit;
using static Tallgrass.App.Tests.MainWindowQaPicturesSupport;

namespace Tallgrass.App.Tests;

/// <summary>Task V123-6: Tab walks every hub and its sub-pages. Each stop must be visible, enabled, on screen and drawn with the keyboard
/// focus state; the walk must come back round (no trap, no loop shorter than the page); and Esc from a sub-page lands on its hub.</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed partial class MainWindowFocusWalkTests : HeadlessTestBase
{
    /// <summary>The three hubs, then pages reached from them (Esc goes Back to the page's hub). V200-14 step 2.7: no Tools page; names follow
    /// the bar (home, pokemon).</summary>
    private static readonly (string Name, AppPage Page, string? Section)[] FocusWalkScreens =
    [
        ("home", AppPage.Home, null),
        ("pokemon", AppPage.Pokemon, null),
        ("settings", AppPage.Settings, null),
        ("settings-play", AppPage.Settings, "play"),
        ("settings-controls", AppPage.Settings, "controls"),
        ("settings-display", AppPage.Settings, "display"),
        ("settings-library", AppPage.Settings, "library"),
        ("settings-advanced", AppPage.Settings, "advanced"),
        ("settings-about", AppPage.Settings, "about"),
        ("vault", AppPage.Vault, null),
        ("event-gallery", AppPage.EventGallery, null),
        ("transfer", AppPage.Transfer, null),
        ("link-room", AppPage.LinkRoom, null),
        ("library-care", AppPage.LibraryCare, null),
    ];

    private const int FocusWalkLimit = 120;

    /// <summary>V124-3: at 84 wide the tight bar clipped "Search" to "Sear" beside the magnifier; every bar width keeps room for its placeholder.</summary>
    [Fact]
    public async Task TopBarSearchBoxKeepsRoomForItsPlaceholderAtEveryBarWidth()
    {
        var narrow = new List<string>();
        await Session.Dispatch(() =>
        {
            foreach (var (width, minimum) in new[] { (760, 112.0), (800, 112.0), (900, 140.0), (1100, 200.0) })
            {
                var window = new MainWindow(QaSampleLibrary(ThemeChoice.Dark), _ => { }) { Width = width, Height = 720 };
                window.UseVersionForTest("1.7.0");
                window.Show();
                window.GoTo(AppPage.Home);
                if (window.SearchBox.Width != minimum) narrow.Add(width + ": " + window.SearchBox.Width);
                window.Close();
            }
        }, CancellationToken.None);
        Assert.True(narrow.Count == 0, "search box too narrow: " + string.Join("; ", narrow));
    }

    [Fact]
    public async Task FocusWalkTabVisitsEveryHubAndPageWithAVisibleFocusStateAndEscGoesBack()
    {
        var report = new StringBuilder();
        var problems = new List<string>();
        var inv = CultureInfo.InvariantCulture;
        await Session.Dispatch(() =>
        {
            foreach (var (name, page, section) in FocusWalkScreens)
            {
                var window = new MainWindow(QaSampleLibrary(ThemeChoice.Dark), _ => { }) { Width = 1100, Height = 720 };
                window.UseVersionForTest("1.7.0");
                window.Show();
                window.GoTo(page);
                if (section is not null) window.OpenSettingsSectionForTest(section);
                CaptureQaFrame(window);
                window.Focus();

                var stops = new List<Control>();
                var seen = new HashSet<Control>();
                var cycled = false;
                (Visual? Area, double X, double Y)? last = null;
                for (var i = 0; i < FocusWalkLimit; i++)
                {
                    window.KeyPressQwerty(PhysicalKey.Tab, RawInputModifiers.None);
                    Dispatcher_RunJobs();
                    if (window.FocusManager!.GetFocusedElement() is not Control c)
                    {
                        problems.Add(name + ": Tab " + (i + 1) + " left no focused control");
                        break;
                    }

                    if (!seen.Add(c)) { cycled = true; break; }
                    stops.Add(c);
                    var where = Describe(window, c);
                    report.AppendLine(string.Format(inv, "{0} #{1,2} {2}", name, stops.Count, where));
                    if (!c.IsEffectivelyVisible || !c.IsEffectivelyEnabled || !c.Focusable)
                        problems.Add(name + " stop " + stops.Count + " " + where + ": not visible, enabled and focusable");
                    if (!c.Classes.Contains(":focus-visible"))
                        problems.Add(name + " stop " + stops.Count + " " + where + ": no keyboard focus state");
                    // Reading order: a stop may sit higher than the last one only when it starts a new column (the Settings list to its page)
                    // or a new scroll area; inside one scroll area, position is measured on the scrolled content so scrolling cannot fake a jump.
                    var area = c.FindAncestorOfType<ScrollViewer>()?.Content as Visual;
                    var inArea = area is not null ? c.TranslatePoint(default, area) : c.TranslatePoint(default, window);
                    if (inArea is { } here)
                    {
                        if (last is { } before && before.Area == area && here.Y < before.Y - 8 && here.X < before.X + 100)
                            problems.Add(name + " stop " + stops.Count + " " + where + ": goes back up the page (" + before.Y.ToString("0", inv) + " to " + here.Y.ToString("0", inv) + ")");
                        last = (area, here.X, here.Y);
                    }

                    // The ring sits up to 8 px outside the control: its bottom edge must be on screen too (the top bar sits at the top, so only the bottom is checked).
                    if (c.TranslatePoint(new Point(0, c.Bounds.Height), window) is { } foot && foot.Y + 8 > window.Bounds.Height)
                        problems.Add(name + " stop " + stops.Count + " " + where + ": focus ring runs off the bottom of the window (bottom " + foot.Y.ToString("0", inv) + ")");
                    var origin = c.TranslatePoint(new Point(c.Bounds.Width / 2, c.Bounds.Height / 2), window);
                    if (origin is not { } p || p.X < 0 || p.Y < 0 || p.X > window.Bounds.Width || p.Y > window.Bounds.Height)
                        problems.Add(name + " stop " + stops.Count + " " + where + ": centre off screen " + origin);
                }

                if (!cycled) problems.Add(name + ": Tab did not come back round in " + FocusWalkLimit + " presses");
                if (stops.Count < 2) problems.Add(name + ": only " + stops.Count + " stops");
                report.AppendLine(name + ": " + stops.Count + " stops, cycled " + cycled);

                // Esc: a sub-page goes back to its hub; a hub, or a Pokémon tab (V200-14 step 2.5), stays.
                window.Focus();
                window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
                if (!IsHubPage(window.CurrentPage) && !PokemonAreaView.IsTab(window.CurrentPage))
                    problems.Add(name + ": Esc landed on " + window.CurrentPage + ", not a hub");
                window.Close();
            }
        }, CancellationToken.None);

        File.WriteAllText(Path.Combine(QaBaseline.RepoRoot(), "test-results", "focus-walk.txt"), report.ToString());
        Assert.True(problems.Count == 0, string.Join("\n", problems));
    }

    /// <summary>Pictures of the focus ring on each hub (artifacts/V123-6/after): the first content stop and a later one, Dark and Light.</summary>
    [Fact]
    public async Task FocusWalkPicturesShowTheRingOnEachHub()
    {
        var dir = Directory.CreateDirectory(Path.Combine(QaBaseline.RepoRoot(), "artifacts", "V123-6", "after")).FullName;
        Assert.Equal(18, await WriteFocusPicturesAsync(dir, 1100, 720));
    }

    /// <summary>V124-2: the same pictures at 1500 x 900 (the Light 1500 focus pictures left UNVERIFIED in 1.23).</summary>
    [Fact]
    public async Task FocusWalkPicturesAt1500ShowTheRingOnEachHub()
    {
        var dir = Directory.CreateDirectory(Path.Combine(QaBaseline.RepoRoot(), "artifacts", "V124-2", "focus")).FullName;
        Assert.Equal(18, await WriteFocusPicturesAsync(dir, 1500, 900));
    }

    private async Task<int> WriteFocusPicturesAsync(string dir, int width, int height)
    {
        var written = 0;
        await Session.Dispatch(() =>
        {
            foreach (var theme in new[] { ThemeChoice.Dark, ThemeChoice.Light })
                foreach (var (page, name) in new[] { (AppPage.Home, "home"), (AppPage.Pokemon, "pokemon"), (AppPage.Settings, "settings") })
                {
                    var window = new MainWindow(QaSampleLibrary(theme), _ => { }) { Width = width, Height = height };
                    window.UseVersionForTest("1.7.0");
                    window.Show();
                    window.GoTo(page);
                    CaptureQaFrame(window);
                    window.Focus();
                    // One Tab reaches the hub bar; six more reach content.
                    foreach (var (label, presses) in new[] { ("nav", 1), ("content-a", 6), ("content-b", 6) })
                    {
                        for (var i = 0; i < presses; i++) window.KeyPressQwerty(PhysicalKey.Tab, RawInputModifiers.None);
                        SaveQaFrame(window, Path.Combine(dir, name + "-" + theme.ToString().ToLowerInvariant() + "-" + label + ".png"));
                        written++;
                    }

                    window.Close();
                }
        }, CancellationToken.None);
        return written;
    }

    private static bool IsHubPage(AppPage p) => p is AppPage.Home or AppPage.Pokemon or AppPage.Settings;

    private static void Dispatcher_RunJobs() => Avalonia.Threading.Dispatcher.UIThread.RunJobs();

    private static string Describe(Window window, Control c)
    {
        var p = c.TranslatePoint(new Point(0, 0), window) ?? default;
        var text = c is ContentControl { Content: string s } ? s : c is TextBox t ? t.PlaceholderText ?? "" : "";
        return string.Format(CultureInfo.InvariantCulture, "{0}#{1} \"{2}\" at {3:0},{4:0} {5:0}x{6:0} focus-visible={7}",
            c.GetType().Name, c.Name, text.Length > 24 ? text[..24] : text, p.X, p.Y, c.Bounds.Width, c.Bounds.Height,
            c.Classes.Contains(":focus-visible"));
    }
}
