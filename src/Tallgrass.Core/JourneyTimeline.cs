namespace Tallgrass.Core;

/// <summary>Task V17-4c2: one gym badge on the game page's journey timeline.</summary>
public sealed record TimelineBadge(string Name, bool Earned, bool IsNext);

/// <summary>Task V17-4c2: the eight badges of a game's gym region, in the order the region's gyms are meant to be played, with the ones
/// the save has earned lit (read from the save's badge bits, so a game played out of order lights the right ones) and the first
/// unearned one marked as next. A game whose region is not recognised (a hack with its own title) gets numbered badges.</summary>
public static class JourneyTimeline
{
    private static readonly string[] Kanto = ["Boulder", "Cascade", "Thunder", "Rainbow", "Soul", "Marsh", "Volcano", "Earth"];
    private static readonly string[] Johto = ["Zephyr", "Hive", "Plain", "Fog", "Storm", "Mineral", "Glacier", "Rising"];
    private static readonly string[] Hoenn = ["Stone", "Knuckle", "Dynamo", "Heat", "Balance", "Feather", "Mind", "Rain"];
    private static readonly string[] Sinnoh = ["Coal", "Forest", "Cobble", "Fen", "Relic", "Mine", "Icicle", "Beacon"];
    private static readonly string[] Unova = ["Trio", "Basic", "Insect", "Bolt", "Quake", "Jet", "Freeze", "Legend"];
    private static readonly string[] Unova2 = ["Basic", "Toxic", "Insect", "Bolt", "Quake", "Jet", "Legend", "Wave"];

    /// <summary>The badge names for a game title, or null when the title is not a main-series game we know.</summary>
    public static IReadOnlyList<string>? NamesFor(string? title)
    {
        var key = GameAccent.FamilyKey(title);
        return key switch
        {
            "red" or "blue" or "yellow" or "green" or "firered" or "leafgreen" => Kanto,
            "gold" or "silver" or "crystal" or "heartgold" or "soulsilver" => Johto,
            "ruby" or "sapphire" or "emerald" => Hoenn,
            "diamond" or "pearl" or "platinum" => Sinnoh,
            "black" or "white" => Unova,
            "black 2" or "white 2" => Unova2,
            _ => null,
        };
    }

    /// <summary>The timeline for a game: always eight slots. <paramref name="badgeBits"/> is the save's raw badge bit set (bit n = the
    /// n-th badge). HeartGold and SoulSilver keep Johto in the low byte and Kanto in the high byte; the timeline shows Kanto once
    /// all of Johto is won.</summary>
    public static IReadOnlyList<TimelineBadge> For(string? title, int badgeBits)
    {
        var names = NamesFor(title);
        var bits = badgeBits;
        if (names == Johto && GameAccent.FamilyKey(title) is "heartgold" or "soulsilver" && (bits & 0xFF) == 0xFF)
        {
            names = Kanto;
            bits >>= 8;
        }

        var slots = new List<TimelineBadge>(HomeHero.BadgeSlots);
        var nextMarked = false;
        for (var i = 0; i < HomeHero.BadgeSlots; i++)
        {
            var earned = (bits & (1 << i)) != 0;
            var next = !earned && !nextMarked;
            nextMarked |= next;
            slots.Add(new TimelineBadge(names?[i] ?? "Badge " + (i + 1), earned, next));
        }

        return slots;
    }
}
