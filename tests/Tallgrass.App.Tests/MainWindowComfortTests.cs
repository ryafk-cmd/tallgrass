using Avalonia.Controls;
using Tallgrass.Core;
using Xunit;
using static Tallgrass.App.Tests.MainWindowComfortSupport;
using static Tallgrass.App.Tests.MainWindowSupport;

namespace Tallgrass.App.Tests;

/// <summary>Task V19-2: the game page's Comfort panel.</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed partial class MainWindowComfortTests : HeadlessTestBase
{
    [Fact]
    public async Task OfficialEmeraldGetsTheComfortPanelWithBothSwitchesOffAndSavedPerGame()
    {
        await Session.Dispatch(() =>
        {
            var (library, romPath) = NewLibraryWithEmerald(hack: false);
            new AppPrefsStore(library).Choose(PlayStyle.Comfortable, "");
            var window = new MainWindow(library, _ => { });
            window.Show();
            window.SelectCard(0);

            Assert.Contains("Comfort", window.GameDetailLines);
            var boxes = window.GameDetailChecks.Where(c => c.Name?.StartsWith("comfort-", StringComparison.Ordinal) == true).ToList();
            Assert.Equal(["comfort-instant-text", "comfort-run-anywhere", "comfort-skip-intro", "comfort-fast-bars", "comfort-battle-animations"], boxes.Select(b => b.Name));
            Assert.All(boxes, b => Assert.False(b.IsChecked));

            boxes.Single(b => b.Name == "comfort-run-anywhere").IsChecked = true;
            Assert.Equal(new ComfortSwitches(RunAnywhere: true), new GameSettingsStore(library).Read(romPath).Comfort);
            boxes.Single(b => b.Name == "comfort-instant-text").IsChecked = true;
            Assert.Equal(new ComfortSwitches(true, true), new GameSettingsStore(library).Read(romPath).Comfort);
            boxes.Single(b => b.Name == "comfort-skip-intro").IsChecked = true;
            boxes.Single(b => b.Name == "comfort-fast-bars").IsChecked = true;
            boxes.Single(b => b.Name == "comfort-battle-animations").IsChecked = true;
            Assert.Equal(new ComfortSwitches(true, true, true, true, true), new GameSettingsStore(library).Read(romPath).Comfort);
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task AComfortSwitchThatCannotBeSavedSaysSoAndGoesBackInsteadOfCrashing()
    {
        await Session.Dispatch(() =>
        {
            var (library, romPath) = NewLibraryWithEmerald(hack: false);
            new AppPrefsStore(library).Choose(PlayStyle.Comfortable, "");
            var window = new MainWindow(library, _ => { });
            window.Show();
            window.SelectCard(0);
            var box = window.GameDetailChecks.Single(c => c.Name == "comfort-skip-intro");

            // A folder where the settings file belongs: the atomic write cannot replace it (M2, V19 review).
            var path = new GameSettingsStore(library).PathFor(romPath);
            Directory.CreateDirectory(path);
            File.WriteAllText(Path.Combine(path, "keep.txt"), "x");

            box.IsChecked = true;
            Assert.False(box.IsChecked);
            Assert.Contains(window.GameDetailLines, l => l.StartsWith("Could not save that", StringComparison.Ordinal));
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task ClassicPlayersGetTheComfortBoxesEnabledWithNoOffHint()
    {
        await Session.Dispatch(() =>
        {
            var (library, _) = NewLibraryWithEmerald(hack: false);
            new AppPrefsStore(library).Choose(PlayStyle.Classic, "");
            var window = new MainWindow(library, _ => { });
            window.Show();
            window.SelectCard(0);

            var boxes = window.GameDetailChecks.Where(c => c.Name?.StartsWith("comfort-", StringComparison.Ordinal) == true).ToList();
            Assert.Equal(5, boxes.Count);
            // V200-6: the per-game comfort switches are always on, so a Classic player can use them and is not told they do nothing.
            Assert.All(boxes, b => Assert.True(b.IsEnabled));
            var children = window.GameDetailBlocks.OfType<Border>().Select(b => b.Child).OfType<StackPanel>().Single(p => p.Name == "ComfortPanel").Children.ToList();
            var hint = children.FindIndex(c => c is TextBlock t && t.Text?.StartsWith("Comfort features are off", StringComparison.Ordinal) == true);
            Assert.True(hint < 0, "no 'Comfort features are off' hint");
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task HacksAndGamesWithoutAComfortMapGetNoComfortPanel()
    {
        await Session.Dispatch(() =>
        {
            var (library, _) = NewLibraryWithEmerald(hack: true);
            var hackWindow = new MainWindow(library, _ => { });
            hackWindow.Show();
            hackWindow.SelectCard(0);
            Assert.DoesNotContain("Comfort", hackWindow.GameDetailLines);
            // V200-6: the always-on Reference card brings its spoiler switch to every page; still no comfort- box on a hack.
            Assert.Equal(["ReferenceSpoilers"], hackWindow.GameDetailChecks.Select(c => c.Name ?? "(none)"));
            hackWindow.Close();

            var red = new MainWindow(NewLibraryWithOneRedGame(), _ => { });
            red.Show();
            red.SelectCard(0);
            Assert.DoesNotContain("Comfort", red.GameDetailLines);
            red.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }
}

/// <summary>Helpers of MainWindowComfortTests that other test classes also use (imported with using static).</summary>
internal static class MainWindowComfortSupport
{
    internal const string OfficialEmeraldSha = "A9DEC84DFE7F62AB2220BAFAEF7479DA0929D066ECE16A6885F6226DB19085AF";

    internal static (string Library, string RomPath) NewLibraryWithEmerald(bool hack)
    {
        var dir = Directory.CreateTempSubdirectory("tallgrass-app-test-gba-").FullName;
        var libraryDir = Path.Combine(dir, "library");
        Directory.CreateDirectory(Path.Combine(libraryDir, "GameBoyAdvance"));
        var rom = new byte[0x8000];
        System.Text.Encoding.ASCII.GetBytes("POKEMON EMER").CopyTo(rom, 0xA0);
        System.Text.Encoding.ASCII.GetBytes("BPEE").CopyTo(rom, 0xAC);
        rom[0xB2] = 0x96;
        var relative = Path.Combine("GameBoyAdvance", "emerald.gba");
        File.WriteAllBytes(Path.Combine(libraryDir, relative), rom);
        // The manifest carries the official hash (the file itself is a stand-in): only the entry decides what the page offers.
        var entry = new LibraryEntry(GameSystem.GameBoyAdvance, "Pokémon Emerald Version", "BPEE", "USA/Europe", 3, relative,
            OfficialEmeraldSha, DateTimeOffset.UtcNow, "emerald.gba", IsHack: hack);
        VersionedJson.Write(Path.Combine(libraryDir, "library.json"), new List<LibraryEntry> { entry });
        return (libraryDir, Path.Combine(libraryDir, relative));
    }
}
