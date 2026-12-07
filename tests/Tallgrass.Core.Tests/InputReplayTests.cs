using System.Text;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V133-4: replay checkpoints, the replay rules and the replayer (plans/V133-4.md).</summary>
public class InputReplayTests
{
    private static readonly string RomHash = new('A', 64);
    private static readonly string SaveHash = "0123456789ABCDEF" + new string('E', 48);

    private static InputRecordingHeader Header() =>
        new(GameSystem.GameBoyAdvance, RomHash, SaveHash, 1_760_000_000, "mGBA 0.10.5", 59.7275, ComfortWrites: false);

    /// <summary>A toy game: its picture after each frame depends on every input so far, like a real core's.</summary>
    private sealed class ToyGame
    {
        private ulong state = 0x9E3779B97F4A7C15;

        public ulong Run(InputFrame input)
        {
            state = (state ^ input.Buttons ^ ((ulong)(ushort)input.PointerX << 32)) * 0x100000001B3;
            return state;
        }
    }

    private static List<InputFrame> Play(int frames) =>
        Enumerable.Range(0, frames).Select(i => new InputFrame(i / 50 % 3 == 0 ? 1u << (int)JoypadButton.Right : 0u, 0, 0, false, 0, 0, 0, 0)).ToList();

    /// <summary>Records the play the way PlaySession does: add, run, hash only when a checkpoint is due, then the end checkpoint.</summary>
    private static InputRecording Record(List<InputFrame> play)
    {
        var game = new ToyGame();
        var recorder = new InputRecorder(Header(), [1, 2, 3]);
        ulong last = 0;
        foreach (var f in play)
        {
            recorder.Add(f);
            last = game.Run(f);
            if (recorder.CheckpointDue)
            {
                recorder.Checkpoint(last);
            }
        }

        recorder.Checkpoint(last);
        return recorder.Finish();
    }

    private static InputReplayer Replay(InputRecording recording, Func<long, InputFrame, InputFrame>? change = null)
    {
        var game = new ToyGame();
        var replayer = new InputReplayer(recording);
        while (replayer.TryNext(out var f))
        {
            var hash = game.Run(change?.Invoke(replayer.Played, f) ?? f);
            if (replayer.CheckDue)
            {
                replayer.Check(hash);
            }
        }

        return replayer;
    }

    [Fact]
    public void LoadIsTheInverseOfSnapshot()
    {
        var frame = new InputFrame((1u << (int)JoypadButton.A) | (1u << (int)JoypadButton.L2), 1200, -3400, true, -0x7fff, 0x7fff, 12, -12);
        var state = new LibretroInputState();
        state.SetButton(JoypadButton.B, true);

        state.Load(frame);

        Assert.Equal(frame, state.Snapshot());
        state.Load(default);
        Assert.Equal(default, state.Snapshot());
    }

    [Fact]
    public void CheckpointsEverySixtyFramesAndTheEndReadBack()
    {
        var recording = Record(Play(250));

        var (read, error) = InputRecording.Read(recording.ToBytes());

        Assert.Null(error);
        Assert.Equal([60L, 120, 180, 240, 250], read!.Checkpoints.Select(c => c.Frame));
        Assert.Equal(recording.Checkpoints, read.Checkpoints);
    }

    [Fact]
    public void TheSamePlayMatchesEveryCheckpointAndTheEnd()
    {
        var replayer = Replay(Record(Play(250)));

        Assert.True(replayer.Finished);
        Assert.Equal(250, replayer.Played);
        Assert.Equal(5, replayer.CheckpointsChecked);
        Assert.Equal(5, replayer.CheckpointsMatched);
        Assert.Null(replayer.DesyncFrame);
        Assert.True(replayer.EndMatched);
        Assert.Equal("250 of 250 frames, 5 of 5 checkpoints matched, end picture same", replayer.Summary());
    }

    [Fact]
    public void ADifferentFrameShowsAsDesyncAtTheNextCheckpoint()
    {
        var replayer = Replay(Record(Play(250)), (frame, f) => frame == 100 ? f with { Buttons = 1u << (int)JoypadButton.A } : f);

        Assert.Equal(120, replayer.DesyncFrame);
        Assert.Equal(1, replayer.CheckpointsMatched);
        Assert.False(replayer.EndMatched);
        Assert.Contains("first desync at frame 120", replayer.Summary());
    }

    [Fact]
    public void AJumpStopsTheReplayAndHandsBackThePlayersInput()
    {
        var replayer = new InputReplayer(Record(Play(250)));
        Assert.True(replayer.TryNext(out _));

        replayer.Stop("the game jumped");

        Assert.False(replayer.TryNext(out _));
        Assert.False(replayer.CheckNext);
        Assert.Null(replayer.EndMatched);
        Assert.EndsWith("stopped early: the game jumped", replayer.Summary());
    }

    [Fact]
    public void CheckNextNamesTheFrameBeforeACheckpoint()
    {
        var replayer = new InputReplayer(Record(Play(250)));
        for (var i = 0; i < 59; i++)
        {
            Assert.False(replayer.CheckNext);
            replayer.TryNext(out _);
        }

        Assert.True(replayer.CheckNext);
        replayer.TryNext(out _);
        Assert.True(replayer.CheckDue);
    }

    [Fact]
    public void RecorderHashesOnlyOnCheckpointFrames()
    {
        var recorder = new InputRecorder(Header(), []);
        var due = new List<long>();
        for (var i = 0; i < 130; i++)
        {
            if (recorder.CheckpointNext)
            {
                due.Add(recorder.Frames + 1);
            }

            recorder.Add(default);
            Assert.Equal(due.Contains(recorder.Frames), recorder.CheckpointDue);
        }

        Assert.Equal([60L, 120], due);
        recorder.Cut("jump");
        Assert.False(recorder.CheckpointNext);
    }

    [Theory]
    [InlineData(GameSystem.GameBoyAdvance, "A", "save", "mGBA 0.10.5", null)]
    [InlineData(GameSystem.GameBoyAdvance, "B", "save", "mGBA 0.10.5", "This recording was made with a different copy of the game.")]
    [InlineData(GameSystem.GameBoyColor, "A", "save", "mGBA 0.10.5", "This recording was made with a different copy of the game.")]
    [InlineData(GameSystem.GameBoyAdvance, "A", "other", "mGBA 0.10.5", "Your save has changed since this was recorded.")]
    [InlineData(GameSystem.GameBoyAdvance, "A", "none", "mGBA 0.10.5", "Your save has changed since this was recorded.")]
    [InlineData(GameSystem.GameBoyAdvance, "A", "save", "mGBA 0.11.0", "This recording was made with a different emulator version (mGBA 0.10.5), so it would not play back the same.")]
    public void ReplayIsRefusedPlainlyForAnotherGameSaveOrCore(GameSystem system, string rom, string save, string core, string? refusal)
    {
        var romHash = new string(rom[0], 64).ToLowerInvariant();
        var saveHash = save switch { "save" => SaveHash, "other" => new string('F', 64), _ => null };

        Assert.Equal(refusal, InputReplayRules.Refusal(Header(), system, romHash, saveHash, core));
    }

    [Theory]
    [InlineData(GameSystem.GameBoy, 0x10, "", false)]
    [InlineData(GameSystem.GameBoyColor, 0x10, "", true)]
    [InlineData(GameSystem.GameBoyColor, 0x0F, "", true)]
    [InlineData(GameSystem.GameBoyColor, 0x1B, "", false)]
    [InlineData(GameSystem.GameBoyAdvance, 0, "BPE", true)]
    [InlineData(GameSystem.GameBoyAdvance, 0, "AXV", true)]
    [InlineData(GameSystem.GameBoyAdvance, 0, "BPR", false)]
    public void ReplayClockNoteIsOnlyForGamesThatReadTheClock(GameSystem system, int cartridgeType, string gameCode, bool expected)
    {
        var rom = new byte[0x200];
        rom[0x147] = (byte)cartridgeType;
        Encoding.ASCII.GetBytes(gameCode).CopyTo(rom, 0xAC);

        Assert.Equal(expected, InputReplayRules.ReadsClock(system, rom));
    }

    [Theory]
    [InlineData(GameSystem.NintendoDS)]
    [InlineData(GameSystem.Nintendo3DS)]
    public void ReplayClockNoteAlwaysAppliesToDsAndThreeDs(GameSystem system) =>
        Assert.True(InputReplayRules.ReadsClock(system, ReadOnlySpan<byte>.Empty));

    [Fact]
    public void GamePageFileSitsNextToTheGameAndChecksTheSaveBeforeReplay()
    {
        var dir = Path.Combine(Path.GetTempPath(), "tallgrass-replay-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var rom = Path.Combine(dir, "Emerald.gba");
            Assert.Equal(Path.Combine(dir, "Emerald.tgin"), InputReplayFile.PathFor(rom));
            Assert.Equal(["--record-input", InputReplayFile.PathFor(rom)], InputReplayFile.RecordArgs(rom));
            Assert.Equal(["--replay-input", InputReplayFile.PathFor(rom)], InputReplayFile.ReplayArgs(rom));
            Assert.Equal("There is no recording for this game yet.", InputReplayFile.CheckBeforeReplay(rom).Refusal);

            var save = LibrarySavePaths.BatterySavePath(rom);
            File.WriteAllBytes(save, [1, 2, 3]);
            var header = Header() with { SaveSha256 = InputRecording.SaveSha256(save) };
            var recorder = new InputRecorder(header, [1, 2, 3]);
            foreach (var f in Play(597))
            {
                recorder.Add(f);
            }

            recorder.Finish().Write(InputReplayFile.PathFor(rom));
            var (refusal, length) = InputReplayFile.CheckBeforeReplay(rom);
            Assert.Null(refusal);
            Assert.Equal(10, Math.Round(length.TotalSeconds));

            File.WriteAllBytes(save, [1, 2, 4]);
            Assert.StartsWith("Your save has changed", InputReplayFile.CheckBeforeReplay(rom).Refusal, StringComparison.Ordinal);

            File.WriteAllBytes(InputReplayFile.PathFor(rom), [9, 9, 9]);
            Assert.Equal("This is not a Tallgrass input recording.", InputReplayFile.CheckBeforeReplay(rom).Refusal);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void LauncherPassesExtraArgsOnlyThroughStartWithArgs()
    {
        IReadOnlyList<string>? seen = null;
        var plain = 0;
        var launcher = new GameLauncher(_ => { plain++; return () => false; }, debounce: TimeSpan.Zero)
        {
            StartWithArgs = (_, args) => { seen = args; return () => false; },
        };
        var entry = new LibraryEntry(GameSystem.GameBoyAdvance, "Emerald", "", "USA/Europe", 1, "e.gba", "sha", DateTimeOffset.UtcNow, "e.gba");

        Assert.Equal(LaunchOutcome.Started, launcher.Launch(entry).Outcome);
        Assert.Equal(1, plain);
        Assert.Null(seen);
        Assert.Equal(LaunchOutcome.Started, launcher.Launch(entry, null, ["--replay-input", "x.tgin"]).Outcome);
        Assert.Equal(["--replay-input", "x.tgin"], seen);
        Assert.Equal(1, plain);
    }
}
