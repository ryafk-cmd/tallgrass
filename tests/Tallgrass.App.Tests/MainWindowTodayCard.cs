using Avalonia.Controls;
using Avalonia.LogicalTree;
using Tallgrass.Core;
using Xunit;
using static Tallgrass.App.Tests.MainWindowQaPicturesSupport;
using static Tallgrass.App.Tests.MainWindowWeekdayEventsSupport;
using static Tallgrass.App.Tests.MainWindowSupport;

namespace Tallgrass.App.Tests;

/// <summary>Task V142-4: the Home page's "Today" card (Comfort card behind its Settings > Play switch, not for Classic players, no card
/// when nothing is due).</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed partial class MainWindowTodayCardTests : HeadlessTestBase
{
    private static Control? TodayPanel(MainWindow window) =>
        window.FindControl<StackPanel>("HomeCardsPanel")!.GetLogicalDescendants().OfType<Control>().SingleOrDefault(c => c.Name == "TodayPanel");

    [Fact]
    public async Task TheTodayCardIsAlwaysOnForEveryPlayerAndItsSwitchRowIsHidden()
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
                Assert.True(store.Read().TodayCardOn);
                Assert.False(window.SettingRowOffered("today-card"));
                Assert.True(window.FindControl<ToggleSwitch>("TodayCardCheck")!.IsEnabled);
                Assert.False(window.FindControl<TextBlock>("TodayCardNote")!.IsVisible);
                window.Close();
                Assert.True(store.Read().TodayCardOn);
            }

            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task TheTodayCardShowsOnlyWhenOnNotClassicAndSomethingIsDue()
    {
        // V155-T: Crystal has no Monday event, so the real weekday made this fail on Mondays. Pin a Tuesday (Bug-Catching Contest).
        MainWindow.TodayNow = () => new DateTime(2026, 10, 27, 12, 0, 0);
        try
        {
            await TodayCardShowsOnlyWhenOnNotClassicAndSomethingIsDue();
        }
        finally
        {
            MainWindow.TodayNow = () => DateTime.Now;
        }
    }

    private async Task TodayCardShowsOnlyWhenOnNotClassicAndSomethingIsDue()
    {
        await Session.Dispatch(async () =>
        {
            var library = NewCrystalLibrary();
            var prefs = new AppPrefsStore(library);
            prefs.Choose(PlayStyle.Comfortable, "");
            var off = new MainWindow(library, _ => { });
            off.Show();
            Assert.Null(TodayPanel(off));
            off.Close();

            prefs.Choose(PlayStyle.Classic, "");
            prefs.Update(p => p with { TodayCard = true });
            var classic = new MainWindow(library, _ => { });
            classic.Show();
            Assert.Null(TodayPanel(classic));
            classic.Close();

            prefs.Choose(PlayStyle.Comfortable, "");
            prefs.Update(p => p with { TodayCard = true });
            var on = new MainWindow(library, _ => { });
            on.Show();
            await on.TodayCardReady;
            // V200-13: the card is one line inside the hero; the whole list is in its flyout.
            var panel = Assert.IsType<Button>(TodayPanel(on));
            var flyout = Assert.IsType<Control>(Assert.IsType<Flyout>(panel.Flyout).Content, exactMatch: false);
            var list = flyout.GetLogicalDescendants().OfType<StackPanel>().Single(p => p.Name == "TodayList");
            var texts = list.GetLogicalDescendants().OfType<TextBlock>().Select(t => t.Text).ToList();
            Assert.Contains("Pokemon Crystal Version", texts);
            Assert.Contains("Tuesday: ", texts.Single(t => t != "Pokemon Crystal Version"));
            on.Close();

            // A Gen 1 game, never played: no weekday table, no eggs, no berries, no welcome back, so no card at all (no filler).
            var red = NewLibraryWithOneRedGame();
            var redPrefs = new AppPrefsStore(red);
            redPrefs.Choose(PlayStyle.Comfortable, "");
            redPrefs.Update(p => p with { TodayCard = true });
            var nothing = new MainWindow(red, _ => { });
            nothing.Show();
            await nothing.TodayCardReady;
            Assert.Null(TodayPanel(nothing));
            nothing.Close();
            return 0; // a value makes this Dispatch<Task<int>>: awaited (a plain async lambda binds to Dispatch(Action))
        }, CancellationToken.None);
    }

    [Fact]
    public void TheTodayRowsNameEachGameAndSayWhereTheLinesComeFrom()
    {
        var rows = MainWindow.TodayRows([
            new TodayItem("Pokemon Emerald Version", TodayKind.Berries, "2 berries ripe now"),
            new TodayItem("Pokemon Crystal Version", TodayKind.Weekday, "Bug-Catching Contest · National Park"),
        ]).ToList();
        var list = Assert.IsType<StackPanel>(rows[0]);
        Assert.Equal(2, list.Children.Count);
        Assert.Equal(
            ["Pokemon Emerald Version", "2 berries ripe now", "Pokemon Crystal Version", "Bug-Catching Contest · National Park"],
            list.GetLogicalDescendants().OfType<TextBlock>().Select(t => t.Text));
        Assert.Contains("last saves", Assert.IsType<TextBlock>(rows[1]).Text);
    }

    private static readonly int[] TodayPictureWidths = [1100, 1280];

    /// <summary>V142-4 pictures for the design check (Settings > Play row; Home card); runs only when TALLGRASS_V142_4_PICS names the output folder.</summary>
    [Fact]
    public async Task TodayCardPicturesForTheDesignCheck()
    {
        var outDir = Environment.GetEnvironmentVariable("TALLGRASS_V142_4_PICS");
        if (string.IsNullOrEmpty(outDir))
        {
            return;
        }

        Directory.CreateDirectory(outDir);
        await Session.Dispatch(async () =>
        {
            foreach (var theme in new[] { ThemeChoice.Dark, ThemeChoice.Light })
            {
                var tag = theme.ToString().ToLowerInvariant();
                var library = NewCrystalLibrary();
                new AppPrefsStore(library).Save(AppPrefs.For(PlayStyle.Comfortable, "1.7.0") with { Theme = theme, TodayCard = true });
                foreach (var width in TodayPictureWidths)
                {
                    // Settings is tall so the Today card row (below Weekday events) is in the frame.
                    async Task Shot(string name, Action<MainWindow> open, int height = 1000)
                    {
                        var window = new MainWindow(library, _ => { }) { Width = width, Height = height };
                        window.UseVersionForTest("1.7.0");
                        window.FreezeClockForTest("9:41 AM");
                        window.Show();
                        open(window);
                        await window.TodayCardReady;
                        SaveQaFrame(window, Path.Combine(outDir, $"{name}-{width}-{tag}.png"));
                        window.Close();
                    }

                    await Shot("settings-play", w => { w.GoTo(AppPage.Settings); w.OpenSettingsSectionForTest("play"); }, 3000);
                    await Shot("home", _ => { });
                }
            }

            return 0; // a value makes this Dispatch<Task<int>>: awaited (a plain async lambda binds to Dispatch(Action))
        }, CancellationToken.None);
    }
}
