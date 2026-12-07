namespace Tallgrass.Core;

/// <summary>
/// Task V200-23a: the SDL3 scancode of each game key, as a Core copy of the Player's PlayerInput.ScancodeOf (the Player
/// keeps its own; HotkeyMapTests.ScancodesMatchPlayerInput reads both sources so the two never drift). Core needs it to
/// know which keys the games use, so a hotkey remap never takes one.
/// </summary>
public static class PlayerKeyCodes
{
    public static int Scancode(PlayerKey key) => key switch
    {
        PlayerKey.Up => 82,
        PlayerKey.Down => 81,
        PlayerKey.Left => 80,
        PlayerKey.Right => 79,
        PlayerKey.Z => 29,
        PlayerKey.X => 27,
        PlayerKey.Enter => 40,
        PlayerKey.Backspace => 42,
        PlayerKey.A => 4,
        PlayerKey.S => 22,
        PlayerKey.Q => 20,
        PlayerKey.W => 26,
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
}
