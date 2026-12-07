using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V133-3: the input recording format (plans/V133-3.md), the recorder and its rules.</summary>
public class InputRecordingTests : IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory("tallgrass-tgin-").FullName;

    public void Dispose()
    {
        Directory.Delete(root, recursive: true);
        GC.SuppressFinalize(this);
    }

    private static readonly string RomHash = new('A', 64);
    private static readonly string SaveHash = "0123456789ABCDEF" + new string('E', 48);

    private static InputRecordingHeader Header(string? save = null) =>
        new(GameSystem.GameBoyAdvance, RomHash, save ?? SaveHash, 1_760_000_000, "mGBA 0.10.5", 59.7275, ComfortWrites: false);

    private static InputFrame Press(params JoypadButton[] buttons)
    {
        var state = new LibretroInputState();
        foreach (var b in buttons)
        {
            state.SetButton(b, true);
        }

        return state.Snapshot();
    }

    /// <summary>A short play: walk right, press A, a stylus touch, a stick push, then idle.</summary>
    private static List<InputFrame> Play()
    {
        var frames = new List<InputFrame>();
        frames.AddRange(Enumerable.Repeat(Press(), 30));
        frames.AddRange(Enumerable.Repeat(Press(JoypadButton.Right), 45));
        frames.AddRange(Enumerable.Repeat(Press(JoypadButton.Right, JoypadButton.A), 3));
        frames.Add(new InputFrame(0, 1200, -3400, true, 0, 0, 0, 0));
        frames.AddRange(Enumerable.Repeat(new InputFrame(1u << (int)JoypadButton.L2, 0, 0, false, -0x7fff, 0x7fff, 12, -12), 5));
        frames.AddRange(Enumerable.Repeat(Press(), 600));
        return frames;
    }

    private static InputRecording Record(IEnumerable<InputFrame> frames, byte[]? state = null, InputRecordingHeader? header = null)
    {
        var recorder = new InputRecorder(header ?? Header(), state ?? []);
        foreach (var f in frames)
        {
            recorder.Add(f);
        }

        return recorder.Finish();
    }

    [Fact]
    public void RecordThenReadGivesBackEveryFrameAndTheHeader()
    {
        var play = Play();
        var state = Enumerable.Range(0, 300_000).Select(i => (byte)(i % 7 == 0 ? i : 0)).ToArray();
        var path = Path.Combine(root, "run" + InputRecording.Extension);
        Record(play, state).Write(path);

        var (read, error) = InputRecording.Read(File.ReadAllBytes(path));

        Assert.Null(error);
        Assert.NotNull(read);
        Assert.Equal(play, read.Frames());
        Assert.Equal(play.Count, read.FrameCount);
        Assert.Equal(Header(), read.Header);
        Assert.Equal(state, read.StartState);
        Assert.False(File.Exists(path + ".part"));
    }

    [Fact]
    public void FramesAreKeptAsRunsSoAFileStaysSmall()
    {
        var recording = Record(Play());

        Assert.Equal(6, recording.Runs.Count);
        Assert.Equal(600, recording.Runs[^1].Frames);
        Assert.True(recording.ToBytes().Length < 400, $"{recording.ToBytes().Length} bytes");
    }

    [Fact]
    public void PowerOnRecordingHasNoStartStateAndNoSaveReadsBackAsNull()
    {
        var header = new InputRecordingHeader(GameSystem.GameBoy, RomHash, null, 5, "Gambatte v0.5.0", 59.73, ComfortWrites: true);
        var (read, error) = InputRecording.Read(Record(Play(), [], header).ToBytes());

        Assert.Null(error);
        Assert.Empty(read!.StartState);
        Assert.Null(read.Header.SaveSha256);
        Assert.True(read.Header.ComfortWrites);
        Assert.Equal(GameSystem.GameBoy, read.Header.System);
    }

    [Fact]
    public void SnapshotCarriesButtonsStylusAndSticks()
    {
        var state = new LibretroInputState();
        state.SetButton(JoypadButton.B, true);
        state.SetButton(JoypadButton.Start, true);
        state.SetPointer(-5, 7, true);
        state.SetAnalog(AnalogStick.CStick, 100, -100);

        var frame = state.Snapshot();

        Assert.True(frame.IsHeld(JoypadButton.B));
        Assert.True(frame.IsHeld(JoypadButton.Start));
        Assert.False(frame.IsHeld(JoypadButton.A));
        Assert.Equal((uint)((1 << 0) | (1 << 3)), frame.Buttons);
        Assert.Equal(new InputFrame(frame.Buttons, -5, 7, true, 0, 0, 100, -100), frame);
    }

    [Fact]
    public void AChangedByteOrACutShortFileIsRefusedPlainly()
    {
        var bytes = Record(Play()).ToBytes();
        var changed = (byte[])bytes.Clone();
        changed[bytes.Length / 2] ^= 0x10;

        Assert.Equal("This recording is damaged or was cut short.", InputRecording.Read(changed).Error);
        Assert.Equal("This recording is damaged or was cut short.", InputRecording.Read(bytes[..^5]).Error);
        Assert.Equal("This is not a Tallgrass input recording.", InputRecording.Read("hello world, not a recording at all!!!"u8.ToArray()).Error);
        Assert.Null(InputRecording.Read(bytes).Error);
    }

    [Fact]
    public void ANewerVersionAsksForAnUpdate()
    {
        var bytes = Record(Play()).ToBytes();
        bytes[4] = 2;
        var body = bytes[..^32];
        System.Security.Cryptography.SHA256.HashData(body).CopyTo(bytes, bytes.Length - 32);

        Assert.StartsWith("This recording was made by a newer Tallgrass", InputRecording.Read(bytes).Error);
    }

    [Fact]
    public void ACutKeepsTheFramesBeforeItAndIgnoresLaterOnes()
    {
        var recorder = new InputRecorder(Header(), []);
        recorder.Add(Press(JoypadButton.A));
        recorder.Add(Press(JoypadButton.A));
        recorder.Cut("state loaded");
        recorder.Cut("rewind");
        recorder.Add(Press(JoypadButton.B));

        var recording = recorder.Finish(comfortWrites: true);

        Assert.False(recorder.Recording);
        Assert.Equal("state loaded", recorder.CutReason);
        Assert.Equal(2, recording.FrameCount);
        Assert.True(recording.Header.ComfortWrites);
    }

    [Fact]
    public void TheFourHourCapStopsTheRecorder()
    {
        var recorder = new InputRecorder(Header(), []);
        for (var i = 0; i < InputRecording.MaxFrames + 10; i++)
        {
            recorder.Add(default);
        }

        Assert.Equal(InputRecording.MaxFrames, recorder.Frames);
        Assert.Equal("four-hour limit reached", recorder.CutReason);
        Assert.Null(InputRecording.Read(recorder.Finish().ToBytes()).Error);
    }

    [Theory]
    [InlineData(true, false, false, true)]
    [InlineData(false, false, false, false)]
    [InlineData(true, true, false, false)]
    [InlineData(true, false, true, false)]
    public void OnlyComfortPlayersOutsideRulesRunsRecord(bool comfort, bool nuzlocke, bool challenge, bool allowed) =>
        Assert.Equal(allowed, InputRecordingRules.Allowed(comfort, nuzlocke, challenge));

    [Fact]
    public void SaveHashIsNullWithoutASaveFile()
    {
        var sav = Path.Combine(root, "game.sav");
        Assert.Null(InputRecording.SaveSha256(sav));
        File.WriteAllBytes(sav, [1, 2, 3]);
        Assert.Equal("039058C6F2C0CB492C533B0A4D14EF77CC0F78ABCCCED5287D84A1A2011CFB81", InputRecording.SaveSha256(sav));
    }

    [Fact]
    public void InputRecordingIsAComfortFeatureOnTheGamePage()
    {
        var feature = FeatureCatalogue.All.Single(f => f.Id == "input-recording");
        Assert.Equal(FeatureHome.GamePage, feature.Home);
        Assert.Equal(FeatureKind.Comfort, feature.Kind);
    }
}
