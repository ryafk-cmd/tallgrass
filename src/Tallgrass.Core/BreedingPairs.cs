using System.Collections.Concurrent;
using PKHeX.Core;

namespace Tallgrass.Core;

/// <summary>How a game picks the IVs an egg inherits. Sources and sampled odds: plans/V146-4.md.</summary>
public enum EggIvRule
{
    /// <summary>RS, FRLG, HGSS, BW, B2W2: three different stats, each from a random parent.</summary>
    Distinct3,

    /// <summary>Emerald and DPPt: three rolls where the list loses HP after the first roll and Def after the second, so a stat can be
    /// picked twice (1-3 stats; HP 1/6, Def 1/3, the rest 1/2).</summary>
    EmeraldBug,

    /// <summary>Gen 6-7 with a Destiny Knot on either parent: five different stats, each from a random parent (V147-5).</summary>
    Distinct5,
}

/// <summary>Which parent may hold an Everstone to pass its nature, and how often it works.</summary>
public enum EverstoneRule
{
    None,
    MotherOrDitto50,
    Either50,
    Either100,
}

/// <summary>Task V146-4a: the breeding rules of one Gen 3-7 game (Gen 6-7 added in V147-5). <see cref="For"/> is null for every other game.</summary>
public sealed record BreedingRules(string Name, int Generation, EggIvRule Ivs, bool PowerItems, EverstoneRule Everstone, IPersonalTable Personal)
{
    public const string NotCovered = "Not covered";

    /// <summary>Gen 6+: a Destiny Knot on either parent passes five IVs instead of three.</summary>
    public bool DestinyKnot => Generation >= 6;

    /// <summary>The power item that passes each stat (IV order HP, Atk, Def, SpA, SpD, Spe), Gen 4-5.</summary>
    public static readonly string[] PowerItemNames = ["Power Weight", "Power Bracer", "Power Belt", "Power Lens", "Power Band", "Power Anklet"];

    public static BreedingRules? For(GameVersion game) => game switch
    {
        GameVersion.R or GameVersion.S => new("Ruby / Sapphire", 3, EggIvRule.Distinct3, false, EverstoneRule.None, PersonalTable.RS),
        GameVersion.E => new("Emerald", 3, EggIvRule.EmeraldBug, false, EverstoneRule.MotherOrDitto50, PersonalTable.E),
        GameVersion.FR => new("FireRed", 3, EggIvRule.Distinct3, false, EverstoneRule.None, PersonalTable.FR),
        GameVersion.LG => new("LeafGreen", 3, EggIvRule.Distinct3, false, EverstoneRule.None, PersonalTable.LG),
        GameVersion.D or GameVersion.P => new("Diamond / Pearl", 4, EggIvRule.EmeraldBug, true, EverstoneRule.MotherOrDitto50, PersonalTable.DP),
        GameVersion.Pt => new("Platinum", 4, EggIvRule.EmeraldBug, true, EverstoneRule.MotherOrDitto50, PersonalTable.Pt),
        GameVersion.HG or GameVersion.SS => new("HeartGold / SoulSilver", 4, EggIvRule.Distinct3, true, EverstoneRule.Either50, PersonalTable.HGSS),
        GameVersion.B or GameVersion.W => new("Black / White", 5, EggIvRule.Distinct3, true, EverstoneRule.Either50, PersonalTable.BW),
        GameVersion.B2 or GameVersion.W2 => new("Black 2 / White 2", 5, EggIvRule.Distinct3, true, EverstoneRule.Either100, PersonalTable.B2W2),
        GameVersion.X or GameVersion.Y => new("X / Y", 6, EggIvRule.Distinct3, true, EverstoneRule.Either100, PersonalTable.XY),
        GameVersion.OR or GameVersion.AS => new("Omega Ruby / Alpha Sapphire", 6, EggIvRule.Distinct3, true, EverstoneRule.Either100, PersonalTable.AO),
        GameVersion.SN or GameVersion.MN => new("Sun / Moon", 7, EggIvRule.Distinct3, true, EverstoneRule.Either100, PersonalTable.SM),
        GameVersion.US or GameVersion.UM => new("Ultra Sun / Ultra Moon", 7, EggIvRule.Distinct3, true, EverstoneRule.Either100, PersonalTable.USUM),
        _ => null,
    };
}

/// <summary>One ranked pair. <see cref="EggParent"/> decides the egg's species (the mother, or the partner of a Ditto); <see cref="Partner"/> is the
/// other parent. Items are "" for none. <see cref="GoalChance"/> is the chance one egg has every wanted IV and the nature;
/// <see cref="ExpectedMet"/> is how many wanted IVs an egg meets on average.</summary>
public sealed record BreedingPair(TeamPoolMon EggParent, TeamPoolMon Partner, string EggParentItem, string PartnerItem, double GoalChance,
    double NatureChance, double ExpectedMet, int EggSpecies, IReadOnlyList<string> Notes)
{
    /// <summary>Every Gen 3-5 egg hatches in a Poké Ball whatever the parents' balls (PKHeX EncounterEgg3/4/5.FixedBall).</summary>
    public const string Ball = "Poké Ball";
}

/// <summary>The finder's answer for one game: null <see cref="Rules"/> means the game is not covered (<see cref="BreedingRules.NotCovered"/>).</summary>
public sealed record BreedingPairResult(BreedingRules? Rules, IReadOnlyList<BreedingPair> Pairs, int Parents);

/// <summary>Task V146-4a: ranks pairs of owned Pokemon by the chance their egg meets the breeding goal in one Gen 3-5 game, with the
/// Everstone and power item to hold. The goal needs a species or the pairs are any breedable pair.</summary>
public static class BreedingPairs
{
    public const int PerRole = 40;
    public const int MaxPairs = 10;
    private const int Ditto = BreedingGoal.Ditto;
    private const int EggGroupUndiscovered = 15;

    /// <summary>Stat indexes (our IV order) in the game's own list order HP, Atk, Def, Spe, SpA, SpD; the bug removes list positions 0 and 1.</summary>
    private static readonly int[] GameOrder = [0, 1, 2, 5, 3, 4];

    private static readonly ConcurrentDictionary<(EggIvRule, int, int), IReadOnlyList<(byte[] From, double P)>> Outcomes = new();

    private sealed record Parent(TeamPoolMon Mon, PKM Pk, int[] Ivs, int Nature, int Gender, PersonalInfo Info);

    public static BreedingPairResult Rank(BreedingGoal goal, IEnumerable<TeamPoolMon> pool, Func<TeamPoolMon, PKM?> read, GameVersion game)
    {
        var rules = BreedingRules.For(game);
        if (rules is null)
        {
            return new(null, [], 0);
        }

        var parents = new List<(Parent P, BreedingCandidate C)>();
        foreach (var mon in pool)
        {
            if (read(mon) is not { } pk || pk.IsEgg || pk.Format < 3 || pk.Format > rules.Generation || pk.Species == 0 || pk.Species > rules.Personal.MaxSpeciesID)
            {
                continue;
            }

            var info = rules.Personal[pk.Species];
            if (info.EggGroup1 == EggGroupUndiscovered || info.EggGroup2 == EggGroupUndiscovered)
            {
                continue;
            }

            int[] ivs = [pk.IV_HP, pk.IV_ATK, pk.IV_DEF, pk.IV_SPA, pk.IV_SPD, pk.IV_SPE];
            parents.Add((new Parent(mon, pk, ivs, (int)pk.Nature, pk.Gender, info), BreedingTracker.Measure(goal, mon, pk)));
        }

        static IEnumerable<Parent> Top(IEnumerable<(Parent P, BreedingCandidate C)> list) =>
            list.Select((x, i) => (x, i)).OrderBy(t => t.x.C.Missing.Count).ThenBy(t => t.x.C.PointsShort).ThenBy(t => t.i).Take(PerRole).Select(t => t.x.P);

        var eggSide = Top(parents.Where(x => x.P.Pk.Species != Ditto && (goal.Species == 0 || BreedingTracker.FamilyOf(x.P.Pk.Species) == BreedingTracker.FamilyOf(goal.Species)))).ToList();
        var partners = Top(parents).ToList();
        var pairs = new List<(BreedingPair Pair, int Order)>();
        foreach (var a in eggSide)
        {
            foreach (var b in partners)
            {
                if (!ReferenceEquals(a, b) && CanBreed(a, b) && (b.Pk.Species == Ditto || a.Gender == 1))
                {
                    pairs.Add((Best(goal, rules, a, b), pairs.Count));
                }
            }
        }

        var ranked = pairs.OrderByDescending(p => p.Pair.GoalChance).ThenByDescending(p => p.Pair.ExpectedMet).ThenBy(p => p.Order)
            .Select(p => p.Pair).Take(MaxPairs).ToList();
        return new(rules, ranked, parents.Count);
    }

    /// <summary>Male + female sharing an egg group, or Ditto + any breedable non-Ditto (genderless too); never Ditto + Ditto.</summary>
    private static bool CanBreed(Parent a, Parent b)
    {
        var aDitto = a.Pk.Species == Ditto;
        var bDitto = b.Pk.Species == Ditto;
        if (aDitto || bDitto)
        {
            return aDitto != bDitto;
        }

        var oneOfEach = (a.Gender, b.Gender) is (0, 1) or (1, 0);
        int[] ga = [a.Info.EggGroup1, a.Info.EggGroup2];
        var shared = ga.Contains(b.Info.EggGroup1) || ga.Contains(b.Info.EggGroup2);
        return oneOfEach && shared;
    }

    /// <summary>The best item choice for the pair: none, an Everstone on a parent with the goal nature where the game allows it, and at most one
    /// power item on a parent whose IV meets the want (both parents holding one makes only one of them work); Gen 6+ adds a Destiny Knot on
    /// either parent (one knot is enough).</summary>
    private static BreedingPair Best(BreedingGoal goal, BreedingRules rules, Parent egg, Parent partner)
    {
        var choicesEgg = Items(goal, rules, egg, egg.Gender == 1 || egg.Pk.Species == Ditto);
        var choicesPartner = Items(goal, rules, partner, partner.Gender == 1 || partner.Pk.Species == Ditto);
        var notes = Notes(rules, egg, partner);
        BreedingPair? best = null;
        var bestItems = int.MaxValue;
        foreach (var ie in choicesEgg)
        {
            foreach (var ip in choicesPartner)
            {
                if ((ie.Power >= 0 && ip.Power >= 0) || (ie.Knot && ip.Knot))
                {
                    continue;
                }

                var nature = NatureChance(goal, rules, ie.Everstone ? egg : ip.Everstone ? partner : null);
                var ivRule = ie.Knot || ip.Knot ? EggIvRule.Distinct5 : rules.Ivs;
                var (ivChance, met) = IvChance(goal, ivRule, egg, partner, ie.Power >= 0 ? (ie.Power, 1) : ip.Power >= 0 ? (ip.Power, 2) : (-1, 0));
                var items = (ie.Name.Length > 0 ? 1 : 0) + (ip.Name.Length > 0 ? 1 : 0);
                var power = ie.Power >= 0 || ip.Power >= 0;
                var pair = new BreedingPair(egg.Mon, partner.Mon, ie.Name, ip.Name, nature * ivChance, nature, met, BreedingTracker.FamilyOf(egg.Pk.Species),
                    power && rules.Ivs == EggIvRule.EmeraldBug ? [.. notes, "Power item odds in this game are an estimate"] : notes);
                if (best is null || pair.GoalChance > best.GoalChance + 1e-12
                    || (Math.Abs(pair.GoalChance - best.GoalChance) <= 1e-12 && (pair.ExpectedMet > best.ExpectedMet + 1e-12
                        || (Math.Abs(pair.ExpectedMet - best.ExpectedMet) <= 1e-12 && items < bestItems))))
                {
                    best = pair;
                    bestItems = items;
                }
            }
        }

        return best!;
    }

    private static List<(string Name, bool Everstone, int Power, bool Knot)> Items(BreedingGoal goal, BreedingRules rules, Parent p, bool motherOrDitto)
    {
        var list = new List<(string, bool, int, bool)> { ("", false, -1, false) };
        var everstone = rules.Everstone switch
        {
            EverstoneRule.MotherOrDitto50 => motherOrDitto,
            EverstoneRule.Either50 or EverstoneRule.Either100 => true,
            _ => false,
        };
        if (everstone && goal.Nature >= 0 && p.Nature == goal.Nature)
        {
            list.Add(("Everstone", true, -1, false));
        }

        for (var s = 0; rules.PowerItems && s < 6; s++)
        {
            if (goal.Ivs[s] is { } want && p.Ivs[s] >= want)
            {
                list.Add((BreedingRules.PowerItemNames[s], false, s, false));
            }
        }

        if (rules.DestinyKnot && goal.Ivs.Any(w => w is not null))
        {
            list.Add(("Destiny Knot", false, -1, true));
        }

        return list;
    }

    private static double NatureChance(BreedingGoal goal, BreedingRules rules, Parent? holder)
    {
        if (goal.Nature < 0)
        {
            return 1;
        }

        var pass = holder is null ? 0 : rules.Everstone == EverstoneRule.Either100 ? 1.0 : 0.5;
        return pass + ((1 - pass) / 25);
    }

    /// <summary>The chance every wanted IV meets its want, and the expected count that do. A random IV meets w with (32 - w) / 32.</summary>
    private static (double All, double Met) IvChance(BreedingGoal goal, EggIvRule rule, Parent a, Parent b, (int Stat, int From) forced)
    {
        var all = 0.0;
        var met = 0.0;
        foreach (var (from, p) in OutcomesFor(rule, forced.Stat, forced.From))
        {
            var each = 1.0;
            for (var s = 0; s < 6; s++)
            {
                if (goal.Ivs[s] is not { } want)
                {
                    continue;
                }

                var ok = from[s] switch
                {
                    1 => a.Ivs[s] >= want ? 1.0 : 0.0,
                    2 => b.Ivs[s] >= want ? 1.0 : 0.0,
                    _ => (32.0 - want) / 32,
                };
                each *= ok;
                met += p * ok;
            }

            all += p * each;
        }

        return (all, met);
    }

    /// <summary>Every way the egg's six IV sources (0 random, 1 parent A, 2 parent B) can come out, with its chance. <paramref name="stat"/> is
    /// the power item's stat (-1 none) held by parent <paramref name="from"/>: it takes the first slot.</summary>
    internal static IReadOnlyList<(byte[] From, double P)> OutcomesFor(EggIvRule rule, int stat, int from) =>
        Outcomes.GetOrAdd((rule, stat, from), k => Enumerate(k.Item1, k.Item2, k.Item3));

    private static List<(byte[] From, double P)> Enumerate(EggIvRule rule, int stat, int from)
    {
        var acc = new Dictionary<string, (byte[] From, double P)>();
        void Add(byte[] v, double p)
        {
            var key = Convert.ToHexString(v);
            acc[key] = acc.TryGetValue(key, out var e) ? (e.From, e.P + p) : ((byte[])v.Clone(), p);
        }

        // First slot: the power item's stat, or a roll over the full list (each parent 1/2).
        var firsts = stat >= 0 ? [(stat, (byte)from, 1.0)] : GameOrder.SelectMany(s => new[] { (s, (byte)1, 1.0 / 12), (s, (byte)2, 1.0 / 12) }).ToArray();
        foreach (var (s1, p1, q1) in firsts)
        {
            var v1 = new byte[6];
            v1[s1] = p1;
            if (rule == EggIvRule.EmeraldBug)
            {
                // Rolls 2 and 3 pick from the list after positions 0 then 1 are removed (by place, not by the stat already used); a later roll overwrites.
                var list = GameOrder.ToList();
                list.RemoveAt(0);
                foreach (var s2 in list)
                {
                    var list3 = list.ToList();
                    list3.RemoveAt(1);
                    foreach (var s3 in list3)
                    {
                        for (byte p2 = 1; p2 <= 2; p2++)
                        {
                            for (byte p3 = 1; p3 <= 2; p3++)
                            {
                                var v = (byte[])v1.Clone();
                                v[s2] = p2;
                                v[s3] = p3;
                                Add(v, q1 / list.Count / list3.Count / 4);
                            }
                        }
                    }
                }

                continue;
            }

            // Distinct3 / Distinct5: two (or four) more different stats from the five left, each from a random parent.
            var rest = Enumerable.Range(0, 6).Where(s => s != s1).ToArray();
            var more = rule == EggIvRule.Distinct5 ? 4 : 2;
            var picks = Enumerable.Range(0, 1 << rest.Length).Where(m => int.PopCount(m) == more).ToArray();
            foreach (var mask in picks)
            {
                var stats = Enumerable.Range(0, rest.Length).Where(i => (mask & (1 << i)) != 0).Select(i => rest[i]).ToArray();
                for (var who = 0; who < 1 << more; who++)
                {
                    var v = (byte[])v1.Clone();
                    for (var k = 0; k < more; k++)
                    {
                        v[stats[k]] = (byte)(((who >> k) & 1) + 1);
                    }

                    Add(v, q1 / picks.Length / (1 << more));
                }
            }
        }

        return [.. acc.Values];
    }

    private static List<string> Notes(BreedingRules rules, Parent egg, Parent partner)
    {
        var notes = new List<string> { EggBall(rules, egg, partner) };
        if (rules.Ivs == EggIvRule.EmeraldBug)
        {
            notes.Add($"{rules.Name} passes 1 to 3 IVs (a game bug)");
        }

        // Gen 6: only a mother passes her hidden ability; Gen 7 also a male or genderless parent bred with Ditto (60% either way).
        if (rules.Generation >= 6 && egg.Pk.AbilityNumber == 4 && (egg.Gender == 1 || (rules.Generation >= 7 && partner.Pk.Species == Ditto)))
        {
            notes.Add($"Hidden ability passes 60% of the time ({SpeciesFinder.NameOf(egg.Pk.Species)} has it)");
        }

        return notes;
    }

    /// <summary>The egg's ball. Gen 3-5: always a Poké Ball. Gen 6: the mother's ball; a male or genderless parent with Ditto gives a Poké Ball.
    /// Gen 7: also the non-Ditto parent's ball with Ditto, and either parent's ball (50%) when both are the same species. A Master or Cherish
    /// Ball is never passed (Poké Ball instead).</summary>
    private static string EggBall(BreedingRules rules, Parent egg, Parent partner)
    {
        if (rules.Generation < 6)
        {
            return $"The egg hatches in a {BreedingPair.Ball}";
        }

        var withDitto = partner.Pk.Species == Ditto;
        if (rules.Generation >= 7 && !withDitto && egg.Pk.Species == partner.Pk.Species && BallName(egg.Pk) != BallName(partner.Pk))
        {
            return $"The egg hatches in a {BallName(egg.Pk)} or a {BallName(partner.Pk)} (half each)";
        }

        var passes = egg.Gender == 1 || (rules.Generation >= 7 && withDitto);
        return $"The egg hatches in a {(passes ? BallName(egg.Pk) : BreedingPair.Ball)}";
    }

    private static string BallName(PKM pk) => pk.Ball is (byte)PKHeX.Core.Ball.Master or (byte)PKHeX.Core.Ball.Cherish or 0 || pk.Ball >= BallNames.Length
        ? BreedingPair.Ball
        : BallNames[pk.Ball];

    private static readonly string[] BallNames = [.. GameInfo.GetStrings("en").balllist];
}
