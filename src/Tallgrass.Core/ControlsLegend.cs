namespace Tallgrass.Core;

/// <summary>One row of the Controls legend: what it does, the keyboard key(s), and the controller button(s) (Pad is empty when there is none).</summary>
public sealed record ControlsLine(string Action, string Keyboard, string Pad);

/// <summary>Task V17-4d5: the keys and buttons for one game, shown from the pause menu's Controls row. The game's own buttons are read from
/// <see cref="KeyboardMapping.For"/> and <see cref="ControllerMapping.DefaultFor(GamepadKind, GameSystem)"/> so the legend cannot drift from what
/// the player really does; the player's own keys (menu, fast-forward, save states, fullscreen) come from <see cref="PlayerShortcuts"/>' fixed list.
/// Controller names are the Xbox ones (South = A, East = B, West = X, North = Y).</summary>
public static class ControlsLegend
{
    public static IReadOnlyList<ControlsLine> For(GameSystem system, bool rewindOn, OneHandedSide? oneHanded = null, bool macroOn = false, bool breakOn = false, HotkeyMap? hotkeys = null)
    {
        var keys = oneHanded is { } side ? OneHandedLayouts.Keys(side, system) : KeyboardMapping.For(system);
        var pad = oneHanded is { } padSide ? OneHandedLayouts.Pad(padSide) : ControllerMapping.DefaultFor(GamepadKind.Xbox, system);
        var lines = new List<ControlsLine>();

        var dpadKeys = JoinKeys(keys, JoypadButton.Up, JoypadButton.Left, JoypadButton.Down, JoypadButton.Right);
        lines.Add(new("D-pad", dpadKeys, oneHanded == OneHandedSide.Right ? "A, B, X, Y buttons" : "D-pad"));
        if (keys.StickKeys.Count > 0)
        {
            lines.Add(new("Circle pad", StickKeysFor(keys, AnalogStick.CirclePad), "Left stick"));
            lines.Add(new("C-stick", StickKeysFor(keys, AnalogStick.CStick), "Right stick"));
        }

        foreach (var (button, label) in ButtonLabels)
        {
            var key = JoinKeys(keys, button);
            var padName = PadNames(pad, button);
            if (key.Length > 0 || padName.Length > 0)
            {
                lines.Add(new(label, key, padName));
            }
        }

        // V200-23b: the player's own keys come from their hotkey map (Settings > Controls); null = the defaults.
        hotkeys ??= new HotkeyMap();
        string Key(HotkeyAction action) => hotkeys.KeyName(action);
        var menuKeys = hotkeys.KeysFor(HotkeyAction.Menu).Count == 0 ? "Esc" : $"Esc, {Key(HotkeyAction.Menu)}";
        var fullscreen = hotkeys.KeysFor(HotkeyAction.Fullscreen).Count == 0 ? "Alt+Enter" : $"{Key(HotkeyAction.Fullscreen)}, Alt+Enter";
        lines.Add(new("Menu", menuKeys, PauseHint.LegendPad));
        lines.Add(new("Fast-forward: hold", Key(HotkeyAction.FastForward), "R stick click"));
        lines.Add(new("Fast-forward: toggle", Key(HotkeyAction.FastForwardToggle), "L stick click"));
        lines.Add(new("Quick save / load", $"{Key(HotkeyAction.QuickSave)} / {Key(HotkeyAction.QuickLoad)}", string.Empty));
        lines.Add(new("Fullscreen", fullscreen, string.Empty));
        if (rewindOn && RewindSupport.Supports(system))
        {
            lines.Add(new("Rewind: hold", Key(HotkeyAction.Rewind), string.Empty));
            lines.Add(new("Save a clip (GIF)", Key(HotkeyAction.Clip), string.Empty));
        }

        if (breakOn)
        {
            lines.Add(new("Snooze break reminder", Key(HotkeyAction.Snooze), string.Empty));
        }

        if (macroOn)
        {
            // V130-1: the macro key (backslash) starts this game's macro and stops it when pressed again; the legend lists it only when a macro is active.
            lines.Add(new("Run macro", Key(HotkeyAction.Macro), string.Empty));
        }

        if (system == GameSystem.NintendoDS)
        {
            lines.Add(new("Screen layout", Key(HotkeyAction.DsLayout), string.Empty));
            lines.Add(new("Swap screens", hotkeys.IsDefault(HotkeyAction.DsSwap) ? "` (left of 1)" : Key(HotkeyAction.DsSwap), string.Empty));
        }

        return lines;
    }

    private static readonly (JoypadButton Button, string Label)[] ButtonLabels =
    [
        (JoypadButton.A, "A"),
        (JoypadButton.B, "B"),
        (JoypadButton.X, "X"),
        (JoypadButton.Y, "Y"),
        (JoypadButton.L, "L"),
        (JoypadButton.R, "R"),
        (JoypadButton.L2, "ZL"),
        (JoypadButton.R2, "ZR"),
        (JoypadButton.Start, "Start"),
        (JoypadButton.Select, "Select"),
    ];

    private static readonly PlayerKey[] ArrowKeys = [PlayerKey.Up, PlayerKey.Left, PlayerKey.Down, PlayerKey.Right];

    /// <summary>The keys bound to these buttons, in the order given (the d-pad's four are one phrase when they are the arrow keys).</summary>
    private static string JoinKeys(KeyboardMapping keys, params JoypadButton[] buttons)
    {
        var found = new List<PlayerKey>();
        foreach (var button in buttons)
        {
            found.AddRange(keys.Bindings.Where(b => b.Value == button).Select(b => b.Key));
        }

        return found.Count == 4 && found.Order().SequenceEqual(ArrowKeys.Order()) ? "Arrow keys" : string.Join(' ', found.Select(KeyName));
    }

    private static string StickKeysFor(KeyboardMapping keys, AnalogStick stick)
    {
        // Up, Left, Down, Right, like the d-pad phrase.
        var found = keys.StickKeys.Where(k => k.Value.Stick == stick)
            .OrderBy(k => k.Value.Y < 0 ? 0 : k.Value.X < 0 ? 1 : k.Value.Y > 0 ? 2 : 3)
            .Select(k => k.Key).ToList();
        return found.Count == 4 && found.Order().SequenceEqual(ArrowKeys.Order()) ? "Arrow keys" : string.Join(' ', found.Select(KeyName));
    }

    private static string PadNames(ControllerMapping pad, JoypadButton button) =>
        string.Join(", ", pad.Bindings.Where(b => b.Value == button).Select(b => PadName(b.Key)));

    private static string KeyName(PlayerKey key) => key switch
    {
        PlayerKey.Num1 => "1",
        PlayerKey.Num2 => "2",
        PlayerKey.Num7 => "7",
        PlayerKey.Num8 => "8",
        PlayerKey.Num9 => "9",
        PlayerKey.Num0 => "0",
        PlayerKey.Backspace => "Backspace",
        _ => key.ToString(),
    };

    private static string PadName(GamepadButton button) => button switch
    {
        GamepadButton.South => "A",
        GamepadButton.East => "B",
        GamepadButton.West => "X",
        GamepadButton.North => "Y",
        GamepadButton.Back => "Back",
        GamepadButton.LeftShoulder => "L bumper",
        GamepadButton.RightShoulder => "R bumper",
        GamepadButton.LeftTrigger => "L trigger",
        GamepadButton.RightTrigger => "R trigger",
        _ => button.ToString(),
    };
}
