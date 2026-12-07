using System.Runtime.InteropServices;
using Tallgrass.Core;

namespace Tallgrass.App;

/// <summary>Task V17-5c: where the window gets the held controller buttons. The real source is SDL; a test passes a fake.</summary>
internal interface IGamepadSource
{
    IReadOnlySet<GamepadButton> Poll();

    /// <summary>Controllers connected at the last poll (task V113-5: the Link Room's couch-mode line).</summary>
    int PadCount => 0;

    /// <summary>Task V116-3: the names of those controllers, in connection order (the Link Room's seat badges).</summary>
    IReadOnlyList<string> PadNames => [];

    /// <summary>Task V115-S3: a short rumble pulse on every connected pad (menu feedback). Sources with no motors ignore it.</summary>
    void Pulse(int milliseconds)
    {
    }
}

/// <summary>Reads every connected gamepad through SDL3 (SDL3.dll sits next to the app in the release; if it is missing or SDL cannot start,
/// the source reports nothing held and the window simply has no controller navigation). A stick pushed past half counts as the D-pad.</summary>
internal sealed partial class SdlGamepadSource : IGamepadSource, IDisposable
{
    private const string Lib = "SDL3";
    private const uint InitGamepad = 0x2000;
    private const short StickThreshold = 16384;
    private readonly Dictionary<uint, nint> _open = new();
    private bool _started;
    private bool _failed;
    private volatile int _padCount;

    public int PadCount => _padCount;

    private volatile string[] _padNames = [];

    public IReadOnlyList<string> PadNames => _padNames;

    public IReadOnlySet<GamepadButton> Poll()
    {
        var held = new HashSet<GamepadButton>();
        if (!Start())
        {
            return held;
        }

        try
        {
            SDL_UpdateGamepads();
            var ids = SDL_GetGamepads(out var count);
            if (ids == 0)
            {
                _padCount = 0;
                _padNames = [];
                return held;
            }

            _padCount = count;

            var seen = new HashSet<uint>();
            var names = new string[count];
            for (var i = 0; i < count; i++)
            {
                var id = (uint)Marshal.ReadInt32(ids, i * sizeof(int));
                seen.Add(id);
                names[i] = Marshal.PtrToStringUTF8(SDL_GetGamepadNameForID(id)) is { Length: > 0 } name ? name : $"Controller {i + 1}";
                if (!_open.TryGetValue(id, out var pad))
                {
                    pad = SDL_OpenGamepad(id);
                    _open[id] = pad;
                }

                if (pad != 0)
                {
                    Read(pad, held);
                }
            }

            SDL_free(ids);
            _padNames = names;
            foreach (var gone in _open.Keys.Where(k => !seen.Contains(k)).ToList())
            {
                if (_open[gone] != 0)
                {
                    SDL_CloseGamepad(_open[gone]);
                }

                _open.Remove(gone);
            }
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
            _failed = true;
        }

        return held;
    }

    public void Pulse(int milliseconds)
    {
        try
        {
            foreach (var pad in _open.Values.Where(p => p != 0).ToList())
            {
                SDL_RumbleGamepad(pad, 0x5000, 0x5000, (uint)milliseconds);
            }
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or InvalidOperationException)
        {
            // No SDL or the dictionary changed under a poll: a missed pulse is harmless.
        }
    }

    private static void Read(nint pad, HashSet<GamepadButton> held)
    {
        Map(pad, 0, GamepadButton.South, held);
        Map(pad, 1, GamepadButton.East, held);
        Map(pad, 9, GamepadButton.LeftShoulder, held);
        Map(pad, 10, GamepadButton.RightShoulder, held);
        Map(pad, 11, GamepadButton.DpadUp, held);
        Map(pad, 12, GamepadButton.DpadDown, held);
        Map(pad, 13, GamepadButton.DpadLeft, held);
        Map(pad, 14, GamepadButton.DpadRight, held);
        var x = SDL_GetGamepadAxis(pad, 0);
        var y = SDL_GetGamepadAxis(pad, 1);
        if (x <= -StickThreshold) { held.Add(GamepadButton.DpadLeft); }
        if (x >= StickThreshold) { held.Add(GamepadButton.DpadRight); }
        if (y <= -StickThreshold) { held.Add(GamepadButton.DpadUp); }
        if (y >= StickThreshold) { held.Add(GamepadButton.DpadDown); }
    }

    private static void Map(nint pad, int sdlButton, GamepadButton button, HashSet<GamepadButton> held)
    {
        if (SDL_GetGamepadButton(pad, sdlButton))
        {
            held.Add(button);
        }
    }

    private bool Start()
    {
        if (_failed)
        {
            return false;
        }

        if (_started)
        {
            return true;
        }

        try
        {
            _started = SDL_InitSubSystem(InitGamepad);
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
            _started = false;
        }

        _failed = !_started;
        return _started;
    }

    public void Dispose()
    {
        foreach (var pad in _open.Values.Where(p => p != 0))
        {
            SDL_CloseGamepad(pad);
        }

        _open.Clear();
    }

    [LibraryImport(Lib)]
    [return: MarshalAs(UnmanagedType.U1)]
    private static partial bool SDL_InitSubSystem(uint flags);

    [LibraryImport(Lib)]
    private static partial void SDL_UpdateGamepads();

    [LibraryImport(Lib)]
    private static partial nint SDL_GetGamepads(out int count);

    [LibraryImport(Lib)]
    private static partial nint SDL_GetGamepadNameForID(uint instanceId);

    [LibraryImport(Lib)]
    private static partial void SDL_free(nint mem);

    [LibraryImport(Lib)]
    private static partial nint SDL_OpenGamepad(uint instanceId);

    [LibraryImport(Lib)]
    private static partial void SDL_CloseGamepad(nint gamepad);

    [LibraryImport(Lib)]
    [return: MarshalAs(UnmanagedType.U1)]
    private static partial bool SDL_GetGamepadButton(nint gamepad, int button);

    [LibraryImport(Lib)]
    private static partial short SDL_GetGamepadAxis(nint gamepad, int axis);

    [LibraryImport(Lib)]
    [return: MarshalAs(UnmanagedType.U1)]
    private static partial bool SDL_RumbleGamepad(nint gamepad, ushort low, ushort high, uint durationMs);
}
