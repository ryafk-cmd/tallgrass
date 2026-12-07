using System.Text;
using System.Text.Json;

namespace Tallgrass.Core;

/// <summary>One gym leader, Elite Four member or champion: the top level of their party and the map (group:number) their room is on.
/// Badge is the badge bit that beating a gym leader sets (0-7), or -1 for the league.</summary>
public sealed record NuzlockeBoss(string Name, string Kind, int Badge, int Level, IReadOnlyList<string> Maps);

/// <summary>What the level-cap logic says right now: the boss the run is heading for, the cap that boss sets, and, when the
/// player stands in that boss's room (or on the way into the league) with a party member over the cap, a warning.</summary>
public sealed record NuzlockeBossStatus(NuzlockeBoss Next, int Cap, string? Warning, bool BaseGame = false);

/// <summary>
/// Task V14-3c1: one game's boss list for Nuzlocke level caps, loaded from Data/nuzlocke/&lt;id&gt;.json (embedded; the id is the
/// LiveMap id, so Ruby and Sapphire share one file). Levels and map ids come from the pret decompilations; each file's
/// "source" says where. Bosses are listed in the order the game sends the player to them: the cap is the top level of the
/// first gym whose badge bit is still unset; once the gyms before the league are done it is the champion (nothing in memory
/// says how far through the league the player is). Gen 2 lists Johto gyms, the league, the Kanto gyms and Red: the league
/// counts as passed once any later gym badge is held, and a "bonus" boss (Red) is the last stop.
/// </summary>
public sealed record NuzlockeBossData(string Id, string Name, string Source, IReadOnlyList<NuzlockeBoss> Bosses, IReadOnlyList<string> LeagueApproachMaps)
{
    private static readonly Lazy<IReadOnlyList<NuzlockeBossData>> Embedded = new(LoadEmbedded);

    public static IReadOnlyList<NuzlockeBossData> All => Embedded.Value;

    /// <summary>The boss list for a live map id (for example "pokeemerald"), or null when that game has none yet.</summary>
    public static NuzlockeBossData? For(string liveMapId) =>
        All.FirstOrDefault(d => string.Equals(d.Id, liveMapId, StringComparison.OrdinalIgnoreCase));

    public IEnumerable<NuzlockeBoss> Gyms => Bosses.Where(b => b.Kind == "gym").OrderBy(b => b.Badge);

    public IEnumerable<NuzlockeBoss> League => Bosses.Where(b => b.Kind != "gym");

    /// <summary>The next boss, walking the list in order: the first gym whose badge bit is unset; the champion when the league
    /// has not been passed (no gym listed after it has its badge); a bonus boss; else the last boss (everything done).</summary>
    public NuzlockeBoss? NextBoss(int badgeBits)
    {
        for (var i = 0; i < Bosses.Count; i++)
        {
            var boss = Bosses[i];
            switch (boss.Kind)
            {
                case "gym" when (badgeBits & (1 << boss.Badge)) == 0:
                case "bonus":
                    return boss;
                case "champion" when !Bosses.Skip(i + 1).Any(b => b.Kind == "gym" && (badgeBits & (1 << b.Badge)) != 0):
                    return boss;
            }
        }

        return Bosses.Count > 0 ? Bosses[^1] : null;
    }

    /// <summary>The cap, and a warning when the map is the next boss's room (or, for the league, any league room or the way in)
    /// while a party member is above the cap (only when <paramref name="warn"/>: a run whose rules have no level caps just shows the cap). Null when the game has no bosses listed.</summary>
    public NuzlockeBossStatus? Status(LiveSnapshot snapshot, bool warn = true, bool baseGame = false)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        if (NextBoss(snapshot.BadgeBits) is not { } next)
        {
            return null;
        }

        var cap = next.Level;
        var over = snapshot.Party.Where(m => m.Level > cap).OrderByDescending(m => m.Level).FirstOrDefault();
        string? warning = null;
        if (warn && over is not null && InBossArea(next, NuzlockeTracker.MapKey(snapshot)))
        {
            warning = $"{over.SpeciesName} Lv{over.Level} > cap {cap} ({next.Name})";
        }

        return new NuzlockeBossStatus(next, cap, warning, baseGame);
    }

    /// <summary>True on the boss's own map(s); for the league, on any league room or an approach map (Indigo Plateau, the league lobby).</summary>
    public bool InBossArea(NuzlockeBoss boss, string mapKey)
    {
        if (boss.Maps.Contains(mapKey))
        {
            return true;
        }

        return boss.Kind is "elite4" or "champion" && (LeagueApproachMaps.Contains(mapKey) || League.Any(b => b.Maps.Contains(mapKey)));
    }

    /// <summary>True when a ROM hash is not one of the official dumps Tallgrass knows (<see cref="KnownDumps"/>): a hack, which
    /// keeps its base game's header, so it is read with the base game's map and boss list and its cap may differ.</summary>
    public static bool IsHackHash(string sha256) => KnownDumps.Match(sha256) is null;

    public static NuzlockeBossData Parse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var r = doc.RootElement;
        var bosses = r.GetProperty("bosses").EnumerateArray()
            .Select(b => new NuzlockeBoss(
                b.GetProperty("name").GetString()!,
                b.GetProperty("kind").GetString()!,
                b.TryGetProperty("badge", out var badge) ? badge.GetInt32() : -1,
                b.GetProperty("level").GetInt32(),
                [.. b.GetProperty("maps").EnumerateArray().Select(m => m.GetString()!)]))
            .ToList();
        return new NuzlockeBossData(
            r.GetProperty("id").GetString()!,
            r.GetProperty("name").GetString()!,
            r.GetProperty("source").GetString()!,
            bosses,
            r.TryGetProperty("leagueApproachMaps", out var approach) ? [.. approach.EnumerateArray().Select(m => m.GetString()!)] : []);
    }

    private static List<NuzlockeBossData> LoadEmbedded()
    {
        var asm = typeof(NuzlockeBossData).Assembly;
        var all = new List<NuzlockeBossData>();
        foreach (var name in asm.GetManifestResourceNames().Where(n => n.Contains(".nuzlocke.", StringComparison.Ordinal) && n.EndsWith(".json", StringComparison.Ordinal)).Order(StringComparer.Ordinal))
        {
            using var stream = asm.GetManifestResourceStream(name)!;
            using var reader = new StreamReader(stream, Encoding.UTF8);
            all.Add(Parse(reader.ReadToEnd()));
        }

        return all;
    }
}
