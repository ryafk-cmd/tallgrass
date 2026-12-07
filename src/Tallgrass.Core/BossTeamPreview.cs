using System.Text;
using System.Text.Json;

namespace Tallgrass.Core;

/// <summary>One Pokemon on a boss's team: national dex number, name, its own level and its two types (equal when it has one).</summary>
public sealed record BossMon(int Species, string Name, int Level, int Type1, int Type2);

/// <summary>One possible team. <paramref name="Variant"/> names the branch when the boss has several (the rival, by his last
/// Pokemon) and is null when there is only one.</summary>
public sealed record BossTeam(string? Variant, IReadOnlyList<BossMon> Party);

/// <summary>How one of the player's Pokemon stands against one boss Pokemon, by type only (moves are not looked at):
/// <paramref name="Offence"/> is the best multiplier of the player's own types against the boss Pokemon, <paramref name="Defence"/>
/// the best multiplier of the boss Pokemon's types against the player's.</summary>
public sealed record BossPartyMatchup(string Name, double Offence, double Defence);

/// <summary>One boss Pokemon with how every member of the player's party stands against it.</summary>
public sealed record BossMonMatchup(BossMon Foe, IReadOnlyList<BossPartyMatchup> Party);

/// <summary>The preview of one boss in one game: the name and every possible team.</summary>
public sealed record BossPreview(string GameId, string Name, IReadOnlyList<BossTeam> Teams);

/// <summary>
/// Task V140-1: for a game and a boss, the party species, levels and types, and the type-chart matchup against the player's party.
/// Teams are authored from the pret decompilations in Data/bossteams/&lt;id&gt;.json (embedded; the id is the LiveMap id, as for
/// <see cref="NuzlockeBossData"/>, and the boss names are the same). Show less rather than a wrong fact: a game with no file, or a
/// boss not in it, returns null, and nothing is guessed. Pure numbers, no game memory.
/// </summary>
public sealed record BossTeamData(string Id, string Name, int Generation, string Source, IReadOnlyList<BossTeamEntry> Bosses)
{
    private static readonly Lazy<IReadOnlyList<BossTeamData>> Embedded = new(LoadEmbedded);

    public static IReadOnlyList<BossTeamData> All => Embedded.Value;

    /// <summary>The team table for a live map id (for example "pokered"), or null when that game has none yet.</summary>
    public static BossTeamData? For(string liveMapId) =>
        All.FirstOrDefault(d => string.Equals(d.Id, liveMapId, StringComparison.OrdinalIgnoreCase));

    /// <summary>The preview of the named boss, or null for an unknown boss or a game with no table.</summary>
    public static BossPreview? Preview(string liveMapId, string bossName) => For(liveMapId)?.Preview(bossName);

    public BossPreview? Preview(string bossName)
    {
        var boss = Bosses.FirstOrDefault(b => string.Equals(b.Name, bossName, StringComparison.OrdinalIgnoreCase));
        if (boss is null)
        {
            return null;
        }

        var teams = boss.Teams
            .Select(t => new BossTeam(t.Variant, [.. t.Party.Select(m => ToMon(Generation, m))]))
            .ToList();
        return new BossPreview(Id, boss.Name, teams);
    }

    private static BossMon ToMon(int generation, BossSlot slot)
    {
        var (t1, t2) = BattleHelper.SpeciesTypes(generation, slot.Species);
        return new BossMon(slot.Species, SpeciesNameOf(slot.Species), slot.Level, t1, t2);
    }

    private static string SpeciesNameOf(int species) =>
        PKHeX.Core.SpeciesName.GetSpeciesName((ushort)species, (int)PKHeX.Core.LanguageID.English);

    /// <summary>The player's party against one team, by type only. Eggs and species outside the game's range are left out.</summary>
    public IReadOnlyList<BossMonMatchup> Matchup(BossTeam team, IEnumerable<LivePartyMon> party)
    {
        ArgumentNullException.ThrowIfNull(team);
        ArgumentNullException.ThrowIfNull(party);
        var era = TypeChart.EraFor(Generation);
        var mine = party
            .Where(m => !m.Egg && m.Species >= 1)
            .Select(m => (m.SpeciesName, Types: BattleHelper.SpeciesTypes(Generation, m.Species)))
            .ToList();
        return
        [
            .. team.Party.Select(foe => new BossMonMatchup(foe,
            [
                .. mine.Select(p => new BossPartyMatchup(
                    p.SpeciesName,
                    Best(era, [p.Types.Type1, p.Types.Type2], foe.Type1, foe.Type2),
                    Best(era, [foe.Type1, foe.Type2], p.Types.Type1, p.Types.Type2))),
            ])),
        ];
    }

    /// <summary>The strongest multiplier any of the attacking types makes against a defender with one or two types.</summary>
    private static double Best(TypeChartEra era, int[] attackTypes, int defend1, int defend2) =>
        attackTypes.Max(a => defend1 == defend2
            ? TypeChart.Multiplier(era, a, defend1)
            : TypeChart.Multiplier(era, a, defend1) * TypeChart.Multiplier(era, a, defend2));

    public static BossTeamData Parse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var r = doc.RootElement;
        var bosses = r.GetProperty("bosses").EnumerateArray()
            .Select(b => new BossTeamEntry(
                b.GetProperty("name").GetString()!,
                [.. b.GetProperty("teams").EnumerateArray().Select(t => new BossTeamSlots(
                    t.TryGetProperty("variant", out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null,
                    [.. t.GetProperty("party").EnumerateArray().Select(m => new BossSlot(m.GetProperty("species").GetInt32(), m.GetProperty("level").GetInt32()))]))]))
            .ToList();
        return new BossTeamData(
            r.GetProperty("id").GetString()!,
            r.GetProperty("name").GetString()!,
            r.GetProperty("generation").GetInt32(),
            r.GetProperty("source").GetString()!,
            bosses);
    }

    private static List<BossTeamData> LoadEmbedded()
    {
        var asm = typeof(BossTeamData).Assembly;
        var all = new List<BossTeamData>();
        foreach (var name in asm.GetManifestResourceNames().Where(n => n.Contains(".bossteams.", StringComparison.Ordinal) && n.EndsWith(".json", StringComparison.Ordinal)).Order(StringComparer.Ordinal))
        {
            using var stream = asm.GetManifestResourceStream(name)!;
            using var reader = new StreamReader(stream, Encoding.UTF8);
            all.Add(Parse(reader.ReadToEnd()));
        }

        return all;
    }
}

/// <summary>One authored Pokemon: national dex number and its own level.</summary>
public sealed record BossSlot(int Species, int Level);

/// <summary>One authored team as read from the data file.</summary>
public sealed record BossTeamSlots(string? Variant, IReadOnlyList<BossSlot> Party);

/// <summary>One authored boss: name and every possible team.</summary>
public sealed record BossTeamEntry(string Name, IReadOnlyList<BossTeamSlots> Teams);
