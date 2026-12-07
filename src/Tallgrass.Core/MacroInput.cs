namespace Tallgrass.Core;

/// <summary>Task V126-5b: one step of a macro: these buttons are held for this many frames (no buttons = wait).</summary>
public sealed record MacroStep(IReadOnlySet<JoypadButton> Buttons, int Frames);

/// <summary>Task V126-5b: a parsed macro. Written as text: steps separated by spaces or commas; a step is buttons joined by + and an optional
/// :frames (4 when left out), e.g. "A:4 wait:30 Down+A:6"; "wait" or "-" alone presses nothing.</summary>
public sealed record MacroPlan(IReadOnlyList<MacroStep> Steps)
{
    public int TotalFrames => Steps.Sum(s => s.Frames);
}

/// <summary>Task V126-5b: what a macro may be. Runtime only, per game, off by default and a Comfort feature, like auto-fire; a Nuzlocke or a
/// challenge switches it off (it reuses <see cref="TurboRules"/>), because a helper that presses for you has no place in a rules run.</summary>
public static class MacroRules
{
    public const int DefaultFrames = 4;
    public const int MaxSteps = 64;
    public const int MaxTotalFrames = 1800;
    public const int MaxTextLength = 400;
    public const string PausedNote = "The macro is paused while a Nuzlocke or challenge is on.";

    public static bool Allowed(bool nuzlockeActive, bool challengeActive) => TurboRules.Allowed(nuzlockeActive, challengeActive);

    /// <summary>The buttons a macro may press. L2 and R2 (ZL, ZR) only exist on the 3DS.</summary>
    public static bool SupportsButton(JoypadButton button, GameSystem system) => button switch
    {
        JoypadButton.L2 or JoypadButton.R2 => system == GameSystem.Nintendo3DS,
        JoypadButton.X or JoypadButton.Y => system is GameSystem.NintendoDS or GameSystem.Nintendo3DS,
        JoypadButton.L or JoypadButton.R => system is GameSystem.GameBoyAdvance or GameSystem.NintendoDS or GameSystem.Nintendo3DS,
        _ => true,
    };

    private static readonly Dictionary<string, JoypadButton> Names = new(StringComparer.OrdinalIgnoreCase)
    {
        ["A"] = JoypadButton.A,
        ["B"] = JoypadButton.B,
        ["X"] = JoypadButton.X,
        ["Y"] = JoypadButton.Y,
        ["L"] = JoypadButton.L,
        ["R"] = JoypadButton.R,
        ["ZL"] = JoypadButton.L2,
        ["ZR"] = JoypadButton.R2,
        ["Start"] = JoypadButton.Start,
        ["Select"] = JoypadButton.Select,
        ["Up"] = JoypadButton.Up,
        ["Down"] = JoypadButton.Down,
        ["Left"] = JoypadButton.Left,
        ["Right"] = JoypadButton.Right,
    };

    /// <summary>Reads macro text. Empty text is "no macro" (plan null, no error); anything wrong gives a plain sentence for the player.</summary>
    public static (MacroPlan? Plan, string? Error) Parse(string? text, GameSystem system)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return (null, null);
        }

        if (text.Length > MaxTextLength)
        {
            return (null, $"That macro is too long (at most {MaxTextLength} characters).");
        }

        var steps = new List<MacroStep>();
        foreach (var raw in text.Split([' ', ',', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            var colon = raw.IndexOf(':', StringComparison.Ordinal);
            var buttonText = colon < 0 ? raw : raw[..colon];
            var frames = DefaultFrames;
            if (colon >= 0
                && (!int.TryParse(raw[(colon + 1)..], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out frames)
                    || frames < 1 || frames > MaxTotalFrames))
            {
                return (null, $"\"{raw}\": the frames after the colon must be a whole number from 1 to {MaxTotalFrames}.");
            }

            var buttons = new HashSet<JoypadButton>();
            if (!buttonText.Equals("wait", StringComparison.OrdinalIgnoreCase) && buttonText != "-")
            {
                foreach (var name in buttonText.Split('+'))
                {
                    if (!Names.TryGetValue(name, out var button) || !SupportsButton(button, system))
                    {
                        return (null, $"\"{name}\" is not a button this game has. Use A, B, Start, Select, Up, Down, Left, Right (and L, R, X, Y, ZL, ZR where the system has them), or wait.");
                    }

                    buttons.Add(button);
                }
            }

            steps.Add(new MacroStep(buttons, frames));
        }

        if (steps.Count > MaxSteps)
        {
            return (null, $"That macro has {steps.Count} steps (at most {MaxSteps}).");
        }

        var plan = new MacroPlan(steps);
        return plan.TotalFrames > MaxTotalFrames
            ? (null, $"That macro runs {plan.TotalFrames} frames (at most {MaxTotalFrames}, about 30 seconds).")
            : (plan, null);
    }
}

/// <summary>Task V126-5b: runs a <see cref="MacroPlan"/> as a pure state machine, like <see cref="TurboInput"/>. The Player calls
/// <see cref="Toggle"/> when the macro key is pressed (start, or stop if already running) and <see cref="Step"/> once a frame with the
/// buttons held by hand; while it runs the macro's buttons are added to them. A Nuzlocke or challenge stops it and passes the held set through.</summary>
public sealed class MacroInput(MacroPlan plan)
{
    private int stepIndex = -1;
    private int stepFrame;

    public bool Running => stepIndex >= 0;

    /// <summary>How many times the macro has been started (for the play report).</summary>
    public int Starts { get; private set; }

    /// <summary>Key press: starts the macro, or stops it when it is already running.</summary>
    public void Toggle()
    {
        if (Running)
        {
            Reset();
            return;
        }

        stepIndex = 0;
        stepFrame = 0;
        Starts++;
    }

    public HashSet<JoypadButton> Step(IReadOnlySet<JoypadButton> held, bool allowed)
    {
        var result = new HashSet<JoypadButton>(held);
        if (!allowed)
        {
            Reset();
            return result;
        }

        if (!Running)
        {
            return result;
        }

        result.UnionWith(plan.Steps[stepIndex].Buttons);
        stepFrame++;
        if (stepFrame >= plan.Steps[stepIndex].Frames)
        {
            stepFrame = 0;
            stepIndex++;
            if (stepIndex >= plan.Steps.Count)
            {
                Reset();
            }
        }

        return result;
    }

    /// <summary>Stops the macro (the pause menu opened, or the game was reloaded).</summary>
    public void Reset()
    {
        stepIndex = -1;
        stepFrame = 0;
    }
}
