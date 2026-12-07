using Avalonia.Controls;
using Avalonia.LogicalTree;
using Tallgrass.Core;
using Xunit;
using static Tallgrass.App.Tests.MainWindowSupport;
using static Tallgrass.App.Tests.MainWindowNotesSupport;
using static Tallgrass.App.Tests.MainWindowBerryTimersSupport;
using static Tallgrass.App.Tests.MainWindowQaPicturesSupport;

namespace Tallgrass.App.Tests;

/// <summary>Task V148-3: the Game page's "Battle records" card (Comfort card, Emerald and Platinum (V149-5), not built for Classic players).</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed partial class MainWindowBattleRecordsTests : HeadlessTestBase
{
    private static StackPanel? BattleRecordsPanel(MainWindow window) =>
        window.GameDetailBlocks.OfType<Border>().Select(b => b.Child).OfType<StackPanel>().SingleOrDefault(p => p.Name == "BattleRecordsPanel");

    // The sample Red game filed as an Emerald retail game, so the card applies to its page.
    private static string NewEmeraldLibrary()
    {
        var library = NewLibraryWithOneRedGame();
        var entry = new LibraryImporter(library).ReadManifest().Single() with { IsHack = false, System = GameSystem.GameBoyAdvance, Title = "Pokemon Emerald", GameCode = "BPE" };
        VersionedJson.Write(Path.Combine(library, "library.json"), new List<LibraryEntry> { entry });
        return library;
    }

    [Fact]
    public async Task TheBattleRecordsCardShowsForEveryPlayerAndSaysWhyWhenThereIsNoSave()
    {
        await Session.Dispatch(() =>
        {
            var library = NewEmeraldLibrary();
            var prefs = new AppPrefsStore(library);
            prefs.Choose(PlayStyle.Classic, "");
            var classic = new MainWindow(library, _ => { });
            classic.Show();
            classic.SelectCard(0);
            Assert.NotNull(BattleRecordsPanel(classic)); // V200-6: always on, for Classic too
            classic.Close();

            prefs.Choose(PlayStyle.Comfortable, "");
            var on = new MainWindow(library, _ => { });
            on.Show();
            on.SelectCard(0);
            var panel = BattleRecordsPanel(on)!;
            Assert.Contains("no save yet", Named<Control>(panel, "BattleRecordsEmpty").GetLogicalDescendants().OfType<TextBlock>().Single().Text);

            // V149-1: with the progress cards, above Notes, not at the very bottom of the long page.
            var names = on.GameDetailBlocks.OfType<Border>().Select(b => b.Child).OfType<StackPanel>().Select(p => p.Name).ToList();
            Assert.InRange(names.IndexOf("BattleRecordsPanel"), 0, names.IndexOf("NotesPanel") - 1);
            on.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task TheBattleRecordsCardIsNotOnARubyPage()
    {
        await Session.Dispatch(() =>
        {
            var library = NewGbaLibrary();
            new AppPrefsStore(library).Choose(PlayStyle.Comfortable, "");
            var window = new MainWindow(library, _ => { });
            window.Show();
            window.SelectCard(0);
            Assert.Null(BattleRecordsPanel(window));
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public void ARealListShowsTheBestFirstWithRunningStreaksLitAndSymbolsBelow()
    {
        var saved = new DateTimeOffset(2026, 10, 12, 8, 0, 0, TimeSpan.Zero);
        var card = new BattleRecordsCard(
            [new BattleRecordLine("Battle Arena", "", "Open level", 9, 0), new BattleRecordLine("Battle Tower", "Singles", "Level 50", 21, 3)],
            [new BattleSymbols("Battle Tower", true, true)], true, "", saved);
        var rows = MainWindow.BattleRecordsRows(card).ToList();
        var list = Assert.IsType<StackPanel>(rows[0]);
        Assert.Equal("BattleRecordsList", list.Name);
        var lines = list.Children.Select(c => c.GetLogicalDescendants().OfType<TextBlock>().Single()).ToList();
        Assert.Equal(["Battle Tower · Singles · Level 50: best 21, now 3", "Battle Arena · Open level: best 9"], lines.Select(t => t.Text));
        Assert.True((bool)lines[0].Tag!);
        Assert.False((bool)lines[1].Tag!);
        var symbols = Assert.IsType<StackPanel>(rows[1]);
        Assert.Equal("BattleRecordsSymbols", symbols.Name);
        Assert.Equal("Battle Tower: Silver and Gold symbols", symbols.Children.Single().GetLogicalDescendants().OfType<TextBlock>().Single().Text);
        Assert.Contains(rows.OfType<TextBlock>(), t => t.Text!.StartsWith("Read from your last save (", StringComparison.Ordinal));
    }

    [Fact]
    public void ASaveWithNoFrontierPlaySaysSoInOneSentence()
    {
        var card = new BattleRecordsCard([], [], false, "", DateTimeOffset.UnixEpoch);
        var rows = MainWindow.BattleRecordsRows(card).ToList();
        var empty = Assert.IsAssignableFrom<Control>(rows[0]);
        Assert.Equal("BattleRecordsEmpty", empty.Name);
        Assert.Contains("no Battle Frontier streaks yet", empty.GetLogicalDescendants().OfType<TextBlock>().Single().Text);
    }

    // An Emerald save (game code at SaveBlock2 +0xAC is neither 0 (Ruby) nor 1 (FireRed)) with Frontier play, written beside the library game.
    private static void WriteFrontierSave(string library)
    {
        var rom = Path.Combine(library, new LibraryImporter(library).ReadManifest().Single().LibraryFileName);
        var shell = new byte[0x20000];
        for (var i = 0; i < 14; i++)
        {
            var footer = i * 0x1000 + 0xFF4;
            BitConverter.GetBytes((ushort)i).CopyTo(shell, footer);
            BitConverter.GetBytes(0x08012025u).CopyTo(shell, footer + 4);
            BitConverter.GetBytes(1u).CopyTo(shell, footer + 8);
        }

        shell[0xAC] = 0x34;
        var sav = new PKHeX.Core.SAV3E(shell) { OT = "EMERALD", TID16 = 1234 };
        void Set(PKHeX.Core.BattleFrontierFacility3 f, PKHeX.Core.BattleFrontierBattleMode3 m, PKHeX.Core.BattleFrontierRecordType3 l, int best, int now)
        {
            sav.SmallBlock.BattleFrontier.SetStat(f, m, l, PKHeX.Core.BattleFrontierStatType3.RecordStreak, (ushort)best);
            sav.SmallBlock.BattleFrontier.SetStat(f, m, l, PKHeX.Core.BattleFrontierStatType3.CurrentStreak, (ushort)now);
        }

        Set(PKHeX.Core.BattleFrontierFacility3.Tower, PKHeX.Core.BattleFrontierBattleMode3.Singles, PKHeX.Core.BattleFrontierRecordType3.Level50, 21, 3);
        Set(PKHeX.Core.BattleFrontierFacility3.Tower, PKHeX.Core.BattleFrontierBattleMode3.Doubles, PKHeX.Core.BattleFrontierRecordType3.Level50, 14, 0);
        Set(PKHeX.Core.BattleFrontierFacility3.Arena, PKHeX.Core.BattleFrontierBattleMode3.Singles, PKHeX.Core.BattleFrontierRecordType3.OpenLevel, 9, 0);
        Set(PKHeX.Core.BattleFrontierFacility3.Factory, PKHeX.Core.BattleFrontierBattleMode3.Singles, PKHeX.Core.BattleFrontierRecordType3.Level50, 10, 2);
        sav.SetEventFlag(2244, true);
        sav.SetEventFlag(2245, true);
        sav.SetEventFlag(2246, true);
        File.WriteAllBytes(LibrarySavePaths.BatterySavePath(rom), sav.Write().ToArray());
    }

    /// <summary>V148-3 pictures for the design check (game-page card empty and filled); runs only when TALLGRASS_V148_3_PICS names the output folder.</summary>
    [Fact]
    public async Task BattleRecordsPicturesForTheDesignCheck()
    {
        var outDir = Environment.GetEnvironmentVariable("TALLGRASS_V148_3_PICS");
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
                var library = NewEmeraldLibrary();
                new AppPrefsStore(library).Save(AppPrefs.For(PlayStyle.Comfortable, "1.7.0") with { Theme = theme });
                foreach (var (width, height) in new[] { (1100, 2200), (1280, 2200) })
                {
                    void Shot(string name)
                    {
                        var window = new MainWindow(library, _ => { }) { Width = width, Height = height };
                        window.UseVersionForTest("1.7.0");
                        window.FreezeClockForTest("9:41 AM");
                        window.Show();
                        window.SelectCard(0);
                        SaveQaFrame(window, Path.Combine(outDir, $"{name}-{width}-{tag}.png"));
                        window.Close();
                    }

                    Shot("card-empty");
                    WriteFrontierSave(library);
                    Shot("card-filled");
                    File.Delete(LibrarySavePaths.BatterySavePath(Path.Combine(library, new LibraryImporter(library).ReadManifest().Single().LibraryFileName)));
                }
            }

            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    // V149-5: the same sample game filed as a Platinum retail game.
    private static string NewPlatinumLibrary()
    {
        var library = NewLibraryWithOneRedGame();
        var entry = new LibraryImporter(library).ReadManifest().Single() with { IsHack = false, System = GameSystem.NintendoDS, Title = "Pokemon Platinum", GameCode = "CPUE" };
        VersionedJson.Write(Path.Combine(library, "library.json"), new List<LibraryEntry> { entry });
        return library;
    }

    // A blank in-memory SAV4Pt cannot Write(), so the real Platinum fixture is copied and given Frontier stats; false when test-games/ is absent.
    private static bool WritePlatinumFrontierSave(string library)
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "Tallgrass.sln")))
        {
            dir = Path.GetDirectoryName(dir);
        }

        var fixture = Path.Combine(dir ?? "", "test-games", "fixtures", "platinum-d1-4.sav");
        if (!File.Exists(fixture) || !PKHeX.Core.SaveUtil.TryGetSaveFile(File.ReadAllBytes(fixture), out var loaded) || loaded is not PKHeX.Core.SAV4Pt sav)
        {
            return false;
        }

        var rom = Path.Combine(library, new LibraryImporter(library).ReadManifest().Single().LibraryFileName);
        void Set(int index, int value) => BitConverter.GetBytes((ushort)value).CopyTo(sav.General.Slice(0x68D8 + 2 * index, 2));
        Set(0, 35);
        Set(1, 12);
        Set(2, 18);
        Set(10, 9);
        Set(70, 21);
        Set(94, 15);
        File.WriteAllBytes(LibrarySavePaths.BatterySavePath(rom), sav.Write().ToArray());
        return true;
    }

    [Fact]
    public async Task ThePlatinumBattleRecordsCardListsFrontierStreaks()
    {
        await Session.Dispatch(() =>
        {
            var library = NewPlatinumLibrary();
            new AppPrefsStore(library).Choose(PlayStyle.Comfortable, "");
            if (!WritePlatinumFrontierSave(library))
            {
                return Task.CompletedTask; // test-games/ is absent on a clean checkout
            }

            var window = new MainWindow(library, _ => { });
            window.Show();
            window.SelectCard(0);
            var panel = BattleRecordsPanel(window)!;
            var text = string.Join(" | ", panel.GetLogicalDescendants().OfType<TextBlock>().Select(t => t.Text));
            Assert.Contains("Battle Tower · Singles: best 35, last 12", text);
            Assert.Contains("Battle Factory · Singles · Level 50: best 9", text);
            Assert.Contains("Battle Castle · Singles: best 21", text);
            Assert.Contains("Battle Arcade · Singles: best 15", text);
            Assert.Contains("Platinum shows its last streak", text);
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    /// <summary>V149-5 pictures (Platinum card filled, dark and light); runs only when TALLGRASS_V149_5_PICS names the output folder.</summary>
    [Fact]
    public async Task PlatinumBattleRecordsPicturesForTheDesignCheck()
    {
        var outDir = Environment.GetEnvironmentVariable("TALLGRASS_V149_5_PICS");
        if (string.IsNullOrEmpty(outDir))
        {
            return;
        }

        Directory.CreateDirectory(outDir);
        await Session.Dispatch(() =>
        {
            foreach (var theme in new[] { ThemeChoice.Dark, ThemeChoice.Light })
            {
                var library = NewPlatinumLibrary();
                new AppPrefsStore(library).Save(AppPrefs.For(PlayStyle.Comfortable, "1.7.0") with { Theme = theme });
                if (!WritePlatinumFrontierSave(library))
                {
                    return Task.CompletedTask;
                }

                var window = new MainWindow(library, _ => { }) { Width = 1280, Height = 2200 };
                window.UseVersionForTest("1.7.0");
                window.FreezeClockForTest("9:41 AM");
                window.Show();
                window.SelectCard(0);
                SaveQaFrame(window, Path.Combine(outDir, $"platinum-card-1280-{theme.ToString().ToLowerInvariant()}.png"));
                window.Close();
            }

            return Task.CompletedTask;
        }, CancellationToken.None);
    }
}
