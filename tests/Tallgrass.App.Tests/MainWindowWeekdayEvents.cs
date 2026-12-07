using Avalonia.Controls;
using Avalonia.LogicalTree;
using Tallgrass.Core;
using Xunit;
using static Tallgrass.App.Tests.MainWindowSupport;
using static Tallgrass.App.Tests.MainWindowQaPicturesSupport;
using static Tallgrass.App.Tests.MainWindowWeekdayEventsSupport;
using static Tallgrass.App.Tests.MainWindowNotesSupport;

namespace Tallgrass.App.Tests;

/// <summary>Task V139-2: the Game page's "Weekday events" card (Comfort card behind its Settings > Play switch, not for Classic players, nothing for hacks).</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed partial class MainWindowWeekdayEventsTests : HeadlessTestBase
{
    private static StackPanel? WeekdayPanel(MainWindow window) =>
        window.GameDetailBlocks.OfType<Border>().Select(b => b.Child).OfType<StackPanel>().SingleOrDefault(p => p.Name == "WeekdayEventsPanel");

    [Fact]
    public async Task TheWeekdayEventsIsAlwaysOnForEveryPlayerAndItsSwitchRowIsHidden()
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
                Assert.True(store.Read().WeekdayEventsOn);
                Assert.False(window.SettingRowOffered("weekday-events"));
                Assert.True(window.FindControl<ToggleSwitch>("WeekdayEventsCheck")!.IsEnabled);
                Assert.False(window.FindControl<TextBlock>("WeekdayEventsNote")!.IsVisible);
                window.Close();
                Assert.True(store.Read().WeekdayEventsOn);
            }

            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task TheWeekdayEventsCardShowsForEveryPlayerAndForAnOfficialGame()
    {
        await Session.Dispatch(() =>
        {
            var library = NewCrystalLibrary();
            var prefs = new AppPrefsStore(library);
            prefs.Choose(PlayStyle.Comfortable, "");
            var off = new MainWindow(library, _ => { });
            off.Show();
            off.SelectCard(0);
            Assert.NotNull(WeekdayPanel(off)); // V200-6: always on, no switch needed
            off.Close();

            prefs.Choose(PlayStyle.Classic, "");
            prefs.Update(p => p with { WeekdayEvents = true });
            var classic = new MainWindow(library, _ => { });
            classic.Show();
            classic.SelectCard(0);
            Assert.NotNull(WeekdayPanel(classic)); // V200-6: Classic players get the card too
            classic.Close();

            prefs.Choose(PlayStyle.Comfortable, "");
            prefs.Update(p => p with { WeekdayEvents = true });
            var on = new MainWindow(library, _ => { });
            on.Show();
            on.SelectCard(0);
            var panel = WeekdayPanel(on)!;
            Assert.StartsWith("Today is ", Named<TextBlock>(panel, "WeekdayEventsHeadline").Text);
            Assert.NotEmpty(Named<StackPanel>(panel, "WeekdayEventsList").Children);
            on.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task TheWeekdayEventsCardIsAbsentForAHackAndAGameWithoutATable()
    {
        await Session.Dispatch(() =>
        {
            foreach (var library in new[] { NewCrystalLibrary(hack: true), NewLibraryWithOneRedGame() })
            {
                var prefs = new AppPrefsStore(library);
                prefs.Choose(PlayStyle.Comfortable, "");
                prefs.Update(p => p with { WeekdayEvents = true });
                var window = new MainWindow(library, _ => { });
                window.Show();
                window.SelectCard(0);
                Assert.Null(WeekdayPanel(window));
                window.Close();
            }

            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public void TheRowsNameTheDayListTheEventsAndSayWhereTheDayComesFrom()
    {
        var card = new WeekdayCard(DayOfWeek.Saturday, [new WeekdayEvent("Bug-Catching Contest", "National Park"), new WeekdayEvent("Santos gives a Spell Tag the first time", "Blackthorn City")]);
        var rows = MainWindow.WeekdayEventsRows(card).ToList();
        Assert.Equal("Today is Saturday", Assert.IsType<TextBlock>(rows[0]).Text);
        var list = Assert.IsType<StackPanel>(rows[1]);
        Assert.Equal(
            ["Bug-Catching Contest · National Park", "Santos gives a Spell Tag the first time · Blackthorn City"],
            list.Children.OfType<TextBlock>().Select(t => t.Text));
        Assert.Contains("Game clock offset", Assert.IsType<TextBlock>(rows[2]).Text);
    }

    /// <summary>V139-2 pictures for the design check (Settings > Play row; game-page card); runs only when TALLGRASS_V139_2_PICS names the output folder.</summary>
    [Fact]
    public async Task WeekdayEventsPicturesForTheDesignCheck()
    {
        var outDir = Environment.GetEnvironmentVariable("TALLGRASS_V139_2_PICS");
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
                var library = NewCrystalLibrary();
                new AppPrefsStore(library).Save(AppPrefs.For(PlayStyle.Comfortable, "1.7.0") with { Theme = theme, WeekdayEvents = true });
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
                    Shot("card", w => w.SelectCard(0));
                }
            }

            return Task.CompletedTask;
        }, CancellationToken.None);
    }
}

/// <summary>Helpers of MainWindowWeekdayEventsTests that other test classes also use (imported with using static).</summary>
internal static class MainWindowWeekdayEventsSupport
{
    // The sample Red game filed as a Gen 2 Game Boy Color game, so the card applies to its page.
    internal static string NewCrystalLibrary(bool hack = false)
    {
        var library = NewLibraryWithOneRedGame();
        var entry = new LibraryImporter(library).ReadManifest().Single() with
        {
            IsHack = hack, System = GameSystem.GameBoyColor, Title = "Pokemon Crystal Version", Generation = 2,
        };
        VersionedJson.Write(Path.Combine(library, "library.json"), new List<LibraryEntry> { entry });
        return library;
    }
}
