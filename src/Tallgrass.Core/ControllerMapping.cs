namespace Tallgrass.Core;

/// <summary>
/// One physical gamepad's mapping from SDL3-normalized physical buttons (GamepadButton) to Tallgrass's
/// retro joypad actions (JoypadButton) — task 1.12. Scoped per GameSystem by the caller (ControllerProfileStore
/// keys on it) so remapping one system's buttons never touches another's, even though GB/GBC/GBA all
/// share the same action set today via one libretro joypad shape.
/// </summary>
public sealed class ControllerMapping
{
    private readonly Dictionary<GamepadButton, JoypadButton> _bindings;

    public ControllerMapping(IReadOnlyDictionary<GamepadButton, JoypadButton> bindings)
    {
        _bindings = new Dictionary<GamepadButton, JoypadButton>(bindings);
    }

    public IReadOnlyDictionary<GamepadButton, JoypadButton> Bindings => _bindings;

    public bool TryMap(GamepadButton physical, out JoypadButton action) => _bindings.TryGetValue(physical, out action);

    /// <summary>
    /// Sensible defaults for the gamepad brands the task names. Xbox and PlayStation share one scheme:
    /// SDL3 already normalizes face buttons by physical POSITION, and Xbox's South button happens to be
    /// labeled "A" — matching what players expect a Nintendo-style "A" (confirm) button to be; PlayStation
    /// has no A/B labels to conflict with, so it follows the same position-based scheme. The Switch Pro
    /// controller also has buttons labeled A/B, but Nintendo's diamond layout puts B at South and A at
    /// East — the mirror of Xbox — so its default flips South/East to match the printed LABEL instead of
    /// the position, the same fix SDL's own migration guide demonstrates for exactly this case (comparing
    /// SDL_GetGamepadButtonLabel, not just the button id) — see knowledge captured from Context7's SDL3
    /// docs. GamepadKind.Other gets the same plain default as Xbox/PlayStation.
    /// </summary>
    /// <summary>Task D1-3: <see cref="DefaultFor(GamepadKind)"/> plus the system's extra buttons. GBA and DS put
    /// L/R on the shoulders; DS puts X on the top face button (North) and Y on the left one (West), where they
    /// sit on a DS, whatever the pad prints there. Game Boy / Color get the plain default.</summary>
    public static ControllerMapping DefaultFor(GamepadKind kind, GameSystem system)
    {
        var plain = DefaultFor(kind);
        if (system is not (GameSystem.GameBoyAdvance or GameSystem.NintendoDS or GameSystem.Nintendo3DS))
        {
            return plain;
        }

        var bindings = new Dictionary<GamepadButton, JoypadButton>(plain.Bindings)
        {
            [GamepadButton.LeftShoulder] = JoypadButton.L,
            [GamepadButton.RightShoulder] = JoypadButton.R,
        };
        if (system is GameSystem.NintendoDS or GameSystem.Nintendo3DS)
        {
            bindings[GamepadButton.North] = JoypadButton.X;
            bindings[GamepadButton.West] = JoypadButton.Y;
        }

        if (system == GameSystem.Nintendo3DS)
        {
            // Task V13-3: ZL / ZR on the triggers; the sticks are the circle pad and C-stick (PlayerInput reads them).
            bindings[GamepadButton.LeftTrigger] = JoypadButton.L2;
            bindings[GamepadButton.RightTrigger] = JoypadButton.R2;
        }

        return new ControllerMapping(bindings);
    }

    public static ControllerMapping DefaultFor(GamepadKind kind) => kind == GamepadKind.SwitchPro
        ? new ControllerMapping(new Dictionary<GamepadButton, JoypadButton>
        {
            [GamepadButton.South] = JoypadButton.B,
            [GamepadButton.East] = JoypadButton.A,
            [GamepadButton.Back] = JoypadButton.Select,
            [GamepadButton.Start] = JoypadButton.Start,
            [GamepadButton.DpadUp] = JoypadButton.Up,
            [GamepadButton.DpadDown] = JoypadButton.Down,
            [GamepadButton.DpadLeft] = JoypadButton.Left,
            [GamepadButton.DpadRight] = JoypadButton.Right,
        })
        : new ControllerMapping(new Dictionary<GamepadButton, JoypadButton>
        {
            [GamepadButton.South] = JoypadButton.A,
            [GamepadButton.East] = JoypadButton.B,
            [GamepadButton.Back] = JoypadButton.Select,
            [GamepadButton.Start] = JoypadButton.Start,
            [GamepadButton.DpadUp] = JoypadButton.Up,
            [GamepadButton.DpadDown] = JoypadButton.Down,
            [GamepadButton.DpadLeft] = JoypadButton.Left,
            [GamepadButton.DpadRight] = JoypadButton.Right,
        });
}
