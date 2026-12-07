using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.LogicalTree;
using PKHeX.Core;
using Tallgrass.Core;
using Xunit;
using static Tallgrass.App.Tests.MainWindowNotesSupport;
using static Tallgrass.App.Tests.MainWindowSupport;
using static Tallgrass.App.Tests.MainWindowQaPicturesSupport;

namespace Tallgrass.App.Tests;

/// <summary>Task V136-7: the Game page's "Next goal" card (Comfort card behind its Settings > Play switch, not for Classic players).</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed partial class MainWindowNextGoalTests : HeadlessTestBase
{
    private static StackPanel? GoalPanel(MainWindow window) =>
        window.GameDetailBlocks.OfType<Border>().Select(b => b.Child).OfType<StackPanel>().SingleOrDefault(p => p.Name == "NextGoalPanel");

    // The empty state is an icon-and-words row named NextGoalEmpty; its words are the one TextBlock inside.
    private static string? EmptyText(Control panel) =>
        Named<Control>(panel, "NextGoalEmpty").GetLogicalDescendants().OfType<TextBlock>().Single().Text;

    // A Red library game filed as retail, optionally with a battery save (badge bits, lead Pikachu knowing Cut and Surf) written the way
    // GamePagePartyTests does it: PKHeX only detects a synthetic Gen 1 save once the current-box terminator is set.
    private static (string Library, string Rom) NewRedLibrary()
    {
        var library = NewLibraryWithOneRedGame();
        var entry = new LibraryImporter(library).ReadManifest().Single() with { IsHack = false };
        VersionedJson.Write(Path.Combine(library, "library.json"), new List<LibraryEntry> { entry });
        return (library, Path.Combine(library, entry.LibraryFileName));
    }

    private static void WriteRedSave(string romPath, int badges)
    {
        var sav = new SAV1(LanguageID.English, GameVersion.RD) { OT = "RED", TID16 = 17088, Badges = badges };
        var pk = sav.BlankPKM;
        pk.Species = 25;
        pk.CurrentLevel = 30;
        pk.Moves = [15, 57, 0, 0];
        sav.SetPartySlotAtIndex(pk, 0);
        var bytes = sav.Write().ToArray();
        bytes[0x30C1] = 0xFF;
        File.WriteAllBytes(LibrarySavePaths.BatterySavePath(romPath), bytes);
    }

    [Fact]
    public async Task TheNextGoalIsAlwaysOnForEveryPlayerAndItsSwitchRowIsHidden()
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
                Assert.True(store.Read().NextGoalOn);
                Assert.False(window.SettingRowOffered("next-goal"));
                Assert.True(window.FindControl<ToggleSwitch>("NextGoalCheck")!.IsEnabled);
                Assert.False(window.FindControl<TextBlock>("NextGoalNote")!.IsVisible);
                window.Close();
                Assert.True(store.Read().NextGoalOn);
            }

            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task TheNextGoalCardShowsForEveryPlayerWithTheSaveFacts()
    {
        await Session.Dispatch(() =>
        {
            var (library, romPath) = NewRedLibrary();
            WriteRedSave(romPath, 0b0000_0011);
            var prefs = new AppPrefsStore(library);
            prefs.Choose(PlayStyle.Comfortable, "");
            var off = new MainWindow(library, _ => { });
            off.Show();
            off.SelectCard(0);
            Assert.NotNull(GoalPanel(off)); // V200-6: always on, no switch needed
            off.Close();

            prefs.Choose(PlayStyle.Classic, "");
            prefs.Update(p => p with { NextGoal = true });
            var classic = new MainWindow(library, _ => { });
            classic.Show();
            classic.SelectCard(0);
            Assert.NotNull(GoalPanel(classic)); // V200-6: Classic players get the card too
            classic.Close();

            prefs.Choose(PlayStyle.Comfortable, "");
            prefs.Update(p => p with { NextGoal = true });
            var on = new MainWindow(library, _ => { });
            on.Show();
            on.SelectCard(0);
            var panel = GoalPanel(on)!;
            Assert.DoesNotContain(panel.GetLogicalDescendants().OfType<Control>(), c => c.Name == "NextGoalEmpty");
            Assert.Equal("Next gym: Vermilion City", Named<TextBlock>(panel, "NextGoalHeadline").Text);
            var badges = Named<UniformGrid>(panel, "NextGoalBadges");
            Assert.Equal(8, badges.Children.Count);
            Assert.Equal(2, badges.Columns);
            var moves = Named<StackPanel>(panel, "NextGoalMoves");
            var lines = moves.GetLogicalDescendants().OfType<TextBlock>().Select(t => t.Text).ToList();
            Assert.Contains(lines, l => l!.StartsWith("Cut: Pikachu", StringComparison.Ordinal) && l.Contains("ready to use", StringComparison.Ordinal));
            Assert.Contains(lines, l => l!.StartsWith("Surf: Pikachu", StringComparison.Ordinal) && l.Contains("needs the", StringComparison.Ordinal));
            Assert.Contains(lines, l => l!.Contains("Flash: nobody on your team knows it"));
            Assert.DoesNotContain(panel.GetLogicalDescendants().OfType<Control>(), c => c.Name == "NextGoalEmpty");
            on.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task TheNextGoalCardSaysPlainlyWhenThereIsNoSaveOrTheSaveIsUnreadable()
    {
        await Session.Dispatch(() =>
        {
            var (library, romPath) = NewRedLibrary();
            var prefs = new AppPrefsStore(library);
            prefs.Choose(PlayStyle.Comfortable, "");
            prefs.Update(p => p with { NextGoal = true });

            var none = new MainWindow(library, _ => { });
            none.Show();
            none.SelectCard(0);
            Assert.Contains("no save yet", EmptyText(GoalPanel(none)!));
            none.Close();

            File.WriteAllBytes(LibrarySavePaths.BatterySavePath(romPath), [1, 2, 3, 4]);
            var bad = new MainWindow(library, _ => { });
            bad.Show();
            bad.SelectCard(0);
            var panel = GoalPanel(bad)!;
            Assert.Equal("The save could not be read.", EmptyText(panel));
            Assert.DoesNotContain(panel.GetLogicalDescendants().OfType<TextBlock>(), t => t.Name == "NextGoalHeadline");
            bad.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public void ABadgesOnlyGameShowsTheCountAndNoGymGridOrMoves()
    {
        var facts = new NextGoalFacts("Platinum", 3, 8, false, [], null, []);
        var rows = MainWindow.NextGoalRows(facts).ToList();
        Assert.Equal("3 of 8 badges", Assert.IsType<TextBlock>(rows[0]).Text);
        Assert.Contains(rows.OfType<TextBlock>(), t => t.Text!.Contains("no gym list for Platinum"));
        Assert.DoesNotContain(rows, r => r.Name == "NextGoalBadges" || r.Name == "NextGoalMoves");
    }

    [Fact]
    public void AllBadgesHeldSaysSoInsteadOfNamingAGym()
    {
        var gyms = Enumerable.Range(0, 8).Select(i => new NextGoalBadge("Badge " + i, "Town " + i, true)).ToList();
        var rows = MainWindow.NextGoalRows(new NextGoalFacts("Red / Blue", 8, 8, true, gyms, null, [])).ToList();
        Assert.Equal("All 8 badges collected", Assert.IsType<TextBlock>(rows[0]).Text);
    }

    /// <summary>V136-7 pictures for the design check (Settings > Play row; game-page card filled and empty); runs only when TALLGRASS_V136_7_PICS names the output folder.</summary>
    [Fact]
    public async Task NextGoalPicturesForTheDesignCheck()
    {
        var outDir = Environment.GetEnvironmentVariable("TALLGRASS_V136_7_PICS");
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
                var (library, romPath) = NewRedLibrary();
                new AppPrefsStore(library).Save(AppPrefs.For(PlayStyle.Comfortable, "1.7.0") with { Theme = theme, NextGoal = true });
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
                    Shot("card-empty", w => w.SelectCard(0));
                    WriteRedSave(romPath, 0b0000_0111);
                    Shot("card-filled", w => w.SelectCard(0));
                    File.Delete(LibrarySavePaths.BatterySavePath(romPath));
                }
            }

            return Task.CompletedTask;
        }, CancellationToken.None);
    }
}
