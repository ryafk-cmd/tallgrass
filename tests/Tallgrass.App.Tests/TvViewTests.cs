using Avalonia;
using Avalonia.Controls;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.VisualTree;
using Tallgrass.App.Theme;
using Tallgrass.Core;
using Xunit;
using static Tallgrass.App.Tests.TvViewSupport;
using static Tallgrass.App.Tests.MainWindowSupport;

namespace Tallgrass.App.Tests;

/// <summary>Task V17-4g2: the TV screen drawn from a TvShelf, on hand-built library rows whose files do not exist (art falls back to the
/// accent wash, the hero to "Not played yet"). Runs on the shared headless session.</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed partial class TvViewTests : HeadlessTestBase
{
    private static TvView NewTvView(List<string> played, List<string> backs, params LibraryEntry[] games) =>
        new(Path.Combine(Path.GetTempPath(), "tallgrass-no-library"), games, e => played.Add(e.Title), () => backs.Add("back"));

    [Fact]
    public async Task TheTvScreenShowsThePickedGameAndOneCardPerGame()
    {
        await Session.Dispatch(() =>
        {
            var view = NewTvView([], [], TvLibrary);

            Assert.Equal("Emerald", view.SelectedTitle);
            Assert.Equal(["All", "GBA", "DS"], view.PillLabels);
            Assert.Equal("All", view.CheckedPill);
            Assert.Equal(3, view.CardCount);
            Assert.Contains(view.HeroLines, l => l.EndsWith("Not played yet", StringComparison.Ordinal));
            Assert.Equal("Play", view.PlayLabel);
            Assert.True(view.PlayEnabled);
            Assert.Equal(["Play", "Back", "Console"], view.LegendTexts);
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task TheTvScreenStepsCardsAndConsolesAndPlaysTheSelectedGame()
    {
        await Session.Dispatch(() =>
        {
            var played = new List<string>();
            var backs = new List<string>();
            var view = NewTvView(played, backs, TvLibrary);

            view.Step(1);
            Assert.Equal("FireRed", view.SelectedTitle);
            view.Step(99);
            Assert.Equal("Platinum", view.SelectedTitle);
            view.StepConsole(1);
            Assert.Equal("GBA", view.CheckedPill);
            view.StepConsole(-1);
            Assert.Equal("All", view.CheckedPill);
            view.StepConsole(-1); // wraps from All back to the last pill
            Assert.Equal("DS", view.CheckedPill);
            Assert.Equal(1, view.CardCount);

            view.PlaySelected();
            view.GoBack();
            Assert.Equal(["Pokémon Platinum Version"], played);
            Assert.Single(backs);
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task BigPictureKeepsTheOneThemeAccentWhateverGameIsPickedAndAnEmptyLibraryStillDraws()
    {
        await Session.Dispatch(() =>
        {
            // V200-19 C1 (look rule 6): Play and the focus ring use the theme's TgAccent; a game's colour no longer recolours the app.
            var app = Application.Current!;
            var before = app.RequestedThemeVariant;
            app.RequestedThemeVariant = Avalonia.Styling.ThemeVariant.Dark; // a game accent could only apply in the Dark look
            HubLook.ApplyAccent(app, GameAccent.For("Pokémon Ruby Version")); // a stale game accent from elsewhere is cleared too
            var view = NewTvView([], [], TvLibrary);
            var first = HubLook.CurrentAccent(app);
            view.Step(2);
            var last = HubLook.CurrentAccent(app);
            HubLook.ApplyAccent(app, null);
            app.RequestedThemeVariant = before;

            Assert.Null(first);
            Assert.Null(last);

            var empty = NewTvView([], [], []);
            Assert.Equal("No games yet", empty.SelectedTitle);
            Assert.Equal(0, empty.CardCount);
            empty.PlaySelected();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task TheTvScreenShowsTheClockAndProfileInItsCornerAndAnHonestBackLegend()
    {
        await Session.Dispatch(() =>
        {
            var plain = new TvView(Path.Combine(Path.GetTempPath(), "tallgrass-no-library"), TvLibrary, _ => { }, () => { });
            Assert.Equal("", plain.ProfileText);
            Assert.Equal(["Play", "Back", "Console"], plain.LegendTexts);
            Assert.NotEmpty(plain.ClockText);

            // With the TV mode setting on, B stays on the TV screen, so the legend names Esc instead of promising B leaves.
            var started = new TvView(Path.Combine(Path.GetTempPath(), "tallgrass-no-library"), TvLibrary, _ => { }, () => { }, "Sam", backWithB: false);
            Assert.Equal("Sam", started.ProfileText);
            Assert.Equal(["Play", "Desktop", "Console"], started.LegendTexts);
            Assert.NotNull(started.GetLogicalDescendants().OfType<Border>().FirstOrDefault(b => b.Name == "TvProfile"));
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task TheTvPlayButtonIsTheBigPrimaryAction()
    {
        await Session.Dispatch(() =>
        {
            var view = NewTvView([], [], TvLibrary);
            var play = view.GetLogicalDescendants().OfType<Button>().First(b => b.Name == "TvPlay");
            Assert.Contains("tvplay", play.Classes);
            Assert.Contains("cta", play.Classes);
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task TheFocusedTileScalesAndTheBackdropFollowsTheFocus()
    {
        await Session.Dispatch(() =>
        {
            var view = NewTvView([], [], TvLibrary);
            HeroArtTests.Settle();
            var cards = view.GetLogicalDescendants().OfType<Button>().Where(b => b.Name?.StartsWith("TvCard", StringComparison.Ordinal) == true).ToList();
            Assert.Equal(3, cards.Count);
            Assert.All(cards, c => Assert.Equal((TvShelf.CardWidth, TvShelf.CardHeight), (c.Width, c.Height)));
            Assert.Equal([true, false, false], cards.Select(c => c.Classes.Contains("sel"))); // the theme scales ".tvcard.sel" to SelectedScale
            var first = view.Ambient.ShownKey;
            Assert.NotNull(first);

            view.Step(1);
            HeroArtTests.Settle();
            var moved = view.GetLogicalDescendants().OfType<Button>().Where(b => b.Name?.StartsWith("TvCard", StringComparison.Ordinal) == true).ToList();
            Assert.Equal([false, true, false], moved.Select(c => c.Classes.Contains("sel")));
            Assert.Same(cards[1], moved[1]); // a move inside the row only re-marks the focus: no cover is rebuilt or reloaded
            Assert.NotEqual(first, view.Ambient.ShownKey); // V200-17: the blurred-art ground follows the focused game
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task TheTvScreenIsAlwaysDrawnInTheDarkThemeWhateverTheWindowUses()
    {
        await Session.Dispatch(() =>
        {
            var view = NewTvView([], [], TvLibrary);
            var scope = Assert.IsType<Avalonia.Controls.ThemeVariantScope>(view.Child);
            Assert.Equal(Avalonia.Styling.ThemeVariant.Dark, scope.RequestedThemeVariant);
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task TheTvScreenStaysInHighContrastOnAPlainGround()
    {
        await Session.Dispatch(() =>
        {
            var window = new Window { Width = 1100, Height = 720, RequestedThemeVariant = TgThemeVariants.HighContrast };
            var view = NewTvView([], [], TvLibrary);
            window.Content = view;
            window.Show();
            HeroArtTests.Settle();
            window.UpdateLayout();
            try
            {
                var scope = Assert.IsType<Avalonia.Controls.ThemeVariantScope>(view.Child);
                Assert.Equal(TgThemeVariants.HighContrast, scope.RequestedThemeVariant);
                Assert.False(view.Ambient.IsVisible); // look rule 5: no blurred art in High contrast
                Assert.Equal(TvLibrary.Length, view.GetVisualDescendants().OfType<DesignedCover>().Count()); // V200-10 covers, no letter tiles
            }
            finally
            {
                window.Close();
            }

            return Task.CompletedTask;
        }, CancellationToken.None);
    }
}

public sealed partial class TvViewTests
{
    [Fact]
    public async Task EveryCoverHasItsNameUnderItNeverOnTheArt()
    {
        await Session.Dispatch(() =>
        {
            var view = NewTvView([], [], TvLibrary);
            Assert.Equal(["Emerald", "FireRed", "Platinum"], view.CardNames);
            var names = view.GetLogicalDescendants().OfType<TextBlock>().Where(t => t.Classes.Contains("tvcardname")).ToList();
            Assert.Equal(TvLibrary.Length, names.Count);
            Assert.Equal([true, false, false], names.Select(n => n.Classes.Contains("sel"))); // the focused game's name is the bright one
            foreach (var card in view.GetLogicalDescendants().OfType<Button>().Where(b => b.Classes.Contains("tvcard")))
            {
                Assert.Empty(card.GetLogicalDescendants().OfType<TextBlock>()); // look rule 2: no text on the art
            }

            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    /// <summary>V200-17 (look rule 12, board steam-big-picture): at 1920x1080 the Play button is at least 80 px tall, the covers are 300 px
    /// wide and 2:3, the focused one carries the 6 px accent ring, the names sit below the covers and the prompts sit bottom-right.</summary>
    [Fact]
    public async Task AtTenEightyPlayIsEightyTallCoversAreThreeHundredWideAndThePromptsSitBottomRight()
    {
        await Session.Dispatch(() =>
        {
            var window = new Window { Width = 1920, Height = 1080 };
            var view = NewTvView([], [], TvLibrary);
            window.Content = view;
            window.Show();
            HeroArtTests.Settle();
            window.UpdateLayout();
            try
            {
                var root = view.GetVisualDescendants().OfType<Grid>().First(g => g.Name == "TvRoot");
                Rect Box(Visual v) => v.TransformToVisual(root) is { } m ? new Rect(v.Bounds.Size).TransformToAABB(m) : default;

                var play = view.GetLogicalDescendants().OfType<Button>().First(b => b.Name == "TvPlay");
                Assert.True(play.Bounds.Height >= 80, "Play is " + play.Bounds.Height + " px tall");

                var cards = view.GetLogicalDescendants().OfType<Button>().Where(b => b.Classes.Contains("tvcard")).ToList();
                Assert.All(cards, c => Assert.Equal((304d, 456d), (c.Bounds.Width, c.Bounds.Height))); // rule 12's 300 px on the 4 px grid
                var rings = cards.Select(c => c.GetVisualDescendants().OfType<Border>().First(b => b.Classes.Contains("tvring"))).ToList();
                Assert.Equal(6, rings[0].BorderThickness.Top);
                Assert.True(rings[0].BorderBrush is Avalonia.Media.ISolidColorBrush { Color.A: > 0 }, "the focused cover is ringed");
                Assert.True(rings.Skip(1).All(r => r.BorderBrush is Avalonia.Media.ISolidColorBrush { Color.A: 0 }), "only the focused cover is ringed");

                var name = view.GetLogicalDescendants().OfType<TextBlock>().First(t => t.Classes.Contains("tvcardname"));
                Assert.True(Box(name).Top >= Box(cards[0]).Bottom, "the name sits under the cover");
                Assert.True(Box(name).Bottom <= 1080);

                var legend = view.GetLogicalDescendants().OfType<StackPanel>().First(p => p.Name == "TvLegend");
                Assert.True(Box(legend).Left > 960 && Box(legend).Bottom > 1000, "prompts at " + Box(legend));
                Assert.True(Box(legend).Top > Box(name).Bottom, "the prompts never sit on a name");
            }
            finally
            {
                window.Close();
            }

            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task TheTvHostPaintsItsOwnDarkBackgroundSoALightWindowNeverShowsThroughTheBars()
    {
        await Session.Dispatch(() =>
        {
            Ui.ApplyTheme(Application.Current!, ThemeChoice.Light);
            var window = new MainWindow(NewLibraryWithOneRedGame(), _ => { });
            window.Show();
            window.OpenTv();
            var host = window.FindControl<ContentControl>("TvHost")!;
            var brush = Assert.IsType<Avalonia.Media.SolidColorBrush>(host.Background);
            Assert.True(brush.Color.R < 0x30 && brush.Color.G < 0x30 && brush.Color.B < 0x30, "TV host background is not dark: " + brush.Color);
            window.Close();
            Ui.ApplyTheme(Application.Current!, ThemeChoice.Dark);
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    /// <summary>V200-19 LF3 F5: Big Picture is Dark in the Light look and High contrast in High contrast, and the window takes that look while
    /// it shows (so its caption buttons are drawn for the dark screen) with bars of the same ground; closing it gives the app's look back.</summary>
    [Fact]
    public async Task BigPictureGivesTheWindowItsOwnLookInEveryThemeAndGivesItBackOnClose()
    {
        await Session.Dispatch(() =>
        {
            var app = Application.Current!;
            foreach (var (choice, look) in new[] { (ThemeChoice.Light, Avalonia.Styling.ThemeVariant.Dark), (ThemeChoice.HighContrast, TgThemeVariants.HighContrast),
                (ThemeChoice.Dark, Avalonia.Styling.ThemeVariant.Dark) })
            {
                var window = new MainWindow(NewLibraryWithOneRedGame(), _ => { });
                window.Show();
                Ui.ApplyTheme(app, choice); // after the window has applied its library's own look
                var before = window.ActualThemeVariant;
                Assert.Equal(choice == ThemeChoice.Light ? Avalonia.Styling.ThemeVariant.Light : look, before);
                window.OpenTv();
                window.OpenPadBrowser();
                Assert.Equal(look, window.ActualThemeVariant);
                Assert.True(app.TryGetResource("TgBackBrush", look, out var back));
                Assert.Same(back, window.FindControl<ContentControl>("TvHost")!.Background);
                window.CloseTv();
                Assert.Equal(before, window.ActualThemeVariant);
                window.Close();
            }

            // A theme change while Big Picture shows re-picks its look; closing it hands the window back to the app's look.
            var open = new MainWindow(NewLibraryWithOneRedGame(), _ => { });
            open.Show();
            Ui.ApplyTheme(app, ThemeChoice.Light);
            open.OpenTv();
            Ui.ApplyTheme(app, ThemeChoice.HighContrast);
            Assert.Equal(TgThemeVariants.HighContrast, open.ActualThemeVariant);
            Ui.ApplyTheme(app, ThemeChoice.Light);
            Assert.Equal(Avalonia.Styling.ThemeVariant.Dark, open.ActualThemeVariant);
            open.CloseTv();
            Assert.Equal(Avalonia.Styling.ThemeVariant.Light, open.ActualThemeVariant);
            open.Close();

            Ui.ApplyTheme(app, ThemeChoice.Dark);
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    /// <summary>V200-17 step 4: the tile the screen's right edge cuts shows half its cover but no name (the pictures showed "Add gam");
    /// after the row slides, the name of a tile that now fits shows again.</summary>
    [Fact]
    public async Task ATileCutByTheRightEdgeHidesItsNameSoNoCutWordShows()
    {
        await Session.Dispatch(() =>
        {
            var view = new TvView(Path.Combine(Path.GetTempPath(), "tallgrass-no-library"), [.. TvLibrary, .. TvLibrary.Select(g => TvGame(g.System, g.Title + " Copy"))], _ => { }, () => { }, addGames: () => { });
            List<bool> Shown() => [.. view.GetLogicalDescendants().OfType<TextBlock>().Where(t => t.Classes.Contains("tvcardname")).Select(t => t.IsVisible)];

            Assert.Equal([true, true, true, true, true, false, false], Shown()); // 6 games and the Add games tile; tile 6 starts at x 1776
            // V200-19 C1 (look rule 12): 5 whole covers, then a faded peek (no hard cut): opaque to the gap after tile 5, 45 % at tile 6.
            Assert.Equal(5, TvView.WholeTiles);
            var fade = Assert.IsType<LinearGradientBrush>(view.RowFade);
            Assert.Equal([0xFF, 0xFF, 0x73, 0x00], fade.GradientStops.Select(g => (int)g.Color.A));
            Assert.Equal(1680.0 / 1840, fade.GradientStops[1].Offset, 6);
            Assert.Equal(1696.0 / 1840, fade.GradientStops[2].Offset, 6);
            // V200-19 LF D7: measured in the host's own pixels, so it stays put when the row slides (a relative mask followed the content).
            Assert.Equal(RelativeUnit.Absolute, fade.StartPoint.Unit);
            Assert.Equal(new RelativePoint(1840, 0, RelativeUnit.Absolute), fade.EndPoint);
            view.Step(1);
            Assert.Equal([true, true, true, true, true, true, false], Shown()); // the row slid one tile: the 6th now ends at 1664
            view.Step(5);
            Assert.True(view.GetLogicalDescendants().OfType<TextBlock>().Last(t => t.Classes.Contains("tvcardname")).IsVisible, "the focused Add games tile shows its name");
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    /// <summary>V200-18 B4 (look rule 13): the shelf slides over the Fast token (150 ms) when motion is on; under Reduce motion the row
    /// has no transition (a cut). The pick and the tile names do not depend on it.</summary>
    [Fact]
    public async Task TheShelfSlidesOver150MsAndReduceMotionMakesItACut()
    {
        await Session.Dispatch(() =>
        {
            var pageFade = PageFade.Enabled;
            try
            {
                PageFade.Enabled = true;
                var view = NewTvView([], [], TvLibrary);
                var window = new Window { Width = 1280, Height = 720, Content = view };
                window.Show();
                var first = view.SelectedTitle;
                view.Step(1);
                var slide = Assert.Single(view.RowTransitions!.OfType<Avalonia.Animation.TransformOperationsTransition>());
                Assert.Equal(TimeSpan.FromMilliseconds(150), slide.Duration);
                var second = view.SelectedTitle;
                Assert.NotEqual(first, second);

                PageFade.ReduceMotion = true;
                view.Step(1);
                Assert.Null(view.RowTransitions);
                Assert.NotEqual(second, view.SelectedTitle);
                window.Close();
            }
            finally
            {
                PageFade.Enabled = pageFade;
                PageFade.ReduceMotion = false;
            }

            return Task.CompletedTask;
        }, CancellationToken.None);
    }
}

/// <summary>Helpers of TvViewTests that other test classes also use (imported with using static).</summary>
internal static class TvViewSupport
{
    internal static LibraryEntry TvGame(GameSystem system, string title, bool hack = false) =>
        new(system, title, "CODE", "USA", 3, title + ".rom", "00", DateTimeOffset.UnixEpoch, title + ".rom", hack);

    internal static readonly LibraryEntry[] TvLibrary =
    [
        TvGame(GameSystem.GameBoyAdvance, "Pokémon Emerald Version"),
        TvGame(GameSystem.GameBoyAdvance, "Pokémon FireRed Version"),
        TvGame(GameSystem.NintendoDS, "Pokémon Platinum Version"),
    ];
}
