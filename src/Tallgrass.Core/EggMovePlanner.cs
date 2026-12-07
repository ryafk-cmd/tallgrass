using PKHeX.Core;

namespace Tallgrass.Core;

/// <summary>An owned Pokemon that can father an egg move: <see cref="Level"/> is 0 when it knows the move now, else the level its species
/// learns it at in the game.</summary>
public sealed record EggMoveFather(TeamPoolMon Mon, int Level);

/// <summary>One egg move of the egg's species and who could pass it. <see cref="Breeders"/> are species the player has no usable father of that
/// learn the move by level up and can father the egg, lowest level first (one per evolution family).</summary>
public sealed record EggMovePlan(int Move, string Name, IReadOnlyList<EggMoveFather> Knows, IReadOnlyList<EggMoveFather> CanLearn,
    IReadOnlyList<(int Species, int Level)> Breeders)
{
    public bool Ready => Knows.Count > 0;
}

/// <summary>The planner's answer: null <see cref="Rules"/> means the game is not covered (<see cref="BreedingRules.NotCovered"/>);
/// <see cref="Problem"/> says why a covered game has no plan (the species is not in the game or cannot pass egg moves).
/// <see cref="Incense"/> names the item a parent holds for the baby form, when <see cref="EggSpecies"/> is that baby.</summary>
public sealed record EggMoveResult(BreedingRules? Rules, int EggSpecies, string? Problem, IReadOnlyList<EggMovePlan> Moves, string? Incense);

/// <summary>Task V147-4: the egg moves of a goal species in one Gen 3-7 game and which of the player's Pokemon could pass each one. In Gen 3 to 5
/// only the father passes egg moves: a male of an egg group the egg's species shares (the same family when that species is male only); from
/// Gen 6 a mother of the egg's family passes them too (V147-5).
/// Uses <see cref="BreedingRules"/> for the game and its egg groups, PKHeX's learn sources for the egg and level-up moves.</summary>
public static class EggMovePlanner
{
    public const int MaxFathers = 3;
    public const int MaxBreeders = 3;
    private const int EggGroupUndiscovered = 15;

    /// <summary>Each baby (egg group Undiscovered, so it cannot breed itself) and the stage after it, which lays its egg.</summary>
    private static readonly Dictionary<int, int> BabyNext = new()
    {
        [172] = 25, [173] = 35, [174] = 39, [175] = 176, [236] = 106, [238] = 124, [239] = 125, [240] = 126, [298] = 183,
        [360] = 202, [406] = 315, [433] = 358, [438] = 185, [439] = 122, [440] = 113, [446] = 143, [447] = 448, [458] = 226,
    };

    /// <summary>Babies that hatch only when a parent holds an incense (Gen 3: Azurill and Wynaut; the rest arrive in Gen 4); without it the egg is
    /// the stage after the baby.</summary>
    private static readonly Dictionary<int, string> IncenseOf = new()
    {
        [298] = "Sea Incense", [360] = "Lax Incense", [406] = "Rose Incense", [433] = "Pure Incense", [438] = "Rock Incense",
        [439] = "Odd Incense", [440] = "Luck Incense", [446] = "Full Incense", [458] = "Wave Incense",
    };

    public static EggMoveResult Plan(int goalSpecies, IEnumerable<TeamPoolMon> pool, Func<TeamPoolMon, PKM?> read, GameVersion game)
    {
        var rules = BreedingRules.For(game);
        if (rules is null)
        {
            return new(null, 0, null, [], null);
        }

        var max = rules.Personal.MaxSpeciesID;
        var goalName = SpeciesFinder.NameOf(goalSpecies);
        if (goalSpecies <= 0 || goalSpecies > max)
        {
            return new(rules, 0, $"{goalName} is not in {rules.Name}", [], null);
        }

        var family = BreedingTracker.FamilyOf(goalSpecies);
        var egg = family;
        string? incense = null;
        if (IncenseOf.TryGetValue(egg, out var item) && (goalSpecies != egg || egg > max))
        {
            egg = BabyNext[egg];
        }
        else if (IncenseOf.ContainsKey(egg))
        {
            incense = item;
        }

        // A baby cannot breed: the stage after it lays the egg, so its egg groups and gender decide the father.
        var layer = Breedable(rules.Personal[egg]) ? egg : BabyNext.GetValueOrDefault(egg, egg);
        var info = rules.Personal[layer];
        if (!Breedable(info))
        {
            return new(rules, egg, $"{goalName} cannot breed", [], null);
        }

        if (info.Genderless)
        {
            return new(rules, egg, $"{goalName} has no gender, so it breeds only with Ditto and no father can pass it egg moves", [], null);
        }

        var source = Source(game);
        var eggMoves = ((IEggSource)source).GetEggMoves((ushort)egg, 0).ToArray();
        var fathers = new List<(TeamPoolMon Mon, PKM Pk)>();
        foreach (var mon in pool)
        {
            if (read(mon) is { } pk && !pk.IsEgg && pk.Format >= 3 && pk.Format <= rules.Generation && pk.Species is > 0 && pk.Species <= max
                && ((CanFather(rules.Personal, info, family, pk.Species) && pk.Gender == 0) || IsMother(rules, family, pk)))
            {
                fathers.Add((mon, pk));
            }
        }

        var names = GameInfo.GetStrings("en").movelist;
        var plans = new List<EggMovePlan>();
        foreach (var move in eggMoves)
        {
            var knows = fathers.Where(f => f.Pk.HasMove(move)).Select(f => new EggMoveFather(f.Mon, 0)).Take(MaxFathers).ToList();
            var canLearn = fathers.Where(f => !f.Pk.HasMove(move)).Select(f => new EggMoveFather(f.Mon, LevelOf(source, f.Pk.Species, move)))
                .Where(f => f.Level > 0).OrderBy(f => f.Level).Take(MaxFathers).ToList();
            var owned = fathers.Select(f => BreedingTracker.FamilyOf(f.Pk.Species)).ToHashSet();
            var breeders = knows.Count + canLearn.Count > 0 ? [] : Enumerable.Range(1, max)
                .Where(s => CanFather(rules.Personal, info, family, s) && !owned.Contains(BreedingTracker.FamilyOf(s)))
                .Select(s => (Species: s, Level: LevelOf(source, s, move)))
                .Where(x => x.Level > 0)
                .GroupBy(x => BreedingTracker.FamilyOf(x.Species))
                .Select(g => g.OrderBy(x => x.Level).ThenBy(x => x.Species).First())
                .OrderBy(x => x.Level).ThenBy(x => x.Species).Take(MaxBreeders).ToList();
            plans.Add(new EggMovePlan(move, names[move], knows, canLearn, breeders));
        }

        // Ready moves first, then those a father can learn, then the rest; each group keeps the game's own list order.
        var ordered = plans.Select((p, i) => (p, i)).OrderBy(t => t.p.Ready ? 0 : t.p.CanLearn.Count > 0 ? 1 : 2).ThenBy(t => t.i).Select(t => t.p).ToList();
        return new(rules, egg, null, ordered, incense);
    }

    /// <summary>A male of this species can father the egg: not Ditto, can be male, breedable, shares an egg group with the egg's layer, and of the
    /// same family when the layer is male only (a male-only species breeds with Ditto, whose egg is the father's species).</summary>
    private static bool CanFather(IPersonalTable table, PersonalInfo layer, int family, int species)
    {
        if (species == BreedingGoal.Ditto)
        {
            return false;
        }

        var f = table[species];
        if (!Breedable(f) || f.Genderless || f.OnlyFemale || (layer.OnlyMale && BreedingTracker.FamilyOf(species) != family))
        {
            return false;
        }

        return f.EggGroup1 == layer.EggGroup1 || f.EggGroup1 == layer.EggGroup2 || f.EggGroup2 == layer.EggGroup1 || f.EggGroup2 == layer.EggGroup2;
    }

    /// <summary>From Gen 6 the mother passes egg moves too: a female of the egg's own family (her egg is her species).</summary>
    private static bool IsMother(BreedingRules rules, int family, PKM pk) =>
        rules.Generation >= 6 && pk.Gender == 1 && pk.Species != BreedingGoal.Ditto && BreedingTracker.FamilyOf(pk.Species) == family;

    private static bool Breedable(PersonalInfo p) => p.EggGroup1 != EggGroupUndiscovered && p.EggGroup2 != EggGroupUndiscovered;

    /// <summary>The level the species first learns the move by level up in this game, or 0 when it does not.</summary>
    private static int LevelOf(ILearnSource source, int species, ushort move)
    {
        var learnset = source.GetLearnset((ushort)species, 0);
        var moves = learnset.GetAllMoves();
        var levels = learnset.GetAllLevels();
        for (var i = 0; i < moves.Length && i < levels.Length; i++)
        {
            if (moves[i] == move)
            {
                return Math.Max(1, (int)levels[i]);
            }
        }

        return 0;
    }

    private static ILearnSource Source(GameVersion game) => game switch
    {
        GameVersion.R or GameVersion.S => LearnSource3RS.Instance,
        GameVersion.E => LearnSource3E.Instance,
        GameVersion.FR => LearnSource3FR.Instance,
        GameVersion.LG => LearnSource3LG.Instance,
        GameVersion.D or GameVersion.P => LearnSource4DP.Instance,
        GameVersion.Pt => LearnSource4Pt.Instance,
        GameVersion.HG or GameVersion.SS => LearnSource4HGSS.Instance,
        GameVersion.B or GameVersion.W => LearnSource5BW.Instance,
        GameVersion.B2 or GameVersion.W2 => LearnSource5B2W2.Instance,
        GameVersion.X or GameVersion.Y => LearnSource6XY.Instance,
        GameVersion.OR or GameVersion.AS => LearnSource6AO.Instance,
        GameVersion.SN or GameVersion.MN => LearnSource7SM.Instance,
        _ => LearnSource7USUM.Instance,
    };
}
