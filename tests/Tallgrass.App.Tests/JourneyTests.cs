using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using Avalonia.VisualTree;
using Tallgrass.Core;
using Xunit;
using static Tallgrass.App.Tests.MainWindowSupport;
using static Tallgrass.App.Tests.CoverCardViewSupport;

namespace Tallgrass.App.Tests;

/// <summary>V200-7: milestones, the journal page and the journey card (split out of MainWindowTests). Runs on the shared headless session.</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed class JourneyTests : HeadlessTestBase
{
    [Fact]
    public async Task MilestonesShowOnTheGamePage()
    {
        await Session.Dispatch(() =>
        {
            var libraryDir = NewLibraryWithOneRedGame();
            var entry = new LibraryImporter(libraryDir).ReadManifest().Single();

            // Nothing unlocked yet: no game page.
            var window = new MainWindow(libraryDir, _ => { });
            window.Show();
            Assert.Empty(window.GameDetailLines);
            window.Close();

            // Two unlocked (as a play session or a save refresh stores them): the page lists all six.
            var store = new MilestoneStore(libraryDir);
            var state = new MilestoneState { GameId = store.KeyFor(Path.Combine(libraryDir, entry.LibraryFileName)) };
            MilestoneStore.Apply(state, [MilestoneIds.FirstBadge, MilestoneIds.FullParty], new DateTimeOffset(2026, 10, 1, 12, 0, 0, TimeSpan.Zero), "save");
            store.Save(state);

            window = new MainWindow(libraryDir, _ => { });
            window.Show();
            window.SelectCard(0);
            var lines = window.GameDetailLines;
            Assert.Equal("Milestones", lines[0]);
            Assert.Equal(6, lines.Count(l => l.StartsWith('★') || l.StartsWith('☆')));
            Assert.Contains(lines, l => l.StartsWith("★ First badge - ", StringComparison.Ordinal) && !l.EndsWith("locked", StringComparison.Ordinal));
            Assert.Contains("☆ Hall of Fame - locked", lines);
            Assert.Contains(lines, l => l.StartsWith("★ Full party - ", StringComparison.Ordinal));
            window.Close();
        }, CancellationToken.None);
    }

    [Fact]
    public async Task JournalPageShowsTheEmptySentenceThenTheRecordedJourneyAndGoesBack()
    {
        await Session.Dispatch(async () =>
        {
            var libraryDir = NewLibraryWithOneRedGame();
            var entry = new LibraryImporter(libraryDir).ReadManifest().Single();
            var romPath = Path.Combine(libraryDir, entry.LibraryFileName);
            var window = new MainWindow(libraryDir, _ => { });
            window.Show();
            Assert.False(window.JournalOpen);
            Assert.Empty(window.JournalLines);

            // Nothing played: one plain sentence under the title; the shelves are hidden meanwhile.
            window.ToggleJournal();
            Assert.Equal(["Loading..."], window.JournalLines);
            await window.JournalReady;
            Assert.True(window.JournalOpen);
            // LF3-3: the empty page is a preview of the filled one (title, sentence, one button, the names of what will show).
            Assert.Equal("Journal", window.JournalLines[0]);
            Assert.Contains(JournalPageModel.EmptyText, window.JournalLines);
            Assert.Contains("Hours per game", window.JournalLines);
            Assert.Contains("Go to Home", window.JournalButtonLabels); // V122-8: the action is a button, not a text block
            Assert.Equal(AppPage.Journal, window.CurrentPage);
            Assert.False(window.FindControl<StackPanel>("ShelvesPanel")!.IsVisible);

            // Back to the shelves, play two sessions (as the Player records them), open the page again: it is rebuilt from the stores.
            window.ToggleJournal();
            Assert.False(window.JournalOpen);
            Assert.Equal(AppPage.Pokemon, window.CurrentPage); // Back goes to the hub, not the library
            Assert.Equal("Journal", Avalonia.Automation.AutomationProperties.GetName(window.FindControl<Button>("JournalButton")!));
            var start = DateTimeOffset.Now.AddHours(-3);
            JournalRecorder.Begin(libraryDir, romPath, entry.Title, GameSystem.GameBoy, start).End(start.AddMinutes(45));
            JournalRecorder.Begin(libraryDir, romPath, entry.Title, GameSystem.GameBoy, start.AddHours(1)).End(start.AddHours(1).AddMinutes(15));

            window.ToggleJournal();
            await window.JournalReady;
            var lines = window.JournalLines;
            Assert.Equal("Journal", lines[0]);
            Assert.Contains("1 hour across 1 game", lines);
            Assert.Contains("Sessions", lines);   // the stat tile splits "Sessions: 2" into a number and a label
            Assert.Contains("2", lines);
            Assert.Contains("Hours per game", lines);
            Assert.True(lines.Any(l => l.StartsWith(entry.Title + " (hack): 1 hour · 2 sessions", StringComparison.Ordinal)), string.Join(" // ", lines));   // the importer files a fake dump as a hack
            Assert.Contains("Timeline", lines);
            Assert.Contains(lines, l => l.EndsWith(entry.Title + ": First played", StringComparison.Ordinal));
            window.Close();
            return 0; // a value makes this the awaited overload (a plain async lambda is async void)
        }, CancellationToken.None);
    }

    [Fact]
    public async Task JourneyCardButtonsWriteAPngToThePickedFolderAndRevealItAndCancelWritesNothing()
    {
        await Session.Dispatch(async () =>
        {
            var libraryDir = NewLibraryWithOneRedGame();
            var entry = new LibraryImporter(libraryDir).ReadManifest().Single();
            var outDir = Path.Combine(Path.GetTempPath(), "tallgrass-card-" + Guid.NewGuid().ToString("N"));
            var revealed = new List<string>();
            var window = new MainWindow(libraryDir, _ => { });
            window.Show();
            window.RevealFile = revealed.Add;
            window.SelectCard(0);
            Assert.Contains("Journey card", window.GameOptionLabels);

            // Cancelling the folder picker writes nothing and says so.
            window.JourneyCardFolderPicker = () => Task.FromResult<string?>(null);
            Assert.Contains("no folder chosen", window.CreateJourneyCardAsync(entry).GetAwaiter().GetResult(), StringComparison.Ordinal);
            Assert.Empty(revealed);

            // A picked folder gets a real PNG (the signature and a 1200 x 690 header), and Explorer is asked to show it.
            window.JourneyCardFolderPicker = () => Task.FromResult<string?>(outDir);
            var message = window.CreateJourneyCardAsync(entry).GetAwaiter().GetResult();
            var file = Assert.Single(Directory.GetFiles(outDir));
            Assert.Contains("journey card saved", message, StringComparison.Ordinal);
            Assert.Equal(file, Assert.Single(revealed));
            var png = File.ReadAllBytes(file);
            Assert.Equal([0x89, (byte)'P', (byte)'N', (byte)'G'], png[..4]);
            Assert.Equal(1200, (png[16] << 24) | (png[17] << 16) | (png[18] << 8) | png[19]);
            Assert.Equal(690, (png[20] << 24) | (png[21] << 16) | (png[22] << 8) | png[23]);

            // A second card the same day never overwrites the first.
            window.CreateJourneyCardAsync(entry).GetAwaiter().GetResult();
            Assert.Equal(2, Directory.GetFiles(outDir).Length);

            // Review L8: a thumbnail that is not an image gives a card without a picture, not a failure.
            var plain = JourneyCardRenderer.Render(new JourneyCardModel("Red", "Game Boy", [("Hours", "1")], [], [], "footer", "red.png"), [1, 2, 3, 4, 5, 6, 7, 8]);
            Assert.Equal([0x89, (byte)'P', (byte)'N', (byte)'G'], plain[..4]);

            // The Journal page lists a button per game still in the library.
            window.ToggleJournal();
            window.ToggleJournal();
            var start = DateTimeOffset.Now.AddHours(-2);
            JournalRecorder.Begin(libraryDir, Path.Combine(libraryDir, entry.LibraryFileName), entry.Title, GameSystem.GameBoy, start).End(start.AddMinutes(30));
            window.ToggleJournal();
            await window.JournalReady;
            Assert.Equal(["Journey card"], window.JournalButtonLabels);
            window.Close();
            Directory.Delete(outDir, recursive: true);
            return 0; // a value makes this the awaited overload (a plain async lambda is async void)
        }, CancellationToken.None);
    }

    [Fact]
    public async Task GamePageOffersCopyTeamAndSaysPlainlyWhenThereIsNoSave()
    {
        await Session.Dispatch(() =>
        {
            var libraryDir = NewLibraryWithOneRedGame();
            var entry = new LibraryImporter(libraryDir).ReadManifest().Single();
            var window = new MainWindow(libraryDir, _ => { });
            window.Show();
            window.SelectCard(0);

            Assert.Contains("Copy team", window.GameOptionLabels);
            // Red has no clock chip: no clock offset row, and no "not available" line either.
            Assert.DoesNotContain(window.GameDetailLines, l => l.Contains("clock", StringComparison.OrdinalIgnoreCase));
            var message = window.CopyTeamAsync(entry).GetAwaiter().GetResult();
            Assert.Contains("has no save yet", message, StringComparison.Ordinal);

            // The clock offset a player sets is stored per game and survives a reload.
            var romPath = Path.Combine(libraryDir, entry.LibraryFileName);
            window.SaveClockOffset(romPath, -90);
            Assert.Equal(-90, new GameSettingsStore(libraryDir).OwnClockOffset(romPath));
            window.Close();
        }, CancellationToken.None);
    }
}
