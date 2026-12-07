using Tallgrass.Core;
using Xunit;
using static Tallgrass.App.Tests.MainWindowSupport;

namespace Tallgrass.App.Tests;

/// <summary>Task V133-4: Play and record, Replay recording and Delete recording on the Game page. Runs on the shared headless session.</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed partial class MainWindowInputReplayTests : HeadlessTestBase
{
    [Fact]
    public async Task GamePageRecordsReplaysAndDeletesInputForComfortPlayersOnly()
    {
        await Session.Dispatch(() =>
        {
            var libraryDir = NewLibraryWithOneRedGame();
            var entry = new LibraryImporter(libraryDir).ReadManifest().Single();
            var romPath = Path.Combine(libraryDir, entry.LibraryFileName);
            var recordingPath = InputReplayFile.PathFor(romPath);
            var started = new List<IReadOnlyList<string>>();
            var launcher = new GameLauncher(_ => () => false, debounce: TimeSpan.Zero)
            {
                StartWithArgs = (_, args) => { started.Add(args); return () => false; },
            };

            // Classic (the default): no recording items.
            var classic = new MainWindow(libraryDir, launcher);
            classic.Show();
            classic.SelectCard(0);
            Assert.DoesNotContain("Play and record", classic.GameOptionLabels);
            classic.Close();

            new AppPrefsStore(libraryDir).Choose(PlayStyle.Comfortable, "1.33.0");
            var window = new MainWindow(libraryDir, launcher);
            window.Show();
            window.SelectCard(0);
            Assert.Contains("Play and record", window.GameOptionLabels);
            Assert.Contains("Replay recording", window.GameOptionLabels);
            Assert.Contains("Delete recording", window.GameOptionLabels);

            // No recording yet: replay says so and starts nothing.
            Assert.Equal("There is no recording for this game yet.", window.ReplayRecording(entry));
            Assert.Empty(started);

            Assert.Null(window.PlayAndRecord(entry));
            Assert.Equal(["--record-input", recordingPath], started.Single());

            // A recording made against today's save replays; the Player is told which file.
            var header = new InputRecordingHeader(GameSystem.GameBoy, new string('A', 64),InputRecording.SaveSha256(LibrarySavePaths.BatterySavePath(romPath)), 0, "core", 59.7275, false);
            var recorder = new InputRecorder(header, []);
            recorder.Add(default);
            recorder.Finish().Write(recordingPath);
            Assert.Null(window.ReplayRecording(entry));
            Assert.Equal(["--replay-input", recordingPath], started[^1]);

            Assert.Null(window.DeleteRecording(entry));
            Assert.False(File.Exists(recordingPath));
            window.Close();
        }, CancellationToken.None);
    }
}
