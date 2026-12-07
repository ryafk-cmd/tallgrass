using System.Globalization;
using Tallgrass.Core;

namespace Tallgrass.Player.Sdl;

/// <summary>
/// Verification aid for `--play --script` (V1-2), not a player feature. Runs the same scripted-input DSL as
/// --debug-run (wait / press / snap / sram, e.g. tools/spike-b-input.txt) plus `resize:WxH` and (DS) `touch:X:Y:frames`, but delivers
/// every press through the real input path instead of calling SetButton directly: as SDL key events pushed
/// onto SDL's event queue (keyboard mode, mapped back through KeyboardMapping.Default) or as button changes on
/// an SDL virtual gamepad (gamepad mode, mapped back through ControllerMapping). Steps fire at exact emulated
/// frame numbers, so a run is frame-for-frame the same as --debug-run with the same script.
/// </summary>
internal sealed class ScriptedInput : IDisposable
{
    public enum Kind { KeyDown, KeyUp, Snap, Sram, Resize, FKeyDown, FKeyUp, TouchDown, TouchUp, Live, Ram, Until, Label, PadDown, PadUp }

    /// <summary>V200-23b: the joystick id the script's pad events carry (no real pad gets it).</summary>
    public const uint ScriptPadId = 0x7A110000;

    public readonly record struct Step(long Frame, Kind What, JoypadButton Button, string Arg);

    private readonly List<Step> steps = [];
    private readonly bool useGamepad;
    private readonly GameSystem system;
    private readonly OneHandedSide? oneHanded; // V125-4: presses go through the one-handed layout when the game chose one
    private readonly long baseEnd;
    private int next;
    private long shift;
    private long untilWaited;
    private uint virtualId;
    private nint virtualJoystick;

    public ScriptedInput(string script, bool useGamepad, GameSystem system = GameSystem.Unknown, OneHandedSide? oneHanded = null)
    {
        this.oneHanded = oneHanded;
        this.useGamepad = useGamepad;
        this.system = system;
        long frame = 0;
        foreach (var raw in script.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var p = raw.Split(':');
            switch (p[0])
            {
                case "wait":
                    frame += int.Parse(p[1], CultureInfo.InvariantCulture);
                    break;
                case "press":
                    // press:A:6 holds one button; press:L+R+Start+Select:6 holds a chord (DS-RST soft reset).
                    var hold = int.Parse(p[2], CultureInfo.InvariantCulture);
                    var chord = p[1].Split('+').Select(Enum.Parse<JoypadButton>).ToArray();
                    foreach (var button in chord)
                    {
                        steps.Add(new Step(frame, Kind.KeyDown, button, ""));
                    }

                    foreach (var button in chord)
                    {
                        steps.Add(new Step(frame + hold, Kind.KeyUp, button, ""));
                    }

                    frame += hold + 1;
                    break;
                case "snap":
                    steps.Add(new Step(frame, Kind.Snap, default, p[1]));
                    break;
                case "sram":
                    steps.Add(new Step(frame, Kind.Sram, default, p[1]));
                    break;
                case "live":
                    steps.Add(new Step(frame, Kind.Live, default, p[1]));
                    break;
                case "ram":
                    steps.Add(new Step(frame, Kind.Ram, default, p[1]));
                    break;
                case "resize":
                    steps.Add(new Step(frame, Kind.Resize, default, p[1]));
                    break;
                case "label":
                    steps.Add(new Step(frame, Kind.Label, default, p[1]));
                    break;
                case "until":
                    // V118-3b: until:X:Y:RRGGBB:maxFrames holds the script until core-frame pixel (X, Y) has that colour
                    // (or maxFrames pass); every later step moves back by the frames waited. With a 6th part,
                    // until:X:Y:RRGGBB:maxFrames:name jumps forward to label:name when met and goes on with the next step on timeout.
                    // "!RRGGBB" waits for any other colour.
                    var untilArg = string.Join(';', p[1..]);
                    ParseUntil(untilArg);
                    steps.Add(new Step(frame, Kind.Until, default, untilArg));
                    break;
                case "touch":
                    // Task D1-3: touch:X:Y:frames holds the stylus on DS touch-screen pixel (X, Y). The player turns
                    // it into real SDL mouse events at wherever that pixel is in the window right now.
                    var tHold = int.Parse(p[3], CultureInfo.InvariantCulture);
                    steps.Add(new Step(frame, Kind.TouchDown, default, p[1] + ";" + p[2]));
                    steps.Add(new Step(frame + tHold, Kind.TouchUp, default, p[1] + ";" + p[2]));
                    frame += tHold + 1;
                    break;
                case "pad":
                    // V200-23b: pad:Start+Back:40 pushes SDL gamepad button events from a made-up pad id (the pad chord check).
                    // Only the session's shortcut code sees them: PlayerInput samples real pad handles, so the game never does.
                    var padHold = int.Parse(p[2], CultureInfo.InvariantCulture);
                    var padButtons = p[1].Split('+').Select(PadButtonOf).ToArray();
                    foreach (var b in padButtons)
                    {
                        steps.Add(new Step(frame, Kind.PadDown, default, b.ToString(CultureInfo.InvariantCulture)));
                    }

                    foreach (var b in padButtons)
                    {
                        steps.Add(new Step(frame + padHold, Kind.PadUp, default, b.ToString(CultureInfo.InvariantCulture)));
                    }

                    frame += padHold + 1;
                    break;
                case "fkey" or "key":
                    // Verification only (task V1-3, widened in V1-13): pushes a real scancode (F1-F11, Esc, Tab, Space, Enter,
                    // arrows), always via keyboard: these are session and menu keys, so gamepad mode doesn't apply.
                    var scancode = FScancodeOf(p[1]);
                    var fHold = int.Parse(p[2], CultureInfo.InvariantCulture);
                    steps.Add(new Step(frame, Kind.FKeyDown, default, scancode.ToString(CultureInfo.InvariantCulture)));
                    steps.Add(new Step(frame + fHold, Kind.FKeyUp, default, scancode.ToString(CultureInfo.InvariantCulture)));
                    frame += fHold + 1;
                    break;
                default:
                    throw new FormatException("unknown script step: " + raw);
            }
        }

        for (var i = 0; i < steps.Count; i++)
        {
            if (steps[i].What == Kind.Until && ParseUntil(steps[i].Arg).Label is { } label
                && steps.FindIndex(i, s => s.What == Kind.Label && s.Arg == label) < 0)
            {
                throw new FormatException("until jumps to a missing (or earlier) label: " + label);
            }
        }

        baseEnd = frame;
    }

    /// <summary>Emulated frame count at which the script has nothing left to do (moves back while an until step waits).</summary>
    public long EndFrame => baseEnd + shift;

    /// <summary>One line per until step: "until X;Y;RRGGBB;max met|timeout @ frame F after N frames".</summary>
    public List<string> UntilLog { get; } = [];

    public bool Finished => next >= steps.Count;

    public string Mode => useGamepad ? "virtual SDL gamepad" : "SDL key events";

    /// <summary>Gamepad mode: attach an SDL virtual gamepad (SDL_JOYSTICK_TYPE_GAMEPAD, buttons 0..14 in
    /// SDL_GamepadButton order). It then arrives as a normal SDL_EVENT_GAMEPAD_ADDED and PlayerInput opens it
    /// like any real pad.</summary>
    public unsafe void AttachVirtualGamepad()
    {
        if (!useGamepad)
        {
            return;
        }

        var name = System.Runtime.InteropServices.Marshal.StringToHGlobalAnsi("Tallgrass virtual pad");
        var desc = new Sdl3.VirtualJoystickDesc
        {
            Version = (uint)sizeof(Sdl3.VirtualJoystickDesc),
            Type = Sdl3.JoystickTypeGamepad,
            NButtons = 15,
            ButtonMask = (1u << 15) - 1,
            Name = name,
        };
        virtualId = Sdl3.SDL_AttachVirtualJoystick(in desc);
        System.Runtime.InteropServices.Marshal.FreeHGlobal(name);
        if (virtualId == 0)
        {
            throw new InvalidOperationException("SDL_AttachVirtualJoystick failed: " + Sdl3.GetError());
        }

        virtualJoystick = Sdl3.SDL_OpenJoystick(virtualId);
    }

    /// <summary>An until step's argument "X;Y;RRGGBB;max[;label]" as numbers (Label null when absent). A colour written
    /// "!RRGGBB" sets Not: the step is then met when the pixel is any other colour (a box closing, a screen changing).</summary>
    public static (int X, int Y, byte R, byte G, byte B, int Max, string? Label, bool Not) ParseUntil(string arg)
    {
        var p = arg.Split(';');
        var not = p[2].StartsWith('!');
        var rgb = int.Parse(p[2].TrimStart('!'), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        return (int.Parse(p[0], CultureInfo.InvariantCulture), int.Parse(p[1], CultureInfo.InvariantCulture),
            (byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, int.Parse(p[3], CultureInfo.InvariantCulture), p.Length > 4 ? p[4] : null, not);
    }

    /// <summary>Fires every step due at this emulated frame. Input steps go out through SDL (so the caller
    /// must poll events afterwards, before Run); snap/sram/resize are handed back to the caller. An until step
    /// asks <paramref name="until"/> (null = never met) and, while unmet, stops here and moves every later step back one frame.</summary>
    public List<Step> Fire(long frame, Func<string, bool>? until = null)
    {
        var handBack = new List<Step>();
        while (next < steps.Count && steps[next].Frame + shift <= frame)
        {
            var step = steps[next];
            if (step.What == Kind.Until)
            {
                var met = until?.Invoke(step.Arg) ?? false;
                var (_, _, _, _, _, max, label, _) = ParseUntil(step.Arg);
                if (!met && untilWaited < max)
                {
                    untilWaited++;
                    shift++;
                    break;
                }

                UntilLog.Add($"until {step.Arg} {(met ? "met" : "timeout")} @ frame {frame} after {untilWaited} frames");
                untilWaited = 0;
                next++;
                if (met && label is not null)
                {
                    // Jump forward: the label's frame becomes now, so the steps after it keep their spacing.
                    next = steps.FindIndex(next, s => s.What == Kind.Label && s.Arg == label);
                    shift = frame - steps[next].Frame;
                }

                continue;
            }

            next++;
            if (step.What is Kind.KeyDown or Kind.KeyUp)
            {
                Send(step.Button, step.What == Kind.KeyDown);
            }
            else if (step.What is Kind.FKeyDown or Kind.FKeyUp)
            {
                SendScancode(int.Parse(step.Arg, CultureInfo.InvariantCulture), step.What == Kind.FKeyDown);
            }
            else if (step.What is Kind.PadDown or Kind.PadUp)
            {
                SendPadButton(byte.Parse(step.Arg, CultureInfo.InvariantCulture), step.What == Kind.PadDown);
            }
            else
            {
                handBack.Add(step);
            }
        }

        return handBack;
    }

    private void Send(JoypadButton button, bool down)
    {
        if (useGamepad)
        {
            var mapping = oneHanded is { } padHand ? OneHandedLayouts.Pad(padHand) : ControllerMapping.DefaultFor(GamepadKind.Other, system);
            var physical = mapping.Bindings.First(kv => kv.Value == button).Key;
            Sdl3.SDL_SetJoystickVirtualButton(virtualJoystick, PlayerInput.SdlButtonOf(physical), down);
            return;
        }

        var key = (oneHanded is { } hand ? OneHandedLayouts.Keys(hand, system) : KeyboardMapping.For(system)).Bindings.First(kv => kv.Value == button).Key;
        SendScancode(PlayerInput.ScancodeOf(key), down);
    }

    private static void SendScancode(int scancode, bool down)
    {
        var e = new Sdl3.Event { Type = down ? Sdl3.EventKeyDown : Sdl3.EventKeyUp, KeyScancode = scancode, KeyDown = down ? (byte)1 : (byte)0 };
        if (!Sdl3.SDL_PushEvent(ref e))
        {
            throw new InvalidOperationException("SDL_PushEvent failed: " + Sdl3.GetError());
        }
    }

    private static void SendPadButton(byte button, bool down)
    {
        var e = new Sdl3.Event
        {
            Type = down ? Sdl3.EventGamepadButtonDown : Sdl3.EventGamepadButtonUp,
            GamepadWhich = ScriptPadId,
            GamepadButton = button,
            GamepadButtonIsDown = down ? (byte)1 : (byte)0,
        };
        if (!Sdl3.SDL_PushEvent(ref e))
        {
            throw new InvalidOperationException("SDL_PushEvent failed: " + Sdl3.GetError());
        }
    }

    /// <summary>SDL_GamepadButton values by name (positions: South is the bottom face button).</summary>
    private static byte PadButtonOf(string name) => name switch
    {
        "South" => 0,
        "East" => 1,
        "West" => 2,
        "North" => 3,
        "Back" or "Select" => 4,
        "Guide" => 5,
        "Start" => 6,
        "LeftStick" => 7,
        "RightStick" => 8,
        "Up" => 11,
        "Down" => 12,
        "Left" => 13,
        "Right" => 14,
        _ => throw new FormatException("unknown pad button: " + name),
    };

    private static int FScancodeOf(string name) => name switch
    {
        "F1" => Sdl3.ScancodeF1,
        "F2" => Sdl3.ScancodeF2,
        "F3" => Sdl3.ScancodeF3,
        "F4" => Sdl3.ScancodeF4,
        "F5" => Sdl3.ScancodeF5,
        "F6" => Sdl3.ScancodeF6,
        "F7" => Sdl3.ScancodeF7,
        "F8" => Sdl3.ScancodeF8,
        "F9" => Sdl3.ScancodeF9,
        "F10" => Sdl3.ScancodeF10,
        "F11" => PlayerShortcuts.ScancodeF11,
        "F12" => PlayerShortcuts.ScancodeF12,
        "Grave" => PlayerShortcuts.ScancodeGrave,
        "C" => PlayerShortcuts.ScancodeC,
        "R" => PlayerShortcuts.ScancodeR,
        "N" => PlayerShortcuts.ScancodeN,
        "P" => PlayerShortcuts.ScancodeP,
        "Backslash" => PlayerShortcuts.ScancodeBackslash,
        "LBracket" => PlayerShortcuts.ScancodeLeftBracket,
        "RBracket" => PlayerShortcuts.ScancodeRightBracket,
        "Esc" => PlayerShortcuts.ScancodeEscape,
        "Tab" => PlayerShortcuts.ScancodeTab,
        "Space" => PlayerShortcuts.ScancodeSpace,
        "Enter" => PlayerShortcuts.ScancodeReturn,
        "Up" => PlayerShortcuts.ScancodeUp,
        "Down" => PlayerShortcuts.ScancodeDown,
        "Left" => PlayerShortcuts.ScancodeLeft,
        "Right" => PlayerShortcuts.ScancodeRight,
        // V200-23b: any key the hotkey card can name ("Y", "O", "Digit1"), for the remap checks.
        _ => HotkeyKeys.FromCode(name) ?? throw new FormatException("unknown fkey: " + name),
    };

    public void Dispose()
    {
        if (virtualJoystick != 0)
        {
            Sdl3.SDL_CloseJoystick(virtualJoystick);
            virtualJoystick = 0;
        }

        if (virtualId != 0)
        {
            Sdl3.SDL_DetachVirtualJoystick(virtualId);
            virtualId = 0;
        }
    }
}
