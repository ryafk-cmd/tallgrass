using Avalonia.Controls;
using Tallgrass.Core;
using Xunit;
using static Tallgrass.App.Tests.MainWindowSupport;
using static Tallgrass.App.Tests.MainWindowQaPicturesSupport;

namespace Tallgrass.App.Tests;

/// <summary>Task V125-5: the 3-step first-run tour on Home, the news card read from CHANGELOG.md, and the About page's switch and buttons.</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed partial class MainWindowIntroTests : HeadlessTestBase
{
    private static bool HasLine(MainWindow window, string start) => window.HomeCardLines.Any(l => l.StartsWith(start, StringComparison.Ordinal));

    [Fact]
    public async Task TourStartsForANewPlayerInThreeStepsThenNeverReturnsAndNewsIsSkippedForThem()
    {
        await Session.Dispatch(() =>
        {
            var library = NewLibraryWithOneRedGame();
            var window = new MainWindow(library, _ => { });
            window.UseVersionForTest("1.24.0");
            window.Show();
            // V200-6: no "How do you like to play?" card any more; a library with games and no prefs file gets the tour at once
            // (V200-16: an empty new install gets the 3-screen first run instead, FirstRunTests).
            Assert.True(HasLine(window, "Step 1 of 3"));
            Assert.False(HasLine(window, "New in this update"));
            Assert.True(window.PressHomeCardButton("TourNextButton"));
            Assert.True(HasLine(window, "Step 2 of 3"));
            Assert.True(window.PressHomeCardButton("TourNextButton"));
            Assert.True(HasLine(window, "Step 3 of 3"));
            Assert.False(window.PressHomeCardButton("TourSkipButton")); // no Skip on the last step
            Assert.True(window.PressHomeCardButton("TourDoneButton"));
            Assert.False(HasLine(window, "Step "));
            Assert.False(HasLine(window, "New in this update"));
            var prefs = new AppPrefsStore(library).Read();
            Assert.False(prefs.TourPending);
            Assert.Equal("1.24.0", prefs.LastSeenVersion);
            window.Close();

            var again = new MainWindow(library, _ => { });
            again.UseVersionForTest("1.24.0");
            again.Show();
            Assert.False(HasLine(again, "Step "));
            again.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task SkippingEndsTheTourAtOnce()
    {
        await Session.Dispatch(() =>
        {
            var library = NewLibraryWithOneRedGame();
            var window = new MainWindow(library, _ => { });
            window.Show();
            Assert.True(window.PressHomeCardButton("TourSkipButton"));
            Assert.False(HasLine(window, "Step "));
            Assert.False(new AppPrefsStore(library).Read().TourPending);
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task SwitchOffHidesBothCardsAndAboutButtonsStillShowThemWithPlainTextFromTheChangelog()
    {
        await Session.Dispatch(() =>
        {
            var library = NewLibraryWithOneRedGame();
            var store = new AppPrefsStore(library);
            store.Choose(PlayStyle.Classic, "1.24.0");
            store.Update(p => p with { IntroCards = false });
            var window = new MainWindow(library, _ => { });
            window.UseVersionForTest("1.24.0");
            window.Show();
            Assert.False(HasLine(window, "Step "));
            Assert.False(HasLine(window, "New in this update"));

            window.GoTo(AppPage.Settings);
            window.OpenSettingsSectionForTest("about");
            Assert.Contains("intro-cards", window.VisibleSettingIds);
            Assert.Equal(FeatureKind.Core, FeatureCatalogue.All.Single(f => f.Id == "intro-cards").Kind);
            Assert.False(window.FindControl<ToggleSwitch>("IntroCardsCheck")!.IsChecked);

            window.FindControl<Button>("ShowWhatsNewButton")!.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            Assert.Equal(AppPage.Home, window.CurrentPage);
            Assert.True(HasLine(window, "New in this update (1.24.0)"));
            Assert.DoesNotContain(window.HomeCardLines, l => l.Contains('`') || l.Contains("**"));
            Assert.True(window.PressHomeCardButton("WhatsNewDismissButton"));

            window.GoTo(AppPage.Settings);
            window.OpenSettingsSectionForTest("about");
            window.FindControl<Button>("ShowTourButton")!.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            Assert.True(HasLine(window, "Step 1 of 3"));

            window.GoTo(AppPage.Settings);
            window.OpenSettingsSectionForTest("about");
            var check = window.FindControl<ToggleSwitch>("IntroCardsCheck")!;
            check.IsChecked = true;
            Assert.True(store.Read().IntroCards);
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    [Trait("Suite", "QaVisual")]
    public async Task IntroCardPicturesAreWrittenForTheDesignCheck()
    {
        var outDir = Directory.CreateDirectory(Path.Combine(QaBaseline.RepoRoot(), "artifacts", "V125-5")).FullName;
        await Session.Dispatch(() =>
        {
            foreach (var theme in new[] { ThemeChoice.Dark, ThemeChoice.Light })
            {
                var library = QaSampleLibrary(theme);
                foreach (var (width, height) in new[] { (1100, 720), (1500, 900) })
                {
                    foreach (var (name, button) in new[] { ("tour", "ShowTourButton"), ("news", "ShowWhatsNewButton") })
                    {
                        var window = new MainWindow(library, _ => { }) { Width = width, Height = height };
                        window.UseVersionForTest("1.24.0");
                        window.FreezeClockForTest("9:41 AM");
                        window.Show();
                        window.GoTo(AppPage.Settings);
                        window.OpenSettingsSectionForTest("about");
                        window.FindControl<Button>(button)!.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
                        var size = SaveQaFrame(window, Path.Combine(outDir, $"{name}-{width}-{theme.ToString().ToLowerInvariant()}.png"));
                        Assert.Equal(new Avalonia.PixelSize(width, height), size);
                        window.Close();
                    }
                }
            }

            Ui.ApplyTheme(Avalonia.Application.Current!, ThemeChoice.Dark);
            return Task.CompletedTask;
        }, CancellationToken.None);
    }
}
