namespace Tallgrass.Core;

/// <summary>Task V122-4: the Link Table strip's three states. Waiting = the cartridges and the cable with nothing crossing; Trading = the
/// two Pokemon are crossing the cable; Done = they have arrived (or nothing was traded).</summary>
public enum LinkTableState
{
    Waiting,
    Trading,
    Done,
}

/// <summary>Task V122-4: what the Link Table strip shows at one moment, with no window in it so tests can run the whole animation.
/// <see cref="Progress"/> is the eased travel 0..1 (0 = each Pokemon still beside its own cartridge, 1 = beside the other's). The
/// session's trades are only known once the link window closes and the saves are read, so the cross plays then, not live.</summary>
public sealed record LinkTableModel(LinkTableState State, double Progress, string? LeftMon, string? RightMon, string Caption)
{
    /// <summary>How long the Pokemon take to cross (design V122-1: about 1.5 s).</summary>
    public static readonly TimeSpan CrossLength = TimeSpan.FromSeconds(1.5);

    /// <summary>Before and during a session: nothing crosses.</summary>
    public static LinkTableModel Waiting(bool sessionRunning) => new(LinkTableState.Waiting, 0, null, null,
        sessionRunning ? "Both cartridges are in. The cable waits for the trade." : "Pick two games. The cable joins their cartridges.");

    /// <summary>A finished battle session: the cable carried a fight, nothing crossed.</summary>
    public static LinkTableModel Battled() => new(LinkTableState.Done, 1, null, null, "The battle is over. A battle moves no Pokémon.");

    /// <summary>The model <paramref name="elapsed"/> into the cross for a finished trade-mode session; <paramref name="trades"/> is the left game's
    /// summary then the right game's (<see cref="LinkRoom.Summarise"/> order). With no Pokemon moved, or a summary that did not read, it is Done at once
    /// with a caption that says so. <paramref name="animate"/> false (Reduce Motion, Windows animations off) skips the travel.</summary>
    public static LinkTableModel After(IReadOnlyList<LinkTrade> trades, TimeSpan elapsed, bool animate = true)
    {
        var left = Outgoing(trades, 0);
        var right = Outgoing(trades, 1);
        if (left is null || right is null)
        {
            return new LinkTableModel(LinkTableState.Done, 1, null, null, "No Pokémon crossed the cable.");
        }

        var raw = animate ? Math.Clamp(elapsed / CrossLength, 0, 1) : 1;
        var state = raw >= 1 ? LinkTableState.Done : LinkTableState.Trading;
        var caption = state == LinkTableState.Done
            ? "Each save now holds the other one's Pokémon. Backups were made first."
            : $"{left.Name} and {right.Name} cross the cable at the same time.";
        return new LinkTableModel(state, Ease(raw), left.Name, right.Name, caption);
    }

    private static HeldMon? Outgoing(IReadOnlyList<LinkTrade> trades, int side) =>
        side < trades.Count && trades[side].Readable && trades[side].Sent.Count > 0 ? trades[side].Sent[0] : null;

    /// <summary>Ease-out cubic: fast start, soft landing (the theme's decelerate curve).</summary>
    public static double Ease(double t) => 1 - Math.Pow(1 - Math.Clamp(t, 0, 1), 3);
}
