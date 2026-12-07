using PKHeX.Core;

namespace Tallgrass.Core;

/// <summary>One team member as the report card sees it: its own types and the types it attacks with (modern numbering, see <see cref="TypeChart"/>).
/// <paramref name="MoveTypes"/> (V151-1) is only the types of the damaging moves it knows, without its own types.
/// <paramref name="BaseSpeed"/> and <paramref name="Speed"/> (V152-2) are the species' base Speed and the Speed stat at its current level (0 = not read).</summary>
public sealed record TeamReportMember(string Name, int Generation, int Type1, int Type2, IReadOnlyList<int> AttackTypes, IReadOnlyList<int>? MoveTypes = null,
    int BaseSpeed = 0, int Speed = 0);

/// <summary>One row of the team's speed order (V152-2): <paramref name="Rank"/> is shared by ties (1, 1, 3), <paramref name="Outspeeds"/> counts the teammates it is strictly faster than.</summary>
public sealed record SpeedEntry(string Name, int Value, int Rank, bool Tied, int Outspeeds);

/// <summary>A defending type and the members whose chosen moves hit it super-effectively (V151-1).</summary>
public sealed record MoveCoverage(int Type, IReadOnlyList<string> By)
{
    public string Name => TypeChart.Name(Type);
}

/// <summary>An attacking type that hits several members hard: who is weak to it and who takes it at half or less.</summary>
public sealed record SharedWeakness(int Type, IReadOnlyList<string> Weak, IReadOnlyList<string> Resist)
{
    public string Name => TypeChart.Name(Type);
}

/// <summary>The whole card: the chart it used, shared weaknesses (worst first), types nobody hits super-effectively and a one-line verdict.</summary>
public sealed record TeamReportCard(TypeChartEra Era, int Members, IReadOnlyList<SharedWeakness> SharedWeaknesses, IReadOnlyList<int> Uncovered, string Verdict)
{
    /// <summary>V151-1: types hit super-effectively by at least one member's chosen damaging move, with who does it (chart order).</summary>
    public IReadOnlyList<MoveCoverage> MovesHit { get; init; } = [];

    /// <summary>V151-1: types no chosen move on the team hits super-effectively.</summary>
    public IReadOnlyList<int> MovesMiss { get; init; } = [];

    /// <summary>V151-1: members that know at least one damaging move the card could count.</summary>
    public int MembersWithMoves { get; init; }

    /// <summary>V152-2: the team fastest to slowest (empty under two members, or when no member has a Speed figure).</summary>
    public IReadOnlyList<SpeedEntry> SpeedOrder { get; init; } = [];

    /// <summary>V152-2: "Speed" (the stat at each Pokémon's level, when every member's was read) or "base Speed" (the species figure).</summary>
    public string SpeedBasis { get; init; } = "";

    /// <summary>V152-2: one line on who outspeeds whom.</summary>
    public string SpeedLine { get; init; } = "";
}

/// <summary>
/// Task V141-4: the Team builder's report card (idea 2 of reports/Feature ideas after v1.40.md). Pure type-chart arithmetic over the
/// members' own types and their damaging moves; it reads nothing from a game and changes nothing.
/// </summary>
public static class TeamReport
{
    /// <summary>The member as the card counts it: its own format's types (Gen 1 Clefairy stays Normal) and the types of its own types plus
    /// every damaging move. Move power comes from <see cref="BattleMoves"/> (Gen 1-3 moves); a newer move has no figure there and is not counted.</summary>
    public static TeamReportMember Member(PKM pk)
    {
        ArgumentNullException.ThrowIfNull(pk);
        var names = GameInfo.Strings.specieslist;
        var name = pk.Species < names.Length ? names[pk.Species] : "#" + pk.Species;
        var generation = Math.Clamp((int)pk.Format, 1, 9);
        var info = pk.PersonalInfo;
        var type1 = Modern(generation, info.Type1);
        var type2 = Modern(generation, info.Type2);
        var attack = new List<int> { type1 };
        var moveTypes = new List<int>();
        if (type2 != type1)
        {
            attack.Add(type2);
        }

        for (var i = 0; i < 4; i++)
        {
            var move = pk.GetMove(i);
            if (move == 0 || BattleMoves.Power(move, Math.Min(generation, 3)) == 0)
            {
                continue;
            }

            var type = (int)MoveInfo.GetType(move, pk.Context);
            if (type is >= 0 and < 18 && !attack.Contains(type))
            {
                attack.Add(type);
            }

            if (type is >= 0 and < 18 && !moveTypes.Contains(type))
            {
                moveTypes.Add(type);
            }
        }

        return new TeamReportMember(name, generation, type1, type2, attack, moveTypes, info.SPE, SpeedStat(pk));
    }

    // V152-2: the Speed stat at the Pokémon's own level, worked out from its IVs/DVs, EVs/stat experience and nature (as the Vault stat card does); 0 when it cannot be.
    private static int SpeedStat(PKM pk)
    {
        try
        {
            var copy = pk.Clone();
            copy.ResetPartyStats();
            return Math.Max(0, copy.Stat_SPE);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or IndexOutOfRangeException)
        {
            return 0;
        }
    }

    /// <summary>The chart for the team: the newest generation among the members, so a Gen 6 Pokemon brings Fairy in.</summary>
    public static TypeChartEra EraOf(IReadOnlyList<TeamReportMember> members) =>
        TypeChart.EraFor(members.Count == 0 ? 3 : members.Max(m => m.Generation));

    /// <summary>How many members must be weak to a type for it to count as shared: half the team rounded up, at least two.</summary>
    public static int SharedThreshold(int members) => Math.Max(2, (members + 1) / 2);

    public static TeamReportCard Build(IReadOnlyList<TeamReportMember> members) => Build(EraOf(members), members);

    public static TeamReportCard Build(TypeChartEra era, IReadOnlyList<TeamReportMember> members)
    {
        ArgumentNullException.ThrowIfNull(members);
        var types = TypeChart.Types(era);
        var shared = new List<SharedWeakness>();
        if (members.Count >= 2)
        {
            var threshold = SharedThreshold(members.Count);
            foreach (var attack in types)
            {
                var weak = members.Where(m => Hit(era, attack, m) > 1).Select(m => m.Name).ToList();
                if (weak.Count >= threshold)
                {
                    shared.Add(new SharedWeakness(attack, weak, [.. members.Where(m => Hit(era, attack, m) < 1).Select(m => m.Name)]));
                }
            }
        }

        var ordered = shared.OrderByDescending(s => s.Weak.Count).ThenBy(s => s.Resist.Count).ThenBy(s => s.Type).ToList();
        List<int> uncovered = members.Count == 0
            ? []
            : types.Where(defend => !members.Any(m => m.AttackTypes.Any(a => TypeChart.Multiplier(era, a, defend) >= 2))).ToList();
        var hit = new List<MoveCoverage>();
        var miss = new List<int>();
        foreach (var defend in types)
        {
            var by = members.Where(m => (m.MoveTypes ?? []).Any(a => TypeChart.Multiplier(era, a, defend) >= 2)).Select(m => m.Name).ToList();
            if (by.Count > 0)
            {
                hit.Add(new MoveCoverage(defend, by));
            }
            else
            {
                miss.Add(defend);
            }
        }

        var speed = SpeedOf(members);
        return new TeamReportCard(era, members.Count, ordered, uncovered, Verdict(members.Count, ordered, uncovered))
        {
            MovesHit = hit,
            MovesMiss = miss,
            MembersWithMoves = members.Count(m => (m.MoveTypes?.Count ?? 0) > 0),
            SpeedOrder = speed.Order,
            SpeedBasis = speed.Basis,
            SpeedLine = speed.Line,
        };
    }

    /// <summary>V152-2: fastest to slowest. Uses the Speed stat when every member's was read, else every member's base Speed (never a mix);
    /// members with neither figure are left out. Ties share a rank. Under two ranked members there is no order to show.</summary>
    private static (IReadOnlyList<SpeedEntry> Order, string Basis, string Line) SpeedOf(IReadOnlyList<TeamReportMember> members)
    {
        var useStat = members.Count > 0 && members.All(m => m.Speed > 0);
        var seen = new Dictionary<string, int>();
        var counted = members.Select(m => (m.Name, Value: useStat ? m.Speed : m.BaseSpeed)).Where(m => m.Value > 0).ToList();
        var ranked = counted.Select(m =>
            {
                var same = counted.Count(o => o.Name == m.Name);
                seen[m.Name] = seen.GetValueOrDefault(m.Name) + 1;
                return (Name: same > 1 ? $"{m.Name} #{seen[m.Name]}" : m.Name, m.Value);
            })
            .OrderByDescending(m => m.Value).ToList();
        if (ranked.Count < 2)
        {
            return ([], "", "");
        }

        var order = new List<SpeedEntry>();
        for (var i = 0; i < ranked.Count; i++)
        {
            var value = ranked[i].Value;
            var rank = ranked.FindIndex(m => m.Value == value) + 1;
            var tied = ranked.Count(m => m.Value == value) > 1;
            order.Add(new SpeedEntry(ranked[i].Name, value, rank, tied, ranked.Count(m => m.Value < value)));
        }

        var top = order.Where(e => e.Rank == 1).ToList();
        var last = order.Where(e => e.Value == order[^1].Value).ToList();
        string line;
        if (top.Count == order.Count)
        {
            line = $"All {order.Count} tie at {order[0].Value}: nobody outspeeds anybody.";
        }
        else
        {
            var fast = top.Count == 1
                ? $"{top[0].Name} ({top[0].Value}) outspeeds {(order.Count == 2 ? "the other one" : $"the other {order.Count - 1}")}"
                : $"{Join(top.Select(e => e.Name))} tie for fastest ({top[0].Value}) and outspeed {(order.Count - top.Count == 1 ? "the other one" : $"the other {order.Count - top.Count}")}";
            var slow = last.Count == 1
                ? $"{last[0].Name} ({last[0].Value}) is outspeeded by {(order.Count == 2 ? "the other one" : $"all {order.Count - 1} others")}"
                : $"{Join(last.Select(e => e.Name))} tie for slowest ({last[0].Value})";
            line = fast + "; " + slow + ".";
        }

        return (order, useStat ? "Speed" : "base Speed", line);
    }

    private static string Join(IEnumerable<string> names)
    {
        var list = names.ToList();
        return list.Count <= 1 ? string.Join("", list) : string.Join(", ", list.Take(list.Count - 1)) + " and " + list[^1];
    }

    private static double Hit(TypeChartEra era, int attack, TeamReportMember m)
    {
        var x = TypeChart.Multiplier(era, attack, m.Type1);
        return m.Type2 == m.Type1 ? x : x * TypeChart.Multiplier(era, attack, m.Type2);
    }

    private static string Verdict(int members, List<SharedWeakness> shared, List<int> uncovered)
    {
        if (members == 0)
        {
            return "Add Pokémon to the team to see its report card.";
        }

        if (shared.Count == 0 && uncovered.Count == 0)
        {
            return members == 1
                ? "One Pokémon hits every type hard. Add more to check shared weaknesses."
                : "Well balanced: no shared weakness, and every type is hit super-effectively by someone.";
        }

        if (shared.Count > 0)
        {
            var worst = shared[0];
            var resist = worst.Resist.Count == 0 ? "nobody resists it" : $"{worst.Resist.Count} resist{(worst.Resist.Count == 1 ? "s" : "")} it";
            return $"Watch out for {worst.Name}: {worst.Weak.Count} of {members} weak, {resist}.";
        }

        return uncovered.Count == 1
            ? $"No shared weakness. Nobody hits {TypeChart.Name(uncovered[0])} super-effectively."
            : $"No shared weakness. Nobody hits {uncovered.Count} types super-effectively.";
    }

    private static int Modern(int generation, int type)
    {
        var modern = BattleHelper.ModernType(generation, type);
        return modern is >= 0 and < 18 ? modern : 0;
    }
}
