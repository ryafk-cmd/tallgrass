using Avalonia.Controls;
using Tallgrass.Core;
using Xunit;
using static Tallgrass.App.Tests.MainWindowQaPicturesSupport;
using static Tallgrass.App.Tests.MainWindowSupport;

namespace Tallgrass.App.Tests;

/// <summary>Task V136-5: the Battle recap switch in Settings > Play (off by default, greyed for Classic players) and the Journal's
/// "Battles" section (shown only when the switch is on).</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed partial class MainWindowBattleRecapTests : HeadlessTestBase
{
    [Fact]
    public async Task TheBattleRecapIsAlwaysOnForEveryPlayerAndItsSwitchRowIsHidden()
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
                Assert.True(store.Read().BattleRecapOn);
                Assert.False(window.SettingRowOffered("battle-recap"));
                Assert.True(window.FindControl<ToggleSwitch>("BattleRecapCheck")!.IsEnabled);
                Assert.False(window.FindControl<TextBlock>("BattleRecapNote")!.IsVisible);
                window.Close();
                Assert.True(store.Read().BattleRecapOn);
            }

            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task TheJournalShowsBattleLinesForEveryPlayer()
    {
        await Session.Dispatch(async () =>
        {
            var libraryDir = NewLibraryWithOneRedGame();
            var entry = new LibraryImporter(libraryDir).ReadManifest().Single();
            var romPath = Path.Combine(libraryDir, entry.LibraryFileName);
            var start = DateTimeOffset.Now.AddHours(-2);
            JournalRecorder.Begin(libraryDir, romPath, entry.Title, GameSystem.GameBoy, start).End(start.AddMinutes(30));
            var recaps = new BattleRecapStore(libraryDir);
            Assert.True(recaps.Add(romPath, entry.Title, new BattleRecap(BattleKind.Trainer, null, BattleOutcome.Won, 4, 6, []), start.AddMinutes(10)));
            Assert.True(recaps.Add(romPath, entry.Title, new BattleRecap(BattleKind.Wild, null, BattleOutcome.Caught, 6, 6, []), start.AddMinutes(20)));
            var prefs = new AppPrefsStore(libraryDir);
            prefs.Choose(PlayStyle.Comfortable, "");

            var off = new MainWindow(libraryDir, _ => { });
            off.Show();
            off.ToggleJournal();
            await off.JournalReady;
            Assert.Contains("Battles", off.JournalLines); // V200-6: battle recap is always on, no switch needed
            off.Close();

            prefs.Update(p => p with { BattleRecap = true });
            var on = new MainWindow(libraryDir, _ => { });
            on.Show();
            on.ToggleJournal();
            await on.JournalReady;
            var lines = on.JournalLines;
            Assert.Contains("Battles", lines);
            Assert.Contains(lines, l => l.Contains("Beat a trainer", StringComparison.Ordinal) && l.Contains("4 of 6 standing", StringComparison.Ordinal));
            Assert.Contains("2 fainted", lines); // the faint note sits under the line
            Assert.True(lines.ToList().IndexOf("Battles") < lines.ToList().IndexOf("Timeline"));
            on.Close();
            return 0; // awaited overload (a plain async lambda would be async void)
        }, CancellationToken.None);
    }

    /// <summary>V136-5 pictures for the design check (Settings > Play with the switch on and in Classic; the Journal with sample battle lines); runs only when TALLGRASS_V136_5_PICS names the output folder.</summary>
    [Fact]
    public async Task BattleRecapPicturesForTheDesignCheck()
    {
        var outDir = Environment.GetEnvironmentVariable("TALLGRASS_V136_5_PICS");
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
                var library = NewLibraryWithOneRedGame();
                var entry = new LibraryImporter(library).ReadManifest().Single();
                var romPath = Path.Combine(library, entry.LibraryFileName);
                var start = DateTimeOffset.Now.AddHours(-3);
                JournalRecorder.Begin(library, romPath, entry.Title, GameSystem.GameBoy, start).End(start.AddMinutes(90));
                var recaps = new BattleRecapStore(library);
                recaps.Add(romPath, entry.Title, new BattleRecap(BattleKind.Trainer, null, BattleOutcome.Won, 5, 6, ["Charizard Lv 38"]), start.AddMinutes(20));
                recaps.Add(romPath, entry.Title, new BattleRecap(BattleKind.Wild, new LiveFoe(25, "Pikachu", 12, true), BattleOutcome.Caught, 6, 6, []), start.AddMinutes(45));
                recaps.Add(romPath, entry.Title, new BattleRecap(BattleKind.Trainer, null, BattleOutcome.Lost, 0, 6, []), start.AddMinutes(70));
                foreach (var width in (int[])[1100, 1500])
                {
                    async Task Shot(string name, PlayStyle style, bool on, Func<MainWindow, Task> open)
                    {
                        new AppPrefsStore(library).Save(AppPrefs.For(style, "1.7.0") with { Theme = theme, BattleRecap = on });
                        var window = new MainWindow(library, _ => { }) { Width = width, Height = 2400 };
                        window.UseVersionForTest("1.7.0");
                        window.FreezeClockForTest("9:41 AM");
                        window.Show();
                        await open(window);
                        SaveQaFrame(window, Path.Combine(outDir, $"{name}-{width}-{tag}.png"));
                        window.Close();
                    }

                    Task Settings(MainWindow w) { w.GoTo(AppPage.Settings); w.OpenSettingsSectionForTest("play"); return Task.CompletedTask; }
                    await Shot("settings-play-on", PlayStyle.Comfortable, true, Settings);
                    await Shot("settings-play-classic", PlayStyle.Classic, false, Settings);
                    await Shot("journal-battles", PlayStyle.Comfortable, true, async w => { w.ToggleJournal(); await w.JournalReady; });
                }
            }
            return 0; // a value makes this Dispatch<Task<int>>: awaited (a plain async lambda binds to Dispatch(Action))
        }, CancellationToken.None);
    }
}
