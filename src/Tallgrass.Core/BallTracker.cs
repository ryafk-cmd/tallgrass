using PKHeX.Core;

namespace Tallgrass.Core;

/// <summary>Task V144-4: one species held in one ball: how many copies and where they are.</summary>
public sealed record BallSpecies(int Species, IReadOnlyList<TeamPoolMon> Copies)
{
    public string Name => SpeciesName.GetSpeciesName((ushort)Species, (int)LanguageID.English);
}

/// <summary>One Poke Ball type (PKHeX's <see cref="PKHeX.Core.Ball"/> id) and the species owned in it, by National Dex number.</summary>
public sealed record BallRow(int Ball, string Name, IReadOnlyList<BallSpecies> Species);

/// <summary>The ball grid: every ball the player's games can hold (<see cref="Balls"/>, used or not) against the species owned in each.
/// <see cref="NoBall"/> counts Game Boy and Game Boy Color Pokemon, which store no ball; <see cref="Skipped"/> counts files that could
/// not be read (left out, never guessed).</summary>
public sealed record BallReport(IReadOnlyList<BallRow> Balls, int Compared, int NoBall, int Skipped)
{
    public IEnumerable<BallRow> Used => Balls.Where(b => b.Species.Count > 0);

    public IEnumerable<BallRow> Unused => Balls.Where(b => b.Species.Count == 0);

    /// <summary>Species-and-ball pairs owned: the collector's score.</summary>
    public int Pairs => Balls.Sum(b => b.Species.Count);

    /// <summary>How many copies of <paramref name="species"/> sit in <paramref name="ball"/> (0 when none).</summary>
    public int Cell(int species, int ball) =>
        Balls.FirstOrDefault(b => b.Ball == ball)?.Species.FirstOrDefault(s => s.Species == species)?.Copies.Count ?? 0;
}

public static class BallTracker
{
    /// <summary>Highest ball id in Gen 3-7 (Beast Ball, Sun and Moon). Strange Ball and the Legends: Arceus balls come later.</summary>
    public const int LastBall = (int)PKHeX.Core.Ball.Beast;

    /// <summary>Reads the ball stored on each Pokemon (Gen 3 and later) and groups species by ball. The grid lists every ball up to the
    /// newest one the player's Pokemon can hold (PKHeX's <see cref="PKM.MaxBallID"/>), so a Gen 3-only collection is not padded with
    /// Dream and Beast Balls. Poke, Great, Ultra and Master Ball come first, then the rest in PKHeX id order. Read only.</summary>
    public static BallReport Build(IEnumerable<TeamPoolMon> pool, Func<TeamPoolMon, PKM?> read)
    {
        var held = new Dictionary<int, Dictionary<int, List<TeamPoolMon>>>();
        var compared = 0;
        var noBall = 0;
        var skipped = 0;
        var maxBall = 0;
        foreach (var mon in pool.Where(m => m.Species > 0))
        {
            var pk = read(mon);
            if (pk is null || pk.Species == 0 || pk.Format is < PokemonReference.FirstGeneration or > PokemonReference.LastGeneration)
            {
                skipped++;
                continue;
            }

            if (pk.Format < 3)
            {
                compared++;
                noBall++;
                continue;
            }

            var ball = pk.Ball;
            if (ball is 0 or > LastBall)
            {
                skipped++; // no ball, or a ball id no Gen 3-7 game has: not guessed
                continue;
            }

            compared++;
            maxBall = Math.Max(maxBall, Math.Min(pk.MaxBallID, LastBall));
            var bySpecies = held.TryGetValue(ball, out var b) ? b : held[ball] = [];
            (bySpecies.TryGetValue(pk.Species, out var copies) ? copies : bySpecies[pk.Species] = []).Add(mon);
        }

        maxBall = Math.Max(maxBall, held.Count == 0 ? 0 : held.Keys.Max());
        var names = GameInfo.GetStrings("en").balllist;
        var rows = Order(maxBall)
            .Select(id => new BallRow(id, id < names.Length ? names[id] : ((Ball)id).ToString(),
                held.TryGetValue(id, out var s)
                    ? [.. s.OrderBy(p => p.Key).Select(p => new BallSpecies(p.Key, p.Value))]
                    : []))
            .ToList();
        return new BallReport(rows, compared, noBall, skipped);
    }

    /// <summary>Ball ids 1..<paramref name="max"/>, the four everyday balls first.</summary>
    public static IEnumerable<int> Order(int max)
    {
        int[] first = [(int)Ball.Poke, (int)Ball.Great, (int)Ball.Ultra, (int)Ball.Master];
        return first.Where(id => id <= max).Concat(Enumerable.Range(1, Math.Max(0, max)).Except(first));
    }
}
