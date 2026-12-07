using System.Runtime.InteropServices;
using Avalonia.Platform;

namespace Tallgrass.App;

/// <summary>Task V115-S3: the moments the app can answer with a sound or a controller pulse (the Xbox/PS5 event list, 01-premium-platforms.md).</summary>
internal enum UiCue
{
    /// <summary>Focus moved to another control.</summary>
    Move,

    /// <summary>A control was pressed (A, Enter, Space).</summary>
    Accept,

    /// <summary>Back (B, Esc).</summary>
    Back,

    /// <summary>A move found nothing further in that direction.</summary>
    End,

    /// <summary>A shoulder button switched hub.</summary>
    Hub,
}

/// <summary>Where the window sends its menu sounds. The real sink plays Kenney's CC0 clicks through SDL; a test passes a recorder.</summary>
internal interface IUiSoundSink
{
    void Play(UiCue cue);
}

/// <summary>Reads the bundled 16-bit PCM WAV files into mono samples (the SDL stream is opened once as mono 44.1 kHz).</summary>
internal static class UiWav
{
    public const int Rate = 44100;

    /// <summary>The samples of <paramref name="wav"/> mixed down to mono, or null when it is not 16-bit PCM at 44.1 kHz.</summary>
    public static short[]? ParseMono(ReadOnlySpan<byte> wav)
    {
        if (wav.Length < 12 || !wav[..4].SequenceEqual("RIFF"u8) || !wav.Slice(8, 4).SequenceEqual("WAVE"u8))
        {
            return null;
        }

        var channels = 0;
        var ok = false;
        var at = 12;
        while (at + 8 <= wav.Length)
        {
            var size = BitConverter.ToInt32(wav.Slice(at + 4, 4));
            var body = at + 8;
            if (wav.Slice(at, 4).SequenceEqual("fmt "u8) && size >= 16 && body + 16 <= wav.Length)
            {
                var format = BitConverter.ToInt16(wav.Slice(body, 2));
                channels = BitConverter.ToInt16(wav.Slice(body + 2, 2));
                var rate = BitConverter.ToInt32(wav.Slice(body + 4, 4));
                var bits = BitConverter.ToInt16(wav.Slice(body + 14, 2));
                ok = format == 1 && bits == 16 && rate == Rate && channels is 1 or 2;
            }
            else if (wav.Slice(at, 4).SequenceEqual("data"u8) && ok)
            {
                var length = Math.Min(size, wav.Length - body) / (2 * channels);
                var mono = new short[length];
                for (var i = 0; i < length; i++)
                {
                    var sum = 0;
                    for (var c = 0; c < channels; c++)
                    {
                        sum += BitConverter.ToInt16(wav.Slice(body + ((i * channels) + c) * 2, 2));
                    }

                    mono[i] = (short)(sum / channels);
                }

                return mono;
            }

            at = body + size + (size & 1);
        }

        return null;
    }
}

/// <summary>Plays the five menu cues through SDL3 audio (SDL3.dll sits next to the app in the release). Opened on the first sound; if SDL or an
/// audio device is missing it stays silent. A new cue cuts off the one still playing, so fast moves do not pile up.</summary>
internal sealed partial class SdlUiSounds : IUiSoundSink, IDisposable
{
    private const string Lib = "SDL3";
    private const uint InitAudio = 0x10;
    private const uint FormatS16 = 0x8010;
    private const uint DefaultPlayback = 0xFFFFFFFFu;
    private const float Gain = 0.7f;
    private readonly Dictionary<UiCue, (nint Ptr, int Bytes)> _clips = new();
    private nint _stream;
    private bool _failed;

    public void Play(UiCue cue)
    {
        if (!Start() || !_clips.TryGetValue(cue, out var clip) || clip.Bytes == 0)
        {
            return;
        }

        try
        {
            SDL_ClearAudioStream(_stream);
            SDL_PutAudioStreamData(_stream, clip.Ptr, clip.Bytes);
            SDL_ResumeAudioStreamDevice(_stream);
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
            _failed = true;
        }
    }

    private bool Start()
    {
        if (_failed)
        {
            return false;
        }

        if (_stream != 0)
        {
            return true;
        }

        try
        {
            if (!SDL_InitSubSystem(InitAudio))
            {
                _failed = true;
                return false;
            }

            var spec = new AudioSpec { Format = FormatS16, Channels = 1, Freq = UiWav.Rate };
            _stream = SDL_OpenAudioDeviceStream(DefaultPlayback, in spec, 0, 0);
            if (_stream == 0)
            {
                _failed = true;
                return false;
            }

            SDL_SetAudioStreamGain(_stream, Gain);
            foreach (var cue in Enum.GetValues<UiCue>())
            {
                _clips[cue] = Load(cue);
            }
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
            _failed = true;
            _stream = 0;
        }

        return _stream != 0;
    }

    private static (nint, int) Load(UiCue cue)
    {
        try
        {
            using var file = AssetLoader.Open(new Uri($"avares://Tallgrass.App/Assets/Sounds/{cue.ToString().ToLowerInvariant()}.wav"));
            using var copy = new MemoryStream();
            file.CopyTo(copy);
            if (UiWav.ParseMono(copy.ToArray()) is not { Length: > 0 } samples)
            {
                return (0, 0);
            }

            var bytes = samples.Length * sizeof(short);
            var ptr = Marshal.AllocHGlobal(bytes);
            Marshal.Copy(samples, 0, ptr, samples.Length);
            return (ptr, bytes);
        }
        catch (Exception ex) when (ex is IOException or FileNotFoundException or UriFormatException)
        {
            return (0, 0);
        }
    }

    public void Dispose()
    {
        foreach (var (ptr, _) in _clips.Values.Where(c => c.Ptr != 0))
        {
            Marshal.FreeHGlobal(ptr);
        }

        _clips.Clear();
        _stream = 0;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct AudioSpec
    {
        public uint Format;
        public int Channels;
        public int Freq;
    }

    [LibraryImport(Lib)]
    [return: MarshalAs(UnmanagedType.U1)]
    private static partial bool SDL_InitSubSystem(uint flags);

    [LibraryImport(Lib)]
    private static partial nint SDL_OpenAudioDeviceStream(uint devid, in AudioSpec spec, nint callback, nint userdata);

    [LibraryImport(Lib)]
    [return: MarshalAs(UnmanagedType.U1)]
    private static partial bool SDL_PutAudioStreamData(nint stream, nint buf, int len);

    [LibraryImport(Lib)]
    [return: MarshalAs(UnmanagedType.U1)]
    private static partial bool SDL_ResumeAudioStreamDevice(nint stream);

    [LibraryImport(Lib)]
    [return: MarshalAs(UnmanagedType.U1)]
    private static partial bool SDL_ClearAudioStream(nint stream);

    [LibraryImport(Lib)]
    [return: MarshalAs(UnmanagedType.U1)]
    private static partial bool SDL_SetAudioStreamGain(nint stream, float gain);
}
