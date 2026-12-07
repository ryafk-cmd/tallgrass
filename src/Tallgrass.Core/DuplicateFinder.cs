using System.Globalization;
using PKHeX.Core;

namespace Tallgrass.Core;

/// <summary>Task V144-2: one Pokemon held more than once across the saves and the Vault. Copies match on species, original trainer name,
/// trainer ID (TID16 as shown before Gen 7; the secret ID, 0 before Gen 3, must match too but is not shown) and all six IVs; <see cref="Copies"/> lists where each one lives, in pool order.</summary>
public sealed record DuplicateGroup(int Species, string Ot, int TrainerId, IReadOnlyList<int> Ivs, IReadOnlyList<TeamPoolMon> Copies)
{
    public string Name => SpeciesName.GetSpeciesName((ushort)Species, (int)LanguageID.English);

    /// <summary>"OT RED, ID 12345, IVs 15/10/8/12/12/9".</summary>
    public string Identity => $"OT {(Ot.Length > 0 ? Ot : "unnamed")}, ID {TrainerId.ToString("D5", CultureInfo.InvariantCulture)}, IVs {string.Join('/', Ivs.Select(v => v.ToString(CultureInfo.InvariantCulture)))}";
}

/// <summary>The finder's result: the groups, how many Pokemon were compared and how many files could not be read (left out, never
/// guessed).</summary>
public sealed record DuplicateReport(IReadOnlyList<DuplicateGroup> Groups, int Compared, int Skipped)
{
    /// <summary>Copies beyond the first of each group: what could be cleared out.</summary>
    public int Extra => Groups.Sum(g => g.Copies.Count - 1);
}

public static class DuplicateFinder
{
    /// <summary>Groups the pool's Pokemon that are the same Pokemon held twice or more, by species then OT. <paramref name="read"/> gives
    /// the Pokemon's PKHeX view (<see cref="TeamPool.Pokemon"/> in the app); a Pokemon it cannot read is counted in Skipped. Read only.</summary>
    public static DuplicateReport Find(IEnumerable<TeamPoolMon> pool, Func<TeamPoolMon, PKM?> read)
    {
        var groups = new Dictionary<string, List<(TeamPoolMon Mon, PKM Pk)>>(StringComparer.Ordinal);
        var compared = 0;
        var skipped = 0;
        foreach (var mon in pool.Where(m => m.Species > 0))
        {
            var pk = read(mon);
            if (pk is null || pk.Species == 0)
            {
                skipped++;
                continue;
            }

            compared++;
            var key = KeyOf(pk);
            if (!groups.TryGetValue(key, out var list))
            {
                groups[key] = list = [];
            }

            list.Add((mon, pk));
        }

        var found = groups.Values.Where(g => g.Count > 1).Select(g =>
        {
            var pk = g[0].Pk;
            return new DuplicateGroup(pk.Species, pk.OriginalTrainerName.Trim(), pk.TID16, IvsOf(pk), [.. g.Select(c => c.Mon)]);
        });
        return new DuplicateReport(
            [.. found.OrderBy(g => g.Species).ThenBy(g => g.Ot, StringComparer.Ordinal).ThenBy(g => g.TrainerId)], compared, skipped);
    }

    private static int[] IvsOf(PKM pk) => [pk.IV_HP, pk.IV_ATK, pk.IV_DEF, pk.IV_SPA, pk.IV_SPD, pk.IV_SPE];

    private static string KeyOf(PKM pk) =>
        string.Join('|', pk.Species.ToString(CultureInfo.InvariantCulture), pk.OriginalTrainerName.Trim(),
            pk.TID16.ToString(CultureInfo.InvariantCulture), pk.SID16.ToString(CultureInfo.InvariantCulture),
            string.Join(',', IvsOf(pk).Select(v => v.ToString(CultureInfo.InvariantCulture))));
}
