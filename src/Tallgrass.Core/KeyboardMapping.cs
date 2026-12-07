namespace Tallgrass.Core;

/// <summary>Physical keyboard keys the player loop cares about (task 1.1's "input map"), named plainly
/// rather than tied to any UI framework's own Key enum — the local SDL3/Avalonia wiring translates its own
/// key codes into these before consulting KeyboardMapping.</summary>
public enum PlayerKey
{
    Up,
    Down,
    Left,
    Right,
    Z,
    X,
    Enter,
    Backspace,

    // Task D1-3: the extra DS / GBA buttons, on melonDS's own default keys.
    A,
    S,
    Q,
    W,

    // Task V13-3: the 3DS layout (Citra's own default keys): 1/2 = ZL/ZR, TFGH = d-pad, IJKL = C-stick.
    Num1,
    Num2,
    T,
    F,
    G,
    H,
    I,
    J,
    K,
    L,

    // Task V125-4: the one-handed layouts (left hand on WASD, right hand on IJKL) need these as well.
    B,
    C,
    D,
    E,
    M,
    N,
    O,
    U,
    V,
    Num7,
    Num8,
    Num9,
    Num0,
}

/// <summary>Maps keyboard keys to retro joypad actions (task 1.1). Unlike controller mappings there's
/// only ever one keyboard, so there's a single Default rather than a per-brand DefaultFor: Up/Down/Left/
/// Right on the arrow keys, Z/X for B/A and Enter/Backspace for Start/Select — the same layout BGB (a
/// long-standing reference Game Boy emulator) defaults to, which many players already know by habit.</summary>
public sealed class KeyboardMapping
{
    private readonly Dictionary<PlayerKey, JoypadButton> _bindings;

    private readonly Dictionary<PlayerKey, StickDirection> _stickKeys;

    public KeyboardMapping(IReadOnlyDictionary<PlayerKey, JoypadButton> bindings, IReadOnlyDictionary<PlayerKey, StickDirection>? stickKeys = null)
    {
        _bindings = new Dictionary<PlayerKey, JoypadButton>(bindings);
        _stickKeys = stickKeys is null ? [] : new Dictionary<PlayerKey, StickDirection>(stickKeys);
    }

    public static KeyboardMapping Default { get; } = new(new Dictionary<PlayerKey, JoypadButton>
    {
        [PlayerKey.Up] = JoypadButton.Up,
        [PlayerKey.Down] = JoypadButton.Down,
        [PlayerKey.Left] = JoypadButton.Left,
        [PlayerKey.Right] = JoypadButton.Right,
        [PlayerKey.X] = JoypadButton.A,
        [PlayerKey.Z] = JoypadButton.B,
        [PlayerKey.Enter] = JoypadButton.Start,
        [PlayerKey.Backspace] = JoypadButton.Select,
    });

    /// <summary>Task D1-3: the keyboard layout for one system. Game Boy / Color keep <see cref="Default"/>; GBA adds
    /// Q/W for L/R; DS also adds S for X and A for Y — melonDS's own default keys, so DS players feel at home.</summary>
    public static KeyboardMapping For(GameSystem system)
    {
        if (system == GameSystem.Nintendo3DS)
        {
            return ThreeDs;
        }

        if (system is not (GameSystem.GameBoyAdvance or GameSystem.NintendoDS))
        {
            return Default;
        }

        var bindings = new Dictionary<PlayerKey, JoypadButton>(Default.Bindings)
        {
            [PlayerKey.Q] = JoypadButton.L,
            [PlayerKey.W] = JoypadButton.R,
        };
        if (system == GameSystem.NintendoDS)
        {
            bindings[PlayerKey.S] = JoypadButton.X;
            bindings[PlayerKey.A] = JoypadButton.Y;
        }

        return new KeyboardMapping(bindings);
    }

    /// <summary>Task V13-3: the arrow keys are the circle pad, because Sun and Moon only walk with it; the d-pad moves
    /// to T/F/G/H and the C-stick sits on I/J/K/L. Face buttons, L/R and Start/Select stay where DS players have them.</summary>
    private static KeyboardMapping ThreeDs { get; } = new(
        new Dictionary<PlayerKey, JoypadButton>
        {
            [PlayerKey.X] = JoypadButton.A,
            [PlayerKey.Z] = JoypadButton.B,
            [PlayerKey.S] = JoypadButton.X,
            [PlayerKey.A] = JoypadButton.Y,
            [PlayerKey.Q] = JoypadButton.L,
            [PlayerKey.W] = JoypadButton.R,
            [PlayerKey.Num1] = JoypadButton.L2,
            [PlayerKey.Num2] = JoypadButton.R2,
            [PlayerKey.Enter] = JoypadButton.Start,
            [PlayerKey.Backspace] = JoypadButton.Select,
            [PlayerKey.T] = JoypadButton.Up,
            [PlayerKey.G] = JoypadButton.Down,
            [PlayerKey.F] = JoypadButton.Left,
            [PlayerKey.H] = JoypadButton.Right,
        },
        new Dictionary<PlayerKey, StickDirection>
        {
            [PlayerKey.Up] = new(AnalogStick.CirclePad, 0, -1),
            [PlayerKey.Down] = new(AnalogStick.CirclePad, 0, 1),
            [PlayerKey.Left] = new(AnalogStick.CirclePad, -1, 0),
            [PlayerKey.Right] = new(AnalogStick.CirclePad, 1, 0),
            [PlayerKey.I] = new(AnalogStick.CStick, 0, -1),
            [PlayerKey.K] = new(AnalogStick.CStick, 0, 1),
            [PlayerKey.J] = new(AnalogStick.CStick, -1, 0),
            [PlayerKey.L] = new(AnalogStick.CStick, 1, 0),
        });

    public IReadOnlyDictionary<PlayerKey, JoypadButton> Bindings => _bindings;

    /// <summary>Keys that push an analog stick instead of a button (3DS only).</summary>
    public IReadOnlyDictionary<PlayerKey, StickDirection> StickKeys => _stickKeys;

    /// <summary>Where the held keys push <paramref name="stick"/> (libretro analog range, +Y down).</summary>
    public (short X, short Y) StickFrom(AnalogStick stick, Func<PlayerKey, bool> isDown)
    {
        int x = 0, y = 0;
        foreach (var (key, dir) in _stickKeys)
        {
            if (dir.Stick == stick && isDown(key))
            {
                x += dir.X;
                y += dir.Y;
            }
        }

        return StickInput.FromKeys(up: y < 0, down: y > 0, left: x < 0, right: x > 0);
    }

    public bool TryMap(PlayerKey key, out JoypadButton action) => _bindings.TryGetValue(key, out action);
}
