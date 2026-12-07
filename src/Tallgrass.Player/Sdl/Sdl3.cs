using System.Runtime.InteropServices;

namespace Tallgrass.Player.Sdl;

/// <summary>
/// Minimal SDL3 P/Invoke surface for the player window (task 1.1 / V1-2): window + renderer + streaming texture,
/// an audio stream fed from a callback, keyboard events and SDL_Gamepad. Signatures confirmed via Context7
/// (/libsdl-org/sdlwiki); constant values copied from the SDL 3.4.16 headers (the pinned release, see
/// tools/DOWNLOADS.md). SDL3's C `bool` is one byte, hence the U1 marshalling. Pointers to opaque SDL types
/// (SDL_Window*, SDL_Renderer*, ...) are plain nint.
/// </summary>
internal static unsafe partial class Sdl3
{
    private const string Lib = "SDL3";

    // SDL_init.h
    public const uint InitAudio = 0x00000010u;
    public const uint InitVideo = 0x00000020u;
    public const uint InitGamepad = 0x00002000u;

    // SDL_video.h
    public const ulong WindowFullscreen = 0x0000000000000001UL;
    public const ulong WindowResizable = 0x0000000000000020UL;
    public const ulong WindowInputFocus = 0x0000000000000200UL;
    public const ulong WindowMaximized = 0x0000000000000080UL;
    public const ulong WindowOccluded = 0x0000000000000004UL;   // task V200-20: pacing bench window share
    public const ulong WindowHidden = 0x0000000000000008UL;
    public const ulong WindowMinimized = 0x0000000000000040UL;

    /// <summary>SDL_DisplayMode (SDL_video.h, SDL 3.2+ layout); task V200-20 reads refresh_rate.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct DisplayMode
    {
        public uint DisplayId;
        public uint Format;
        public int W;
        public int H;
        public float PixelDensity;
        public float RefreshRate;
        public int RefreshRateNumerator;
        public int RefreshRateDenominator;
        public nint Internal;
    }

    /// <summary>The display the window is mostly on; 0 on failure.</summary>
    [LibraryImport(Lib)]
    public static partial uint SDL_GetDisplayForWindow(nint window);

    /// <summary>The display's current mode (owned by SDL; do not free); null on failure.</summary>
    [LibraryImport(Lib)]
    public static partial DisplayMode* SDL_GetCurrentDisplayMode(uint displayId);

    // SDL_mouse.h
    public const byte MouseButtonLeft = 1;
    public const uint MouseButtonLeftMask = 1;

    // SDL_events.h (SDL_EventType)
    public const uint EventQuit = 0x100;
    public const uint EventWindowPixelSizeChanged = 0x207;
    public const uint EventWindowCloseRequested = 0x210;
    public const uint EventRenderTargetsReset = 0x2000; // task V200-25: render targets lost (SDL_EVENT_RENDER_TARGETS_RESET)
    public const uint EventRenderDeviceReset = 0x2001;  // SDL_EVENT_RENDER_DEVICE_RESET
    public const uint EventKeyDown = 0x300;
    public const uint EventKeyUp = 0x301;
    public const uint EventMouseMotion = 0x400;
    public const uint EventMouseButtonDown = 0x401;
    public const uint EventMouseButtonUp = 0x402;
    public const uint EventGamepadButtonDown = 0x650;
    public const uint EventGamepadButtonUp = 0x651;
    public const uint EventGamepadAdded = 0x653;
    public const uint EventGamepadRemoved = 0x654;

    // SDL_pixels.h (SDL_PixelFormat)
    public const uint PixelFormatXrgb1555 = 0x15130f02u;
    public const uint PixelFormatRgb565 = 0x15151002u;
    public const uint PixelFormatXrgb8888 = 0x16161804u;
    public const uint PixelFormatArgb8888 = 0x16362004u;

    /// <summary>Task V200-25: SDL_PIXELFORMAT_ABGR8888 = bytes R, G, B, A in memory on little-endian (LcdMask.Cell's order).</summary>
    public const uint PixelFormatAbgr8888 = 0x16762004u;

    // SDL_render.h / SDL_surface.h
    public const int TextureAccessStatic = 0;       // task V200-25: the LCD mask (made once)
    public const int TextureAccessStreaming = 1;
    public const int TextureAccessTarget = 2;       // task V200-25: the Sharp fill render target
    public const uint BlendModeNone = 0x00000000u;   // task V200-25: the look target replaces, never blends
    public const uint BlendModeBlend = 0x00000001u;
    public const uint BlendModeMod = 0x00000004u;   // task V200-25: the LCD mask multiplies the picture
    public const ushort KeyModAlt = 0x0100 | 0x0200;    // SDL_KMOD_LALT | SDL_KMOD_RALT
    public const int ScaleModeNearest = 0;
    public const int ScaleModeLinear = 1;

    // SDL_audio.h
    public const uint AudioS16 = 0x8010; // SDL_AUDIO_S16LE; x64 Windows/Linux are little-endian
    public const uint AudioDeviceDefaultPlayback = 0xFFFFFFFFu;

    // SDL_scancode.h
    public const int ScancodeA = 4;
    public const int ScancodeQ = 20;
    public const int ScancodeS = 22;
    public const int ScancodeW = 26;
    public const int ScancodeX = 27;
    public const int ScancodeZ = 29;
    public const int ScancodeReturn = 40;
    public const int ScancodeEscape = 41;
    public const int ScancodeBackspace = 42;
    public const int ScancodePageUp = 75;
    public const int ScancodePageDown = 78;
    public const int ScancodeRight = 79;
    public const int ScancodeLeft = 80;
    public const int ScancodeDown = 81;
    public const int ScancodeUp = 82;

    // F1-F10 (task V1-3: save-state slot keys), confirmed via Context7 /libsdl-org/sdlwiki SDL_Scancode.
    public const int ScancodeF1 = 58;
    public const int ScancodeF2 = 59;
    public const int ScancodeF3 = 60;
    public const int ScancodeF4 = 61;
    public const int ScancodeF5 = 62;
    public const int ScancodeF6 = 63;
    public const int ScancodeF7 = 64;
    public const int ScancodeF8 = 65;
    public const int ScancodeF9 = 66;
    public const int ScancodeF10 = 67;

    // SDL_joystick.h (SDL_JoystickType)
    public const ushort JoystickTypeGamepad = 1;

    [StructLayout(LayoutKind.Sequential)]
    public struct AudioSpec
    {
        public uint Format; // SDL_AudioFormat is a C enum (4 bytes)
        public int Channels;
        public int Freq;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct FRect
    {
        public float X, Y, W, H;
    }

    /// <summary>SDL_Event is a 128-byte union; only the fields this player reads are exposed.</summary>
    [StructLayout(LayoutKind.Explicit, Size = 128)]
    public struct Event
    {
        [FieldOffset(0)] public uint Type;
        [FieldOffset(8)] public ulong Timestamp;

        // SDL_KeyboardEvent: type, reserved, timestamp, windowID, which, scancode, key, mod(u16), raw(u16), down, repeat
        [FieldOffset(16)] public uint KeyWindowId;
        [FieldOffset(24)] public int KeyScancode;
        [FieldOffset(32)] public ushort KeyMod;
        [FieldOffset(36)] public byte KeyDown;
        [FieldOffset(37)] public byte KeyRepeat;

        // SDL_GamepadDeviceEvent: type, reserved, timestamp, which (SDL_JoystickID)
        [FieldOffset(16)] public uint GamepadWhich;

        // SDL_GamepadButtonEvent: type, reserved, timestamp, which, button (SDL_GamepadButton), down
        [FieldOffset(20)] public byte GamepadButton;
        [FieldOffset(21)] public byte GamepadButtonIsDown;

        // SDL_WindowEvent: type, reserved, timestamp, windowID, data1, data2
        [FieldOffset(20)] public int WindowData1;
        [FieldOffset(24)] public int WindowData2;

        // Task D1-3. SDL_MouseMotionEvent: type, reserved, timestamp, windowID, which, state (button mask), x, y, ...
        // SDL_MouseButtonEvent: type, reserved, timestamp, windowID, which, button(u8), down(u8), clicks(u8), pad, x, y.
        [FieldOffset(16)] public uint MouseWindowId;
        [FieldOffset(24)] public uint MouseMotionState;
        [FieldOffset(24)] public byte MouseButton;
        [FieldOffset(25)] public byte MouseButtonIsDown;
        [FieldOffset(28)] public float MouseX;
        [FieldOffset(32)] public float MouseY;
    }

    /// <summary>The public part of SDL_Surface (read-only fields).</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct Surface
    {
        public uint Flags;
        public uint Format;
        public int W;
        public int H;
        public int Pitch;
        public nint Pixels;
    }

    /// <summary>SDL_VirtualJoystickDesc (136 bytes on 64-bit; SDL_INIT_INTERFACE sets Version = sizeof).
    /// Used only by the scripted smoke test to attach a virtual gamepad when no real one is plugged in.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct VirtualJoystickDesc
    {
        public uint Version;
        public ushort Type;
        public ushort Padding;
        public ushort VendorId;
        public ushort ProductId;
        public ushort NAxes;
        public ushort NButtons;
        public ushort NBalls;
        public ushort NHats;
        public ushort NTouchpads;
        public ushort NSensors;
        public ushort Padding2a;
        public ushort Padding2b;
        public uint ButtonMask;
        public uint AxisMask;
        public nint Name;
        public nint Touchpads;
        public nint Sensors;
        public nint Userdata;
        public nint Update;
        public nint SetPlayerIndex;
        public nint Rumble;
        public nint RumbleTriggers;
        public nint SetLed;
        public nint SendEffect;
        public nint SetSensorsEnabled;
        public nint Cleanup;
    }

    [LibraryImport(Lib)]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_Init(uint flags);

    [LibraryImport(Lib)]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_InitSubSystem(uint flags);

    [LibraryImport(Lib)]
    public static partial void SDL_Quit();

    [LibraryImport(Lib)]
    private static partial nint SDL_GetError();

    public static string GetError() => Marshal.PtrToStringUTF8(SDL_GetError()) ?? "";

    [LibraryImport(Lib, StringMarshalling = StringMarshalling.Utf8)]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_CreateWindowAndRenderer(string title, int width, int height, ulong windowFlags, out nint window, out nint renderer);

    [LibraryImport(Lib)]
    public static partial void SDL_DestroyWindow(nint window);

    [LibraryImport(Lib)]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_SetWindowSize(nint window, int w, int h);

    // Return value intentionally ignored (declared void): only used to show setup progress, never checked.
    [LibraryImport(Lib, StringMarshalling = StringMarshalling.Utf8)]
    public static partial void SDL_SetWindowTitle(nint window, string title);

    [LibraryImport(Lib)]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_SyncWindow(nint window);

    [LibraryImport(Lib)]
    public static partial void SDL_DestroyRenderer(nint renderer);

    [LibraryImport(Lib)]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_SetRenderVSync(nint renderer, int vsync);

    [LibraryImport(Lib)]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_GetRenderOutputSize(nint renderer, out int w, out int h);

    [LibraryImport(Lib)]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_SetRenderDrawColor(nint renderer, byte r, byte g, byte b, byte a);

    [LibraryImport(Lib)]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_RenderClear(nint renderer);

    [LibraryImport(Lib)]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_RenderTexture(nint renderer, nint texture, FRect* srcrect, FRect* dstrect);

    [LibraryImport(Lib)]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_RenderPresent(nint renderer);

    [LibraryImport(Lib)]
    public static partial Surface* SDL_RenderReadPixels(nint renderer, nint rect);

    [LibraryImport(Lib)]
    public static partial nint SDL_CreateTexture(nint renderer, uint format, int access, int w, int h);

    [LibraryImport(Lib)]
    public static partial void SDL_DestroyTexture(nint texture);

    /// <summary>Task V200-25: draws into a target texture; 0 = back to the window.</summary>
    [LibraryImport(Lib)]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_SetRenderTarget(nint renderer, nint texture);

    [LibraryImport(Lib)]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_SetTextureScaleMode(nint texture, int scaleMode);

    [LibraryImport(Lib)]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_UpdateTexture(nint texture, nint rect, void* pixels, int pitch);

    // V115-13f: tinted coverage masks for the pause menu's rounded shapes (UiPainter).
    [LibraryImport(Lib)]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_SetTextureColorMod(nint texture, byte r, byte g, byte b);

    [LibraryImport(Lib)]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_SetTextureAlphaMod(nint texture, byte alpha);

    [LibraryImport(Lib)]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_SetTextureBlendMode(nint texture, uint blendMode);

    [LibraryImport(Lib)]
    public static partial Surface* SDL_ConvertSurface(Surface* surface, uint format);

    [LibraryImport(Lib)]
    public static partial void SDL_DestroySurface(Surface* surface);

    [LibraryImport(Lib)]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_PollEvent(out Event e);

    [LibraryImport(Lib)]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_PushEvent(ref Event e);

    [LibraryImport(Lib)]
    public static partial void SDL_DelayPrecise(ulong ns);

    [LibraryImport(Lib)]
    public static partial nint SDL_OpenAudioDeviceStream(uint devid, in AudioSpec spec, delegate* unmanaged[Cdecl]<nint, nint, int, int, void> callback, nint userdata);

    [LibraryImport(Lib)]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_PutAudioStreamData(nint stream, void* buf, int len);

    [LibraryImport(Lib)]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_ResumeAudioStreamDevice(nint stream);

    [LibraryImport(Lib)]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_PauseAudioStreamDevice(nint stream);

    [LibraryImport(Lib)]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_ClearAudioStream(nint stream);

    // Task V1-13: fullscreen, cursor and the pause-menu overlay (SDL's built-in 8x8 debug font, no font file needed).
    [LibraryImport(Lib)]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_SetWindowFullscreen(nint window, [MarshalAs(UnmanagedType.U1)] bool fullscreen);

    [LibraryImport(Lib)]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_ShowCursor();

    [LibraryImport(Lib)]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_HideCursor();

    // Task D1-3: DS touch screen by mouse (window points <-> renderer pixels) and re-sizing on a layout change.
    [LibraryImport(Lib)]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_RenderCoordinatesFromWindow(nint renderer, float windowX, float windowY, out float x, out float y);

    [LibraryImport(Lib)]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_RenderCoordinatesToWindow(nint renderer, float x, float y, out float windowX, out float windowY);

    [LibraryImport(Lib)]
    public static partial ulong SDL_GetWindowFlags(nint window);

    [LibraryImport(Lib)]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_SetRenderScale(nint renderer, float scaleX, float scaleY);

    [LibraryImport(Lib)]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_SetRenderDrawBlendMode(nint renderer, uint blendMode);

    [LibraryImport(Lib)]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_RenderFillRect(nint renderer, FRect* rect);

    [LibraryImport(Lib, EntryPoint = "SDL_RenderDebugText", StringMarshalling = StringMarshalling.Utf8)]
    [return: MarshalAs(UnmanagedType.U1)]
    private static partial bool RenderDebugTextNative(nint renderer, float x, float y, string text);

    /// <summary>V146-6a TGU-14: SDL's debug font is ASCII only, so shared UI text ("Pokémon") is folded to ASCII here
    /// instead of drawing a "?" box.</summary>
    public static bool SDL_RenderDebugText(nint renderer, float x, float y, string text) =>
        RenderDebugTextNative(renderer, x, y, DebugAscii(text));

    internal static string DebugAscii(string text)
    {
        if (System.Text.Ascii.IsValid(text)) return text;
        var sb = new System.Text.StringBuilder(text.Length);
        foreach (var c in text.Normalize(System.Text.NormalizationForm.FormD))
            if (System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c) != System.Globalization.UnicodeCategory.NonSpacingMark)
                sb.Append(c);
        return sb.ToString();
    }

    [LibraryImport(Lib)]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_SetAudioStreamFrequencyRatio(nint stream, float ratio);

    [LibraryImport(Lib)]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_SetAudioStreamGain(nint stream, float gain);

    [LibraryImport(Lib)]
    public static partial void SDL_DestroyAudioStream(nint stream);

    [LibraryImport(Lib)]
    public static partial nint SDL_OpenGamepad(uint instanceId);

    [LibraryImport(Lib)]
    public static partial void SDL_CloseGamepad(nint gamepad);

    /// <summary>Task V200-23b: both motors for duration_ms (0 strength stops); false when the pad has no rumble.</summary>
    [LibraryImport(Lib)]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_RumbleGamepad(nint gamepad, ushort lowFrequency, ushort highFrequency, uint durationMs);

    [LibraryImport(Lib)]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_GetGamepadButton(nint gamepad, int button);

    [LibraryImport(Lib)]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_GamepadHasButton(nint gamepad, int button);

    [LibraryImport(Lib)]
    public static partial int SDL_GetGamepadType(nint gamepad);

    public const int GamepadButtonLeftShoulder = 9;
    public const int GamepadButtonRightShoulder = 10;

    /// <summary>Task V13-3: sticks (-32768..32767, +Y down) and triggers (0..32767). SDL_GamepadAxis order.</summary>
    [LibraryImport(Lib)]
    public static partial short SDL_GetGamepadAxis(nint gamepad, int axis);

    public const int GamepadAxisLeftX = 0;
    public const int GamepadAxisLeftY = 1;
    public const int GamepadAxisRightX = 2;
    public const int GamepadAxisRightY = 3;
    public const int GamepadAxisLeftTrigger = 4;
    public const int GamepadAxisRightTrigger = 5;

    [StructLayout(LayoutKind.Sequential)]
    public struct Rect
    {
        public int X, Y, W, H;
    }

    [LibraryImport(Lib)]
    public static partial uint SDL_GetPrimaryDisplay();

    /// <summary>Task V13-3: the desktop area minus the taskbar, in window coordinates, so the first window fits.</summary>
    [LibraryImport(Lib)]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_GetDisplayUsableBounds(uint displayId, out Rect rect);

    /// <summary>The device's implementation-dependent GUID (task V1-4): a stable per-physical-pad identifier
    /// for ControllerProfileStore, callable from just the instance id (SDL_GamepadDeviceEvent.which) before
    /// the pad is even opened. .NET's System.Guid is exactly SDL_GUID's 16 raw bytes reinterpreted — its own
    /// field layout doesn't matter here since the result is only ever used as an opaque, stable string key.</summary>
    [LibraryImport(Lib)]
    public static partial Guid SDL_GetGamepadGUIDForID(uint instanceId);

    [LibraryImport(Lib)]
    private static partial nint SDL_GetGamepadName(nint gamepad);

    public static string GetGamepadName(nint gamepad) => Marshal.PtrToStringUTF8(SDL_GetGamepadName(gamepad)) ?? "";

    [LibraryImport(Lib)]
    public static partial uint SDL_AttachVirtualJoystick(in VirtualJoystickDesc desc);

    [LibraryImport(Lib)]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_DetachVirtualJoystick(uint instanceId);

    [LibraryImport(Lib)]
    public static partial nint SDL_OpenJoystick(uint instanceId);

    [LibraryImport(Lib)]
    public static partial void SDL_CloseJoystick(nint joystick);

    [LibraryImport(Lib)]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_SetJoystickVirtualButton(nint joystick, int button, [MarshalAs(UnmanagedType.U1)] bool down);

    [LibraryImport(Lib)]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_GetJoystickButton(nint joystick, int button);

    [LibraryImport(Lib)]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_IsGamepad(uint instanceId);
}
