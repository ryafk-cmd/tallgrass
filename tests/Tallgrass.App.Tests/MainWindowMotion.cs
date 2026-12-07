using Avalonia;
using Avalonia.Animation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.VisualTree;
using Tallgrass.App.Theme;
using Tallgrass.Core;
using Xunit;
using static Tallgrass.App.Tests.MainWindowQaPicturesSupport;
using static Tallgrass.App.Tests.MainWindowSupport;

namespace Tallgrass.App.Tests;

/// <summary>Task V115-11b: card lift and press, the hero crossfade, skeletons, directional focus and the shortcut tooltips.</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed partial class MainWindowMotionTests : HeadlessTestBase
{
    private static string ScaleOf(Visual visual) =>
        visual.RenderTransform is { } t
            ? t.Value.M11.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)
            : "1.00";

    /// <summary>Task LF3-8: the timings of the audit (card lift, page entry, art crossfade) are the Fast, Page and Backdrop tokens (150 ms each
    /// since V200-18, look rule 13); the page host fades over the Page token; Reduce Motion zeroes them all.</summary>
    [Fact]
    public async Task CardLiftPageEntryAndArtCrossfadeUseTheThreeMotionTokensAndReduceMotionZeroesThem()
    {
        await Session.Dispatch(() =>
        {
            var pageFade = PageFade.Enabled;
            try
            {
                PageFade.Enabled = true;
                var window = new MainWindow(QaSampleLibrary(ThemeChoice.Dark), _ => { }) { Width = 1100, Height = 800 };
                window.Show();
                // V200-11: hero art and page background. V200-18 (look rule 13): every move but the three is 150 ms; Hero is the tile-to-hero move.
                var expected = new (string Key, int Ms)[] { ("TgMotionFast", 150), ("TgMotionPage", 150), ("TgMotionBackdrop", 150), ("TgMotionArtFade", 250), ("TgMotionHero", 280) };
                foreach (var (key, ms) in expected)
                {
                    Assert.True(window.TryFindResource(key, window.ActualThemeVariant, out var token), key);
                    Assert.Equal(TimeSpan.FromMilliseconds(ms), token);
                }

                var host = window.FindControl<StackPanel>("PageHost")!;
                var fade = Assert.Single(host.Transitions!.OfType<DoubleTransition>());
                Assert.Equal(TimeSpan.FromMilliseconds(150), fade.Duration);
                window.Close();

                var reduced = QaSampleLibrary(ThemeChoice.Dark);
                new AppPrefsStore(reduced).Update(p => p with { ReduceMotion = true });
                window = new MainWindow(reduced, _ => { }) { Width = 1100, Height = 800 };
                window.Show();
                foreach (var (key, _) in expected)
                {
                    Assert.True(window.TryFindResource(key, window.ActualThemeVariant, out var token), key);
                    Assert.Equal(TimeSpan.Zero, token);
                }

                host = window.FindControl<StackPanel>("PageHost")!;
                Assert.All(host.Transitions!.OfType<DoubleTransition>(), t => Assert.Equal(TimeSpan.Zero, t.Duration));
                window.Close();
            }
            finally
            {
                PageFade.Enabled = pageFade;
                PageFade.ReduceMotion = false;
                Ui.ApplyReduceMotion(Avalonia.Application.Current!, false);
            }

            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    /// <summary>V200-18 B1 (look rule 13): three moves only. Hero (tile to hero, 250-300 ms), ArtFade (250 ms) and Launch (200 ms); every
    /// other duration token is 150 ms; Pulse is a loading loop, not a move. Every TgMotion* key in Motion.axaml is in Ui.MotionTokens (so
    /// Reduce motion zeroes it), and Reduce motion makes the three cuts.</summary>
    private static readonly string[] ThreeMoves = ["TgMotionHero", "TgMotionArtFade", "TgMotionLaunch"];

    [Fact]
    public async Task OnlyTheThreeRule13MovesRunLongerThan150MsAndReduceMotionCutsThem()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(root.FullName, "Tallgrass.sln")))
        {
            root = root.Parent!;
        }

        var axaml = File.ReadAllText(Path.Combine(root.FullName, "src", "Tallgrass.App", "Theme", "Palette", "Motion.axaml"));
        var keys = System.Text.RegularExpressions.Regex.Matches(axaml, "x:TimeSpan x:Key=\"(TgMotion\\w+)\"").Select(m => m.Groups[1].Value).ToList();
        Assert.Equal(keys.Order(StringComparer.Ordinal), Ui.MotionTokens.Order(StringComparer.Ordinal));

        await Session.Dispatch(() =>
        {
            try
            {
                var window = new MainWindow(QaSampleLibrary(ThemeChoice.Dark), _ => { }) { Width = 1100, Height = 800 };
                window.Show();
                TimeSpan Token(string key) => window.TryFindResource(key, window.ActualThemeVariant, out var t) && t is TimeSpan s ? s : TimeSpan.MinValue;
                foreach (var key in Ui.MotionTokens)
                {
                    var ms = Token(key).TotalMilliseconds;
                    switch (key)
                    {
                        case "TgMotionHero": Assert.InRange(ms, 250, 300); break;
                        case "TgMotionArtFade": Assert.Equal(250, ms); break;
                        case "TgMotionLaunch": Assert.Equal(200, ms); break;
                        case "TgMotionPulse": break; // a loading loop
                        default: Assert.True(ms == 150, $"{key} is {ms} ms; look rule 13 allows instant or 150 ms"); break;
                    }
                }

                window.Close();
                var reduced = QaSampleLibrary(ThemeChoice.Dark);
                new AppPrefsStore(reduced).Update(p => p with { ReduceMotion = true });
                window = new MainWindow(reduced, _ => { }) { Width = 1100, Height = 800 };
                window.Show();
                Assert.False(PageFade.IsOn);
                foreach (var key in ThreeMoves)
                {
                    Assert.Equal(TimeSpan.Zero, Token(key));
                }

                window.Close();
            }
            finally
            {
                PageFade.ReduceMotion = false;
                Ui.ApplyReduceMotion(Avalonia.Application.Current!, false);
            }

            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task CoverCardsLiftOnHoverAndKeyFocusAndSinkWhenPressedWithTheMotionTokenAsDuration()
    {
        await Session.Dispatch(() =>
        {
            var pageFade = PageFade.Enabled;
            try
            {
                // Motion on: the card eases its transform over the Fast token.
                PageFade.Enabled = true;
                var library = QaSampleLibrary(ThemeChoice.Dark);
                var window = new MainWindow(library, _ => { }) { Width = 1100, Height = 800 };
                window.Show();
                var card = window.GetVisualDescendants().OfType<CoverCardView>().First();
                var move = Assert.Single(card.Transitions!.OfType<TransformOperationsTransition>());
                Assert.True(window.TryFindResource("TgMotionFast", window.ActualThemeVariant, out var fast));
                Assert.Equal((TimeSpan)fast!, move.Duration);
                Assert.True(move.Duration > TimeSpan.Zero);
                window.Close();

                // Motion off: the transform lands at once, so the end values can be read.
                var reduced = QaSampleLibrary(ThemeChoice.Dark);
                new AppPrefsStore(reduced).Update(p => p with { ReduceMotion = true });
                window = new MainWindow(reduced, _ => { }) { Width = 1100, Height = 800 };
                window.Show();
                card = window.GetVisualDescendants().OfType<CoverCardView>().First();
                // A transition ends on the next clock tick even at zero length; drop it so the style end values read at once.
                card.Transitions = null;
                var rest = ScaleOf(card);
                var pseudo = (IPseudoClasses)card.Classes;

                pseudo.Set(":pointerover", true);
                Assert.Contains("1.04", ScaleOf(card));
                Assert.Equal(1, card.ZIndex);
                pseudo.Set(":pointerover", false);
                Assert.Equal(rest, ScaleOf(card));

                pseudo.Set(":focus-visible", true);
                Assert.Contains("1.08", ScaleOf(card));
                pseudo.Set(":focus-visible", false);

                pseudo.Set(":pressed", true);
                Assert.Contains("0.98", ScaleOf(card));
                pseudo.Set(":pressed", false);

                // The nav pills sink too (D-26): the shared Button/ToggleButton press rule.
                var nav = window.FindControl<ToggleButton>("NavCollectionButton")!;
                nav.Transitions = null;
                ((IPseudoClasses)nav.Classes).Set(":pressed", true);
                Assert.Contains("0.98", ScaleOf(nav));
                window.Close();
            }
            finally
            {
                PageFade.Enabled = pageFade;
                PageFade.ReduceMotion = false;
                Ui.ApplyReduceMotion(Avalonia.Application.Current!, false);
            }

            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task HeroCrossfadeLayersTheNewPictureOverTheOldAndIsInstantWithMotionOff()
    {
        await Session.Dispatch(() =>
        {
            var pageFade = PageFade.Enabled;
            try
            {
                var library = QaSampleLibrary(ThemeChoice.Dark);
                var window = new MainWindow(library, _ => { }) { Width = 1100, Height = 800 };
                window.Show();
                var host = new Border { Child = new Grid() };
                var panel = window.FindControl<StackPanel>("HomeCardsPanel")!;
                panel.Children.Add(host);

                PageFade.Enabled = false;
                var first = host.Child;
                var instant = new Grid();
                Crossfade.Swap(host, instant);
                Assert.Same(instant, host.Child);
                Assert.NotSame(first, host.Child);

                PageFade.Enabled = true;
                var before = Crossfade.Started;
                var next = new Grid();
                Crossfade.Swap(host, next);
                Assert.Equal(before + 1, Crossfade.Started);
                var layers = Assert.IsType<Grid>(host.Child);
                Assert.Equal(new Control[] { instant, next }, layers.Children.ToArray());
                Assert.Equal(0, next.Opacity);
                var fade = Assert.Single(next.Transitions!.OfType<DoubleTransition>());
                Assert.True(window.TryFindResource("TgMotionBackdrop", window.ActualThemeVariant, out var backdrop));
                Assert.Equal((TimeSpan)backdrop!, fade.Duration);
                window.Close();
            }
            finally
            {
                PageFade.Enabled = pageFade;
            }

            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task JournalShowsSkeletonLinesWhileLoadingAndTheyStandStillWithReduceMotion()
    {
        await Session.Dispatch(async () =>
        {
            var library = NewLibraryWithOneRedGame();
            var window = new MainWindow(library, _ => { });
            window.Show();
            window.ToggleJournal();
            var panel = window.FindControl<StackPanel>("JournalPanel")!;
            var blocks = panel.GetVisualDescendants().OfType<Skeleton>().ToList();
            Assert.True(blocks.Count >= 3, "the Journal page shows no skeleton while it loads");
            Assert.All(blocks, b => Assert.Contains("skeleton", b.Classes));
            await window.JournalReady;
            Assert.Empty(panel.GetVisualDescendants().OfType<Skeleton>());
            window.Close();
            return 0; // a value makes this the awaited overload (a plain async lambda is async void)
        }, CancellationToken.None);
    }

    [Fact]
    public async Task ArrowKeysMoveFocusSpatiallyFromTheHeroToTheCoverGridAndNavTabsCarryTheirShortcuts()
    {
        await Session.Dispatch(() =>
        {
            var library = QaSampleLibrary(ThemeChoice.Dark);
            var window = new MainWindow(library, _ => { }) { Width = 1100, Height = 800 };
            window.Show();
            var modes = XYFocus.GetNavigationModes(window);
            Assert.True(modes.HasFlag(XYFocusNavigationModes.Keyboard) && modes.HasFlag(XYFocusNavigationModes.Gamepad));

            window.UpdateLayout();
            var cards = window.CoverGrid!.CardViews.ToList(); // V200-13: All games (the Hacks shelf above holds one card)
            Assert.True(cards.Count >= 2);
            cards[0].Focus();
            Assert.Same(cards[0], window.FocusManager!.GetFocusedElement());
            Assert.True(window.FocusManager.TryMoveFocus(NavigationDirection.Right));
            Assert.Same(cards[1], window.FocusManager.GetFocusedElement());

            Assert.Equal("Home (Ctrl+1)", ToolTip.GetTip(window.FindControl<ToggleButton>("NavPlayButton")!));
            Assert.Equal("Settings (Ctrl+3)", ToolTip.GetTip(window.FindControl<ToggleButton>("NavSettingsButton")!));
            Assert.Equal("Back (Esc)", ToolTip.GetTip(window.FindControl<Button>("BackButton")!));
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task CoverCardStatePicturesAreWrittenForTheDesignReview()
    {
        await Session.Dispatch(() =>
        {
            var window = new MainWindow(QaSampleLibrary(ThemeChoice.Dark), _ => { }) { Width = 1100, Height = 800 };
            window.Show();
            var card = window.GetVisualDescendants().OfType<CoverCardView>().First();
            var pseudo = (IPseudoClasses)card.Classes;
            var dir = QaOutDir();
            SaveQaFrame(window, Path.Combine(dir, "card-rest.png"));
            pseudo.Set(":pointerover", true);
            SaveQaFrame(window, Path.Combine(dir, "card-hover.png"));
            pseudo.Set(":pointerover", false);
            card.Focus(NavigationMethod.Tab);
            SaveQaFrame(window, Path.Combine(dir, "card-focus.png"));
            window.Focus();
            pseudo.Set(":pressed", true);
            SaveQaFrame(window, Path.Combine(dir, "card-pressed.png"));
            pseudo.Set(":pressed", false);
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }
}
