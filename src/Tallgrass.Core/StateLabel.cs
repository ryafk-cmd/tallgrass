namespace Tallgrass.Core;

/// <summary>Task V126-3: a short name for a save state made from what the live reader saw at that moment, e.g.
/// "Route 101 · Treecko Lv 7 · 2 badges". Gen 3 and Gen 4 games only (their readers are proven in play); Gen 1, Gen 2 and anything the
/// reader could not read give null, and the state shows its time only. Pure: it formats a snapshot the Player already read (read-only
/// memory copies), so it never touches game memory and never changes what a state can load (challenge rules gate loads elsewhere).</summary>
public static class StateLabel
{
    private const int MaxLength = 80;

    /// <summary>The label for a snapshot, or null. <paramref name="generation"/> is the live map's generation; <paramref name="useNames"/> is
    /// false for hacks whose maps differ from their base game's (the place then falls back to the map id text).</summary>
    public static string? For(LiveSnapshot? snapshot, int generation, bool useNames = true)
    {
        if (snapshot is null || generation is not (3 or 4) || snapshot.Party.Count == 0)
        {
            return null;
        }

        var parts = new List<string>(3);
        var place = (useNames ? MapNames.For(snapshot) : null) ?? MapNames.IdText($"{snapshot.MapGroup}:{snapshot.MapNumber}");
        parts.Add(place);
        var lead = snapshot.Party[0];
        parts.Add($"{lead.SpeciesName} Lv {lead.Level}");
        parts.Add(snapshot.BadgeCount == 1 ? "1 badge" : $"{snapshot.BadgeCount} badges");
        var text = string.Join(" · ", parts);
        return text.Length <= MaxLength ? text : text[..(MaxLength - 1)] + "…";
    }

    /// <summary>The label for a snapshot of a known live map id (looks the generation up), or null.</summary>
    public static string? For(LiveSnapshot? snapshot, bool useNames = true) =>
        snapshot is null ? null : For(snapshot, LiveMap.All.FirstOrDefault(m => m.Id == snapshot.GameId)?.Generation ?? 0, useNames);
}
