namespace Tallgrass.Core;

/// <summary>Task V200-23b: a save-state key saves or loads.</summary>
public enum StateKeyKind
{
    Save,
    Load,
}

/// <summary>
/// What the player window's non-game keys and controller buttons mean (task V1-13), as plain numbers so the
/// mapping is testable without SDL. Scancodes are SDL3's (USB HID usage ids); gamepad buttons are SDL_GamepadButton
/// values, which name buttons by position (south = the bottom face button), so one table covers every brand.
/// </summary>
public static class PlayerShortcuts
{
    public const int ScancodeZ = 29;
    public const int ScancodeX = 27;
    public const int ScancodeR = 21;
    public const int ScancodeN = 17;
    public const int ScancodeReturn = 40;
    public const int ScancodeEscape = 41;
    public const int ScancodeBackspace = 42;
    public const int ScancodeTab = 43;
    public const int ScancodeSpace = 44;
    public const int ScancodeF11 = 68;
    public const int ScancodeF12 = 69;
    public const int ScancodeGrave = 53;
    public const int ScancodeRight = 79;
    public const int ScancodeLeft = 80;
    public const int ScancodeDown = 81;
    public const int ScancodeUp = 82;

    public const int ButtonSouth = 0;
    public const int ButtonEast = 1;
    public const int ButtonGuide = 5;
    public const int ButtonLeftStick = 7;
    public const int ButtonRightStick = 8;
    public const int ButtonDpadUp = 11;
    public const int ButtonDpadDown = 12;
    public const int ButtonDpadLeft = 13;
    public const int ButtonDpadRight = 14;

    /// <summary>Keyboard: opens the pause menu (and closes it again).</summary>
    public static bool OpensMenu(int scancode) => scancode == ScancodeEscape;

    /// <summary>Keyboard: hold to fast-forward.</summary>
    public static bool IsFastForwardHold(int scancode) => scancode == ScancodeTab;

    /// <summary>Keyboard (task V17-4d4): hold R to rewind, when the Rewind setting is on. The game's own keys are Z, X, Enter, Backspace and the arrows, so R is free.</summary>
    public static bool IsRewindHold(int scancode) => scancode == ScancodeR;

    /// <summary>Keyboard (task V131-2): N snoozes the break reminder while it shows. None of the game keys is N.</summary>
    public static bool IsSnoozeBreak(int scancode) => scancode == ScancodeN;

    public const int ScancodeC = 6;

    /// <summary>Keyboard (task V131-3): C saves the last seconds as a GIF clip, when the Rewind setting is on. The game's own keys are Z, X, A, S, Q, W, Enter, Backspace and the arrows; F1 to F10 are the Player's save-state keys (the first cut used F3, which is save slot 2, and was caught in review).</summary>
    public static bool SavesClip(int scancode) => scancode == ScancodeC;

    /// <summary>Keyboard: press to switch fast-forward on or off.</summary>
    public static bool IsFastForwardToggle(int scancode) => scancode == ScancodeSpace;

    /// <summary>Keyboard: F11 toggles fullscreen; Alt+Enter does too (pass whether an Alt key is down).</summary>
    public static bool TogglesFullscreen(int scancode, bool altDown) => scancode == ScancodeF11 || (altDown && scancode == ScancodeReturn);

    /// <summary>Keyboard, DS games (task D1-3): F12 steps to the next screen layout.</summary>
    public static bool CyclesDsLayout(int scancode) => scancode == ScancodeF12;

    /// <summary>Keyboard, Gen 1-3 games with the shiny hunt's Quick reset on (task V14-4b): F12 (the DS layout key on DS games, which have no hunt) resets the game.</summary>
    public static bool QuickResets(int scancode) => scancode == ScancodeF12;

    /// <summary>Keyboard, DS games (task D1-3): the key left of 1 (` on US keyboards) swaps the two screens.</summary>
    public static bool SwapsDsScreens(int scancode) => scancode == ScancodeGrave;

    /// <summary>Controller: the Guide button opens the pause menu (the face buttons and Start/Select belong to the game).</summary>
    public static bool PadOpensMenu(int sdlButton) => sdlButton == ButtonGuide;

    /// <summary>Controller: hold the right stick click to fast-forward.</summary>
    public static bool PadIsFastForwardHold(int sdlButton) => sdlButton == ButtonRightStick;

    /// <summary>Controller: click the left stick to switch fast-forward on or off.</summary>
    public static bool PadIsFastForwardToggle(int sdlButton) => sdlButton == ButtonLeftStick;

    public const int ScancodeP = 19;
    public const int ScancodeLeftBracket = 47;
    public const int ScancodeRightBracket = 48;

    public const int ScancodeBackslash = 49;

    /// <summary>The key left of Z on ISO keyboards (UK, German); it prints \ there, so it runs the macro too.</summary>
    public const int ScancodeNonUsBackslash = 100;

    /// <summary>Keyboard (task V126-5b): \ starts the game's macro, or stops it while it runs. No game layout uses that key.</summary>
    public static bool RunsMacro(int scancode) => scancode is ScancodeBackslash or ScancodeNonUsBackslash;

    /// <summary>Keyboard (task LF3-6): P collapses or expands the HUD rail. The game's own keys never include P.</summary>
    public static bool TogglesHudRail(int scancode) => scancode == ScancodeP;

    /// <summary>Keyboard (task LF3-6): [ and ] step the HUD rail to the previous or next tab (-1, +1); 0 for any other key.</summary>
    public static int HudTabStep(int scancode) => scancode switch
    {
        ScancodeLeftBracket => -1,
        ScancodeRightBracket => 1,
        _ => 0,
    };

    /// <summary>Controller (task LF3-6): clicking both sticks together collapses or expands the HUD rail (each click alone is fast-forward).</summary>
    public static bool PadTogglesHudRail(bool leftStickDown, bool rightStickDown) => leftStickDown && rightStickDown;

    /// <summary>Task V200-23b: what a save-state key does, as (Save or Load, slot), or null for any other key. Quick save
    /// and quick load follow the hotkey map (F5 and F9 by default; a moved one frees its F key); the numbered slot keys stay
    /// fixed: F1-F4 save slot 0-3, F6-F8 load slot 0-2, F10 loads slot 3.</summary>
    public static (StateKeyKind Kind, int Slot)? StateKey(int scancode, HotkeyMap hotkeys)
    {
        if (hotkeys.Is(HotkeyAction.QuickSave, scancode))
        {
            return (StateKeyKind.Save, SaveStateManager.QuickSlot);
        }

        if (hotkeys.Is(HotkeyAction.QuickLoad, scancode))
        {
            return (StateKeyKind.Load, SaveStateManager.QuickSlot);
        }

        return scancode switch
        {
            58 => (StateKeyKind.Save, 0),
            59 => (StateKeyKind.Save, 1),
            60 => (StateKeyKind.Save, 2),
            61 => (StateKeyKind.Save, 3),
            63 => (StateKeyKind.Load, 0),
            64 => (StateKeyKind.Load, 1),
            65 => (StateKeyKind.Load, 2),
            67 => (StateKeyKind.Load, 3),
            _ => null,
        };
    }

    /// <summary>Keyboard while the menu is open: arrows move, Enter/Z choose, Escape/X/Backspace go back.</summary>
    public static MenuInput? MenuInputForKey(int scancode) => scancode switch
    {
        ScancodeUp => MenuInput.Up,
        ScancodeDown => MenuInput.Down,
        ScancodeLeft => MenuInput.Left,
        ScancodeRight => MenuInput.Right,
        ScancodeReturn or ScancodeZ => MenuInput.Accept,
        ScancodeEscape or ScancodeX or ScancodeBackspace => MenuInput.Back,
        _ => null,
    };

    /// <summary>Controller while the menu is open: D-pad moves, south (A on Xbox) chooses, east or Guide goes back.</summary>
    public static MenuInput? MenuInputForPadButton(int sdlButton) => sdlButton switch
    {
        ButtonDpadUp => MenuInput.Up,
        ButtonDpadDown => MenuInput.Down,
        ButtonDpadLeft => MenuInput.Left,
        ButtonDpadRight => MenuInput.Right,
        ButtonSouth => MenuInput.Accept,
        ButtonEast or ButtonGuide => MenuInput.Back,
        _ => null,
    };
}
