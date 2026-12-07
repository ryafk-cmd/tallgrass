using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;

namespace Tallgrass.Core;

/// <summary>Task V133-3: what the core reads in one frame: the joypad buttons as a bit mask (bit n = <see cref="JoypadButton"/> id n),
/// the stylus, and the two sticks (left X, left Y, right X, right Y).</summary>
public readonly record struct InputFrame(uint Buttons, short PointerX, short PointerY, bool PointerPressed, short LeftX, short LeftY, short RightX, short RightY)
{
    public bool IsHeld(JoypadButton button) => (uint)button < 32 && (Buttons & (1u << (int)button)) != 0;
}

/// <summary>Task V133-3: one stretch of frames that all read the same input.</summary>
public readonly record struct InputRun(InputFrame Input, int Frames);

/// <summary>Task V133-4: after <paramref name="Frame"/> recorded frames the picture had this hash; replay compares it to find a desync.</summary>
public readonly record struct InputCheckpoint(long Frame, ulong Hash);

/// <summary>Task V133-3: a recording's identity: what it must be replayed against (plans/V133-3.md, desync rules).</summary>
public sealed record InputRecordingHeader(
    GameSystem System,
    string RomSha256,
    string? SaveSha256,
    long ClockSeedUnix,
    string Core,
    double Fps,
    bool ComfortWrites);

/// <summary>Task V133-3: a recording of button presses per frame (format in plans/V133-3.md). The frames are kept run-length, so an hour of play
/// is a few thousand runs. <see cref="StartState"/> is the core's save state at frame 0, or empty when the recording starts at power-on.</summary>
public sealed class InputRecording
{
    public const string Extension = ".tgin";
    public const ushort Version = 1;
    public const int MaxFrames = 60 * 60 * 60 * 4;
    public const int MaxStartStateBytes = 64 * 1024 * 1024;
    private static readonly byte[] Magic = "TGIN"u8.ToArray();
    private const int HashBytes = 32;

    /// <summary>Task V133-4: a checkpoint every this many recorded frames, plus one at the last frame.</summary>
    public const int CheckpointEvery = 60;

    public InputRecording(InputRecordingHeader header, byte[] startState, IReadOnlyList<InputRun> runs, IReadOnlyList<InputCheckpoint>? checkpoints = null)
    {
        Header = header;
        StartState = startState;
        Runs = runs;
        Checkpoints = checkpoints ?? [];
    }

    public InputRecordingHeader Header { get; }

    public byte[] StartState { get; }

    public IReadOnlyList<InputRun> Runs { get; }

    /// <summary>Task V133-4: picture hashes in frame order (frame 1..FrameCount); empty when the core drew nothing to hash.</summary>
    public IReadOnlyList<InputCheckpoint> Checkpoints { get; }

    public long FrameCount => Runs.Sum(r => (long)r.Frames);

    /// <summary>The input of every frame in order (runs expanded).</summary>
    public IEnumerable<InputFrame> Frames() => Runs.SelectMany(r => Enumerable.Repeat(r.Input, r.Frames));

    public byte[] ToBytes()
    {
        using var ms = new MemoryStream();
        using (var w = new BinaryWriter(ms, Encoding.UTF8, leaveOpen: true))
        {
            w.Write(Magic);
            w.Write(Version);
            w.Write((byte)Header.System);
            w.Write((byte)((StartState.Length > 0 ? 1 : 0) | (Header.ComfortWrites ? 2 : 0)));
            w.Write(HashOrZero(Header.RomSha256));
            w.Write(HashOrZero(Header.SaveSha256));
            w.Write(Header.ClockSeedUnix);
            w.Write(Header.Core);
            w.Write(Header.Fps);
            var state = StartState.Length > 0 ? Deflate(StartState) : [];
            w.Write(state.Length);
            w.Write(state);
            w.Write(Runs.Count);
            foreach (var run in Runs)
            {
                var f = run.Input;
                w.Write(f.Buttons);
                w.Write(f.PointerX);
                w.Write(f.PointerY);
                w.Write(f.PointerPressed);
                w.Write(f.LeftX);
                w.Write(f.LeftY);
                w.Write(f.RightX);
                w.Write(f.RightY);
                w.Write7BitEncodedInt(run.Frames);
            }

            w.Write(Checkpoints.Count);
            foreach (var c in Checkpoints)
            {
                w.Write7BitEncodedInt64(c.Frame);
                w.Write(c.Hash);
            }
        }

        ms.Write(SHA256.HashData(ms.GetBuffer().AsSpan(0, (int)ms.Length)));
        return ms.ToArray();
    }

    public void Write(string path)
    {
        var tmp = path + ".part";
        File.WriteAllBytes(tmp, ToBytes());
        File.Move(tmp, path, overwrite: true);
    }

    /// <summary>Reads a recording; anything wrong (not a recording, a newer version, damaged or cut short) gives a plain sentence and no recording.</summary>
    public static (InputRecording? Recording, string? Error) Read(byte[] data)
    {
        const string Damaged = "This recording is damaged or was cut short.";
        if (data.Length < Magic.Length + HashBytes || !data.AsSpan(0, Magic.Length).SequenceEqual(Magic))
        {
            return (null, "This is not a Tallgrass input recording.");
        }

        var body = data.AsSpan(0, data.Length - HashBytes);
        if (!SHA256.HashData(body).AsSpan().SequenceEqual(data.AsSpan(data.Length - HashBytes)))
        {
            return (null, Damaged);
        }

        try
        {
            using var r = new BinaryReader(new MemoryStream(data, 0, body.Length), Encoding.UTF8);
            r.ReadBytes(Magic.Length);
            if (r.ReadUInt16() != Version)
            {
                return (null, "This recording was made by a newer Tallgrass. Update Tallgrass to play it.");
            }

            var system = (GameSystem)r.ReadByte();
            var flags = r.ReadByte();
            var rom = HexOrNull(r.ReadBytes(HashBytes)) ?? "";
            var save = HexOrNull(r.ReadBytes(HashBytes));
            var clock = r.ReadInt64();
            var core = r.ReadString();
            var fps = r.ReadDouble();
            var stateLength = r.ReadInt32();
            if (stateLength < 0 || stateLength > body.Length)
            {
                return (null, Damaged);
            }

            var state = stateLength > 0 ? Inflate(r.ReadBytes(stateLength)) : [];
            var count = r.ReadInt32();
            if (count < 0 || count > MaxFrames)
            {
                return (null, Damaged);
            }

            var runs = new List<InputRun>(count);
            long total = 0;
            for (var i = 0; i < count; i++)
            {
                var input = new InputFrame(r.ReadUInt32(), r.ReadInt16(), r.ReadInt16(), r.ReadBoolean(), r.ReadInt16(), r.ReadInt16(), r.ReadInt16(), r.ReadInt16());
                var frames = r.Read7BitEncodedInt();
                total += frames;
                if (frames < 1 || total > MaxFrames)
                {
                    return (null, Damaged);
                }

                runs.Add(new InputRun(input, frames));
            }

            var checkpointCount = r.ReadInt32();
            if (checkpointCount < 0 || checkpointCount > total)
            {
                return (null, Damaged);
            }

            var checkpoints = new List<InputCheckpoint>(checkpointCount);
            for (var i = 0; i < checkpointCount; i++)
            {
                var c = new InputCheckpoint(r.Read7BitEncodedInt64(), r.ReadUInt64());
                if (c.Frame < 1 || c.Frame > total || (i > 0 && c.Frame <= checkpoints[^1].Frame))
                {
                    return (null, Damaged);
                }

                checkpoints.Add(c);
            }

            if (r.BaseStream.Position != body.Length || (state.Length > 0) != ((flags & 1) != 0))
            {
                return (null, Damaged);
            }

            var header = new InputRecordingHeader(system, rom, save, clock, core, fps, (flags & 2) != 0);
            return (new InputRecording(header, state, runs, checkpoints), null);
        }
        catch (Exception e) when (e is EndOfStreamException or InvalidDataException or FormatException)
        {
            return (null, Damaged);
        }
    }

    /// <summary>SHA-256 of a battery save file as upper-case hex, or null when there is no save file yet.</summary>
    public static string? SaveSha256(string savePath) => File.Exists(savePath) ? Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(savePath))) : null;

    private static byte[] HashOrZero(string? hex) => string.IsNullOrEmpty(hex) ? new byte[HashBytes] : Convert.FromHexString(hex);

    private static string? HexOrNull(byte[] hash) => hash.Length != HashBytes ? throw new EndOfStreamException() : hash.All(b => b == 0) ? null : Convert.ToHexString(hash);

    private static byte[] Deflate(byte[] data)
    {
        using var ms = new MemoryStream();
        using (var z = new DeflateStream(ms, CompressionLevel.Optimal, leaveOpen: true))
        {
            z.Write(data);
        }

        return ms.ToArray();
    }

    private static byte[] Inflate(byte[] data)
    {
        using var z = new DeflateStream(new MemoryStream(data), CompressionMode.Decompress);
        using var ms = new MemoryStream();
        z.CopyTo(ms);
        return ms.ToArray();
    }
}

/// <summary>Task V133-3: who may record. A Comfort feature like the macro: never for a Classic player, never in a Nuzlocke or challenge.</summary>
public static class InputRecordingRules
{
    public static bool Allowed(bool comfortFeatures, bool nuzlockeActive, bool challengeActive) => comfortFeatures && TurboRules.Allowed(nuzlockeActive, challengeActive);
}

/// <summary>Task V133-3: records one <see cref="InputFrame"/> per emulated frame as runs. A cut (state loaded, rewind, rules switched on, the cap)
/// ends the recording at that frame and keeps what came before; after a cut <see cref="Add"/> does nothing.</summary>
public sealed class InputRecorder(InputRecordingHeader header, byte[] startState)
{
    private readonly List<InputRun> runs = [];
    private readonly List<InputCheckpoint> checkpoints = [];
    private InputCheckpoint? end;
    private InputFrame last;
    private int lastFrames;

    public long Frames { get; private set; }

    /// <summary>Why recording stopped early, or null while it is still running.</summary>
    public string? CutReason { get; private set; }

    public bool Recording => CutReason is null;

    public void Add(InputFrame input)
    {
        if (CutReason is not null)
        {
            return;
        }

        if (Frames >= InputRecording.MaxFrames)
        {
            Cut("four-hour limit reached");
            return;
        }

        if (lastFrames > 0 && input == last)
        {
            lastFrames++;
        }
        else
        {
            Flush();
            last = input;
            lastFrames = 1;
        }

        Frames++;
    }

    /// <summary>Stops recording here; the first reason wins.</summary>
    public void Cut(string reason) => CutReason ??= reason;

    /// <summary>Task V133-4: true when the frame just added is a checkpoint frame, so the caller hashes the picture only then (hashing every
    /// frame of a large 3DS picture would cost milliseconds); the end checkpoint is taken separately when recording stops.</summary>
    public bool CheckpointDue => CutReason is null && Frames > 0 && Frames % InputRecording.CheckpointEvery == 0 && end?.Frame != Frames;

    /// <summary>True when the next frame added will be a checkpoint frame, so frame skip still draws it.</summary>
    public bool CheckpointNext => CutReason is null && (Frames + 1) % InputRecording.CheckpointEvery == 0;

    /// <summary>Task V133-4: the picture hash after the frame just added has run. Kept every <see cref="InputRecording.CheckpointEvery"/>
    /// frames; the newest one is kept too, as the end checkpoint.</summary>
    public void Checkpoint(ulong hash)
    {
        if (CutReason is not null || Frames == 0 || end?.Frame == Frames)
        {
            return;
        }

        end = new InputCheckpoint(Frames, hash);
        if (Frames % InputRecording.CheckpointEvery == 0)
        {
            checkpoints.Add(end.Value);
        }
    }

    /// <summary>The recording so far; <paramref name="comfortWrites"/> marks that cheats or comfort memory writes ran while it recorded.</summary>
    public InputRecording Finish(bool comfortWrites = false)
    {
        Flush();
        var all = checkpoints.ToList();
        if (end is { } final && (all.Count == 0 || all[^1].Frame < final.Frame))
        {
            all.Add(final);
        }

        return new InputRecording(header with { ComfortWrites = header.ComfortWrites || comfortWrites }, startState, [.. runs], all);
    }

    private void Flush()
    {
        if (lastFrames > 0)
        {
            runs.Add(new InputRun(last, lastFrames));
            lastFrames = 0;
        }
    }
}

/// <summary>Task V133-4: whether a recording may play on this game, save and core (plans/V133-3.md desync rules 1-3).</summary>
public static class InputReplayRules
{
    /// <summary>A plain sentence saying why the recording cannot play here, or null when it can.</summary>
    public static string? Refusal(InputRecordingHeader header, GameSystem system, string romSha256, string? saveSha256, string core)
    {
        if (header.System != system || !string.Equals(header.RomSha256, romSha256, StringComparison.OrdinalIgnoreCase))
        {
            return "This recording was made with a different copy of the game.";
        }

        if (!string.Equals(header.SaveSha256 ?? "", saveSha256 ?? "", StringComparison.OrdinalIgnoreCase))
        {
            return "Your save has changed since this was recorded.";
        }

        return header.Core == core ? null : $"This recording was made with a different emulator version ({header.Core}), so it would not play back the same.";
    }

    /// <summary>Task V134-1: whether a drifting replay may come from the time of day. Game Boy never; Game Boy Color only for an MBC3+timer
    /// cartridge; Game Boy Advance only for the cartridges with a clock chip (Ruby, Sapphire, Emerald, Boktai); DS and 3DS always
    /// (the console has a clock; their <paramref name="rom"/> is empty because they load from disk).</summary>
    public static bool ReadsClock(GameSystem system, ReadOnlySpan<byte> rom) => system switch
    {
        GameSystem.GameBoyColor => rom.Length > 0x147 && rom[0x147] is 0x0F or 0x10,
        GameSystem.GameBoyAdvance => rom.Length > 0xAF && Encoding.ASCII.GetString(rom.Slice(0xAC, 3)) is "AXV" or "AXP" or "BPE" or "U3I" or "U32" or "U33",
        GameSystem.NintendoDS or GameSystem.Nintendo3DS => true,
        _ => false,
    };
}

/// <summary>Task V133-4: the Game page keeps one recording per game, next to the game file, and starts the Player to record or replay it.</summary>
public static class InputReplayFile
{
    public static string PathFor(string romPath) => Path.ChangeExtension(romPath, InputRecording.Extension);

    public static IReadOnlyList<string> RecordArgs(string romPath) => ["--record-input", PathFor(romPath)];

    public static IReadOnlyList<string> ReplayArgs(string romPath) => ["--replay-input", PathFor(romPath)];

    /// <summary>What the App can tell before starting the Player: (null, length) when the recording may play, else a plain sentence.
    /// The Player still checks the game copy and emulator version.</summary>
    public static (string? Refusal, TimeSpan Length) CheckBeforeReplay(string romPath)
    {
        InputRecording? recording;
        try
        {
            (recording, var error) = InputRecording.Read(File.ReadAllBytes(PathFor(romPath)));
            if (recording is null)
            {
                return (error, TimeSpan.Zero);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return ("There is no recording for this game yet.", TimeSpan.Zero);
        }

        var length = TimeSpan.FromSeconds(recording.FrameCount / (recording.Header.Fps > 0 ? recording.Header.Fps : 60));
        var save = InputRecording.SaveSha256(LibrarySavePaths.BatterySavePath(romPath));
        return string.Equals(recording.Header.SaveSha256 ?? "", save ?? "", StringComparison.OrdinalIgnoreCase)
            ? (null, length)
            : ("Your save has changed since this was recorded, so it would not play back the same. Record again to replay.", length);
    }
}

/// <summary>Task V133-4: plays a recording back one frame at a time and compares the picture at each checkpoint. The first mismatch is the
/// desync frame; the replay keeps going so the player sees where it went wrong.</summary>
public sealed class InputReplayer(InputRecording recording)
{
    private int run;
    private int inRun;
    private int nextCheckpoint;

    public InputRecording Recording => recording;

    /// <summary>Frames handed out so far.</summary>
    public long Played { get; private set; }

    /// <summary>True once every frame was handed out or the replay was stopped.</summary>
    public bool Finished { get; private set; }

    /// <summary>Why the replay stopped early, or null.</summary>
    public string? StopReason { get; private set; }

    public int CheckpointsChecked { get; private set; }

    public int CheckpointsMatched { get; private set; }

    /// <summary>The first frame whose picture differed from the recording, or null while every checkpoint matched.</summary>
    public long? DesyncFrame { get; private set; }

    /// <summary>Whether the last recorded frame's picture matched; null until it is reached (or when the recording has no end checkpoint).</summary>
    public bool? EndMatched { get; private set; }

    /// <summary>The next frame's input; false when the recording is used up or stopped (the player's own input takes over).</summary>
    public bool TryNext(out InputFrame input)
    {
        while (!Finished && run < recording.Runs.Count && inRun >= recording.Runs[run].Frames)
        {
            run++;
            inRun = 0;
        }

        if (Finished || run >= recording.Runs.Count)
        {
            Finished = true;
            input = default;
            return false;
        }

        input = recording.Runs[run].Input;
        inRun++;
        Played++;
        return true;
    }

    /// <summary>True when the frame just handed out has a checkpoint, so the caller hashes the picture only then.</summary>
    public bool CheckDue => Played > 0 && NextCheckpointFrame(Played) == Played;

    /// <summary>True when the next frame to hand out has a checkpoint, so frame skip still draws it.</summary>
    public bool CheckNext => !Finished && NextCheckpointFrame(Played + 1) == Played + 1;

    private long NextCheckpointFrame(long from)
    {
        var points = recording.Checkpoints;
        var next = nextCheckpoint;
        while (next < points.Count && points[next].Frame < from)
        {
            next++;
        }

        return next < points.Count ? points[next].Frame : -1;
    }

    /// <summary>The picture hash after the frame just handed out has run.</summary>
    public void Check(ulong hash)
    {
        var points = recording.Checkpoints;
        while (nextCheckpoint < points.Count && points[nextCheckpoint].Frame < Played)
        {
            nextCheckpoint++;
        }

        if (nextCheckpoint >= points.Count || points[nextCheckpoint].Frame != Played)
        {
            return;
        }

        var match = points[nextCheckpoint].Hash == hash;
        CheckpointsChecked++;
        CheckpointsMatched += match ? 1 : 0;
        DesyncFrame ??= match ? null : Played;
        if (nextCheckpoint == points.Count - 1 && Played == recording.FrameCount)
        {
            EndMatched = match;
        }

        nextCheckpoint++;
    }

    /// <summary>Ends the replay here (a state load or rewind made the rest meaningless); the first reason wins.</summary>
    public void Stop(string reason)
    {
        StopReason ??= reason;
        Finished = true;
    }

    /// <summary>One line for the play report.</summary>
    public string Summary() =>
        $"{Played} of {recording.FrameCount} frames, {CheckpointsMatched} of {CheckpointsChecked} checkpoints matched"
        + (DesyncFrame is { } at ? $", first desync at frame {at}" : "")
        + (EndMatched switch { true => ", end picture same", false => ", end picture different", null => "" })
        + (StopReason is { } why ? $", stopped early: {why}" : "");
}
