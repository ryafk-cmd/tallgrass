using Tallgrass.Core;
using Tallgrass.Player.Libretro;

namespace Tallgrass.Player.Sdl;

/// <summary>
/// Keyboard + gamepad state for the player window (task 1.1). Keyboard state is tracked from SDL key events
/// (so anything that arrives through SDL's event queue counts, real or pushed); gamepads are opened on
/// SDL_EVENT_GAMEPAD_ADDED and read with SDL_GetGamepadButton. Each emulated frame, Apply() ORs the keyboard
/// (KeyboardMapping.For the game's system) and every gamepad into LibretroCore.SetButton for all joypad buttons. A gamepad's
/// mapping (task V1-4) is whatever ControllerProfileStore has saved for its GUID + the current GameSystem, or
/// ControllerMapping.DefaultFor its brand if nothing was ever saved — the same lookup a real relaunch does.
/// </summary>
internal sealed class PlayerInput : IDisposable
{
    private static readonly JoypadButton[] AllButtons = Enum.GetValues<JoypadButton>();
    private readonly bool[] keyDown = new bool[512];
    private readonly Dictionary<uint, Pad> pads = [];
    private readonly KeyboardMapping keyboard;
    private readonly ControllerProfileStore? profiles;
    private readonly GameSystem system;

    private readonly GameSettings? game;
    private readonly Func<PlayerKey, bool> isKeyDown;

    /// <param name="game">Task V120-4: this game's own settings; its controller override (when set) replaces the pad's mapping.</param>
    public PlayerInput(ControllerProfileStore? profiles = null, GameSystem system = GameSystem.Unknown, GameSettings? game = null)
    {
        this.profiles = profiles;
        this.system = system;
        this.game = game;
        keyboard = GameOverrides.EffectiveKeyboard(game, system);
        latch = game?.HoldToToggle == true ? new ButtonLatch() : null;
        isKeyDown = key => keyDown[ScancodeOf(key)];
    }

    private readonly ButtonLatch? latch;

    /// <summary>Task V126-5: this game's auto-fire / hold to run (null when off or in Classic); the Player sets it once at start.</summary>
    public TurboInput? Turbo { get; set; }

    /// <summary>Task V126-5: false while a Nuzlocke or challenge is on; the Player refreshes it every frame.</summary>
    public bool TurboAllowed { get; set; } = true;

    /// <summary>Task V126-5b: this game's macro (null when none is set, in Classic, or the text is not valid); the Player sets it once at start.</summary>
    public MacroInput? Macro { get; set; }

    private sealed record Pad(nint Handle, string Name, GamepadKind Kind, ControllerMapping Mapping);

    public long KeyDownEvents { get; private set; }

    /// <summary>Joypad button presses (rising edges) that came from a gamepad, by button.</summary>
    public Dictionary<JoypadButton, int> GamepadPresses { get; } = [];

    /// <summary>Joypad button presses (rising edges) that came from the keyboard, by button.</summary>
    public Dictionary<JoypadButton, int> KeyboardPresses { get; } = [];

    /// <summary>Task V125-4: frames each button was sent to the core as pressed (after the hold-to-toggle latch), by button.</summary>
    public Dictionary<JoypadButton, int> SentFrames { get; } = [];

    public List<string> GamepadsSeen { get; } = [];

    private uint lastKeyboardMask;
    private uint lastPadMask;
    private uint maskedButtons;
    private readonly HashSet<JoypadButton> heldScratch = [];

    internal static uint Bit(JoypadButton button) => 1u << (int)button;

    /// <summary>Filters out non-gamepad HID devices (microphones, headsets, zero-button dongles) that SDL may surface.</summary>
    public static bool IsUsableGamepad(nint handle) =>
        handle != 0 && Sdl3.SDL_GamepadHasButton(handle, PlayerShortcuts.ButtonSouth);

    public static int ScancodeOf(PlayerKey key) => key switch
    {
        PlayerKey.Up => Sdl3.ScancodeUp,
        PlayerKey.Down => Sdl3.ScancodeDown,
        PlayerKey.Left => Sdl3.ScancodeLeft,
        PlayerKey.Right => Sdl3.ScancodeRight,
        PlayerKey.Z => Sdl3.ScancodeZ,
        PlayerKey.X => Sdl3.ScancodeX,
        PlayerKey.Enter => Sdl3.ScancodeReturn,
        PlayerKey.Backspace => Sdl3.ScancodeBackspace,
        PlayerKey.A => Sdl3.ScancodeA,
        PlayerKey.S => Sdl3.ScancodeS,
        PlayerKey.Q => Sdl3.ScancodeQ,
        PlayerKey.W => Sdl3.ScancodeW,
        PlayerKey.Num1 => 30,
        PlayerKey.Num2 => 31,
        PlayerKey.T => 23,
        PlayerKey.F => 9,
        PlayerKey.G => 10,
        PlayerKey.H => 11,
        PlayerKey.I => 12,
        PlayerKey.J => 13,
        PlayerKey.K => 14,
        PlayerKey.L => 15,
        PlayerKey.B => 5,
        PlayerKey.C => 6,
        PlayerKey.D => 7,
        PlayerKey.E => 8,
        PlayerKey.M => 16,
        PlayerKey.N => 17,
        PlayerKey.O => 18,
        PlayerKey.U => 24,
        PlayerKey.V => 25,
        PlayerKey.Num7 => 36,
        PlayerKey.Num8 => 37,
        PlayerKey.Num9 => 38,
        PlayerKey.Num0 => 39,
        _ => throw new ArgumentOutOfRangeException(nameof(key)),
    };

    /// <summary>SDL_GamepadButton value for each of our position-named buttons (SDL_gamepad.h order).</summary>
    public static int SdlButtonOf(GamepadButton button) => button switch
    {
        GamepadButton.South => 0,
        GamepadButton.East => 1,
        GamepadButton.West => 2,
        GamepadButton.North => 3,
        GamepadButton.Back => 4,
        GamepadButton.Start => 6,
        GamepadButton.LeftShoulder => 9,
        GamepadButton.RightShoulder => 10,
        GamepadButton.DpadUp => 11,
        GamepadButton.DpadDown => 12,
        GamepadButton.DpadLeft => 13,
        GamepadButton.DpadRight => 14,
        GamepadButton.LeftTrigger or GamepadButton.RightTrigger => -1, // axes, not buttons: see IsDown
        _ => throw new ArgumentOutOfRangeException(nameof(button)),
    };

    /// <summary>Whether a physical button is held; the triggers (task V13-3, ZL / ZR) count past half travel.</summary>
    public static bool IsDown(nint pad, GamepadButton button) => button switch
    {
        GamepadButton.LeftTrigger => Sdl3.SDL_GetGamepadAxis(pad, Sdl3.GamepadAxisLeftTrigger) >= StickInput.TriggerPressed,
        GamepadButton.RightTrigger => Sdl3.SDL_GetGamepadAxis(pad, Sdl3.GamepadAxisRightTrigger) >= StickInput.TriggerPressed,
        _ => Sdl3.SDL_GetGamepadButton(pad, SdlButtonOf(button)),
    };

    /// <summary>Narrows SDL_GamepadType (SDL_gamepad.h) to the brand families ControllerMapping knows.</summary>
    public static GamepadKind KindOf(int sdlGamepadType) => sdlGamepadType switch
    {
        2 or 3 => GamepadKind.Xbox,                // XBOX360, XBOXONE
        4 or 5 or 6 => GamepadKind.PlayStation,     // PS3, PS4, PS5
        7 or 10 => GamepadKind.SwitchPro,           // NINTENDO_SWITCH_PRO, JOYCON_PAIR (same A/B layout)
        _ => GamepadKind.Other,
    };

    /// <summary>Handles one SDL event; returns false if it wasn't an input event.</summary>
    public bool Handle(in Sdl3.Event e)
    {
        switch (e.Type)
        {
            case Sdl3.EventKeyDown or Sdl3.EventKeyUp:
                if (e.KeyScancode is >= 0 and < 512)
                {
                    var down = e.Type == Sdl3.EventKeyDown;
                    if (down && e.KeyRepeat == 0)
                    {
                        KeyDownEvents++;
                    }

                    keyDown[e.KeyScancode] = down;
                }

                return true;
            case Sdl3.EventGamepadAdded:
                if (!pads.ContainsKey(e.GamepadWhich) && Sdl3.SDL_IsGamepad(e.GamepadWhich))
                {
                    var handle = Sdl3.SDL_OpenGamepad(e.GamepadWhich);
                    if (handle != 0)
                    {
                        if (!IsUsableGamepad(handle))
                        {
                            Sdl3.SDL_CloseGamepad(handle);
                            return true;
                        }

                        var kind = KindOf(Sdl3.SDL_GetGamepadType(handle));
                        var name = Sdl3.GetGamepadName(handle);
                        var deviceKey = Sdl3.SDL_GetGamepadGUIDForID(e.GamepadWhich).ToString("N");
                        var mapping = profiles?.GetMapping(deviceKey, system, kind) ?? ControllerMapping.DefaultFor(kind, system);
                        if (game is not null)
                        {
                            mapping = GameOverrides.EffectiveMapping(mapping, game, system);
                        }

                        pads[e.GamepadWhich] = new Pad(handle, name, kind, mapping);
                        GamepadsSeen.Add($"{name} ({kind})");
                    }
                }

                return true;
            case Sdl3.EventGamepadRemoved:
                if (pads.Remove(e.GamepadWhich, out var pad))
                {
                    Sdl3.SDL_CloseGamepad(pad.Handle);
                }

                return true;
            default:
                return false;
        }
    }

    public int OpenGamepads => pads.Count;

    /// <summary>Task V1-13: after the pause menu closes, a key still held from the menu (Enter to pick Resume) must not
    /// reach the game as a press: every joypad button held right now stays off until it has been released once.</summary>
    public void MaskHeldUntilReleased()
    {
        SampleMasks(out var fromKeyboard, out var fromPad);
        maskedButtons |= fromKeyboard | fromPad;
        latch?.Reset();
        Turbo?.Reset();
        Macro?.Reset();
    }

    /// <summary>Forgets a key that was used for a window shortcut (Alt+Enter) so the game never sees its joypad meaning.</summary>
    public void ReleaseKey(int scancode)
    {
        if (scancode is >= 0 and < 512)
        {
            keyDown[scancode] = false;
        }
    }

    private void SampleMasks(out uint fromKeyboard, out uint fromPad)
    {
        fromKeyboard = 0;
        foreach (var (key, action) in keyboard.Bindings)
        {
            if (keyDown[ScancodeOf(key)])
            {
                fromKeyboard |= Bit(action);
            }
        }

        fromPad = 0;
        foreach (var pad in pads.Values)
        {
            foreach (var (button, action) in pad.Mapping.Bindings)
            {
                if (IsDown(pad.Handle, button))
                {
                    fromPad |= Bit(action);
                }
            }
        }
    }

    /// <summary>The device ids of the connected pads, in the order <see cref="SampleEach"/> lists them.</summary>
    public List<uint> PadIds() => [.. pads.Keys.OrderBy(k => k)];

    /// <summary>Task V116-3: the name of a connected pad (the couch seat overlay), or null when that device is gone.</summary>
    public string? PadName(uint id) => pads.TryGetValue(id, out var pad) ? pad.Name : null;

    /// <summary>Task V16-2, the link window: the keyboard's buttons, and each pad's in the order they were connected
    /// (pad 1 plays the left game, pad 2 the right one).</summary>
    public (HashSet<JoypadButton> Keyboard, List<HashSet<JoypadButton>> Pads) SampleEach()
    {
        var keys = new HashSet<JoypadButton>();
        foreach (var (key, action) in keyboard.Bindings)
        {
            if (keyDown[ScancodeOf(key)])
            {
                keys.Add(action);
            }
        }

        var each = new List<HashSet<JoypadButton>>();
        foreach (var pad in pads.OrderBy(p => p.Key).Select(p => p.Value))
        {
            var held = new HashSet<JoypadButton>();
            foreach (var (button, action) in pad.Mapping.Bindings)
            {
                if (IsDown(pad.Handle, button))
                {
                    held.Add(action);
                }
            }

            each.Add(held);
        }

        return (keys, each);
    }

    /// <summary>Computes the next frame's sent joypad bitmask (masking, rising-edge counts, latch, turbo, macro) without allocating per frame.</summary>
    internal uint StepInput()
    {
        SampleMasks(out var fromKeyboard, out var fromPad);
        if (maskedButtons != 0)
        {
            maskedButtons &= fromKeyboard | fromPad;
            fromKeyboard &= ~maskedButtons;
            fromPad &= ~maskedButtons;
        }

        CountRisingEdges(fromKeyboard, ref lastKeyboardMask, KeyboardPresses);
        CountRisingEdges(fromPad, ref lastPadMask, GamepadPresses);

        // Task V125-4: hold to toggle turns the held set into the latched one (presses are still counted above, as pressed).
        var sentMask = fromKeyboard | fromPad;
        if (latch is not null || Turbo is not null || Macro is not null)
        {
            heldScratch.Clear();
            if (sentMask != 0)
            {
                foreach (var button in AllButtons)
                {
                    if ((sentMask & Bit(button)) != 0)
                    {
                        heldScratch.Add(button);
                    }
                }
            }

            var sent = latch is null ? heldScratch : latch.Step(heldScratch);
            if (Turbo is not null)
            {
                // Task V126-5: auto-fire and hold to run come after the latch, so a latched A fires too; a Nuzlocke or challenge passes the set through.
                sent = Turbo.Step(sent, TurboAllowed);
            }

            if (Macro is not null)
            {
                // Task V126-5b: the macro's buttons are added last; a Nuzlocke or challenge stops it and passes the set through.
                sent = Macro.Step(sent, TurboAllowed);
            }

            sentMask = 0;
            foreach (var button in sent)
            {
                sentMask |= Bit(button);
            }
        }

        if (sentMask != 0)
        {
            foreach (var button in AllButtons)
            {
                if ((sentMask & Bit(button)) != 0)
                {
                    SentFrames[button] = SentFrames.GetValueOrDefault(button) + 1;
                }
            }
        }

        return sentMask;
    }

    /// <summary>Pushes the combined keyboard + gamepad state into the core for the next Run().</summary>
    public void Apply(LibretroCore core)
    {
        var sentMask = StepInput();
        foreach (var button in AllButtons)
        {
            core.SetButton(button, (sentMask & Bit(button)) != 0);
        }

        if (system == GameSystem.Nintendo3DS)
        {
            ApplySticks(core);
        }
    }

    /// <summary>The last circle pad / C-stick values sent to the core (for the play report).</summary>
    public (short X, short Y) CirclePad { get; private set; }

    /// <summary>Frames on which the circle pad was pushed off centre.</summary>
    public long CirclePadFrames { get; private set; }

    /// <summary>Task V13-3: the circle pad and C-stick from the arrow / IJKL keys and every pad's two sticks.</summary>
    private void ApplySticks(LibretroCore core)
    {
        foreach (var stick in (ReadOnlySpan<AnalogStick>)[AnalogStick.CirclePad, AnalogStick.CStick])
        {
            var value = keyboard.StickFrom(stick, isKeyDown);
            foreach (var pad in pads.Values)
            {
                var (ax, ay) = stick == AnalogStick.CirclePad ? (Sdl3.GamepadAxisLeftX, Sdl3.GamepadAxisLeftY) : (Sdl3.GamepadAxisRightX, Sdl3.GamepadAxisRightY);
                value = StickInput.Merge(value, StickInput.FromAxes(Sdl3.SDL_GetGamepadAxis(pad.Handle, ax), Sdl3.SDL_GetGamepadAxis(pad.Handle, ay)));
            }

            core.SetAnalog(stick, value.X, value.Y);
            if (stick == AnalogStick.CirclePad)
            {
                CirclePad = value;
                CirclePadFrames += value == default ? 0 : 1;
            }
        }
    }

    private static void CountRisingEdges(uint now, ref uint last, Dictionary<JoypadButton, int> counts)
    {
        var rising = now & ~last;
        if (rising != 0)
        {
            foreach (var b in AllButtons)
            {
                if ((rising & Bit(b)) != 0)
                {
                    counts[b] = counts.GetValueOrDefault(b) + 1;
                }
            }
        }

        last = now;
    }

    private bool rumbled;

    /// <summary>Task V200-23b: pads that said no to rumble (no motors), named once each for the report.</summary>
    public List<string> RumbleRefused { get; } = [];

    /// <summary>Task V200-23b: sends the game's rumble to every open pad (all pads play port 0); returns how many took it.</summary>
    public int Rumble(RumbleOutput output)
    {
        var took = 0;
        foreach (var pad in pads.Values)
        {
            rumbled = true;
            if (Sdl3.SDL_RumbleGamepad(pad.Handle, output.Low, output.High, output.DurationMs))
            {
                took++;
            }
            else if (!RumbleRefused.Contains(pad.Name))
            {
                RumbleRefused.Add(pad.Name);
            }
        }

        return took;
    }

    public void Dispose()
    {
        foreach (var pad in pads.Values)
        {
            if (rumbled)
            {
                _ = Sdl3.SDL_RumbleGamepad(pad.Handle, 0, 0, 0); // V200-23b: never leave a motor running on exit
            }

            Sdl3.SDL_CloseGamepad(pad.Handle);
        }

        pads.Clear();
    }
}
