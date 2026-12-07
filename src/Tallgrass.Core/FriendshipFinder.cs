using PKHeX.Core;

namespace Tallgrass.Core;

/// <summary>Task V145-2: one Pokemon's friendship (0 to 255; the handler's when a later game tracks it) and the friendship
/// evolutions open to it, each <see cref="EvolveStep.Ready"/> once friendship reaches <see cref="FriendshipFinder.EvolveAt"/>.</summary>
public sealed record FriendshipEntry(TeamPoolMon Mon, int Level, int Friendship, IReadOnlyList<EvolveStep> Evolutions)
{
    public bool AtMax => Friendship >= FriendshipFinder.Max;

    public bool EvolvesByFriendship => Evolutions.Count > 0;

    public bool Ready => Evolutions.Any(s => s.Ready);

    /// <summary>Friendship still needed for a friendship evolution (0 once there).</summary>
    public int ToEvolve => Math.Max(0, FriendshipFinder.EvolveAt - Friendship);
}

/// <summary>The tracker's result; every checked Pokemon is in exactly one list. <see cref="Ready"/>: evolves by friendship and has
/// enough. <see cref="Growing"/>: evolves by friendship, not there yet (closest first). <see cref="AtMax"/>: friendship 255 and no
/// friendship evolution. <see cref="Others"/>: everyone else, highest first. <see cref="NoFriendship"/> counts Gen 1 Pokemon and
/// eggs (a Gen 1 Pokemon has no friendship byte; an egg's counts steps to hatch); <see cref="Skipped"/> counts unreadable files.</summary>
public sealed record FriendshipReport(IReadOnlyList<FriendshipEntry> Ready, IReadOnlyList<FriendshipEntry> Growing,
    IReadOnlyList<FriendshipEntry> AtMax, IReadOnlyList<FriendshipEntry> Others, int Compared, int NoFriendship, int Skipped);

public static class FriendshipFinder
{
    public const int Max = 255;

    /// <summary>The friendship a Gen 2 to 7 friendship evolution needs on level-up (Gen 8 and later use 160, outside Tallgrass's
    /// range). PKHeX's evolution check does not test friendship (it can be raised later), so the number is ours.</summary>
    public const int EvolveAt = 220;

    /// <summary>Reads each Pokemon's friendship through <paramref name="read"/> (<see cref="TeamPool.Pokemon"/> in the app) and matches
    /// it against the friendship evolutions in PKHeX's table for its own game, form and gender, as <see cref="EvolveFinder"/> does.
    /// Read only: nothing is changed.</summary>
    public static FriendshipReport Find(IEnumerable<TeamPoolMon> pool, Func<TeamPoolMon, PKM?> read)
    {
        var all = new List<FriendshipEntry>();
        var none = 0;
        var skipped = 0;
        foreach (var mon in pool.Where(m => m.Species > 0))
        {
            var pk = read(mon);
            if (pk is null || pk.Species == 0 || pk.Format is < PokemonReference.FirstGeneration or > PokemonReference.LastGeneration)
            {
                skipped++;
                continue;
            }

            if (pk.Format == 1 || pk.IsEgg)
            {
                none++;
                continue;
            }

            all.Add(new FriendshipEntry(mon, pk.CurrentLevel, pk.CurrentFriendship, Evolutions(pk)));
        }

        var ready = all.Where(e => e.Ready).OrderBy(e => e.Mon.Species).ThenBy(e => e.Mon.Key, StringComparer.OrdinalIgnoreCase);
        var growing = all.Where(e => e.EvolvesByFriendship && !e.Ready).OrderByDescending(e => e.Friendship).ThenBy(e => e.Mon.Species);
        var max = all.Where(e => !e.EvolvesByFriendship && e.AtMax).OrderBy(e => e.Mon.Species).ThenBy(e => e.Mon.Key, StringComparer.OrdinalIgnoreCase);
        var others = all.Where(e => !e.EvolvesByFriendship && !e.AtMax).OrderByDescending(e => e.Friendship).ThenBy(e => e.Mon.Species);
        return new FriendshipReport([.. ready], [.. growing], [.. max], [.. others], all.Count, none, skipped);
    }

    private static List<EvolveStep> Evolutions(PKM pk)
    {
        var tree = EvolutionTree.GetEvolutionTree(pk.Context);
        var steps = new List<EvolveStep>();
        foreach (var method in tree.Forward.GetForward(pk.Species, pk.Form).Span)
        {
            if (method.Species == 0 || EvolveFinder.KindOf(method, pk.Format) != EvolveKind.Friendship || !EvolveFinder.Possible(method, pk, pk.CurrentLevel))
            {
                continue;
            }

            var how = $"with high friendship{EvolveFinder.FriendshipTime(method, pk.Format)}";
            steps.Add(new EvolveStep(method.Species, EvolveKind.Friendship, how, pk.CurrentFriendship >= EvolveAt));
        }

        return steps;
    }
}
