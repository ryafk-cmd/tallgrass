namespace Tallgrass.Core;

/// <summary>The plain "what's currently held" state behind LibretroCore's RETRO_DEVICE_JOYPAD/POINTER input
/// callback (task R2 — closing the untested-P/Invoke gap R1's review flagged for task 2.5's SetPointer/
/// ReleasePointer, and the same accepted gap SetButton has had since 1.1/0.4): which joypad buttons are
/// held, and the current stylus/pointer position + press state. Pure state tracking, no native calls — the
/// callback itself (LibretroCore.OnInputState) just reads from an instance of this; LibretroCore's own
/// SetButton/ReleaseAllButtons/SetPointer/ReleasePointer delegate straight through, unchanged behavior.
/// </summary>
public sealed class LibretroInputState
{
    private readonly HashSet<uint> heldButtons = [];

    public short PointerX { get; private set; }

    public short PointerY { get; private set; }

    public bool PointerPressed { get; private set; }

    /// <summary>Holds or releases a joypad button on port 0.</summary>
    public void SetButton(JoypadButton button, bool pressed)
    {
        if (pressed)
        {
            heldButtons.Add((uint)button);
        }
        else
        {
            heldButtons.Remove((uint)button);
        }
    }

    /// <summary>Whether the given RETRO_DEVICE_ID_JOYPAD_* id is currently held — what the input callback
    /// reads on every poll.</summary>
    public bool IsButtonHeld(uint buttonId) => heldButtons.Contains(buttonId);

    public void ReleaseAllButtons() => heldButtons.Clear();

    /// <summary>Sets the touch/stylus position and press state a core asking for RETRO_DEVICE_POINTER
    /// (melonDS with melonds_touch_mode=Touch, task 2.5) will read. x/y are libretro's own -0x7fff..0x7fff
    /// full-screen range — Tallgrass.Core.StylusMapping's PointerX/PointerY are already in this range.
    /// </summary>
    public void SetPointer(short x, short y, bool pressed)
    {
        PointerX = x;
        PointerY = y;
        PointerPressed = pressed;
    }

    /// <summary>No touch this frame (StylusMapping.MapWindowPointToTouch returned null: off-screen, or the
    /// touch screen isn't currently shown). Distinct from SetPointer(_, _, pressed: false): PRESSED becomes
    /// false either way, but this also resets X/Y to the coordinate origin rather than leaving a stale
    /// position behind for whichever code path reads it next.</summary>
    public void ReleasePointer() => SetPointer(0, 0, pressed: false);

    private readonly short[] analog = new short[4];

    /// <summary>Task V13-3: one analog stick's position (RETRO_DEVICE_ANALOG, -0x7fff..0x7fff, +Y down).</summary>
    public void SetAnalog(AnalogStick stick, short x, short y)
    {
        analog[(int)stick * 2] = x;
        analog[((int)stick * 2) + 1] = y;
    }

    /// <summary>What RETRO_DEVICE_ANALOG reads: index 0 = left stick (circle pad), 1 = right stick (C-stick); id 0 = X,
    /// 1 = Y. Anything else (the analog-button index 2) reads 0.</summary>
    public short Analog(uint index, uint id) => index < 2 && id < 2 ? analog[(index * 2) + id] : (short)0;

    /// <summary>Task V133-4: makes the core read exactly this recorded frame on the next Run() (the inverse of <see cref="Snapshot"/>).</summary>
    public void Load(InputFrame frame)
    {
        heldButtons.Clear();
        for (var id = 0u; id < 32; id++)
        {
            if ((frame.Buttons & (1u << (int)id)) != 0)
            {
                heldButtons.Add(id);
            }
        }

        SetPointer(frame.PointerX, frame.PointerY, frame.PointerPressed);
        SetAnalog(AnalogStick.CirclePad, frame.LeftX, frame.LeftY);
        SetAnalog(AnalogStick.CStick, frame.RightX, frame.RightY);
    }

    /// <summary>Task V133-3: everything the core will read on the next Run(), as one recordable frame.</summary>
    public InputFrame Snapshot()
    {
        var mask = 0u;
        foreach (var id in heldButtons)
        {
            if (id < 32)
            {
                mask |= 1u << (int)id;
            }
        }

        return new InputFrame(mask, PointerX, PointerY, PointerPressed, analog[0], analog[1], analog[2], analog[3]);
    }
}
