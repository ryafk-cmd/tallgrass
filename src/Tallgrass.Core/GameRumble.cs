namespace Tallgrass.Core;

/// <summary>What one pad's two rumble motors should do now (SDL_RumbleGamepad's arguments).</summary>
public readonly record struct RumbleOutput(ushort Low, ushort High, uint DurationMs);

/// <summary>
/// Task V200-23a: the rumble a game asks for, per port, as plain numbers (no SDL). 23b wires it: the libretro
/// set_rumble_state callback calls <see cref="Set"/>; the Player calls <see cref="Take"/> once a frame per port and sends
/// a non-null result to the pad; <see cref="StopAll"/> on pause, menu, focus loss and exit. The strong motor is the
/// low-frequency one, the weak motor the high-frequency one. A held rumble is re-sent every 100 ms with a 200 ms
/// duration, so it stops by itself within 200 ms if the Player stalls.
/// </summary>
public sealed class GameRumble(Func<TimeSpan> clock)
{
    public const int Ports = 4;
    public const int EffectStrong = 0;
    public const int EffectWeak = 1;
    public static readonly TimeSpan Refresh = TimeSpan.FromMilliseconds(100);
    public const uint DurationMs = 200;

    private readonly ushort[] strong = new ushort[Ports];
    private readonly ushort[] weak = new ushort[Ports];
    private readonly RumbleOutput?[] sent = new RumbleOutput?[Ports];
    private readonly TimeSpan[] sentAt = new TimeSpan[Ports];

    /// <summary>The player's "Rumble in games" setting; off sends zeros.</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>libretro retro_set_rumble_state: effect 0 strong, 1 weak; strength 0-65535. False for a bad port or effect.</summary>
    public bool Set(uint port, int effect, ushort strength)
    {
        if (port >= Ports)
        {
            return false;
        }

        switch (effect)
        {
            case EffectStrong:
                strong[port] = strength;
                return true;
            case EffectWeak:
                weak[port] = strength;
                return true;
            default:
                return false;
        }
    }

    /// <summary>What to send to the pad on <paramref name="port"/> now, or null when nothing changed and no refresh is due.</summary>
    public RumbleOutput? Take(uint port)
    {
        if (port >= Ports)
        {
            return null;
        }

        var (low, high) = Enabled ? (strong[port], weak[port]) : ((ushort)0, (ushort)0);
        var off = low == 0 && high == 0;
        var want = new RumbleOutput(low, high, off ? 0 : DurationMs);
        var now = clock();
        if (sent[port] is { } last && last == want && (off || now - sentAt[port] < Refresh))
        {
            return null;
        }

        if (sent[port] is null && off)
        {
            return null; // never rumbled: nothing to stop
        }

        sent[port] = want;
        sentAt[port] = now;
        return want;
    }

    /// <summary>Zeroes every port; the next <see cref="Take"/> sends the stop to each pad that was rumbling.</summary>
    public void StopAll()
    {
        Array.Clear(strong);
        Array.Clear(weak);
    }
}
