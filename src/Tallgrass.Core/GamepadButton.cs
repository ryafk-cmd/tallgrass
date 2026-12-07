namespace Tallgrass.Core;

/// <summary>
/// Physical gamepad buttons, normalized the way SDL3's SDL_Gamepad API already normalizes them: face
/// buttons are named by their POSITION in the controller's diamond layout (South/East/West/North), not by
/// the label printed on them — SDL reports the same SDL_GAMEPAD_BUTTON_SOUTH id whether that's an Xbox
/// pad's "A", a PlayStation pad's "Cross" or a Switch Pro pad's "B". One set of ids here works for every
/// controller brand; only the DEFAULT mapping from these ids to Tallgrass's own JoypadButton differs per
/// brand (see ControllerMapping.DefaultFor).
/// </summary>
public enum GamepadButton
{
    South,
    East,
    West,
    North,
    Back,
    Start,
    DpadUp,
    DpadDown,
    DpadLeft,
    DpadRight,
    LeftShoulder,
    RightShoulder,

    // Task V13-3: the analog triggers (SDL reports them as axes; PlayerInput counts one as held past half travel).
    LeftTrigger,
    RightTrigger,
}

/// <summary>
/// The controller brands Tallgrass ships a sensible default mapping for (task 1.12). SDL3's
/// SDL_GamepadType enum has finer-grained values (Xbox360/XboxOne, PS3/PS4/PS5, ...); a frontend narrows
/// one of those down to one of these families (or Other, which gets a plain default) before asking
/// ControllerMapping.DefaultFor for a starting point.
/// </summary>
public enum GamepadKind
{
    Other,
    Xbox,
    PlayStation,
    SwitchPro,
}
