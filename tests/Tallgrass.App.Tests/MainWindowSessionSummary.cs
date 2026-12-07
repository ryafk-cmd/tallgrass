using Avalonia.Controls;
using Avalonia.LogicalTree;
using Tallgrass.Core;
using Xunit;
using static Tallgrass.App.Tests.MainWindowQaPicturesSupport;
using static Tallgrass.App.Tests.MainWindowSupport;
using static Tallgrass.App.Tests.MainWindowReferenceSupport;

namespace Tallgrass.App.Tests;

/// <summary>Task V138-2: the Session summary card shown when a game closes (switch in Settings > Play, off in Classic).</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed partial class MainWindowSessionSummaryTests : HeadlessTestBase
{
    private static readonly DateTimeOffset SummaryLaunched = new(2026, 10, 12, 9, 0, 0, TimeSpan.FromHours(10));

    // One recorded session of the library's only game, 80 minutes long, starting 5 s after the Player was launched.
    private static (LibraryEntry Entry, string Rom) WriteSummarySession(string library, DateTimeOffset? start = null)
    {
        var entry = new LibraryImporter(library).ReadManifest().Single();
        var rom = Path.Combine(library, entry.LibraryFileName);
        var journal = new JournalStore(library);
        var begin = start ?? SummaryLaunched.AddSeconds(5);
        journal.Save(new JournalGameState
        {
            GameId = journal.KeyFor(rom),
            Title = entry.Title,
            Sessions = [new JournalSession { Start = JournalSession.Format(begin), End = JournalSession.Format(begin.AddMinutes(80)) }],
        });
        return (entry, rom);
    }

    [Fact]
    public async Task TheSessionSummaryExtraIsOffByDefaultForEveryPlayerAndItsExtrasSwitchIsSaved()
    {
        // V200-6: Session summary is a switch Extra: off for a new Classic or Comfort player, its old row is hidden and the
        // Settings > Play > Extras switch turns it on, for Classic too.
        await Session.Dispatch(() =>
        {
            var library = QaSampleLibrary(ThemeChoice.Dark);
            var store = new AppPrefsStore(library);
            store.Choose(PlayStyle.Comfortable, "");
            var comfort = new MainWindow(library, _ => { });
            comfort.Show();
            comfort.GoTo(AppPage.Settings);
            comfort.OpenSettingsSectionForTest("play");
            Assert.False(store.Read().SessionSummaryOn);
            Assert.False(comfort.SettingRowOffered("session-summary"));
            Assert.False(comfort.ExtrasSwitches["session-summary"].IsChecked);
            comfort.Close();

            store.Choose(PlayStyle.Classic, "");
            var window = new MainWindow(library, _ => { });
            window.Show();
            window.GoTo(AppPage.Settings);
            window.OpenSettingsSectionForTest("play");
            Assert.False(store.Read().SessionSummaryOn);
            var check = window.ExtrasSwitches["session-summary"];
            Assert.True(check.IsEnabled);
            Assert.False(check.IsChecked);
            Assert.False(window.FindControl<TextBlock>("SessionSummaryNote")!.IsVisible);
            check.IsChecked = true;
            Assert.True(store.Read().SessionSummaryOn);
            window.Close();

            var again = new MainWindow(library, _ => { });
            again.Show();
            again.GoTo(AppPage.Settings);
            again.OpenSettingsSectionForTest("play");
            Assert.True(again.ExtrasSwitches["session-summary"].IsChecked);
            again.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public void SessionSummaryNoneWhenTheExtraIsOffOrNoSessionWasRecorded()
    {
        var library = NewLibraryWithOneRedGame();
        var (entry, _) = WriteSummarySession(library);
        var on = AppPrefs.For(PlayStyle.Comfortable, "1.7.0") with { SessionSummary = true };

        Assert.Null(MainWindow.SummaryForExit(library, entry, SummaryLaunched, on with { SessionSummary = false }));
        // V200-6: the Extra decides, not the play style: a Classic player with it on gets the summary too.
        Assert.NotNull(MainWindow.SummaryForExit(library, entry, SummaryLaunched, AppPrefs.For(PlayStyle.Classic, "1.7.0") with { SessionSummary = true }));
        Assert.NotNull(MainWindow.SummaryForExit(library, entry, SummaryLaunched, on));
        Assert.Null(MainWindow.SummaryForExit(library, entry, SummaryLaunched.AddHours(3), on)); // the only session began before this launch
        Assert.Null(MainWindow.SummaryForExit(NewLibraryWithOneRedGame(), entry, SummaryLaunched, on)); // nothing recorded
    }

    [Fact]
    public void SessionSummaryTrustsBattlesOnlyForAHandheldGame()
    {
        var library = NewLibraryWithOneRedGame();
        var (entry, rom) = WriteSummarySession(library);
        new BattleRecapStore(library).Add(rom, entry.Title, new BattleRecap(BattleKind.Trainer, null, BattleOutcome.Won, 3, 3, []), SummaryLaunched.AddMinutes(10));
        new BattleRecapStore(library).Add(rom, entry.Title, new BattleRecap(BattleKind.Wild, null, BattleOutcome.Caught, 3, 3, []), SummaryLaunched.AddMinutes(20));
        var prefs = AppPrefs.For(PlayStyle.Comfortable, "1.7.0") with { SessionSummary = true };

        var timeOnly = MainWindow.SummaryForExit(library, entry with { System = GameSystem.GameBoy }, SummaryLaunched, prefs)!;
        var withRecap = MainWindow.SummaryForExit(library, entry with { System = GameSystem.GameBoy }, SummaryLaunched, prefs with { BattleRecap = true })!;
        var ds = MainWindow.SummaryForExit(library, entry with { System = GameSystem.NintendoDS }, SummaryLaunched, prefs with { BattleRecap = true })!;

        // V200-6: Battle recap is always on, so a handheld game's battles are counted even with the old BattleRecap key off.
        Assert.Equal(2, timeOnly.Battles);
        Assert.Equal(TimeSpan.FromMinutes(80), timeOnly.Length);
        Assert.Equal(2, withRecap.Battles);
        Assert.Equal(1, withRecap.Caught);
        Assert.Null(ds.Battles);
    }

    [Fact]
    public async Task SessionSummaryCardShowsTheTilesAndMilestonesAndClosesFromItsButton()
    {
        await Session.Dispatch(() =>
        {
            var summary = new SessionSummary(TimeSpan.FromMinutes(80), 4, 3, 1, 2, [MilestoneIds.TitleOf(MilestoneIds.FirstBadge)]);
            var dialog = new SessionSummaryWindow("Pokémon Red Version", summary);
            dialog.Show();
            var texts = dialog.GetLogicalDescendants().OfType<TextBlock>().Select(t => t.Text).ToList();
            Assert.Contains("1 h 20 min", texts);
            Assert.Contains("3 of 4", texts);
            Assert.Contains("battles won", texts);
            Assert.Contains("2", texts);
            Assert.Contains("caught", texts);
            Assert.Contains(MilestoneIds.TitleOf(MilestoneIds.FirstBadge), texts);
            Assert.Null(dialog.GetLogicalDescendants().OfType<TextBlock>().SingleOrDefault(t => t.Name == "SessionSummaryTimeOnly"));
            Assert.True(dialog.CloseButton.IsCancel);
            Assert.True(dialog.CloseButton.IsDefault);

            var closed = false;
            dialog.Closed += (_, _) => closed = true;
            dialog.CloseButton.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            Assert.True(closed);
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task SessionSummaryTimeOnlyCardSaysSoPlainly()
    {
        await Session.Dispatch(() =>
        {
            var dialog = new SessionSummaryWindow("Pokémon Platinum Version", SessionSummary.Build(SummaryLaunched, SummaryLaunched.AddMinutes(35), null, null));
            dialog.Show();
            var texts = dialog.GetLogicalDescendants().OfType<TextBlock>().Select(t => t.Text).ToList();
            Assert.Contains("35 min", texts);
            Assert.NotNull(dialog.GetLogicalDescendants().OfType<TextBlock>().SingleOrDefault(t => t.Name == "SessionSummaryTimeOnly"));
            Assert.DoesNotContain("caught", texts);
            dialog.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    /// <summary>V138-2 pictures for the design check; runs only when TALLGRASS_V138_2_PICS names the output folder.</summary>
    [Fact]
    public async Task SessionSummaryPicturesForTheDesignCheck()
    {
        var outDir = Environment.GetEnvironmentVariable("TALLGRASS_V138_2_PICS");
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
                var library = QaSampleLibrary(theme);
                new AppPrefsStore(library).Save(AppPrefs.For(PlayStyle.Comfortable, "1.7.0") with { Theme = theme, SessionSummary = true, BattleRecap = true });
                foreach (var (width, height) in new[] { (1100, 2200), (1500, 2200) })
                {
                    var window = new MainWindow(library, _ => { }) { Width = width, Height = height };
                    window.UseVersionForTest("1.7.0");
                    window.FreezeClockForTest("9:41 AM");
                    window.Show();
                    window.GoTo(AppPage.Settings);
                    window.OpenSettingsSectionForTest("play");
                    SaveQaFrame(window, Path.Combine(outDir, $"settings-play-{width}-{tag}.png"));
                    window.Close();
                }

                (string Name, SessionSummary Summary)[] cards =
                [
                    ("card-full", new SessionSummary(TimeSpan.FromMinutes(80), 4, 3, 1, 2, [MilestoneIds.TitleOf(MilestoneIds.FirstBadge), MilestoneIds.TitleOf(MilestoneIds.FirstShiny)])),
                    ("card-time-only", SessionSummary.Build(SummaryLaunched, SummaryLaunched.AddMinutes(35), null, null)),
                    ("card-quiet", new SessionSummary(TimeSpan.FromSeconds(40), 0, 0, 0, 0, [])),
                ];
                foreach (var (name, summary) in cards)
                {
                    var host = new MainWindow(library, _ => { }) { Width = 1100, Height = 800 };
                    host.Show();
                    var dialog = new SessionSummaryWindow("Pokémon Crystal Version", summary);
                    dialog.Show(host);
                    SaveQaFrame(dialog, Path.Combine(outDir, $"{name}-{tag}.png"));
                    dialog.Close();
                    host.Close();
                }
            }

            return Task.CompletedTask;
        }, CancellationToken.None);
    }
}
