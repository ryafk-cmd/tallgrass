namespace Tallgrass.Core;

/// <summary>Task V126-5: which buttons fire again and again while they are held.</summary>
public enum TurboChoice
{
    Off,
    A,
    B,
    AAndB,
}

/// <summary>Task V126-5: the rules for the grinding helpers (auto-fire and hold to run). They are runtime only, per game, off by default and
/// Comfort features; a Nuzlocke or a challenge switches them off, because a helper that presses for you has no place in a rules run.</summary>
public static class TurboRules
{
    public const string PausedNote = "Auto-fire and hold to run are paused while a Nuzlocke or challenge is on.";

    public static bool Allowed(bool nuzlockeActive, bool challengeActive) => !nuzlockeActive && !challengeActive;

    public static string Label(TurboChoice choice) => choice switch
    {
        TurboChoice.A => "A",
        TurboChoice.B => "B",
        TurboChoice.AAndB => "A and B",
        _ => "Off",
    };

    /// <summary>Hold to run sends B for you; on a Game Boy or Game Boy Color game B does not run, so only GBA, DS and 3DS games offer it.</summary>
    public static bool SupportsRun(GameSystem system) => system is GameSystem.GameBoyAdvance or GameSystem.NintendoDS or GameSystem.Nintendo3DS;
}

/// <summary>Task V126-5: auto-fire and hold to run as a pure state machine, like <see cref="ButtonLatch"/>. The Player feeds it the buttons
/// held this frame and sends back the result. Auto-fire: a held A (or B) is sent for <see cref="OnFrames"/> frames, left off for
/// <see cref="OffFrames"/>, and so on from the first frame of the press, so a single tap still counts. Hold to run: after a direction has been
/// held for <see cref="RunDelayFrames"/> frames in a row, B is sent as well (a short tap that only turns the character or moves a menu cursor
/// stays a plain tap); letting go of the direction lets go of B.</summary>
public sealed class TurboInput(TurboChoice turbo, bool holdToRun)
{
    public const int OnFrames = 2;
    public const int OffFrames = 2;
    public const int RunDelayFrames = 10;

    private static readonly JoypadButton[] Directions = [JoypadButton.Up, JoypadButton.Down, JoypadButton.Left, JoypadButton.Right];

    private readonly Dictionary<JoypadButton, int> heldFrames = [];
    private int directionFrames;

    public bool Enabled => turbo != TurboChoice.Off || holdToRun;

    /// <summary>True when auto-fire covers this button.</summary>
    public bool Fires(JoypadButton button) =>
        (button == JoypadButton.A && turbo is TurboChoice.A or TurboChoice.AAndB) || (button == JoypadButton.B && turbo is TurboChoice.B or TurboChoice.AAndB);

    /// <summary>The buttons that read as pressed this frame. When <paramref name="allowed"/> is false (a Nuzlocke or challenge is on) the held set
    /// passes through untouched and the counters start over.</summary>
    public HashSet<JoypadButton> Step(IReadOnlySet<JoypadButton> held, bool allowed)
    {
        if (!allowed || !Enabled)
        {
            Reset();
            return new HashSet<JoypadButton>(held);
        }

        var result = new HashSet<JoypadButton>(held);
        foreach (var button in new[] { JoypadButton.A, JoypadButton.B })
        {
            if (!Fires(button))
            {
                continue;
            }

            if (!held.Contains(button))
            {
                heldFrames.Remove(button);
                continue;
            }

            var frame = heldFrames.GetValueOrDefault(button);
            heldFrames[button] = frame + 1;
            if (frame % (OnFrames + OffFrames) >= OnFrames)
            {
                result.Remove(button);
            }
        }

        if (holdToRun)
        {
            directionFrames = Directions.Any(held.Contains) ? directionFrames + 1 : 0;
            if (directionFrames > RunDelayFrames)
            {
                result.Add(JoypadButton.B);
            }
        }

        return result;
    }

    /// <summary>Starts every counter over (the pause menu opened, or the game was reloaded).</summary>
    public void Reset()
    {
        heldFrames.Clear();
        directionFrames = 0;
    }
}
