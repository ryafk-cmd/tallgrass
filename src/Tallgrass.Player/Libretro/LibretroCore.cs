using System.Runtime.InteropServices;
using Tallgrass.Core;

namespace Tallgrass.Player.Libretro;

[StructLayout(LayoutKind.Sequential)]
public struct RetroGameInfo
{
    public IntPtr Path;
    public IntPtr Data;
    public nuint Size;
    public IntPtr Meta;
}

[StructLayout(LayoutKind.Sequential)]
public struct RetroSystemInfo
{
    public IntPtr LibraryName;
    public IntPtr LibraryVersion;
    public IntPtr ValidExtensions;
    [MarshalAs(UnmanagedType.I1)] public bool NeedFullpath;
    [MarshalAs(UnmanagedType.I1)] public bool BlockExtract;
}

[StructLayout(LayoutKind.Sequential)]
public struct RetroGameGeometry
{
    public uint BaseWidth, BaseHeight, MaxWidth, MaxHeight;
    public float AspectRatio;
}

[StructLayout(LayoutKind.Sequential)]
public struct RetroSystemTiming
{
    public double Fps, SampleRate;
}

[StructLayout(LayoutKind.Sequential)]
public struct RetroSystemAvInfo
{
    public RetroGameGeometry Geometry;
    public RetroSystemTiming Timing;
}

/// <summary>
/// Minimal libretro frontend: loads a core by path (no build-time DllImport, since the path is only known
/// at runtime) and drives it with the smallest set of environment responses mGBA needs to run headlessly.
/// Covers what Spikes A and B (0.4, 0.5) need — no HW render, no save states beyond battery SRAM.
/// </summary>
public sealed class LibretroCore : IDisposable, ICoreState, ISaveRamCore, IRtcCore
{
    private const uint EnvGetCanDupe = 3;
    private const uint EnvGetSystemDirectory = 9;
    private const uint EnvSetPixelFormat = 10;
    private const uint EnvSetHwRender = 14;
    private const uint EnvGetVariable = 15;
    private const uint EnvGetVariableUpdate = 17;
    private const uint EnvSetSupportNoGame = 18;
    private const uint EnvGetLogInterface = 27;
    internal const uint EnvGetRumbleInterface = 23;
    private const uint EnvGetAudioVideoEnable = 47 | EnvExperimental;
    private const uint EnvGetSaveDirectory = 31;
    private const uint EnvExperimental = 0x10000;
    private const uint EnvSetHwSharedContext = 44 | EnvExperimental;
    private const uint EnvSetMemoryMaps = 36 | EnvExperimental;
    private const uint EnvSetSubsystemInfo = 34;
    private const uint EnvSetNetpacketInterface = 78;
    internal const uint EnvGetUsername = 38;
    internal const uint EnvGetCoreOptionsVersion = 52;
    internal const uint EnvSetCoreOptionsV2 = 67;
    internal const uint EnvSetCoreOptionsV2Intl = 68;

    /// <summary>V200-27 B3: the firmware user name every melonDS DS run gets (decision 6): never the Windows login name.</summary>
    public const string FirmwareUsername = "Tallgrass";
    private static readonly nint FirmwareUsernamePtr = Marshal.StringToCoTaskMemUTF8(FirmwareUsername); // process lifetime
    private const uint RetroMemorySystemRam = 2;
    private static readonly IntPtr HwFrameBufferValid = -1;
    private const uint RetroDeviceJoypad = 1;
    private const uint RetroDevicePointer = 6; // melonDS's touch screen (task 2.5), with melonds_touch_mode=Touch
    private const uint RetroDeviceAnalog = 5;  // Azahar's circle pad (index 0) and C-stick (index 1), task V13-3
    private const uint RetroDeviceIdPointerX = 0;
    private const uint RetroDeviceIdPointerY = 1;
    private const uint RetroDeviceIdPointerPressed = 2;
    private const uint RetroMemorySaveRam = 0;
    private const uint RetroMemoryRtc = 1; // GBC MBC3+RTC registers (task 1.4-RTC); GBA has no equivalent

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate uint RetroApiVersionFn();
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void RetroInitFn();
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void RetroDeinitFn();
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void RetroGetSystemInfoFn(out RetroSystemInfo info);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void RetroGetSystemAvInfoFn(out RetroSystemAvInfo info);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void RetroSetEnvironmentFn(EnvironmentCallback cb);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void RetroSetVideoRefreshFn(VideoRefreshCallback cb);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void RetroSetAudioSampleFn(AudioSampleCallback cb);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void RetroSetAudioSampleBatchFn(AudioSampleBatchCallback cb);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void RetroSetInputPollFn(InputPollCallback cb);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void RetroSetInputStateFn(InputStateCallback cb);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void RetroRunFn();
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void RetroResetFn();
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void RetroCheatResetFn();
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void RetroCheatSetFn(uint index, [MarshalAs(UnmanagedType.I1)] bool enabled, [MarshalAs(UnmanagedType.LPStr)] string code);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    [return: MarshalAs(UnmanagedType.I1)]
    private delegate bool RetroLoadGameFn(in RetroGameInfo game);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    [return: MarshalAs(UnmanagedType.I1)]
    private delegate bool RetroLoadGameSpecialFn(uint type, [In] RetroGameInfo[] games, nuint count);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void RetroUnloadGameFn();

    // Task V16-2: retro_netpacket_callback (env 78), the frontend's side of a core's link cable (gpSP's GBA link).
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void NetSendFn(int flags, IntPtr buf, nuint len, ushort clientId);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void NetPollReceiveFn();
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void NetStartFn(ushort clientId, IntPtr send, IntPtr pollReceive);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void NetReceiveFn(IntPtr buf, nuint len, ushort clientId);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void NetStopFn();
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    [return: MarshalAs(UnmanagedType.I1)]
    private delegate bool NetConnectedFn(ushort clientId);

    // Task V200-23b: retro_set_rumble_state_t (env 23's retro_rumble_interface): port, effect (0 strong, 1 weak), strength 0-65535.
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    [return: MarshalAs(UnmanagedType.U1)]
    private delegate bool SetRumbleStateFn(uint port, int effect, ushort strength);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate IntPtr RetroGetMemoryDataFn(uint id);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate nuint RetroGetMemorySizeFn(uint id);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate nuint RetroSerializeSizeFn();
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    [return: MarshalAs(UnmanagedType.I1)]
    private delegate bool RetroSerializeFn(IntPtr data, nuint size);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    [return: MarshalAs(UnmanagedType.I1)]
    private delegate bool RetroUnserializeFn(IntPtr data, nuint size);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    [return: MarshalAs(UnmanagedType.I1)]
    private delegate bool EnvironmentCallback(uint cmd, IntPtr data);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void VideoRefreshCallback(IntPtr data, uint width, uint height, nuint pitch);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void AudioSampleCallback(short left, short right);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate nuint AudioSampleBatchCallback(IntPtr data, nuint frames);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void InputPollCallback();
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate short InputStateCallback(uint port, uint device, uint index, uint id);

    // retro_log_printf_t is variadic. On Windows x64 variadic args use the normal convention, so the first two
    // varargs arrive in r8/r9 and can be read as pointer-sized values; only %s is dereferenced (see FormatLog).
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void LogPrintfCallback(int level, IntPtr fmt, IntPtr arg0, IntPtr arg1);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate nuint GetFramebufferCallback();
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate IntPtr GetProcAddressCallback([MarshalAs(UnmanagedType.LPUTF8Str)] string sym);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void ContextResetFn();

    private nint handle;
    private RetroInitFn retroInit = null!;
    private RetroDeinitFn retroDeinit = null!;
    private RetroGetSystemInfoFn retroGetSystemInfo = null!;
    private RetroGetSystemAvInfoFn retroGetSystemAvInfo = null!;
    private RetroRunFn retroRun = null!;
    private RetroResetFn retroReset = null!;
    private RetroLoadGameFn retroLoadGame = null!;
    private RetroUnloadGameFn retroUnloadGame = null!;
    private RetroGetMemoryDataFn retroGetMemoryData = null!;
    private RetroGetMemorySizeFn retroGetMemorySize = null!;
    private RetroSerializeSizeFn retroSerializeSize = null!;
    private RetroSerializeFn retroSerialize = null!;
    private RetroUnserializeFn retroUnserialize = null!;

    // Rooted so the GC never collects them while the native core holds function pointers to them.
    private readonly EnvironmentCallback environmentCallback;
    private readonly VideoRefreshCallback videoRefreshCallback;
    private readonly AudioSampleCallback audioSampleCallback;
    private readonly AudioSampleBatchCallback audioSampleBatchCallback;
    private readonly InputPollCallback inputPollCallback;
    private readonly InputStateCallback inputStateCallback;
    private readonly LogPrintfCallback logCallback;
    private readonly GetFramebufferCallback getFramebufferCallback;
    private readonly GetProcAddressCallback getProcAddressCallback;
    private readonly NetSendFn netSendCallback;
    private readonly NetPollReceiveFn netPollCallback;
    private readonly SetRumbleStateFn rumbleCallback;
    private IntPtr netStart, netReceive, netStop, netConnected;
    private WglContext? gl;
    private nint contextReset;
    private nint scratchDirPtr;

    /// <summary>
    /// Let a core that asks for SET_HW_RENDER (OpenGL / OpenGL core) get a headless WGL context. Off by default,
    /// so software-rendered cores (mGBA) never touch the GPU. Frames are read back into LastFrameBytes as XRGB8888.
    /// </summary>
    public bool AllowOpenGl { get; set; }

    /// <summary>Answer GET_CAN_DUPE with yes (a null frame then means "same as last"; OnVideoRefresh already ignores it). Off by default so
    /// every retro_run gives full pixels; gambatte (the Game Boy Printer session, V18-2) refuses to load unless it is on.</summary>
    public bool CanDupeFrames { get; set; }

    /// <summary>Task V125-7 (frame skip): false tells the core (GET_AUDIO_VIDEO_ENABLE) not to draw the frames of the next retro_run, and
    /// the player does not read a hardware frame back for them. The last picture stays; audio is untouched.</summary>
    public bool VideoEnabled { get; set; } = true;

    /// <summary>Task V125-7: frames run with <see cref="VideoEnabled"/> off.</summary>
    public long VideoSkippedFrames { get; private set; }

    private readonly HashSet<uint> seenEnvCalls = [];

    /// <summary>
    /// Diagnostic trail: first use of each environment call (handled or declined), decoded HW-render requests,
    /// and the core's own log lines. Lets a spike see exactly what an unfamiliar core asks the frontend for.
    /// </summary>
    public List<string> Diagnostics { get; } = [];

    /// <summary>Core option values (RETRO_ENVIRONMENT_GET_VARIABLE). Set before Load(); unset keys use the core default.</summary>
    public Dictionary<string, string> Variables { get; } = [];

    /// <summary>V200-27 B3: true for melonDS DS (RomFile.ApplyCoreOptions sets it). The core is told options version 2, its
    /// SET_CORE_OPTIONS_V2 defaults answer GET_VARIABLE for keys not in <see cref="Variables"/>, and GET_USERNAME answers
    /// "Tallgrass". Every other core sees today's environment (version 0, no user name).</summary>
    public bool MelonDsDs { get; set; }

    /// <summary>V200-27 B3: the defaults the core registered with SET_CORE_OPTIONS_V2 (or _V2_INTL), key to default value.</summary>
    public IReadOnlyDictionary<string, string> OptionDefaults => optionDefaults;

    private readonly Dictionary<string, string> optionDefaults = [];

    // Native copies of Variables values; cores may keep the pointer, so they live until Dispose().
    private readonly Dictionary<string, nint> variablePtrs = [];
    private readonly List<nint> retiredVariablePtrs = [];
    private bool variablesUpdated;

    private byte[] lastFrame = [];
    private int pixelFormat = -1;
    private readonly LibretroInputState inputState = new();
    private readonly LibretroInputState port1State = new(); // task V16-2: Game Boy 2 in SameBoy's two-Game-Boy link

    public long FrameCount { get; private set; }

    public long AudioFrameCount { get; private set; }

    public uint LastFrameWidth { get; private set; }

    public uint LastFrameHeight { get; private set; }

    public nuint LastFramePitch { get; private set; }

    public LibretroCore()
    {
        // OPS-9: a managed exception thrown inside a native-to-managed callback must never unwind through the core's frames
        // (it ends the process with a Windows error box and no crash file). Each callback reports it and returns a neutral value.
        environmentCallback = (cmd, data) =>
        {
            try
            {
                return OnEnvironment(cmd, data);
            }
            catch (Exception ex)
            {
                CrashReporter.Caught("libretro environment", ex);
                return false;
            }
        };
        videoRefreshCallback = (data, width, height, pitch) =>
        {
            try
            {
                OnVideoRefresh(data, width, height, pitch);
            }
            catch (Exception ex)
            {
                CrashReporter.Caught("libretro video refresh", ex);
            }
        };
        audioSampleCallback = (left, right) =>
        {
            try
            {
                OnAudioSample(left, right);
            }
            catch (Exception ex)
            {
                CrashReporter.Caught("libretro audio sample", ex);
            }
        };
        audioSampleBatchCallback = (data, frames) =>
        {
            try
            {
                return OnAudioSampleBatch(data, frames);
            }
            catch (Exception ex)
            {
                CrashReporter.Caught("libretro audio batch", ex);
                return frames;
            }
        };
        inputPollCallback = () => { };
        inputStateCallback = (port, device, index, id) =>
        {
            try
            {
                return OnInputState(port, device, index, id);
            }
            catch (Exception ex)
            {
                CrashReporter.Caught("libretro input state", ex);
                return 0;
            }
        };
        logCallback = (level, fmt, a0, a1) => Diagnostics.Add($"log[{level}] {FormatLog(fmt, a0, a1).TrimEnd()}");
        getFramebufferCallback = () => gl?.Framebuffer ?? 0;
        getProcAddressCallback = sym => gl?.GetProcAddress(sym) ?? 0;
        netSendCallback = (flags, buf, len, to) =>
        {
            var bytes = new byte[checked((int)len)];
            if (len > 0 && buf != IntPtr.Zero)
            {
                Marshal.Copy(buf, bytes, 0, bytes.Length);
            }

            NetSend?.Invoke(flags, bytes, to);
        };
        netPollCallback = () => NetPoll?.Invoke();
        rumbleCallback = (port, effect, strength) =>
        {
            try
            {
                return Rumble?.Set(port, effect, strength) ?? false;
            }
            catch (Exception ex)
            {
                CrashReporter.Caught("libretro rumble", ex);
                return false;
            }
        };
    }

    /// <summary>Task V200-23b: where the game's rumble goes. Null (link sessions, golden boot) declines env 23 as before; set it
    /// before Load, since a core asks once and a declined core never asks again.</summary>
    public GameRumble? Rumble { get; set; }

    /// <summary>Task V16-2: the core offered a netpacket interface (env 78), i.e. it can talk over a link cable.</summary>
    public bool HasNetpacket => netStart != IntPtr.Zero && netReceive != IntPtr.Zero;

    /// <summary>Task V16-2: the core sends a link packet: (flags, bytes, destination client id; 0xFFFF = everyone).</summary>
    public Action<int, byte[], ushort>? NetSend { get; set; }

    /// <summary>Task V16-2: the core asks for any packets waiting for it, in the middle of a frame.</summary>
    public Action? NetPoll { get; set; }

    /// <summary>Task V16-2: starts the core's link session as <paramref name="clientId"/> (0 = host).</summary>
    public void NetStartSession(ushort clientId) =>
        Marshal.GetDelegateForFunctionPointer<NetStartFn>(netStart)(clientId, Marshal.GetFunctionPointerForDelegate(netSendCallback), Marshal.GetFunctionPointerForDelegate(netPollCallback));

    /// <summary>Task V16-2: tells a host core that <paramref name="clientId"/> joined; false if the core refuses it.</summary>
    public bool NetClientConnected(ushort clientId) =>
        netConnected == IntPtr.Zero || Marshal.GetDelegateForFunctionPointer<NetConnectedFn>(netConnected)(clientId);

    /// <summary>Task V16-2: hands the core one packet from <paramref name="fromClient"/>.</summary>
    public void NetDeliver(byte[] data, ushort fromClient)
    {
        var p = Marshal.AllocHGlobal(Math.Max(1, data.Length));
        try
        {
            Marshal.Copy(data, 0, p, data.Length);
            Marshal.GetDelegateForFunctionPointer<NetReceiveFn>(netReceive)(p, (nuint)data.Length, fromClient);
        }
        finally
        {
            Marshal.FreeHGlobal(p);
        }
    }

    /// <summary>Task V16-2: ends the core's link session (the cable is pulled).</summary>
    public void NetStopSession()
    {
        if (netStop != IntPtr.Zero)
        {
            Marshal.GetDelegateForFunctionPointer<NetStopFn>(netStop)();
        }
    }

    /// <summary>Receives the core's audio as interleaved stereo int16 (L,R,...) during Run(). Null (the
    /// default) keeps the old behaviour: samples are only counted. The span is only valid during the call.</summary>
    public delegate void AudioBatchSink(ReadOnlySpan<short> interleavedStereo);

    /// <summary>Where the player (--play, task 1.1) sends audio, e.g. into an AudioRingBuffer.</summary>
    public AudioBatchSink? AudioSink { get; set; }

    private void OnAudioSample(short left, short right)
    {
        AudioFrameCount++;
        if (AudioSink is { } sink)
        {
            Span<short> pair = [left, right];
            sink(pair);
        }
    }

    private unsafe nuint OnAudioSampleBatch(IntPtr data, nuint frames)
    {
        AudioFrameCount += (long)frames;
        if (AudioSink is { } sink && data != IntPtr.Zero)
        {
            sink(new ReadOnlySpan<short>((void*)data, checked((int)frames * 2)));
        }

        return frames;
    }

    /// <summary>Holds or releases a joypad button on port 0. Takes effect from the next Run(). State
    /// tracking itself lives in Tallgrass.Core.LibretroInputState (task R2), so it's unit-testable without
    /// a native core.</summary>
    public void SetButton(JoypadButton button, bool pressed) => inputState.SetButton(button, pressed);

    public void ReleaseAllButtons() => inputState.ReleaseAllButtons();

    /// <summary>Task V133-3: port 0's input as the core will read it on the next Run() (for the input recorder).</summary>
    public InputFrame InputSnapshot() => inputState.Snapshot();

    /// <summary>Task V133-4: the next Run() reads exactly this recorded frame (replay).</summary>
    public void LoadInput(InputFrame frame) => inputState.Load(frame);

    /// <summary>Task V133-4: the first 8 bytes of the last picture's SHA-256 (0 when nothing was drawn), for replay checkpoints.</summary>
    public ulong LastFrameHash64()
    {
        if (lastFrame.Length == 0)
        {
            return 0;
        }

        Span<byte> hash = stackalloc byte[32];
        System.Security.Cryptography.SHA256.HashData(lastFrame, hash);
        return System.Buffers.Binary.BinaryPrimitives.ReadUInt64LittleEndian(hash);
    }

    /// <summary>Task V16-2: a joypad button on port 0 or port 1 (SameBoy's link: Game Boy 1 and Game Boy 2).</summary>
    public void SetButton(int port, JoypadButton button, bool pressed) => (port == 1 ? port1State : inputState).SetButton(button, pressed);

    /// <summary>Task V16-2: releases every button on port 0 or port 1.</summary>
    public void ReleaseAllButtons(int port) => (port == 1 ? port1State : inputState).ReleaseAllButtons();

    /// <summary>Sets the touch/stylus position and press state a core asking for RETRO_DEVICE_POINTER
    /// (melonDS with melonds_touch_mode=Touch, task 2.5) will read on the next Run(). x/y are libretro's own
    /// -0x7fff..0x7fff full-screen range — Tallgrass.Core.StylusMapping's PointerX/PointerY are already in
    /// this range, so its output can be passed straight through.</summary>
    public void SetPointer(short x, short y, bool pressed) => inputState.SetPointer(x, y, pressed);

    /// <summary>Task V13-6: changes a core option while the game runs. The core learns of it through
    /// RETRO_ENVIRONMENT_GET_VARIABLE_UPDATE on its next retro_run and reads the new value then.</summary>
    public void SetVariable(string key, string value)
    {
        if (Variables.TryGetValue(key, out var old) && old == value)
        {
            return;
        }

        Variables[key] = value;
        // The core may still hold the old value's pointer, so it is freed only at Dispose; the next read gets a new copy.
        if (variablePtrs.Remove(key, out var ptr))
        {
            retiredVariablePtrs.Add(ptr);
        }

        variablesUpdated = true;
    }

    /// <summary>No touch this frame (StylusMapping.MapWindowPointToTouch returned null: off-screen, or the
    /// touch screen isn't currently shown). Distinct from SetPointer(_, _, pressed: false): PRESSED becomes
    /// false either way, but this also resets X/Y to the coordinate origin rather than leaving a stale
    /// position behind for whichever code path reads it next.</summary>
    public void ReleasePointer() => inputState.ReleasePointer();

    /// <summary>Task V13-3: an analog stick's position for the next Run() (Tallgrass.Core.StickInput's range).</summary>
    public void SetAnalog(AnalogStick stick, short x, short y) => inputState.SetAnalog(stick, x, y);

    /// <summary>Raw pixel bytes of the most recently rendered frame (height * pitch), for screenshotting.</summary>
    public ReadOnlySpan<byte> LastFrameBytes() => lastFrame;

    /// <summary>Battery-backed save RAM, i.e. the .sav content, or empty if the core has none loaded.</summary>
    public byte[] GetSaveRam() => GetMemory(RetroMemorySaveRam);

    /// <summary>Current size in bytes of the core's battery-backed save RAM, or 0 if none.</summary>
    public int SaveRamSize() => (int)retroGetMemorySize(RetroMemorySaveRam);

    /// <summary>Copies battery-backed save RAM into <paramref name="destination"/> without allocating.</summary>
    public unsafe bool TryCopySaveRam(Span<byte> destination, out int length)
    {
        length = (int)retroGetMemorySize(RetroMemorySaveRam);
        if (length <= 0)
        {
            length = 0;
            return false;
        }

        var ptr = retroGetMemoryData(RetroMemorySaveRam);
        if (ptr == IntPtr.Zero || destination.Length < length)
        {
            return false;
        }

        new ReadOnlySpan<byte>((void*)ptr, length).CopyTo(destination);
        return true;
    }

    /// <summary>Writes battery-backed save RAM (task 1.4), e.g. to load a save from disk before the first
    /// frame runs. No-ops if the core has no save RAM, or copies only up to the core's own buffer size.</summary>
    public void SetSaveRam(byte[] data) => SetMemory(RetroMemorySaveRam, data);

    /// <summary>A GBC MBC3+RTC cartridge's real-time-clock register state (task 1.4-RTC), or empty if the
    /// core reports none — every other GB/GBC mapper, and GBA entirely (see RtcManager's doc comment for
    /// why GBA needs no equivalent).</summary>
    public byte[] GetRtcState() => GetMemory(RetroMemoryRtc);

    /// <summary>Writes RTC register state (task 1.4-RTC), e.g. to restore it from disk before the first
    /// frame runs. Same no-op rules as SetSaveRam.</summary>
    public void SetRtcState(byte[] data) => SetMemory(RetroMemoryRtc, data);

    /// <summary>Task V14-1a: the core's memory map (RETRO_ENVIRONMENT_SET_MEMORY_MAPS), as system address ranges and
    /// where each one lives in the core's own memory. Empty if the core never sent one.</summary>
    public IReadOnlyList<LibretroMemoryRegion> MemoryMapRegions => memoryMapRegions;

    private readonly List<LibretroMemoryRegion> memoryMapRegions = [];

    /// <summary>Task V14-1a: RETRO_MEMORY_SYSTEM_RAM's location and size (work RAM), or (0, 0) if the core has none.</summary>
    public (nint Host, int Size) SystemRam()
    {
        var size = (int)retroGetMemorySize(RetroMemorySystemRam);
        var ptr = size == 0 ? IntPtr.Zero : retroGetMemoryData(RetroMemorySystemRam);
        return ptr == IntPtr.Zero ? (0, 0) : (ptr, size);
    }

    /// <summary>Task V16-2: memory by libretro id, e.g. SameBoy's link SRAM ids (1 &lt;&lt; 8) and (3 &lt;&lt; 8). Empty if none.</summary>
    public byte[] GetMemory(uint id)
    {
        var size = (int)retroGetMemorySize(id);
        if (size == 0)
        {
            return [];
        }

        var ptr = retroGetMemoryData(id);
        if (ptr == IntPtr.Zero)
        {
            return [];
        }

        var buf = new byte[size];
        Marshal.Copy(ptr, buf, 0, size);
        return buf;
    }

    /// <summary>Task V16-2: writes memory by libretro id (same no-op rules as SetSaveRam).</summary>
    public void SetMemory(uint id, byte[] data)
    {
        var size = (int)retroGetMemorySize(id);
        if (size == 0 || data.Length == 0)
        {
            return;
        }

        var ptr = retroGetMemoryData(id);
        if (ptr == IntPtr.Zero)
        {
            return;
        }

        Marshal.Copy(data, 0, ptr, Math.Min(size, data.Length));
    }

    public void Load(string corePath, string scratchDir)
    {
        handle = NativeLibrary.Load(corePath);
        scratchDirPtr = Marshal.StringToHGlobalAnsi(scratchDir);

        retroInit = Get<RetroInitFn>("retro_init");
        retroDeinit = Get<RetroDeinitFn>("retro_deinit");
        retroGetSystemInfo = Get<RetroGetSystemInfoFn>("retro_get_system_info");
        retroGetSystemAvInfo = Get<RetroGetSystemAvInfoFn>("retro_get_system_av_info");
        retroRun = Get<RetroRunFn>("retro_run");
        retroReset = Get<RetroResetFn>("retro_reset");
        retroLoadGame = Get<RetroLoadGameFn>("retro_load_game");
        retroUnloadGame = Get<RetroUnloadGameFn>("retro_unload_game");
        retroGetMemoryData = Get<RetroGetMemoryDataFn>("retro_get_memory_data");
        retroGetMemorySize = Get<RetroGetMemorySizeFn>("retro_get_memory_size");
        retroSerializeSize = Get<RetroSerializeSizeFn>("retro_serialize_size");
        retroSerialize = Get<RetroSerializeFn>("retro_serialize");
        retroUnserialize = Get<RetroUnserializeFn>("retro_unserialize");

        Get<RetroSetEnvironmentFn>("retro_set_environment")(environmentCallback);
        Get<RetroSetVideoRefreshFn>("retro_set_video_refresh")(videoRefreshCallback);
        Get<RetroSetAudioSampleFn>("retro_set_audio_sample")(audioSampleCallback);
        Get<RetroSetAudioSampleBatchFn>("retro_set_audio_sample_batch")(audioSampleBatchCallback);
        Get<RetroSetInputPollFn>("retro_set_input_poll")(inputPollCallback);
        Get<RetroSetInputStateFn>("retro_set_input_state")(inputStateCallback);

        retroInit();
    }

    public RetroSystemInfo GetSystemInfo()
    {
        retroGetSystemInfo(out var info);
        return info;
    }

    public RetroSystemAvInfo GetSystemAvInfo()
    {
        retroGetSystemAvInfo(out var info);
        return info;
    }

    public bool LoadGame(string? path, byte[]? data)
    {
        var pathPtr = path is null ? IntPtr.Zero : Marshal.StringToHGlobalAnsi(path);
        var dataPtr = data is null || data.Length == 0 ? IntPtr.Zero : Marshal.AllocHGlobal(data.Length);
        try
        {
            if (dataPtr != IntPtr.Zero)
            {
                Marshal.Copy(data!, 0, dataPtr, data!.Length);
            }

            var info = new RetroGameInfo
            {
                Path = pathPtr,
                Data = dataPtr,
                Size = (nuint)(data?.Length ?? 0),
                Meta = IntPtr.Zero,
            };
            if (!retroLoadGame(in info))
            {
                return false;
            }

            if (gl is not null && contextReset != 0)
            {
                // libretro contract: after a successful load, size the FBO from max geometry, then context_reset.
                var av = GetSystemAvInfo();
                gl.CreateFramebuffer((int)av.Geometry.MaxWidth, (int)av.Geometry.MaxHeight);
                Marshal.GetDelegateForFunctionPointer<ContextResetFn>(contextReset)();
                pixelFormat = 1; // HW frames are read back as BGRA = XRGB8888 in memory
            }

            return true;
        }
        finally
        {
            if (pathPtr != IntPtr.Zero)
            {
                Marshal.FreeHGlobal(pathPtr);
            }

            if (dataPtr != IntPtr.Zero)
            {
                Marshal.FreeHGlobal(dataPtr);
            }
        }
    }

    /// <summary>Task V16-2: retro_load_game_special, e.g. SameBoy's two-Game-Boy link (type 0x101) with both games.</summary>
    public bool LoadGameSpecial(uint type, IReadOnlyList<(string Path, byte[] Data)> games)
    {
        var infos = new RetroGameInfo[games.Count];
        var frees = new List<IntPtr>();
        try
        {
            for (var i = 0; i < games.Count; i++)
            {
                var path = Marshal.StringToHGlobalAnsi(games[i].Path);
                var data = Marshal.AllocHGlobal(Math.Max(1, games[i].Data.Length));
                frees.Add(path);
                frees.Add(data);
                Marshal.Copy(games[i].Data, 0, data, games[i].Data.Length);
                infos[i] = new RetroGameInfo { Path = path, Data = data, Size = (nuint)games[i].Data.Length, Meta = IntPtr.Zero };
            }

            return NativeLibrary.TryGetExport(handle, "retro_load_game_special", out var fn)
                && Marshal.GetDelegateForFunctionPointer<RetroLoadGameSpecialFn>(fn)(type, infos, (nuint)infos.Length);
        }
        finally
        {
            frees.ForEach(Marshal.FreeHGlobal);
        }
    }

    /// <summary>Task V1201-5: retro_cheat_reset then retro_cheat_set(index, true, code) for every code, the libretro cheat
    /// interface. Runtime only: it changes the running core's memory, never the .sav or the state files. A code is one
    /// string with '+' between its lines (the libretro convention). Returns false if the core exports no cheat functions.</summary>
    public bool ApplyCheats(IReadOnlyList<string> codes)
    {
        if (!NativeLibrary.TryGetExport(handle, "retro_cheat_reset", out var reset)
            || !NativeLibrary.TryGetExport(handle, "retro_cheat_set", out var set))
        {
            return false;
        }

        Marshal.GetDelegateForFunctionPointer<RetroCheatResetFn>(reset)();
        var setFn = Marshal.GetDelegateForFunctionPointer<RetroCheatSetFn>(set);
        for (var i = 0; i < codes.Count; i++)
        {
            setFn((uint)i, true, codes[i]);
        }

        return true;
    }

    public void Run()
    {
        if (!VideoEnabled)
        {
            VideoSkippedFrames++;
        }

        retroRun();
    }

    /// <summary>Task V14-4b: retro_reset, the same as pressing the console's reset button; the save file is not touched.</summary>
    public void Reset() => retroReset();

    /// <summary>Full core state (task 1.5 save states), via retro_serialize. Empty if the core has none.</summary>
    public byte[] Serialize()
    {
        var size = (int)retroSerializeSize();
        if (size == 0)
        {
            return [];
        }

        var buf = Marshal.AllocHGlobal(size);
        try
        {
            if (!retroSerialize(buf, (nuint)size))
            {
                throw new InvalidOperationException("retro_serialize failed");
            }

            var result = new byte[size];
            Marshal.Copy(buf, result, 0, size);
            return result;
        }
        finally
        {
            Marshal.FreeHGlobal(buf);
        }
    }

    /// <summary>Restores full core state previously returned by Serialize(), via retro_unserialize.</summary>
    public bool Unserialize(byte[] state)
    {
        if (state.Length == 0)
        {
            return false;
        }

        var buf = Marshal.AllocHGlobal(state.Length);
        try
        {
            Marshal.Copy(state, 0, buf, state.Length);
            return retroUnserialize(buf, (nuint)state.Length);
        }
        finally
        {
            Marshal.FreeHGlobal(buf);
        }
    }

    /// <summary>PNG of the frame currently on screen, for a save-state slot's thumbnail. Empty if no frame yet.</summary>
    public byte[] CaptureThumbnailPng()
    {
        if (LastFrameWidth == 0 || LastFrameHeight == 0)
        {
            return [];
        }

        var rgb = FrameBufferPng.DecodeToRgb(lastFrame, LastFrameWidth, LastFrameHeight, LastFramePitch, pixelFormat);
        return PngWriter.Write(rgb, LastFrameWidth, LastFrameHeight);
    }

    /// <summary>Task V131-3: the frame currently held as 24-bit RGB (3 bytes a pixel), or empty before the first frame.</summary>
    public byte[] CaptureRgb(out int width, out int height)
    {
        width = (int)LastFrameWidth;
        height = (int)LastFrameHeight;
        return width == 0 || height == 0 ? [] : FrameBufferPng.DecodeToRgb(lastFrame, LastFrameWidth, LastFrameHeight, LastFramePitch, pixelFormat);
    }

    /// <summary>SHA-256 of the most recently rendered frame's raw pixel buffer (height * pitch bytes).</summary>
    public string LastFrameHash()
    {
        if (lastFrame.Length == 0)
        {
            return "(no frame rendered)";
        }

        return Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(lastFrame));
    }

    /// <summary>0 = 0RGB1555, 1 = XRGB8888, 2 = RGB565, -1 = not yet told by the core.</summary>
    public int PixelFormat => pixelFormat;

    public string PixelFormatName() => pixelFormat switch
    {
        0 => "0RGB1555",
        1 => "XRGB8888",
        2 => "RGB565",
        _ => "unknown(" + pixelFormat + ")",
    };

    public void Dispose()
    {
        if (handle != 0)
        {
            retroUnloadGame?.Invoke();
            retroDeinit?.Invoke();
            NativeLibrary.Free(handle);
            handle = 0;
        }

        gl?.Dispose();
        gl = null;

        if (scratchDirPtr != 0)
        {
            Marshal.FreeHGlobal(scratchDirPtr);
            scratchDirPtr = 0;
        }

        foreach (var ptr in variablePtrs.Values.Concat(retiredVariablePtrs))
        {
            Marshal.FreeCoTaskMem(ptr);
        }

        variablePtrs.Clear();
        retiredVariablePtrs.Clear();
    }

    private T Get<T>(string export) where T : Delegate =>
        Marshal.GetDelegateForFunctionPointer<T>(NativeLibrary.GetExport(handle, export));

    private short OnInputState(uint port, uint device, uint index, uint id)
    {
        if (port == 1 && device == RetroDeviceJoypad)
        {
            return port1State.IsButtonHeld(id) ? (short)1 : (short)0;
        }

        if (port != 0)
        {
            return 0;
        }

        if (device == RetroDeviceJoypad)
        {
            return inputState.IsButtonHeld(id) ? (short)1 : (short)0;
        }

        if (device == RetroDevicePointer && index == 0)
        {
            return id switch
            {
                RetroDeviceIdPointerX => inputState.PointerX,
                RetroDeviceIdPointerY => inputState.PointerY,
                RetroDeviceIdPointerPressed => (short)(inputState.PointerPressed ? 1 : 0),
                _ => 0,
            };
        }

        if (device == RetroDeviceAnalog)
        {
            return inputState.Analog(index, id);
        }

        return 0;
    }

    internal bool OnEnvironment(uint cmd, IntPtr data)
    {
        var handled = HandleEnvironment(cmd, data);
        if (seenEnvCalls.Add(cmd))
        {
            var experimental = (cmd & EnvExperimental) != 0 ? " (experimental)" : "";
            Diagnostics.Add($"env {cmd & ~EnvExperimental}{experimental}: {(handled ? "handled" : "declined")}");
        }

        return handled;
    }

    private bool HandleEnvironment(uint cmd, IntPtr data)
    {
        switch (cmd)
        {
            case EnvGetCanDupe:
                // Deny the dupe-frame optimisation: always send a full framebuffer, so every retro_run()
                // gives OnVideoRefresh real data (simplifies frame hashing — no "same as last frame" case).
                if (data != IntPtr.Zero)
                {
                    Marshal.WriteByte(data, CanDupeFrames ? (byte)1 : (byte)0);
                }

                return true;
            case EnvGetSystemDirectory:
            case EnvGetSaveDirectory:
                if (data != IntPtr.Zero)
                {
                    Marshal.WriteIntPtr(data, scratchDirPtr);
                }

                return true;
            case EnvSetPixelFormat:
                if (data != IntPtr.Zero)
                {
                    pixelFormat = Marshal.ReadInt32(data);
                }

                return true;
            case EnvSetSupportNoGame:
                return true;
            case EnvGetVariable:
                // retro_variable { const char* key; const char* value; } — answer only options set in Variables (melonDS DS:
                // then the default it registered, V200-27 B3).
                if (data != IntPtr.Zero && Marshal.PtrToStringUTF8(Marshal.ReadIntPtr(data)) is { } key
                    && (Variables.TryGetValue(key, out var value) || (MelonDsDs && optionDefaults.TryGetValue(key, out value))))
                {
                    if (!variablePtrs.TryGetValue(key, out var ptr))
                    {
                        ptr = Marshal.StringToCoTaskMemUTF8(value);
                        variablePtrs[key] = ptr;
                    }

                    Marshal.WriteIntPtr(data, IntPtr.Size, ptr);
                    return true;
                }

                return false;
            case EnvGetVariableUpdate:
                // bool*: true once after SetVariable changed an option (task V13-6); the core then re-reads its options.
                if (data != IntPtr.Zero)
                {
                    Marshal.WriteByte(data, variablesUpdated ? (byte)1 : (byte)0);
                }

                variablesUpdated = false;
                return true;
            case EnvGetAudioVideoEnable:
                // int* bitmask: bit 0 video, bit 1 audio (bit 2 fast savestates and bit 3 hard-disable audio stay 0).
                if (data != IntPtr.Zero)
                {
                    Marshal.WriteInt32(data, VideoEnabled ? 3 : 2);
                }

                return true;
            case EnvGetLogInterface:
                if (data != IntPtr.Zero)
                {
                    Marshal.WriteIntPtr(data, Marshal.GetFunctionPointerForDelegate(logCallback));
                }

                return true;
            case EnvGetRumbleInterface:
                if (Rumble is null || data == IntPtr.Zero)
                {
                    return false;
                }

                Marshal.WriteIntPtr(data, Marshal.GetFunctionPointerForDelegate(rumbleCallback));
                return true;
            case EnvSetHwRender:
                // retro_hw_render_callback layout (x64): 0 context_type, 8 context_reset, 16 get_current_framebuffer,
                // 24 get_proc_address, 32..34 bools, 36 version_major, 40 version_minor, 44 cache_context, 48 context_destroy.
                if (data != IntPtr.Zero)
                {
                    var type = Marshal.ReadInt32(data, 0);
                    var (major, minor) = (Marshal.ReadInt32(data, 36), Marshal.ReadInt32(data, 40));
                    var name = type switch { 1 => "OPENGL", 2 => "OPENGLES2", 3 => "OPENGL_CORE", 4 => "OPENGLES3", 5 => "OPENGLES_VERSION", 6 => "VULKAN", 7 => "D3D11", 8 => "D3D10", 9 => "D3D12", 10 => "D3D9", _ => "NONE/" + type };
                    if (!AllowOpenGl || type is not (1 or 3))
                    {
                        Diagnostics.Add($"SET_HW_RENDER requested {name} {major}.{minor} (declined: OpenGL not enabled for this run)");
                        return false;
                    }

                    try
                    {
                        gl ??= WglContext.Create(Math.Max(major, 3), minor, coreProfile: type == 3);
                    }
                    catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or DllNotFoundException or EntryPointNotFoundException)
                    {
                        Diagnostics.Add($"SET_HW_RENDER requested {name} {major}.{minor} (declined: {ex.Message})");
                        return false;
                    }

                    Marshal.WriteIntPtr(data, 16, Marshal.GetFunctionPointerForDelegate(getFramebufferCallback));
                    Marshal.WriteIntPtr(data, 24, Marshal.GetFunctionPointerForDelegate(getProcAddressCallback));
                    contextReset = Marshal.ReadIntPtr(data, 8);
                    Diagnostics.Add($"SET_HW_RENDER requested {name} {major}.{minor} (accepted: {gl.Version})");
                }

                return true;
            case EnvSetHwSharedContext:
                return AllowOpenGl;
            case EnvSetMemoryMaps:
                // retro_memory_map { const retro_memory_descriptor* descriptors; unsigned num_descriptors; }. Each
                // descriptor (x64, 64 bytes): 0 flags u64, 8 ptr, 16 offset, 24 start, 32 select, 40 disconnect, 48 len,
                // 56 addrspace. Only the numbers are kept; the core's pointers stay valid while the game is loaded.
                if (data != IntPtr.Zero)
                {
                    memoryMapRegions.Clear();
                    var descriptors = Marshal.ReadIntPtr(data, 0);
                    var count = Marshal.ReadInt32(data, IntPtr.Size);
                    for (var i = 0; i < count && descriptors != IntPtr.Zero; i++)
                    {
                        var d = descriptors + (i * 64);
                        var ptr = Marshal.ReadIntPtr(d, 8);
                        var len = (ulong)Marshal.ReadInt64(d, 48);
                        if (ptr != IntPtr.Zero && len > 0)
                        {
                            memoryMapRegions.Add(new LibretroMemoryRegion((ulong)Marshal.ReadInt64(d, 24), len, ptr + (nint)Marshal.ReadInt64(d, 16)));
                        }
                    }

                    Diagnostics.Add("SET_MEMORY_MAPS: " + string.Join(", ", memoryMapRegions.Select(r => $"{r.Start:X}+{r.Length:X}")));
                }

                return true;
            case EnvSetSubsystemInfo:
                return true; // SameBoy lists gb_link_2p; LoadGameSpecial names the type itself
            case EnvGetCoreOptionsVersion when MelonDsDs:
                if (data != IntPtr.Zero)
                {
                    Marshal.WriteInt32(data, 2);
                }

                return true;
            case EnvSetCoreOptionsV2 when MelonDsDs:
                ReadOptionDefaults(data, optionDefaults);
                return data != IntPtr.Zero;
            case EnvSetCoreOptionsV2Intl when MelonDsDs:
                // retro_core_options_v2_intl { retro_core_options_v2* us; retro_core_options_v2* local; }: the US set holds every key.
                ReadOptionDefaults(data == IntPtr.Zero ? IntPtr.Zero : Marshal.ReadIntPtr(data), optionDefaults);
                return data != IntPtr.Zero;
            case EnvGetUsername when MelonDsDs:
                if (data != IntPtr.Zero)
                {
                    Marshal.WriteIntPtr(data, FirmwareUsernamePtr);
                }

                return true;
            case EnvSetNetpacketInterface:
                // retro_netpacket_callback (x64): 0 start, 8 receive, 16 stop, 24 poll, 32 connected, 40 disconnected, 48 protocol_version.
                if (data != IntPtr.Zero)
                {
                    netStart = Marshal.ReadIntPtr(data, 0);
                    netReceive = Marshal.ReadIntPtr(data, 8);
                    netStop = Marshal.ReadIntPtr(data, 16);
                    netConnected = Marshal.ReadIntPtr(data, 32);
                    var version = Marshal.ReadIntPtr(data, 48);
                    Diagnostics.Add("SET_NETPACKET_INTERFACE protocol " + (version == IntPtr.Zero ? "-" : Marshal.PtrToStringUTF8(version)));
                }

                return true;
            default:
                return false;
        }
    }

    /// <summary>V200-27 B3: reads retro_core_options_v2 { categories*; definitions*; } into key to default value. Each
    /// retro_core_option_v2_definition (x64, libretro.h) is key, desc, desc_categorized, info, info_categorized, category_key (6
    /// pointers), values[128] of { value*, label* }, then default_value: 2104 bytes, default at 2096. Ends at a null key.</summary>
    internal static void ReadOptionDefaults(IntPtr options, Dictionary<string, string> into)
    {
        const int definitionSize = (6 + (128 * 2) + 1) * 8;
        const int defaultOffset = (6 + (128 * 2)) * 8;
        var definitions = options == IntPtr.Zero ? IntPtr.Zero : Marshal.ReadIntPtr(options, IntPtr.Size);
        for (var i = 0; definitions != IntPtr.Zero && i < 4096; i++)
        {
            var entry = definitions + (i * definitionSize);
            if (Marshal.PtrToStringUTF8(Marshal.ReadIntPtr(entry)) is not { } key)
            {
                return;
            }

            if (Marshal.PtrToStringUTF8(Marshal.ReadIntPtr(entry, defaultOffset)) is { } value)
            {
                into[key] = value;
            }
        }
    }

    /// <summary>Minimal printf for core log lines: substitutes up to two args, dereferencing only %s.</summary>
    private static string FormatLog(IntPtr fmt, IntPtr a0, IntPtr a1)
    {
        var f = Marshal.PtrToStringUTF8(fmt) ?? "";
        IntPtr[] args = [a0, a1];
        var sb = new System.Text.StringBuilder();
        var next = 0;
        for (var i = 0; i < f.Length; i++)
        {
            if (f[i] != '%' || i + 1 >= f.Length)
            {
                sb.Append(f[i]);
                continue;
            }

            var j = i + 1;
            while (j < f.Length && "-+ #0123456789.lhzjt".Contains(f[j]))
            {
                j++;
            }

            if (j >= f.Length)
            {
                sb.Append(f, i, f.Length - i);
                break;
            }

            var conv = f[j];
            if (conv == '%')
            {
                sb.Append('%');
            }
            else if (next >= args.Length)
            {
                sb.Append(f, i, j - i + 1);
            }
            else if (conv == 's')
            {
                sb.Append(Marshal.PtrToStringUTF8(args[next++]) ?? "(null)");
            }
            else
            {
                sb.Append(System.Globalization.CultureInfo.InvariantCulture, $"{(long)args[next++]}");
            }

            i = j;
        }

        return sb.ToString();
    }

    private void OnVideoRefresh(IntPtr data, uint width, uint height, nuint pitch)
    {
        FrameCount++;
        if (!VideoEnabled)
        {
            return;
        }

        if (data == HwFrameBufferValid && gl is not null)
        {
            var size = checked((int)(width * height * 4));
            if (lastFrame.Length != size)
            {
                lastFrame = new byte[size];
            }

            gl.ReadFrame((int)width, (int)height, lastFrame);
            (LastFrameWidth, LastFrameHeight, LastFramePitch) = (width, height, width * 4);
            return;
        }

        if (data == IntPtr.Zero)
        {
            return;
        }

        var total = checked((int)(height * pitch));
        if (lastFrame.Length != total)
        {
            lastFrame = new byte[total];
        }

        Marshal.Copy(data, lastFrame, 0, total);
        LastFrameWidth = width;
        LastFrameHeight = height;
        LastFramePitch = pitch;
    }
}

/// <summary>Wraps a <see cref="LibretroCore"/> for <see cref="BatterySaveManager"/> so 1 Hz polling compares
/// save RAM in-place against a reusable scratch buffer and only allocates a fresh <c>byte[]</c> when dirty
/// (avoids 512 KB/s LOH allocations on DS).</summary>
internal sealed class CachingSaveRamCore : ISaveRamCore
{
    internal delegate bool TryCopyFn(Span<byte> destination, out int length);

    private readonly Func<int> getSize;
    private readonly TryCopyFn tryCopy;
    private readonly Action<byte[]> setSaveRam;
    private byte[] scratch = [];
    private byte[]? lastSnapshot;

    public CachingSaveRamCore(LibretroCore core)
        : this(core.SaveRamSize, core.TryCopySaveRam, core.SetSaveRam)
    {
    }

    internal CachingSaveRamCore(Func<int> getSize, TryCopyFn tryCopy, Action<byte[]> setSaveRam)
    {
        this.getSize = getSize;
        this.tryCopy = tryCopy;
        this.setSaveRam = setSaveRam;
    }

    public byte[] GetSaveRam()
    {
        var size = getSize();
        if (size <= 0)
        {
            return [];
        }

        if (scratch.Length < size)
        {
            scratch = new byte[size];
        }

        if (!tryCopy(scratch, out var len) || len <= 0)
        {
            return [];
        }

        var span = scratch.AsSpan(0, len);
        if (lastSnapshot is not null && lastSnapshot.Length == len && span.SequenceEqual(lastSnapshot))
        {
            return lastSnapshot;
        }

        lastSnapshot = span.ToArray();
        return lastSnapshot;
    }

    public void SetSaveRam(byte[] data)
    {
        setSaveRam(data);
        lastSnapshot = null;
    }
}
