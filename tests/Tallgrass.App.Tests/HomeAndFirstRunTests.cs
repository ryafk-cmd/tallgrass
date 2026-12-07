using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.LogicalTree;
using Avalonia.VisualTree;
using Tallgrass.Core;
using Xunit;
using static Tallgrass.App.Tests.MainWindowSupport;
using static Tallgrass.App.Tests.MainWindowStructureSupport;
using static Tallgrass.App.Tests.VaultViewSupport;
using static Tallgrass.App.Tests.LinkRoomViewSupport;

namespace Tallgrass.App.Tests;

/// <summary>V200-7: the home page, the first run and the hubs (split out of MainWindowStructureTests). Runs on the shared headless session.</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed class HomeAndFirstRunTests : HeadlessTestBase
{
    [Fact]
    public async Task HubsReplaceTheToolbarAndEveryFeatureHasOneHome()
    {
        await Session.Dispatch(() =>
        {
            var window = new MainWindow(NewLibraryWithOneRedGame(), _ => { });
            window.Show();
            Assert.Equal(AppPage.Home, window.CurrentPage);
            Assert.True(window.FindControl<StackPanel>("ShelvesPanel")!.IsVisible);
            Assert.False(window.FindControl<StackPanel>("BackBar")!.IsVisible);
            Assert.True(window.FindControl<ToggleButton>("NavPlayButton")!.IsChecked);

            Click(window.FindControl<ToggleButton>("NavCollectionButton")!);
            Assert.Equal(AppPage.Pokemon, window.CurrentPage);
            Assert.False(window.FindControl<StackPanel>("ShelvesPanel")!.IsVisible);
            Assert.True(window.FindControl<StackPanel>("CollectionPanel")!.IsVisible);
            Assert.True(window.FindControl<ToggleButton>("NavCollectionButton")!.IsChecked);
            Assert.False(window.FindControl<ToggleButton>("NavPlayButton")!.IsChecked);

            // A page under a hub keeps the hub lit, shows a Back button named for the hub, and never changes the bar.
            // V200-14 step 2.5: the Vault is a Pokémon tab (no Back bar); the Event gallery is a page under the Dex tab.
            window.ToggleVault();
            Assert.True(window.FindControl<ToggleButton>("NavCollectionButton")!.IsChecked);
            Assert.False(window.FindControl<StackPanel>("BackBar")!.IsVisible);
            window.GoTo(AppPage.Pokemon);
            window.ToggleEventGallery();
            Assert.True(window.FindControl<ToggleButton>("NavCollectionButton")!.IsChecked);
            Assert.True(window.FindControl<StackPanel>("BackBar")!.IsVisible);
            Assert.Equal("Back to Pokémon", window.FindControl<Button>("BackButton")!.Content);
            Click(window.FindControl<Button>("BackButton")!);
            Assert.Equal(AppPage.Pokemon, window.CurrentPage);
            Assert.Null(window.EventGalleryScreen);

            // V200-14 step 2.7: no Tools page; the Link Room opened from anywhere but a game page goes back to Home.
            Assert.Null(window.FindControl<ToggleButton>("NavToolsButton"));
            window.ToggleLinkRoom();
            Assert.True(window.FindControl<ToggleButton>("NavPlayButton")!.IsChecked);
            Assert.Equal("Back to Home", window.FindControl<Button>("BackButton")!.Content);

            window.GoTo(AppPage.Home);
            Assert.True(window.FindControl<StackPanel>("ShelvesPanel")!.IsVisible);
            // An empty library shows Add games once, in the "Add your first game" panel; the top button appears with the first game (V115-12a).
            Assert.True(window.FindControl<Button>("AddGamesButton")!.IsEffectivelyVisible || window.FindControl<Button>("EmptyAddGamesButton")!.IsEffectivelyVisible);
            Assert.False(window.FindControl<Button>("JournalButton")!.IsEffectivelyVisible);
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task FirstRunAddsGamesFirstAndNoLongerAsksClassicOrComfort()
    {
        await Session.Dispatch(() =>
        {
            // LF2-9: an empty library never asks the play-style question (V200-16: a new install opens on the first run, no settings).
            var empty = new MainWindow(EmptyLibrary(), _ => { });
            empty.Show();
            Assert.NotNull(empty.FirstRun);
            Assert.DoesNotContain("How do you like to play?", empty.HomeCardLines);
            empty.Close();

            // V200-6: the play-style question is gone. A library with games starts on the always-on set with every Extra off,
            // and no first-run card or helper buttons are built.
            var library = NewLibraryWithOneRedGame();
            var window = new MainWindow(library, _ => { });
            window.UseVersionForTest("1.7.0");
            window.Show();
            Assert.DoesNotContain("How do you like to play?", window.HomeCardLines);
            Assert.False(window.PressHomeCardButton("FirstRunComfortButton"));
            Assert.False(window.PressHomeCardButton("FirstRunClassicButton"));
            var prefs = new AppPrefsStore(library).ReadRaw();
            Assert.Equal(PlayStyle.Comfortable, prefs.Style);
            Assert.True(prefs.ComfortFeatures);
            Assert.False(prefs.HelperTools);
            Assert.Equal(1, prefs.SwitchDiet);
            Assert.Empty(prefs.ExtrasOn);
            window.Close();

            // A second window on the same library still does not ask.
            var again = new MainWindow(library, _ => { });
            again.Show();
            Assert.DoesNotContain("How do you like to play?", again.HomeCardLines);
            again.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task NewInThisUpdateShowsOnceForSomeoneWhoAlreadyHasGamesThenNeverAgain()
    {
        await Session.Dispatch(() =>
        {
            var library = NewLibraryWithOneRedGame();
            var window = new MainWindow(library, _ => { });
            window.UseVersionForTest("1.7.0");
            window.Show();
            window.PressHomeCardButton("TourSkipButton"); // V125-5: the tour comes first; finishing it counts the news as seen
            new AppPrefsStore(library).MarkSeen("");
            window.GoTo(AppPage.Home);
            // Someone who already has games still gets the news for this version after answering.
            Assert.Contains(window.HomeCardLines, l => l.StartsWith("New in this update (1.7.0)", StringComparison.Ordinal));
            // V200-11 (look rule 3): one line, at most 40 px tall, never a card; every note (V126-6 bullets) is under "See all".
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            var strip = window.HomeCardsPanel.Children.OfType<Border>().Single(b => b.Name == "WhatsNewStrip");
            Assert.InRange(strip.Bounds.Height, 1, MainWindow.WhatsNewStripHeight);
            Assert.DoesNotContain("card", strip.Classes);
            Assert.IsType<Flyout>(strip.GetLogicalDescendants().OfType<Button>().Single(b => b.Name == "WhatsNewAllButton").Flyout);

            Assert.True(window.PressHomeCardButton("WhatsNewDismissButton"));
            Assert.DoesNotContain(window.HomeCardLines, l => l.StartsWith("New in this update", StringComparison.Ordinal));
            Assert.Equal("1.7.0", new AppPrefsStore(library).Read().LastSeenVersion);
            window.Close();

            var again = new MainWindow(library, _ => { });
            again.UseVersionForTest("1.7.0");
            again.Show();
            Assert.DoesNotContain(again.HomeCardLines, l => l.StartsWith("New in this update", StringComparison.Ordinal));
            again.Close();

            // A version with no notes shows nothing.
            var other = new MainWindow(library, _ => { });
            other.UseVersionForTest("9.9.9");
            other.Show();
            Assert.DoesNotContain(other.HomeCardLines, l => l.StartsWith("New in this update", StringComparison.Ordinal));
            other.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task ContinueCardLaunchesTheGamePlayedLast()
    {
        await Session.Dispatch(() =>
        {
            var library = NewLibraryWithOneRedGame();
            var entry = new LibraryImporter(library).ReadManifest().Single();
            var romPath = Path.Combine(library, entry.LibraryFileName);
            var launched = new List<LibraryEntry>();

            var quiet = new MainWindow(library, launched.Add);
            quiet.Show();
            // V115-12a (D-01): nothing played yet still leads with a hero for the first title, and its button says "Play".
            Assert.Contains(entry.Title, quiet.HomeCardLines);
            Assert.Contains("Not played yet", quiet.HomeCardLines);
            Assert.Contains("Play", quiet.HomeCardLines);
            Assert.DoesNotContain("Continue", quiet.HomeCardLines);
            quiet.Close();

            var start = DateTimeOffset.Now.AddHours(-5);
            JournalRecorder.Begin(library, romPath, entry.Title, GameSystem.GameBoy, start).End(start.AddMinutes(20));
            var window = new MainWindow(library, launched.Add);
            window.Show();
            Assert.Contains(entry.Title, window.HomeCardLines);
            Assert.Contains("Played 4 hours ago", window.HomeCardLines);
            Assert.True(window.PressHomeCardButton("ContinueButton"));
            Assert.Equal(entry.Title, Assert.Single(launched).Title);
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task HomeHeroKeepsTheOneAccentOnEveryPageAndShowsFactsItHas()
    {
        await Session.Dispatch(() =>
        {
            var library = NewLibraryWithOneRedGame();
            var entry = new LibraryImporter(library).ReadManifest().Single();
            var romPath = Path.Combine(library, entry.LibraryFileName);
            var start = DateTimeOffset.Now.AddHours(-5);
            JournalRecorder.Begin(library, romPath, entry.Title, GameSystem.GameBoy, start).End(start.AddMinutes(20));
            var window = new MainWindow(library, _ => { });
            window.Show();
            var app = Avalonia.Application.Current!;
            Assert.Equal(Avalonia.Styling.ThemeVariant.Dark, app.ActualThemeVariant);
            // V200-13 (look rule 6): one accent, TgAccent: the hero no longer lends the app its game colour, on Home or anywhere.
            Assert.Null(Tallgrass.App.Theme.HubLook.CurrentAccent(app));
            Assert.False(app.Resources.TryGetResource("TgOnAccentBrush", null, out _)); // the theme's own label colour
            Assert.DoesNotContain("Your games", window.HomeCardLines); // V17-7c4: the cover grid is the one list
            Assert.Contains(entry.System.DisplayName(), window.HomeCardLines);

            window.FindControl<ToggleButton>("NavSettingsButton")!.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            Assert.Null(Tallgrass.App.Theme.HubLook.CurrentAccent(app));
            window.FindControl<ToggleButton>("NavPlayButton")!.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            Assert.Null(Tallgrass.App.Theme.HubLook.CurrentAccent(app));
            window.Close();
            Assert.Null(Tallgrass.App.Theme.HubLook.CurrentAccent(app));
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task SwitchingBetweenLightAndDarkKeepsTheOneAccent()
    {
        await Session.Dispatch(() =>
        {
            var library = NewLibraryWithOneRedGame();
            var window = new MainWindow(library, _ => { });
            window.Show();
            var app = Avalonia.Application.Current!;
            Assert.Null(Tallgrass.App.Theme.HubLook.CurrentAccent(app)); // V200-13 (look rule 6): never a game accent
            try
            {
                Ui.ApplyTheme(app, ThemeChoice.Light);
                Assert.Null(Tallgrass.App.Theme.HubLook.CurrentAccent(app)); // V115-12a (D-02)
                Ui.ApplyTheme(app, ThemeChoice.Dark);
                Assert.Null(Tallgrass.App.Theme.HubLook.CurrentAccent(app));
            }
            finally
            {
                Ui.ApplyTheme(app, ThemeChoice.Dark);
                window.Close();
            }

            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task HomeHeroOfAGameNeverPlayedHasJustTheButtonNoEmptyGlassBar()
    {
        await Session.Dispatch(() =>
        {
            var window = new MainWindow(NewLibraryWithOneRedGame(), _ => { });
            window.Show();
            var heroes = window.GetVisualDescendants().OfType<Border>().Where(b => b.Classes.Contains("hero")).ToList();
            var hero = Assert.Single(heroes);
            Assert.Contains(hero.GetVisualDescendants().OfType<Button>(), b => b.Name == "ContinueButton");
            Assert.DoesNotContain(hero.GetVisualDescendants().OfType<Border>(), b => b.Classes.Contains("glass"));
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }
}
