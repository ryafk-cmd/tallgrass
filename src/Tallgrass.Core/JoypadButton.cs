namespace Tallgrass.Core;

/// <summary>Digital joypad button ids (RETRO_DEVICE_ID_JOYPAD_*), port 0 only — all this project drives.
/// Lives in Core (not Player) so the controller mapping model (task 1.12) can reference it without Core
/// depending on Player.</summary>
public enum JoypadButton : uint
{
    B = 0,
    Y = 1,
    Select = 2,
    Start = 3,
    Up = 4,
    Down = 5,
    Left = 6,
    Right = 7,
    A = 8,

    // Task D1-3: the DS's extra buttons (Y above is the DS's Y too); L and R are the GBA's shoulders as well.
    X = 9,
    L = 10,
    R = 11,

    // Task V13-3: the 3DS's ZL / ZR (RETRO_DEVICE_ID_JOYPAD_L2 / R2). L3 (14) is never sent: Azahar reads it as HOME
    // and as "swap screens", which would change the frame layout the player cuts the screens out of.
    L2 = 12,
    R2 = 13,
}
