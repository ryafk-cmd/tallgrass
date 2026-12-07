using Avalonia.Controls;
using Avalonia.LogicalTree;
using Tallgrass.Core;
using Xunit;
using static Tallgrass.App.Tests.MainWindowSupport;
using static Tallgrass.App.Tests.MainWindowQaPicturesSupport;

namespace Tallgrass.App.Tests;

/// <summary>Task V138-4: the Game page's "Welcome back" card (Comfort card behind its Settings > Play switch, not for Classic players,
/// only after the days-away threshold and only when something is known).</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed partial class MainWindowWelcomeBackTests : HeadlessTestBase
{
    private static StackPanel? WelcomePanel(MainWindow window) =>
        window.GameDetailBlocks.OfType<Border>().Select(b => b.Child).OfType<StackPanel>().SingleOrDefault(p => p.Name == "WelcomeBackPanel");

    // The sample Red game, played for an hour `daysAgo` days ago with one finished battle in its recap.
    private static string NewLibraryPlayedDaysAgo(int daysAgo)
    {
        var library = NewLibraryWithOneRedGame();
        var entry = new LibraryImporter(library).ReadManifest().Single();
        var rom = Path.Combine(library, entry.LibraryFileName);
        var then = DateTimeOffset.Now.AddDays(-daysAgo);
        var journal = new JournalStore(library);
        journal.Save(new JournalGameState
        {
            GameId = journal.KeyFor(rom),
            Sessions = [new JournalSession { Start = JournalSession.Format(then.AddHours(-1)), End = JournalSession.Format(then) }],
        });
        new BattleRecapStore(library).Add(rom, entry.Title, new BattleRecap(BattleKind.Trainer, null, BattleOutcome.Won, 3, 3, []), then);
        return library;
    }

    [Fact]
    public async Task TheWelcomeBackIsAlwaysOnForEveryPlayerAndItsSwitchRowIsHidden()
    {
        // V200-6: the card is always on (plan V200-5 rule 6), for Classic too; its own Settings > Play row is hidden, nothing greys it out.
        await Session.Dispatch(() =>
        {
            var library = QaSampleLibrary(ThemeChoice.Dark);
            var store = new AppPrefsStore(library);
            foreach (var style in new[] { PlayStyle.Classic, PlayStyle.Comfortable })
            {
                store.Choose(style, "");
                var window = new MainWindow(library, _ => { });
                window.Show();
                window.GoTo(AppPage.Settings);
                window.OpenSettingsSectionForTest("play");
                Assert.True(store.Read().WelcomeBackOn);
                Assert.False(window.SettingRowOffered("welcome-back"));
                Assert.True(window.FindControl<ToggleSwitch>("WelcomeBackCheck")!.IsEnabled);
                Assert.False(window.FindControl<TextBlock>("WelcomeBackNote")!.IsVisible);
                window.Close();
                Assert.True(store.Read().WelcomeBackOn);
            }

            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task TheWelcomeBackCardShowsForEveryPlayerAndPlayedDaysAgo()
    {
        await Session.Dispatch(() =>
        {
            var library = NewLibraryPlayedDaysAgo(5);
            var prefs = new AppPrefsStore(library);
            prefs.Choose(PlayStyle.Comfortable, "");
            var off = new MainWindow(library, _ => { });
            off.Show();
            off.SelectCard(0);
            Assert.NotNull(WelcomePanel(off)); // V200-6: always on, no switch needed
            off.Close();

            prefs.Choose(PlayStyle.Classic, "");
            prefs.Update(p => p with { WelcomeBackRecap = true });
            var classic = new MainWindow(library, _ => { });
            classic.Show();
            classic.SelectCard(0);
            Assert.NotNull(WelcomePanel(classic)); // V200-6: Classic players get the card too
            classic.Close();

            prefs.Choose(PlayStyle.Comfortable, "");
            prefs.Update(p => p with { WelcomeBackRecap = true });
            var on = new MainWindow(library, _ => { });
            on.Show();
            on.SelectCard(0);
            var panel = WelcomePanel(on)!;
            Assert.StartsWith("Last played 5 days ago", panel.Children.OfType<TextBlock>().Single(b => b.Name == "WelcomeBackHeadline").Text);
            var lines = panel.Children.OfType<StackPanel>().Single(p => p.Name == "WelcomeBackList").Children.OfType<TextBlock>().Select(t => t.Text).ToList();
            Assert.Contains("Beat a trainer · 3 of 3 standing", lines);

            prefs.SetWelcomeBackDays(10);
            var late = new MainWindow(library, _ => { });
            late.Show();
            late.SelectCard(0);
            Assert.Null(WelcomePanel(late)); // five days is under a 10-day threshold
            late.Close();
            on.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task TheWelcomeBackCardHidesItselfForAGamePlayedLatelyOrNeverPlayed()
    {
        await Session.Dispatch(() =>
        {
            foreach (var library in new[] { NewLibraryPlayedDaysAgo(1), NewLibraryWithOneRedGame() })
            {
                var prefs = new AppPrefsStore(library);
                prefs.Choose(PlayStyle.Comfortable, "");
                prefs.Update(p => p with { WelcomeBackRecap = true });
                var window = new MainWindow(library, _ => { });
                window.Show();
                window.SelectCard(0);
                Assert.Null(WelcomePanel(window));
                window.Close();
            }

            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public void TheRowsAreAHeadlineThenEachKnownLineThenAHint()
    {
        var recap = new WelcomeBackRecap(
            TimeSpan.FromDays(1.2),
            "Pallet Town",
            [new WelcomeBackLine(DateTimeOffset.Now, "Beat a trainer · 3 of 3 standing")],
            "Next gym: Pewter City (Boulder).",
            null);
        var rows = MainWindow.WelcomeBackRows(recap).ToList();
        Assert.Equal("Last played 1 day ago.", Assert.IsType<TextBlock>(rows[0]).Text);
        var list = Assert.IsType<StackPanel>(rows[1]);
        Assert.Equal(
            ["You last saved in Pallet Town.", "Beat a trainer · 3 of 3 standing", "Next gym: Pewter City (Boulder)."],
            list.Children.OfType<TextBlock>().Select(t => t.Text));
        Assert.IsType<TextBlock>(rows[2]);
        Assert.Equal(3, rows.Count);
    }

    /// <summary>V138-4 pictures for the design check (Settings > Play row; game-page card with one line and with a run line); runs only when TALLGRASS_V138_4_PICS names the output folder.</summary>
    [Fact]
    public async Task WelcomeBackPicturesForTheDesignCheck()
    {
        var outDir = Environment.GetEnvironmentVariable("TALLGRASS_V138_4_PICS");
        if (string.IsNullOrEmpty(outDir))
        {
            return;
        }

        Directory.CreateDirectory(outDir);
        await Session.Dispatch(() =>
        {
            foreach (var theme in new[] { ThemeChoice.Dark, ThemeChoice.Light })
            {
                var tag = theme.ToString().ToLowerInvariant();
                var library = NewLibraryPlayedDaysAgo(5);
                new AppPrefsStore(library).Save(AppPrefs.For(PlayStyle.Comfortable, "1.7.0") with { Theme = theme, WelcomeBackRecap = true });
                var rom = Path.Combine(library, new LibraryImporter(library).ReadManifest().Single().LibraryFileName);
                foreach (var (width, height) in new[] { (1100, 2200), (1500, 2200) })
                {
                    void Shot(string name, Action<MainWindow> open)
                    {
                        var window = new MainWindow(library, _ => { }) { Width = width, Height = height };
                        window.UseVersionForTest("1.7.0");
                        window.FreezeClockForTest("9:41 AM");
                        window.Show();
                        open(window);
                        SaveQaFrame(window, Path.Combine(outDir, $"{name}-{width}-{tag}.png"));
                        window.Close();
                    }

                    Shot("settings-play", w => { w.GoTo(AppPage.Settings); w.OpenSettingsSectionForTest("play"); });
                    Shot("card-one-line", w => w.SelectCard(0));
                    new ChallengeStore(library).Save(new ChallengeState { GameId = "gb-" + Path.GetFileNameWithoutExtension(rom), Mode = ChallengeSetting.SmallTeam, TeamLimit = 3 });
                    Shot("card-with-run", w => w.SelectCard(0));
                    File.Delete(Path.Combine(new ChallengeStore(library).FolderPath, "gb-" + Path.GetFileNameWithoutExtension(rom) + ".json"));
                }
            }

            return Task.CompletedTask;
        }, CancellationToken.None);
    }
}
