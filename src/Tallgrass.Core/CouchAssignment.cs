namespace Tallgrass.Core;

/// <summary>Where one couch player's buttons come from (task V113-4).</summary>
public enum CouchSource
{
    None,
    Keyboard,
    Pad,
}

/// <summary>One couch seat: the keyboard, or the pad with this position in the connected-pad order (0 = first connected).</summary>
public readonly record struct CouchSeat(CouchSource Source, int PadIndex = 0)
{
    public static CouchSeat Keyboard => new(CouchSource.Keyboard);

    public static CouchSeat Pad(int index) => new(CouchSource.Pad, index);
}

/// <summary>Task V116-3: one seat badge ("P1" or "P2") and the device it reads from; <see cref="Ready"/> is false while the seat has no
/// working input.</summary>
public sealed record CouchBadge(string Seat, string Device, bool Ready);

/// <summary>Task V116-3: what the Link Room page shows for couch mode: the seat badges, and (when couch mode cannot start for want of
/// a pad) the empty state's title and line.</summary>
public sealed record CouchSeatsView(IReadOnlyList<CouchBadge> Badges, string? EmptyTitle, string? EmptyBody);

/// <summary>The result of <see cref="CouchAssignment.Plan"/>: a seat per player (index 0 = Player 1, the left game; index 1 =
/// Player 2, the right game), or the plain reason couch mode cannot start.</summary>
public sealed record CouchPlan(bool Ok, string? Refusal, CouchSeat Player1, CouchSeat Player2, string Summary)
{
    public CouchSeat Seat(int player) => player == 0 ? Player1 : Player2;
}

/// <summary>Task V113-4, couch mode: two players on one PC, each with their own input on the one shared Link Room window. Pure
/// rules (no SDL), so they are tested without a controller: two pads give a pad each in connection order; one pad plus the
/// keyboard gives the pad to whichever player claimed it and the keyboard to the other; anything less is refused with a
/// plain reason (the keyboard alone stays the old Tab-picks mode). Every link pair type uses it, because both
/// <see cref="LinkKind.GameBoyDual"/> and <see cref="LinkKind.GbaNetpacket"/> take one button set per side.</summary>
public static class CouchAssignment
{
    public const string NeedTwoInputs = "Couch mode needs two controllers, or one controller and the keyboard. Plug in a second controller, or use the keyboard for one player.";

    public const string NotLinkPair = "These two games cannot link, so there is no couch mode for them.";

    /// <summary>Whether couch mode applies to a route: every route that links.</summary>
    public static bool Supports(LinkKind kind) => kind is LinkKind.GameBoyDual or LinkKind.GbaNetpacket;

    /// <param name="padCount">Controllers connected now.</param>
    /// <param name="keyboardAvailable">Whether the keyboard may take a seat (true on a desktop; false for a check without one).</param>
    /// <param name="padClaimant">With exactly one pad: the player (0 or 1) who pressed a button on it first; null = Player 1.</param>
    public static CouchPlan Plan(int padCount, bool keyboardAvailable, int? padClaimant = null)
    {
        if (padCount >= 2)
        {
            return Ok(CouchSeat.Pad(0), CouchSeat.Pad(1), "Player 1 uses the first controller, Player 2 the second.");
        }

        if (padCount == 1 && keyboardAvailable)
        {
            var padPlayer = padClaimant == 1 ? 1 : 0;
            return padPlayer == 0
                ? Ok(CouchSeat.Pad(0), CouchSeat.Keyboard, "Player 1 uses the controller, Player 2 the keyboard.")
                : Ok(CouchSeat.Keyboard, CouchSeat.Pad(0), "Player 1 uses the keyboard, Player 2 the controller.");
        }

        return new CouchPlan(false, NeedTwoInputs, default, default, NeedTwoInputs);
    }

    /// <summary>The plan for a pair of games: refused when they cannot link.</summary>
    public static CouchPlan Plan(LinkKind kind, int padCount, bool keyboardAvailable, int? padClaimant = null) =>
        Supports(kind)
            ? Plan(padCount, keyboardAvailable, padClaimant)
            : new CouchPlan(false, NotLinkPair, default, default, NotLinkPair);

    /// <summary>With one pad plus the keyboard the first device to press a button claims Player 1 (task V113-5): true while that
    /// press is still awaited, so the window holds every button until someone presses.</summary>
    public static bool NeedsClaim(int padCount, bool keyboardAvailable, int? padClaimant) =>
        padCount == 1 && keyboardAvailable && padClaimant is null;

    /// <summary>Who pressed first: the player (0 or 1) the pad belongs to, or null while nothing is pressed. The pad pressing first
    /// makes it Player 1's; the keyboard pressing first makes the pad Player 2's; both in the same frame favour the pad.</summary>
    public static int? Claim(bool padPressed, bool keyboardPressed) => padPressed ? 0 : keyboardPressed ? 1 : null;

    /// <summary>The line the Link Room page shows for the pads connected now, before any game window exists.</summary>
    public static string PageText(LinkKind kind, int padCount, bool keyboardAvailable = true)
    {
        var plan = Plan(kind, padCount, keyboardAvailable);
        if (!plan.Ok)
        {
            return plan.Refusal!;
        }

        return NeedsClaim(padCount, keyboardAvailable, null)
            ? "One controller and the keyboard: when the window opens, Player 1 presses a button first (on the controller or the keyboard); the other player gets the other one."
            : plan.Summary;
    }

    /// <summary>The buttons one player holds this frame, from the keyboard's set and each pad's set (in connection order).</summary>
    public static HashSet<JoypadButton> Held(CouchSeat seat, IReadOnlySet<JoypadButton> keyboard, IReadOnlyList<HashSet<JoypadButton>> pads)
    {
        var held = new HashSet<JoypadButton>();
        switch (seat.Source)
        {
            case CouchSource.Keyboard:
                held.UnionWith(keyboard);
                break;
            case CouchSource.Pad when seat.PadIndex < pads.Count:
                held.UnionWith(pads[seat.PadIndex]);
                break;
        }

        return held;
    }

    /// <summary>The title text for a seat ("Player 2 controller missing" when its pad was unplugged mid-session, the link stays up).</summary>
    public static string Describe(CouchPlan plan, int player, int padCount, IReadOnlySet<int>? missingSlots = null)
    {
        var seat = plan.Seat(player);
        var name = $"Player {player + 1}";
        return seat.Source switch
        {
            CouchSource.Keyboard => $"{name} keyboard",
            CouchSource.Pad when seat.PadIndex < padCount && missingSlots?.Contains(seat.PadIndex) != true => $"{name} controller",
            CouchSource.Pad => $"{name} controller missing",
            _ => $"{name} no input",
        };
    }

    /// <summary>Task V116-3: the seat badges of the Link Room page, from the pads connected now (their names, in connection order). A
    /// pair that cannot link gets no badges (the page shows <see cref="PageText"/> instead). Fewer inputs than couch mode needs gives
    /// the empty state: the badges that are filled, plus a title and a plain line saying what to plug in.</summary>
    public static CouchSeatsView Seats(LinkKind kind, IReadOnlyList<string> padNames, bool keyboardAvailable = true)
    {
        if (!Supports(kind))
        {
            return new CouchSeatsView([], null, null);
        }

        var plan = Plan(kind, padNames.Count, keyboardAvailable);
        if (plan.Ok)
        {
            if (NeedsClaim(padNames.Count, keyboardAvailable, null))
            {
                return new CouchSeatsView(
                    [new CouchBadge("P1", $"{padNames[0]} or keyboard: whoever presses first", true), new CouchBadge("P2", "The other one", true)],
                    null, null);
            }

            return new CouchSeatsView(Badges(plan, padNames.Select(n => (string?)n).ToList(), null), null, null);
        }

        var first = padNames.Count > 0 ? new CouchBadge("P1", padNames[0], true) : keyboardAvailable ? new CouchBadge("P1", "Keyboard", true) : new CouchBadge("P1", "No controller", false);
        var title = padNames.Count == 0 && keyboardAvailable ? "Plug in a controller" : "Plug in a second controller";
        return new CouchSeatsView([first, new CouchBadge("P2", "Empty seat: waiting for a controller", false)], title, NeedTwoInputs);
    }

    /// <summary>Task V116-3: one badge per player for a plan. <paramref name="slotNames"/> is the name of the pad in each pad slot (null =
    /// the slot has no pad); <paramref name="missing"/> are slots whose pad was unplugged mid-session (the link stays up, the badge says so).</summary>
    public static List<CouchBadge> Badges(CouchPlan plan, IReadOnlyList<string?> slotNames, IReadOnlySet<int>? missing)
    {
        var badges = new List<CouchBadge>();
        for (var player = 0; player < 2; player++)
        {
            var seat = plan.Seat(player);
            var label = $"P{player + 1}";
            switch (seat.Source)
            {
                case CouchSource.Keyboard:
                    badges.Add(new CouchBadge(label, "Keyboard", true));
                    break;
                case CouchSource.Pad when seat.PadIndex < slotNames.Count && slotNames[seat.PadIndex] is { Length: > 0 } name && missing?.Contains(seat.PadIndex) != true:
                    badges.Add(new CouchBadge(label, name, true));
                    break;
                case CouchSource.Pad:
                    badges.Add(new CouchBadge(label, "Controller missing: plug it back in", false));
                    break;
                default:
                    badges.Add(new CouchBadge(label, "No input", false));
                    break;
            }
        }

        return badges;
    }

    private static CouchPlan Ok(CouchSeat p1, CouchSeat p2, string summary) => new(true, null, p1, p2, summary);
}

/// <summary>Task V1141-4 (v1.13 review S2): couch seats follow the device, not the position in the connected-pad order. A pad that
/// drops out keeps its slot empty, so the other pad stays with its player instead of sliding into the first seat; a pad plugged
/// in later takes the first empty slot.</summary>
public sealed class CouchPadSlots
{
    private readonly List<uint?> slots = [];

    /// <summary>The device id in each slot (null = the pad is gone), for naming the pads in the overlay.</summary>
    public IReadOnlyList<uint?> Slots => slots;

    /// <param name="ids">The device id of each connected pad, in connection order.</param>
    /// <param name="held">The buttons each of those pads holds this frame (same order).</param>
    /// <returns>One set per slot (empty for a pad that is gone) and the slots whose pad is gone.</returns>
    public (List<HashSet<JoypadButton>> Pads, HashSet<int> Missing) Arrange(IReadOnlyList<uint> ids, IReadOnlyList<HashSet<JoypadButton>> held)
    {
        for (var i = 0; i < slots.Count; i++)
        {
            if (slots[i] is { } id && !ids.Contains(id))
            {
                slots[i] = null;
            }
        }

        foreach (var id in ids)
        {
            if (slots.Contains(id))
            {
                continue;
            }

            var free = slots.IndexOf(null);
            if (free >= 0)
            {
                slots[free] = id;
            }
            else
            {
                slots.Add(id);
            }
        }

        var pads = new List<HashSet<JoypadButton>>();
        var missing = new HashSet<int>();
        for (var i = 0; i < slots.Count; i++)
        {
            var at = slots[i] is { } id ? ids.ToList().IndexOf(id) : -1;
            pads.Add(at >= 0 ? held[at] : []);
            if (at < 0)
            {
                missing.Add(i);
            }
        }

        return (pads, missing);
    }
}
