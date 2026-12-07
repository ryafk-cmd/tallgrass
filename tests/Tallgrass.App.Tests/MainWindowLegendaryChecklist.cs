using Avalonia.Controls;
using Tallgrass.Core;
using Xunit;
using static Tallgrass.App.Tests.MainWindowQaPicturesSupport;
using static Tallgrass.App.Tests.MainWindowWeekdayEventsSupport;
using static Tallgrass.App.Tests.MainWindowNotesSupport;

namespace Tallgrass.App.Tests;

/// <summary>Task V139-4: the Game page's "Legendary checklist" card (Comfort card behind its Settings > Play switch, not for Classic players,
/// nothing for hacks or games without a table).</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed partial class MainWindowLegendaryChecklistTests : HeadlessTestBase
{
    private static StackPanel? LegendaryPanel(MainWindow window) =>
        window.GameDetailBlocks.OfType<Border>().Select(b => b.Child).OfType<StackPanel>().SingleOrDefault(p => p.Name == "LegendaryChecklistPanel");

    // Puts a placeholder .sav beside the library game and returns a loader that turns it into a Crystal save that has caught Suicune, Lugia
    // and Celebi-free gifts: Suicune, Lugia and the Togepi egg are ticked, so the card shows a real count.
    private static Func<byte[], PKHeX.Core.SaveFile?> CrystalSaveLoader(string library)
    {
        var entry = new LibraryImporter(library).ReadManifest().Single();
        File.WriteAllBytes(LibrarySavePaths.BatterySavePath(library, entry), [1, 2, 3, 4, 5]);
        var sav = new PKHeX.Core.SAV2(PKHeX.Core.LanguageID.English, PKHeX.Core.GameVersion.C);
        foreach (var species in new[] { PKHeX.Core.Species.Suicune, PKHeX.Core.Species.Lugia, PKHeX.Core.Species.Togepi })
        {
            sav.SetCaught((ushort)species, true);
        }

        return _ => sav;
    }

    [Fact]
    public async Task TheLegendaryChecklistIsAlwaysOnForEveryPlayerAndItsSwitchRowIsHidden()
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
                Assert.True(store.Read().LegendaryChecklistOn);
                Assert.False(window.SettingRowOffered("legendary-checklist"));
                Assert.True(window.FindControl<ToggleSwitch>("LegendaryChecklistCheck")!.IsEnabled);
                Assert.False(window.FindControl<TextBlock>("LegendaryChecklistNote")!.IsVisible);
                window.Close();
                Assert.True(store.Read().LegendaryChecklistOn);
            }

            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task TheLegendaryChecklistCardShowsForEveryPlayerAndForAGameWithATable()
    {
        await Session.Dispatch(() =>
        {
            var library = NewCrystalLibrary();
            var prefs = new AppPrefsStore(library);
            prefs.Choose(PlayStyle.Comfortable, "");
            var off = new MainWindow(library, _ => { });
            off.Show();
            off.SelectCard(0);
            Assert.NotNull(LegendaryPanel(off)); // V200-6: always on, no switch needed
            off.Close();

            prefs.Choose(PlayStyle.Classic, "");
            prefs.Update(p => p with { LegendaryChecklist = true });
            var classic = new MainWindow(library, _ => { });
            classic.Show();
            classic.SelectCard(0);
            Assert.NotNull(LegendaryPanel(classic)); // V200-6: Classic players get the card too
            classic.Close();

            prefs.Choose(PlayStyle.Comfortable, "");
            prefs.Update(p => p with { LegendaryChecklist = true });
            var on = new MainWindow(library, _ => { });
            on.Show();
            on.SelectCard(0);
            var panel = LegendaryPanel(on)!;
            // The sample game has no battery save, so the card says so in one plain sentence instead of a count.
            Assert.Contains("no save yet", Named<TextBlock>(panel, "LegendaryChecklistNote").Text);
            on.Close();

            var withSave = new MainWindow(library, _ => { }) { LegendarySaveLoaderForTest = CrystalSaveLoader(library) };
            withSave.Show();
            withSave.SelectCard(0);
            var counted = LegendaryPanel(withSave)!;
            Assert.Equal("3 of 9 caught", Named<TextBlock>(counted, "LegendaryChecklistHeadline").Text);
            Assert.Equal(9, Named<StackPanel>(counted, "LegendaryChecklistList").Children.Count);
            withSave.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task TheLegendaryChecklistCardIsAbsentForAHack()
    {
        await Session.Dispatch(() =>
        {
            var library = NewCrystalLibrary(hack: true);
            var prefs = new AppPrefsStore(library);
            prefs.Choose(PlayStyle.Comfortable, "");
            prefs.Update(p => p with { LegendaryChecklist = true });
            var window = new MainWindow(library, _ => { });
            window.Show();
            window.SelectCard(0);
            Assert.Null(LegendaryPanel(window));
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public void TheChecklistRowsGiveTheCountTickTheLinesAndSayWhatATickMeans()
    {
        var list = new LegendaryList("Pokemon Crystal Version", 1,
            [new LegendaryItem("Suicune", "Legendary", "Tin Tower", true), new LegendaryItem("Lugia", "Legendary", "Whirl Islands", false)]);
        var rows = MainWindow.LegendaryChecklistRows(new LegendaryResult(list, "")).ToList();
        Assert.Equal("1 of 2 caught", Assert.IsType<TextBlock>(rows[0]).Text);
        var lines = Assert.IsType<StackPanel>(rows[1]).Children.OfType<StackPanel>().Select(l => l.Children.OfType<TextBlock>().Select(t => t.Text).ToList()).ToList();
        Assert.Equal("✓|Suicune · Legendary · Tin Tower", string.Join("|", lines[0]));
        Assert.Equal("○|Lugia · Legendary · Whirl Islands", string.Join("|", lines[1]));
        Assert.Contains("trade or transfer", Assert.IsType<TextBlock>(rows[2]).Text);

        var none = MainWindow.LegendaryChecklistRows(new LegendaryResult(null, "No save.")).ToList();
        Assert.Equal("No save.", Assert.IsType<TextBlock>(Assert.Single(none)).Text);
    }

    /// <summary>V139-4 pictures for the design check; runs only when TALLGRASS_V139_4_PICS names the output folder. A placeholder .sav and a Crystal save loader
    /// (Suicune, Lugia and the Togepi egg caught) give the card a real count.</summary>
    [Fact]
    public async Task LegendaryChecklistPicturesForTheDesignCheck()
    {
        var outDir = Environment.GetEnvironmentVariable("TALLGRASS_V139_4_PICS");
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
                new AppPrefsStore(library).Save(AppPrefs.For(PlayStyle.Comfortable, "1.7.0") with { Theme = theme, LegendaryChecklist = true });
                var loader = CrystalSaveLoader(library);
                foreach (var (width, height) in new[] { (1100, 2200), (1500, 2200) })
                {
                    void Shot(string name, Action<MainWindow> open)
                    {
                        var window = new MainWindow(library, _ => { }) { Width = width, Height = height, LegendarySaveLoaderForTest = loader };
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
