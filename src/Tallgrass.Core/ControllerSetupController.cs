namespace Tallgrass.Core;

/// <summary>
/// Drives the interactive "press a button for each action" flow of a controller setup screen (task 1.12),
/// independent of any UI: presents one JoypadButton action at a time to bind, records whatever physical
/// GamepadButton the caller reports as pressed, and produces the finished mapping. A real setup screen
/// just needs to show CurrentPrompt and call OnButtonPressed as the player acts — testable headlessly with
/// simulated button presses, no SDL3 or a real gamepad needed (those need task 1.1's player-loop wiring).
/// </summary>
public sealed class ControllerSetupController
{
    private static readonly JoypadButton[] BasePrompts =
    [
        JoypadButton.Up, JoypadButton.Down, JoypadButton.Left, JoypadButton.Right,
        JoypadButton.A, JoypadButton.B, JoypadButton.Start, JoypadButton.Select,
    ];

    private readonly JoypadButton[] _promptOrder;
    private readonly Dictionary<GamepadButton, JoypadButton> _bound = [];
    private int _index;

    /// <summary>Task D1-3: GBA also asks for L and R; DS asks for X, Y, L and R too. Game Boy / Color (and the
    /// default) ask for the 8 buttons they have.</summary>
    public static IReadOnlyList<JoypadButton> PromptsFor(GameSystem system) => system switch
    {
        GameSystem.GameBoyAdvance => [.. BasePrompts, JoypadButton.L, JoypadButton.R],
        GameSystem.NintendoDS => [.. BasePrompts, JoypadButton.X, JoypadButton.Y, JoypadButton.L, JoypadButton.R],
        GameSystem.Nintendo3DS => [.. BasePrompts, JoypadButton.X, JoypadButton.Y, JoypadButton.L, JoypadButton.R, JoypadButton.L2, JoypadButton.R2],
        _ => BasePrompts,
    };

    public ControllerSetupController(ControllerMapping? startFrom = null, GameSystem system = GameSystem.Unknown)
    {
        _promptOrder = [.. PromptsFor(system)];
        if (startFrom is null)
        {
            return;
        }

        foreach (var (physical, action) in startFrom.Bindings)
        {
            _bound[physical] = action;
        }
    }

    /// <summary>The action the setup screen should currently ask the player to press a button for, or
    /// null once every action in PromptsFor(system) has been bound.</summary>
    public JoypadButton? CurrentPrompt => _index < _promptOrder.Length ? _promptOrder[_index] : null;

    /// <summary>The name printed on the console for a prompt (task V13-3: L2 / R2 are the 3DS's ZL / ZR).</summary>
    public static string PromptLabel(JoypadButton? prompt) => prompt switch
    {
        JoypadButton.L2 => "ZL",
        JoypadButton.R2 => "ZR",
        null => "",
        { } b => b.ToString(),
    };

    public bool IsComplete => _index >= _promptOrder.Length;

    /// <summary>Binds the current prompt's action to the physical button just pressed, dropping any
    /// earlier binding of that same action (so no action ever keeps two physical buttons, and pressing the
    /// same physical button again simply moves it to the new action), then advances. No-ops once complete.</summary>
    public void OnButtonPressed(GamepadButton physical)
    {
        var prompt = CurrentPrompt;
        if (prompt is null)
        {
            return;
        }

        foreach (var stalePhysical in _bound.Where(kv => kv.Value == prompt.Value).Select(kv => kv.Key).ToList())
        {
            _bound.Remove(stalePhysical);
        }

        _bound[physical] = prompt.Value;
        _index++;
    }

    /// <summary>Leaves the current action's binding as it was (from startFrom, or unbound) and advances.</summary>
    public void SkipCurrent()
    {
        if (!IsComplete)
        {
            _index++;
        }
    }

    public ControllerMapping BuildMapping() => new(_bound);
}
