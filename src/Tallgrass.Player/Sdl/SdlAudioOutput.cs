using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Tallgrass.Core;

namespace Tallgrass.Player.Sdl;

/// <summary>Task V200-21: audio ring counters at one moment (underrun = silence padded in, overrun = samples dropped).</summary>
internal readonly record struct AudioCounts(long UnderrunFrames, int UnderrunEvents, long OverrunFrames)
{
    /// <summary>What happened between <paramref name="start"/> and this moment.</summary>
    public AudioCounts Minus(AudioCounts start) =>
        new(UnderrunFrames - start.UnderrunFrames, UnderrunEvents - start.UnderrunEvents, OverrunFrames - start.OverrunFrames);
}

/// <summary>
/// Plays the core's audio through an SDL3 audio stream (task 1.1). The core's audio callback (main thread,
/// inside retro_run) writes into an AudioRingBuffer; SDL's audio-stream callback (SDL's audio thread) reads
/// exactly what the device asks for from the same ring, under one lock. SDL resamples from the core's rate
/// to the device's. Playback starts once PrefillFrames are buffered, so the first device pull doesn't
/// underrun. Underrun frames (silence padded in) are the objective stand-in for audible crackle.
/// </summary>
internal sealed unsafe class SdlAudioOutput : IDisposable
{
    private readonly AudioRingBuffer ring;
    private readonly Lock sync = new();
    private readonly System.Diagnostics.Stopwatch clock;
    private readonly List<double> underrunTimes = [];
    private GCHandle self;
    private nint stream;
    private short[] pullBuffer = new short[4096];
    private bool started;

    public SdlAudioOutput(int sampleRate, double fps, System.Diagnostics.Stopwatch clock)
    {
        this.clock = clock;
        // Task D1-9: audio starts here, not in SDL_Init, so a machine with no usable audio driver fails only this
        // constructor (PlaySession then plays silent) instead of the whole session.
        if (!Sdl3.SDL_InitSubSystem(Sdl3.InitAudio))
        {
            throw new InvalidOperationException("SDL audio init failed: " + Sdl3.GetError());
        }

        SampleRate = sampleRate;
        var framesPerVideoFrame = (int)Math.Ceiling(sampleRate / fps);
        PrefillFrames = framesPerVideoFrame * 3;      // ~50 ms at 60 fps
        ring = new AudioRingBuffer(sampleRate / 4);   // 250 ms ceiling before overrun
        self = GCHandle.Alloc(this);

        var spec = new Sdl3.AudioSpec { Format = Sdl3.AudioS16, Channels = 2, Freq = sampleRate };
        stream = Sdl3.SDL_OpenAudioDeviceStream(Sdl3.AudioDeviceDefaultPlayback, in spec, &OnAudioPull, GCHandle.ToIntPtr(self));
        if (stream == 0)
        {
            self.Free();
            throw new InvalidOperationException("SDL_OpenAudioDeviceStream failed: " + Sdl3.GetError());
        }
    }

    public int SampleRate { get; }

    public int PrefillFrames { get; }

    public long FramesWritten { get; private set; }

    public long OverrunFrames { get { lock (sync) { return ring.OverrunFrames; } } }

    public long UnderrunFrames { get { lock (sync) { return ring.UnderrunFrames; } } }

    public int UnderrunEvents { get; private set; }

    public int MaxBufferedFrames { get; private set; }

    public int DevicePulls { get; private set; }

    public double? StartedAtSeconds { get; private set; }

    /// <summary>Task V200-21: the ring's underrun and overrun counters, read together under the lock.</summary>
    public AudioCounts Counts()
    {
        lock (sync)
        {
            return new AudioCounts(ring.UnderrunFrames, UnderrunEvents, ring.OverrunFrames);
        }
    }

    /// <summary>Seconds (since the session clock started) of the first 20 underrun events.</summary>
    public IReadOnlyList<double> FirstUnderrunTimes { get { lock (sync) { return [.. underrunTimes]; } } }

    /// <summary>
    /// Task V1-13: while muted (fast-forward or the pause menu) the core's samples are dropped, the device is
    /// paused and the ring emptied, so nothing underruns and no stale audio plays; unmuting goes through the
    /// normal prefill again, exactly like the start of a session.
    /// </summary>
    public void SetMuted(bool value)
    {
        if (muted == value || stream == 0)
        {
            return;
        }

        if (value)
        {
            Sdl3.SDL_PauseAudioStreamDevice(stream);
            Sdl3.SDL_ClearAudioStream(stream);
            lock (sync)
            {
                var stale = new short[ring.AvailableFrames * 2];
                ring.Read(stale);
                started = false;
            }
        }

        muted = value;
    }

    private bool muted;

    /// <summary>Task V130-4: the volume multiplier (0 = silent, 1 = the core's own level), applied by SDL to everything the stream plays.</summary>
    public void SetGain(float gain)
    {
        if (stream != 0 && Math.Abs(gain - currentGain) > 0.0001f)
        {
            currentGain = gain;
            Sdl3.SDL_SetAudioStreamGain(stream, gain);
        }
    }

    private float currentGain = 1f;

    /// <summary>LibretroCore.AudioSink target: called on the main thread during retro_run.</summary>
    public void Write(ReadOnlySpan<short> interleavedStereo)
    {
        if (muted)
        {
            return;
        }

        bool startNow;
        lock (sync)
        {
            ring.Write(interleavedStereo);
            FramesWritten += interleavedStereo.Length / 2;
            MaxBufferedFrames = Math.Max(MaxBufferedFrames, ring.AvailableFrames);
            startNow = !started && ring.AvailableFrames >= PrefillFrames;
            started |= startNow;
        }

        if (startNow)
        {
            StartedAtSeconds = clock.Elapsed.TotalSeconds;
            Sdl3.SDL_ResumeAudioStreamDevice(stream);
        }
    }

    /// <summary>
    /// Call once per emulated frame (main thread). Dynamic rate control: a core's declared sample rate can
    /// disagree with what it really produces per frame at the fps we pace to (mGBA runs SGB-enhanced Red in
    /// SGB mode at 61.17 fps and emits ~2.5% more samples per second than its declared 131072 Hz). So the
    /// stream's frequency ratio = measured production rate / declared rate, nudged by at most +-0.5% toward
    /// a buffer fill of PrefillFrames to absorb clock drift between the wall clock and the audio device.
    /// </summary>
    public void OnVideoFrame(double fps)
    {
        if (muted)
        {
            return; // muted frames write no samples, so they must not count toward the measured production rate
        }

        videoFrames++;
        if (videoFrames < 30 || stream == 0)
        {
            return;
        }

        int buffered;
        lock (sync)
        {
            buffered = ring.AvailableFrames;
        }

        var produced = FramesWritten / (double)videoFrames * fps;
        var fillError = (buffered - PrefillFrames) / (double)PrefillFrames;
        var ratio = produced / SampleRate * (1 + Math.Clamp(fillError * 0.005, -0.005, 0.005));
        if (Math.Abs(ratio - currentRatio) > 0.0001)
        {
            currentRatio = ratio;
            Sdl3.SDL_SetAudioStreamFrequencyRatio(stream, (float)ratio);
        }

        MinRatio = Math.Min(MinRatio, ratio);
        MaxRatio = Math.Max(MaxRatio, ratio);
    }

    private long videoFrames;
    private double currentRatio = 1;

    public double MinRatio { get; private set; } = double.MaxValue;

    public double MaxRatio { get; private set; } = double.MinValue;

    public double CurrentRatio => currentRatio;

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void OnAudioPull(nint userdata, nint audioStream, int additionalAmount, int totalAmount)
    {
        if (additionalAmount <= 0)
        {
            return;
        }

        try
        {
            var output = (SdlAudioOutput)GCHandle.FromIntPtr(userdata).Target!;
            output.Pull(audioStream, additionalAmount);
        }
        catch (Exception ex)
        {
            // OPS-9: an exception escaping an UnmanagedCallersOnly frame kills the process with no crash file.
            CrashReporter.Caught("sdl audio pull", ex);
        }
    }

    private void Pull(nint audioStream, int bytes)
    {
        var samples = bytes / sizeof(short) & ~1; // whole L,R frames
        if (pullBuffer.Length < samples)
        {
            pullBuffer = new short[samples];
        }

        var dest = pullBuffer.AsSpan(0, samples);
        lock (sync)
        {
            DevicePulls++;
            var read = ring.Read(dest);
            if (read < samples / 2)
            {
                UnderrunEvents++;
                if (underrunTimes.Count < 20)
                {
                    underrunTimes.Add(clock.Elapsed.TotalSeconds);
                }
            }
        }

        fixed (short* p = dest)
        {
            Sdl3.SDL_PutAudioStreamData(audioStream, p, samples * sizeof(short));
        }
    }

    public void Dispose()
    {
        if (stream != 0)
        {
            Sdl3.SDL_DestroyAudioStream(stream); // stops the callback before returning
            stream = 0;
        }

        if (self.IsAllocated)
        {
            self.Free();
        }
    }
}
