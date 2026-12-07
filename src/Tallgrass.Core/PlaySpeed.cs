namespace Tallgrass.Core;

/// <summary>The fast-forward speeds the player offers (task V1-13).</summary>
public enum FastForwardSpeed
{
    X2,
    X4,
    Unlimited,
}

/// <summary>
/// Fast-forward state for the player window (task V1-13): which speed the player picked in the pause menu, and
/// whether fast-forward is currently on, either because a key/button is held or because it was toggled. Pure
/// state; the player loop reads <see cref="Multiplier"/> to pace the core and to mute the audio.
/// </summary>
public sealed class PlaySpeed
{
    /// <summary>The speed used whenever fast-forward is on (the pause menu changes it).</summary>
    public FastForwardSpeed Setting { get; set; } = FastForwardSpeed.X2;

    /// <summary>True while the hold key/button is down.</summary>
    public bool Held { get; set; }

    /// <summary>True after the toggle key/button was pressed an odd number of times.</summary>
    public bool Toggled { get; set; }

    public bool Active => Held || Toggled;

    public bool IsUnlimited => Active && Setting == FastForwardSpeed.Unlimited;

    /// <summary>1 at normal speed, 2 or 4 while fast-forwarding, positive infinity for unlimited.</summary>
    public double Multiplier => !Active ? 1 : Setting switch
    {
        FastForwardSpeed.X2 => 2,
        FastForwardSpeed.X4 => 4,
        _ => double.PositiveInfinity,
    };

    public void Toggle() => Toggled = !Toggled;

    /// <summary>Steps the chosen speed one place forward (+1) or back (-1), wrapping around.</summary>
    public void Cycle(int direction)
    {
        var count = Enum.GetValues<FastForwardSpeed>().Length;
        Setting = (FastForwardSpeed)(((int)Setting + (direction % count) + count) % count);
    }

    public static string Label(FastForwardSpeed speed) => speed switch
    {
        FastForwardSpeed.X2 => "2x",
        FastForwardSpeed.X4 => "4x",
        _ => "Unlimited",
    };
}
