using Avalonia.Controls;
using Tallgrass.Core;
using Xunit;
using static Tallgrass.App.Tests.MainWindowQaPicturesSupport;
using static Tallgrass.App.Tests.MainWindowWeekdayEventsSupport;
using static Tallgrass.App.Tests.MainWindowNotesSupport;

namespace Tallgrass.App.Tests;

/// <summary>Task V140-3: the Game page's "Know your opponent" card (Comfort card behind its Settings > Play switch, not for Classic players,
/// nothing for hacks or games without a table; the team stays hidden until the button is pressed).</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed partial class MainWindowBossPreviewTests : HeadlessTestBase
{
    private static StackPanel? BossPanel(MainWindow window) =>
        window.GameDetailBlocks.OfType<Border>().Select(b => b.Child).OfType<StackPanel>().SingleOrDefault(p => p.Name == "BossPreviewPanel");

    // Puts a placeholder .sav beside the library game and returns a loader that turns it into a new Crystal save with a three-Pokemon party,
    // so the next boss is Falkner and the matchup lines are real.
    private static Func<byte[], PKHeX.Core.SaveFile?> BossSaveLoader(string library)
    {
        var entry = new LibraryImporter(library).ReadManifest().Single();
        File.WriteAllBytes(LibrarySavePaths.BatterySavePath(library, entry), [1, 2, 3, 4, 5]);
        var sav = new PKHeX.Core.SAV2(PKHeX.Core.LanguageID.English, PKHeX.Core.GameVersion.C);
        var slot = 0;
        foreach (var species in new[] { PKHeX.Core.Species.Cyndaquil, PKHeX.Core.Species.Pidgey, PKHeX.Core.Species.Rattata })
        {
            var pk = sav.BlankPKM;
            pk.Species = (ushort)species;
            pk.CurrentLevel = 8;
            sav.SetPartySlotAtIndex(pk, slot++);
        }

        return _ => sav;
    }

    [Fact]
    public async Task TheBossPreviewIsAlwaysOnForEveryPlayerAndItsSwitchRowIsHidden()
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
                Assert.True(store.Read().BossPreviewOn);
                Assert.False(window.SettingRowOffered("boss-preview"));
                Assert.True(window.FindControl<ToggleSwitch>("BossPreviewCheck")!.IsEnabled);
                Assert.False(window.FindControl<TextBlock>("BossPreviewNote")!.IsVisible);
                window.Close();
                Assert.True(store.Read().BossPreviewOn);
            }

            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task TheBossPreviewCardShowsForEveryPlayerAndHidesTheTeamUntilPressed()
    {
        await Session.Dispatch(() =>
        {
            var library = NewCrystalLibrary();
            var prefs = new AppPrefsStore(library);
            prefs.Choose(PlayStyle.Comfortable, "");
            var off = new MainWindow(library, _ => { });
            off.Show();
            off.SelectCard(0);
            Assert.NotNull(BossPanel(off)); // V200-6: always on, no switch needed
            off.Close();

            prefs.Choose(PlayStyle.Classic, "");
            prefs.Update(p => p with { BossPreview = true });
            var classic = new MainWindow(library, _ => { });
            classic.Show();
            classic.SelectCard(0);
            Assert.NotNull(BossPanel(classic)); // V200-6: Classic players get the card too
            classic.Close();

            prefs.Choose(PlayStyle.Comfortable, "");
            prefs.Update(p => p with { BossPreview = true });
            var on = new MainWindow(library, _ => { });
            on.Show();
            on.SelectCard(0);
            Assert.Contains("no save yet", Named<TextBlock>(BossPanel(on)!, "BossPreviewNote").Text);
            on.Close();

            var withSave = new MainWindow(library, _ => { }) { BossSaveLoaderForTest = BossSaveLoader(library) };
            withSave.Show();
            withSave.SelectCard(0);
            var panel = BossPanel(withSave)!;
            Assert.Equal("Falkner", Named<TextBlock>(panel, "BossPreviewHeadline").Text);
            var teams = Named<StackPanel>(panel, "BossPreviewTeams");
            var toggle = Named<Button>(panel, "BossPreviewToggle");
            Assert.False(teams.IsVisible);
            Assert.Equal("Show their team", toggle.Content);
            toggle.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            Assert.True(teams.IsVisible);
            Assert.Equal("Hide their team", toggle.Content);
            withSave.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task TheBossPreviewCardIsAbsentForAHack()
    {
        await Session.Dispatch(() =>
        {
            var library = NewCrystalLibrary(hack: true);
            var prefs = new AppPrefsStore(library);
            prefs.Choose(PlayStyle.Comfortable, "");
            prefs.Update(p => p with { BossPreview = true });
            var window = new MainWindow(library, _ => { });
            window.Show();
            window.SelectCard(0);
            Assert.Null(BossPanel(window));
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public void TheBossRowsGiveTheBossTheHiddenTeamAndTheMatchupLines()
    {
        var team = new BossGoalTeam(null, [new BossGoalFoe("Onix", 14, "Rock / Ground", "Squirtle", 4, "Pidgey", 2), new BossGoalFoe("Geodude", 12, "Rock / Ground", null, 0, null, 0)]);
        var rows = MainWindow.BossPreviewRows(new BossGoalResult(new BossGoalFacts("Red / Blue", "Brock", "gym", 14, [team]), "")).ToList();
        Assert.Equal("Brock", Assert.IsType<TextBlock>(rows[0]).Text);
        Assert.Equal("Gym leader · top level 14 · 2 Pokémon", Assert.IsType<TextBlock>(rows[1]).Text);
        Assert.Equal("Show their team", Assert.IsType<Button>(rows[2]).Content);
        var teams = Assert.IsType<StackPanel>(rows[3]);
        Assert.False(teams.IsVisible);
        var texts = Assert.IsType<StackPanel>(teams.Children[0]).Children.OfType<TextBlock>().Select(t => t.Text).ToList();
        Assert.Equal(["Onix Lv14 · Rock / Ground", "Squirtle hits it x4 · Pidgey takes x2 from it", "Geodude Lv12 · Rock / Ground"], texts);

        Assert.Equal("nothing in your party has a type edge on it · Pidgey takes x2 from it", MainWindow.MatchupLine(new BossGoalFoe("Onix", 14, "Rock / Ground", "Squirtle", 1, "Pidgey", 2)));

        var none = MainWindow.BossPreviewRows(new BossGoalResult(null, "No save.")).ToList();
        Assert.Equal("No save.", Assert.IsType<TextBlock>(Assert.Single(none)).Text);
    }

    /// <summary>V140-3 pictures for the design check; runs only when TALLGRASS_V140_3_PICS names the output folder.</summary>
    [Fact]
    public async Task BossPreviewPicturesForTheDesignCheck()
    {
        var outDir = Environment.GetEnvironmentVariable("TALLGRASS_V140_3_PICS");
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
                new AppPrefsStore(library).Save(AppPrefs.For(PlayStyle.Comfortable, "1.7.0") with { Theme = theme, BossPreview = true });
                var loader = BossSaveLoader(library);
                foreach (var (width, height) in new[] { (1100, 2200), (1500, 2200) })
                {
                    void Shot(string name, Action<MainWindow> open)
                    {
                        var window = new MainWindow(library, _ => { }) { Width = width, Height = height, BossSaveLoaderForTest = loader };
                        window.UseVersionForTest("1.7.0");
                        window.FreezeClockForTest("9:41 AM");
                        window.Show();
                        open(window);
                        SaveQaFrame(window, Path.Combine(outDir, $"{name}-{width}-{tag}.png"));
                        window.Close();
                    }

                    Shot("settings-play", w => { w.GoTo(AppPage.Settings); w.OpenSettingsSectionForTest("play"); });
                    Shot("card-hidden", w => w.SelectCard(0));
                    Shot("card-shown", w =>
                    {
                        w.SelectCard(0);
                        Named<Button>(BossPanel(w)!, "BossPreviewToggle").RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
                    });
                }
            }

            return Task.CompletedTask;
        }, CancellationToken.None);
    }
}
