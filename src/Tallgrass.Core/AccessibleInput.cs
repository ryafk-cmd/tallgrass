namespace Tallgrass.Core;

/// <summary>Task V125-4: which half of the keyboard or pad a one-handed player uses.</summary>
public enum OneHandedSide
{
    Left,
    Right,
}

/// <summary>Task V125-4: layouts that put every button the game needs under one hand. Pure data: <see cref="GameOverrides.EffectiveMapping"/>
/// and the Player's keyboard choice read it, so nothing in the mapping code is duplicated. Left hand: WASD for the d-pad, Q/E for B/A,
/// F/G for Start/Select, C/V for L/R. Right hand: IJKL for the d-pad, U/O for B/A, Enter/Backspace for Start/Select, N/M for L/R. DS and 3DS
/// put X and Y on 1 and 2 (left) or 8 and 9 (right); the 3DS puts the circle pad on the d-pad keys and ZL/ZR on T and B (left) or 7 and 0
/// (right). On a pad the d-pad and bumpers/trigger of one half carry D-pad, A, B, Start and Select; L, R, X and Y have no room there.</summary>
public static class OneHandedLayouts
{
    public static string Label(OneHandedSide side) => side == OneHandedSide.Left ? "Left hand" : "Right hand";

    public static KeyboardMapping Keys(OneHandedSide side, GameSystem system)
    {
        var left = side == OneHandedSide.Left;
        var bindings = new Dictionary<PlayerKey, JoypadButton>
        {
            [left ? PlayerKey.E : PlayerKey.O] = JoypadButton.A,
            [left ? PlayerKey.Q : PlayerKey.U] = JoypadButton.B,
            [left ? PlayerKey.F : PlayerKey.Enter] = JoypadButton.Start,
            [left ? PlayerKey.G : PlayerKey.Backspace] = JoypadButton.Select,
        };
        var (up, leftKey, down, right) = left
            ? (PlayerKey.W, PlayerKey.A, PlayerKey.S, PlayerKey.D)
            : (PlayerKey.I, PlayerKey.J, PlayerKey.K, PlayerKey.L);

        if (system is GameSystem.GameBoyAdvance or GameSystem.NintendoDS or GameSystem.Nintendo3DS)
        {
            bindings[left ? PlayerKey.C : PlayerKey.N] = JoypadButton.L;
            bindings[left ? PlayerKey.V : PlayerKey.M] = JoypadButton.R;
        }

        if (system is GameSystem.NintendoDS or GameSystem.Nintendo3DS)
        {
            bindings[left ? PlayerKey.Num1 : PlayerKey.Num8] = JoypadButton.X;
            bindings[left ? PlayerKey.Num2 : PlayerKey.Num9] = JoypadButton.Y;
        }

        if (system != GameSystem.Nintendo3DS)
        {
            bindings[up] = JoypadButton.Up;
            bindings[down] = JoypadButton.Down;
            bindings[leftKey] = JoypadButton.Left;
            bindings[right] = JoypadButton.Right;
            return new KeyboardMapping(bindings);
        }

        // 3DS: the four keys are the circle pad, because Sun and Moon only walk with it.
        bindings[left ? PlayerKey.T : PlayerKey.Num7] = JoypadButton.L2;
        bindings[left ? PlayerKey.B : PlayerKey.Num0] = JoypadButton.R2;
        return new KeyboardMapping(bindings, new Dictionary<PlayerKey, StickDirection>
        {
            [up] = new(AnalogStick.CirclePad, 0, -1),
            [down] = new(AnalogStick.CirclePad, 0, 1),
            [leftKey] = new(AnalogStick.CirclePad, -1, 0),
            [right] = new(AnalogStick.CirclePad, 1, 0),
        });
    }

    /// <summary>The pad layout: the left half uses the d-pad, the right half uses the face buttons as the d-pad (North up, South down,
    /// West left, East right). Bumper = A, trigger = B on the same half; Start and Back stay in the middle.</summary>
    public static ControllerMapping Pad(OneHandedSide side) => side == OneHandedSide.Left
        ? new ControllerMapping(new Dictionary<GamepadButton, JoypadButton>
        {
            [GamepadButton.DpadUp] = JoypadButton.Up,
            [GamepadButton.DpadDown] = JoypadButton.Down,
            [GamepadButton.DpadLeft] = JoypadButton.Left,
            [GamepadButton.DpadRight] = JoypadButton.Right,
            [GamepadButton.LeftShoulder] = JoypadButton.A,
            [GamepadButton.LeftTrigger] = JoypadButton.B,
            [GamepadButton.Start] = JoypadButton.Start,
            [GamepadButton.Back] = JoypadButton.Select,
        })
        : new ControllerMapping(new Dictionary<GamepadButton, JoypadButton>
        {
            [GamepadButton.North] = JoypadButton.Up,
            [GamepadButton.South] = JoypadButton.Down,
            [GamepadButton.West] = JoypadButton.Left,
            [GamepadButton.East] = JoypadButton.Right,
            [GamepadButton.RightShoulder] = JoypadButton.A,
            [GamepadButton.RightTrigger] = JoypadButton.B,
            [GamepadButton.Start] = JoypadButton.Start,
            [GamepadButton.Back] = JoypadButton.Select,
        });
}

/// <summary>Task V125-4: "hold to toggle". One press of a face button, shoulder, trigger or d-pad direction switches it on and it stays on
/// until the next press of that button; a new d-pad direction replaces the latched one, so a character keeps walking in one direction.
/// Start and Select stay momentary. A pure state machine: the Player feeds it the buttons held this frame and sends back the result.</summary>
public sealed class ButtonLatch
{
    private static readonly JoypadButton[] Directions = [JoypadButton.Up, JoypadButton.Down, JoypadButton.Left, JoypadButton.Right];

    private static readonly JoypadButton[] Latching =
    [
        JoypadButton.Up, JoypadButton.Down, JoypadButton.Left, JoypadButton.Right,
        JoypadButton.A, JoypadButton.B, JoypadButton.X, JoypadButton.Y,
        JoypadButton.L, JoypadButton.R, JoypadButton.L2, JoypadButton.R2,
    ];

    private readonly HashSet<JoypadButton> latched = [];
    private readonly HashSet<JoypadButton> lastHeld = [];

    public static bool Latches(JoypadButton button) => Latching.Contains(button);

    /// <summary>The buttons that read as pressed this frame: everything latched, plus whatever is held that does not latch.</summary>
    public HashSet<JoypadButton> Step(IReadOnlySet<JoypadButton> held)
    {
        foreach (var button in Latching)
        {
            if (!held.Contains(button) || lastHeld.Contains(button))
            {
                continue;
            }

            if (latched.Remove(button))
            {
                continue;
            }

            if (Directions.Contains(button))
            {
                latched.ExceptWith(Directions);
            }

            latched.Add(button);
        }

        lastHeld.Clear();
        lastHeld.UnionWith(held);
        var result = new HashSet<JoypadButton>(latched);
        result.UnionWith(held.Where(b => !Latches(b)));
        return result;
    }

    /// <summary>Lets go of everything (the pause menu opened, or the game was reloaded).</summary>
    public void Reset()
    {
        latched.Clear();
        lastHeld.Clear();
    }
}
