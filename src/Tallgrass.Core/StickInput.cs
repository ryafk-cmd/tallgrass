namespace Tallgrass.Core;

/// <summary>The 3DS's two analog sticks as libretro sees them (RETRO_DEVICE_ANALOG index 0 and 1), task V13-3.</summary>
public enum AnalogStick
{
    /// <summary>Left stick = the 3DS circle pad (Sun/Moon walk with it only; the d-pad doesn't move the player).</summary>
    CirclePad = 0,

    /// <summary>Right stick = the New 3DS C-stick.</summary>
    CStick = 1,
}

/// <summary>One keyboard key's push on a stick: X/Y are -1, 0 or 1 (+Y is down, libretro's and SDL's convention).</summary>
public readonly record struct StickDirection(AnalogStick Stick, int X, int Y);

/// <summary>
/// Turns keys and gamepad axes into the libretro analog values a core reads (task V13-3): -0x7fff..0x7fff per
/// axis, +Y down. Keys push the stick all the way; a pad's own reading is used as is (Azahar applies its own
/// deadzone), except a small resting drift is zeroed so an idle pad never overrides a key.
/// </summary>
public static class StickInput
{
    public const short Full = 0x7fff;

    /// <summary>Readings closer to centre than this (about 8%) count as a stick at rest.</summary>
    public const int RestZone = 2600;

    /// <summary>Held past half travel, an analog trigger counts as a pressed ZL / ZR.</summary>
    public const short TriggerPressed = 16384;

    public static (short X, short Y) FromKeys(bool up, bool down, bool left, bool right) =>
        ((short)((right ? Full : 0) - (left ? Full : 0)), (short)((down ? Full : 0) - (up ? Full : 0)));

    public static (short X, short Y) FromAxes(short x, short y)
    {
        var cx = Math.Max(x, (short)-Full);
        var cy = Math.Max(y, (short)-Full);
        return ((long)cx * cx) + ((long)cy * cy) < (long)RestZone * RestZone ? ((short)0, (short)0) : (cx, cy);
    }

    /// <summary>Whichever of two readings is pushed further wins (keyboard and every pad share one stick).</summary>
    public static (short X, short Y) Merge((short X, short Y) a, (short X, short Y) b) =>
        Magnitude(b) > Magnitude(a) ? b : a;

    private static long Magnitude((short X, short Y) v) => ((long)v.X * v.X) + ((long)v.Y * v.Y);
}
