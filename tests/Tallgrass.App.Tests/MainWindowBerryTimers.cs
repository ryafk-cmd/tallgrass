using Avalonia.Controls;
using Avalonia.LogicalTree;
using Tallgrass.Core;
using Xunit;
using static Tallgrass.App.Tests.MainWindowSupport;
using static Tallgrass.App.Tests.MainWindowQaPicturesSupport;
using static Tallgrass.App.Tests.MainWindowBerryTimersSupport;
using static Tallgrass.App.Tests.MainWindowNotesSupport;

namespace Tallgrass.App.Tests;

/// <summary>Task V137-2: the Game page's "Berry timers" card (Comfort card behind its Settings > Play switch, not for Classic players).</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed partial class MainWindowBerryTimersTests : HeadlessTestBase
{
    private static StackPanel? BerryPanel(MainWindow window) =>
        window.GameDetailBlocks.OfType<Border>().Select(b => b.Child).OfType<StackPanel>().SingleOrDefault(p => p.Name == "BerryTimersPanel");

    [Fact]
    public async Task TheBerryTimersIsAlwaysOnForEveryPlayerAndItsSwitchRowIsHidden()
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
                Assert.True(store.Read().BerryTimersOn);
                Assert.False(window.SettingRowOffered("berry-timers"));
                Assert.True(window.FindControl<ToggleSwitch>("BerryTimersCheck")!.IsEnabled);
                Assert.False(window.FindControl<TextBlock>("BerryTimersNote")!.IsVisible);
                window.Close();
                Assert.True(store.Read().BerryTimersOn);
            }

            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task TheBerryTimersCardShowsForEveryPlayerAndSaysWhyWhenThereIsNoSave()
    {
        await Session.Dispatch(() =>
        {
            var library = NewGbaLibrary();
            var prefs = new AppPrefsStore(library);
            prefs.Choose(PlayStyle.Comfortable, "");
            var off = new MainWindow(library, _ => { });
            off.Show();
            off.SelectCard(0);
            Assert.NotNull(BerryPanel(off)); // V200-6: always on, no switch needed
            off.Close();

            prefs.Choose(PlayStyle.Classic, "");
            prefs.Update(p => p with { BerryTimers = true });
            var classic = new MainWindow(library, _ => { });
            classic.Show();
            classic.SelectCard(0);
            Assert.NotNull(BerryPanel(classic)); // V200-6: Classic players get the card too
            classic.Close();

            prefs.Choose(PlayStyle.Comfortable, "");
            prefs.Update(p => p with { BerryTimers = true });
            var on = new MainWindow(library, _ => { });
            on.Show();
            on.SelectCard(0);
            var panel = BerryPanel(on)!;
            Assert.Contains("no save yet", Named<Control>(panel, "BerryTimersEmpty").GetLogicalDescendants().OfType<TextBlock>().Single().Text);
            on.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task TheBerryTimersCardIsNotOnAGameBoyPage()
    {
        await Session.Dispatch(() =>
        {
            var library = NewLibraryWithOneRedGame();
            var prefs = new AppPrefsStore(library);
            prefs.Choose(PlayStyle.Comfortable, "");
            prefs.Update(p => p with { BerryTimers = true });
            var window = new MainWindow(library, _ => { });
            window.Show();
            window.SelectCard(0);
            Assert.Null(BerryPanel(window));
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public void ARealListShowsTheSoonestFirstWithRipeOnesLitAndTheSaveTime()
    {
        var saved = new DateTimeOffset(2026, 10, 12, 8, 0, 0, TimeSpan.Zero);
        var card = new BerryTimersCard(
            [new PlantedBerry(0, "Oran", BerryStage.Taller, 300, 0), new PlantedBerry(1, "Pecha", BerryStage.Berries, 0, 600), new PlantedBerry(2, "Rawst", BerryStage.Sprouted, 100, 0)],
            "1 tree(s) could not be timed.", saved, 1);
        var rows = MainWindow.BerryTimersRows(card, saved.AddMinutes(30)).ToList();
        var list = Assert.IsType<StackPanel>(rows[0]);
        Assert.Equal("BerryTimersList", list.Name);
        var lines = list.Children.Select(c => c.GetLogicalDescendants().OfType<TextBlock>().Single()).ToList();
        Assert.Equal(["Pecha: Ripe now, ready to pick", "Rawst: Ripe in 1 h 10 min", "Oran: Ripe in 4 h 30 min"], lines.Select(t => t.Text));
        Assert.True((bool)lines[0].Tag!);
        Assert.False((bool)lines[1].Tag!);
        var hints = rows.OfType<TextBlock>().Select(t => t.Text!).ToList();
        Assert.Contains("1 tree(s) could not be timed.", hints);
        Assert.Contains(hints, h => h.StartsWith("Counted from your last save (", StringComparison.Ordinal));
    }

    // A Ruby save with five planted berries and a running game clock, written beside the library game (pret layout, plans/V137-1.md).
    private static void WriteRubyGarden(string library)
    {
        var rom = Path.Combine(library, new LibraryImporter(library).ReadManifest().Single().LibraryFileName);
        // PKHeX only detects a GBA save whose 14 sectors carry an id and the 0x08012025 signature in their footers, and the Ruby game code (0) at SaveBlock2 +0xAC; an Emerald shell is detected as FireRed.
        var shell = new byte[0x20000];
        for (var i = 0; i < 14; i++)
        {
            var footer = i * 0x1000 + 0xFF4;
            BitConverter.GetBytes((ushort)i).CopyTo(shell, footer);
            BitConverter.GetBytes(0x08012025u).CopyTo(shell, footer + 4);
            BitConverter.GetBytes(1u).CopyTo(shell, footer + 8);
        }

        var sav = new PKHeX.Core.SAV3RS(shell) { OT = "RUBY", TID16 = 1234 };
        sav.Small[0xA0] = 5;
        sav.Small[0xA2] = 12;
        (int Id, int Berry, int Stage, int Minutes)[] trees = [(0, 7, 5, 300), (1, 2, 3, 90), (2, 16, 2, 20), (3, 31, 4, 400), (4, 9, 1, 500)];
        foreach (var (id, berry, stage, minutes) in trees)
        {
            var t = sav.Large.Slice(0x1608 + id * 6, 6);
            t[0] = (byte)berry;
            t[1] = (byte)stage;
            t[2] = (byte)(minutes & 0xFF);
            t[3] = (byte)(minutes >> 8);
        }

        File.WriteAllBytes(LibrarySavePaths.BatterySavePath(rom), sav.Write().ToArray());
    }

    /// <summary>V137-2 pictures for the design check (Settings > Play row; game-page card filled and empty); runs only when TALLGRASS_V137_2_PICS names the output folder.</summary>
    [Fact]
    public async Task BerryTimersPicturesForTheDesignCheck()
    {
        var outDir = Environment.GetEnvironmentVariable("TALLGRASS_V137_2_PICS");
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
                var library = NewGbaLibrary();
                new AppPrefsStore(library).Save(AppPrefs.For(PlayStyle.Comfortable, "1.7.0") with { Theme = theme, BerryTimers = true });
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
                    WriteRubyGarden(library);
                    Shot("card-filled", w => w.SelectCard(0));
                    File.Delete(LibrarySavePaths.BatterySavePath(Path.Combine(library, new LibraryImporter(library).ReadManifest().Single().LibraryFileName)));
                }
            }

            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public void AnEmptyGardenSaysSoInsteadOfShowingAnEmptyList()
    {
        var rows = MainWindow.BerryTimersRows(new BerryTimersCard([], "", DateTimeOffset.UtcNow, 0), DateTimeOffset.UtcNow).ToList();
        Assert.Equal("BerryTimersEmpty", rows[0].Name);
        Assert.DoesNotContain(rows, r => r.Name == "BerryTimersList");
    }
}

/// <summary>Helpers of MainWindowBerryTimersTests that other test classes also use (imported with using static).</summary>
internal static class MainWindowBerryTimersSupport
{
    // The sample Red game filed as a GBA retail game, so the card applies to its page.
    internal static string NewGbaLibrary()
    {
        var library = NewLibraryWithOneRedGame();
        var entry = new LibraryImporter(library).ReadManifest().Single() with { IsHack = false, System = GameSystem.GameBoyAdvance, Title = "Pokemon Ruby" };
        VersionedJson.Write(Path.Combine(library, "library.json"), new List<LibraryEntry> { entry });
        return library;
    }
}
