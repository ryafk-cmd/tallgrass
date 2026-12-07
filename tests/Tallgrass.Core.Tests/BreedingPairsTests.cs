using PKHeX.Core;
using Tallgrass.Core;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V146-4a: the breeding pair finder on hand-made pairs: who can breed, the Emerald IV bug odds, Everstone and power items per
/// game, and which games and Pokemon are covered. Rules and their sources: plans/V146-4.md; Gen 6-7 (Destiny Knot, ball, hidden ability): plans/V147-5.md.</summary>
public sealed class BreedingPairsTests
{
    private const int Adamant = 3;
    private const int Bold = 5;
    private const int Male = 0;
    private const int Female = 1;
    private const double Tolerance = 1e-9;

    [Fact]
    public void EmeraldBugPassesHpOneSixthDefOneThirdTheRestOneHalf()
    {
        var odds = PerStat(BreedingPairs.OutcomesFor(EggIvRule.EmeraldBug, -1, 0));
        Assert.Equal([1.0 / 6, 1.0 / 2, 1.0 / 3, 1.0 / 2, 1.0 / 2, 1.0 / 2], odds, Close);
    }

    [Fact]
    public void Distinct3AlwaysPassesThreeStatsEachOneHalf()
    {
        var outcomes = BreedingPairs.OutcomesFor(EggIvRule.Distinct3, -1, 0);
        Assert.All(outcomes, o => Assert.Equal(3, o.From.Count(f => f != 0)));
        Assert.Equal(1.0, outcomes.Sum(o => o.P), Tolerance);
        Assert.All(PerStat(outcomes), p => Assert.Equal(0.5, p, Tolerance));

        var forced = BreedingPairs.OutcomesFor(EggIvRule.Distinct3, 5, 2);
        Assert.All(forced, o => Assert.Equal(2, o.From[5]));
        Assert.All(forced, o => Assert.Equal(3, o.From.Count(f => f != 0)));
    }

    [Fact]
    public void EmeraldAndRubyOddsForOneWantedIv()
    {
        var goal = Goal(4, -1, (0, 31));
        var pool = new[] { Mon3("mum", 4, Female, Bold, [31, 0, 0, 0, 0, 0]), Mon3("dad", 4, Male, Bold, [31, 0, 0, 0, 0, 0]) };

        var ruby = Rank(goal, pool, GameVersion.R);
        var emerald = Rank(goal, pool, GameVersion.E);

        // HP passed (both parents 31) or random 31 (1/32).
        Assert.Equal(0.5 + (0.5 / 32), ruby.Pairs.Single().GoalChance, Tolerance);
        Assert.Equal((1.0 / 6) + (5.0 / 6 / 32), emerald.Pairs.Single().GoalChance, Tolerance);
        Assert.Equal("mum", emerald.Pairs[0].EggParent.Key);
        Assert.Equal(4, emerald.Pairs[0].EggSpecies);
        Assert.Contains("The egg hatches in a Poké Ball", emerald.Pairs[0].Notes);
        Assert.Contains("Emerald passes 1 to 3 IVs (a game bug)", emerald.Pairs[0].Notes);
    }

    [Fact]
    public void OnlyCompatiblePairsAreOffered()
    {
        var goal = Goal(4, -1, (0, 31));
        var pool = new[]
        {
            Mon3("charmander-f", 4, Female, Bold, [31, 0, 0, 0, 0, 0]),
            Mon3("pikachu-m", 25, Male, Bold, [31, 31, 31, 31, 31, 31]), // Field/Fairy vs Monster/Dragon: no shared group
            Mon3("charmander-f2", 4, Female, Bold, [0, 0, 0, 0, 0, 0]), // same gender
            Mon3("pichu-m", 172, Male, Bold, [31, 31, 31, 31, 31, 31]), // baby: Undiscovered, never a parent
            Mon3("squirtle-m", 7, Male, Bold, [0, 0, 0, 0, 0, 0]), // Monster/Water 1: shares Monster
        };

        var result = Rank(goal, pool, GameVersion.E);

        Assert.Equal(4, result.Parents);
        Assert.Equal(["charmander-f+squirtle-m", "charmander-f2+squirtle-m"], result.Pairs.Select(Keys));
    }

    [Fact]
    public void DittoBreedsWithAnyoneButAnotherDittoAndGenderlessOnlyWithDitto()
    {
        var anyGoal = Goal(0, -1, (0, 31));
        var dittos = new[] { Mon3("ditto1", 132, 2, Bold, [31, 0, 0, 0, 0, 0]), Mon3("ditto2", 132, 2, Bold, [31, 0, 0, 0, 0, 0]) };
        Assert.Empty(Rank(anyGoal, dittos, GameVersion.E).Pairs);

        var magnemite = Goal(81, -1, (0, 31));
        var pool = new[]
        {
            Mon3("magnemite", 81, 2, Bold, [31, 0, 0, 0, 0, 0]),
            Mon3("geodude-f", 74, Female, Bold, [31, 0, 0, 0, 0, 0]), // Mineral too, but Magnemite has no gender
            dittos[0],
        };
        Assert.Equal(["magnemite+ditto1"], Rank(magnemite, pool, GameVersion.E).Pairs.Select(Keys));

        // A male of the goal family with Ditto: the male decides the egg.
        var maleOnly = new[] { Mon3("charmander-m", 4, Male, Bold, [31, 0, 0, 0, 0, 0]), dittos[0] };
        var pair = Rank(Goal(4, -1, (0, 31)), maleOnly, GameVersion.FR).Pairs.Single();
        Assert.Equal("charmander-m", pair.EggParent.Key);
        Assert.Equal("ditto1", pair.Partner.Key);
    }

    [Fact]
    public void EverstoneOddsFollowTheGame()
    {
        var goal = Goal(4, Adamant);
        var pool3 = new[] { Mon3("mum", 4, Female, Adamant, [0, 0, 0, 0, 0, 0]), Mon3("dad", 4, Male, Bold, [0, 0, 0, 0, 0, 0]) };
        var pool5 = new[] { Mon5("mum", 4, Female, Adamant), Mon5("dad", 4, Male, Bold) };
        var dadAdamant5 = new[] { Mon5("mum", 4, Female, Bold), Mon5("dad", 4, Male, Adamant) };
        var dadAdamant3 = new[] { Mon3("mum", 4, Female, Bold, [0, 0, 0, 0, 0, 0]), Mon3("dad", 4, Male, Adamant, [0, 0, 0, 0, 0, 0]) };

        var ruby = Rank(goal, pool3, GameVersion.R).Pairs.Single();
        Assert.Equal(1.0 / 25, ruby.NatureChance, Tolerance);
        Assert.Equal("", ruby.EggParentItem);

        var emerald = Rank(goal, pool3, GameVersion.E).Pairs.Single();
        Assert.Equal(0.5 + (0.5 / 25), emerald.NatureChance, Tolerance);
        Assert.Equal("Everstone", emerald.EggParentItem);

        // Emerald: a father's Everstone does nothing; Black / White: either parent, 50%; Black 2 / White 2: either parent, always.
        Assert.Equal(1.0 / 25, Rank(goal, dadAdamant3, GameVersion.E).Pairs.Single().NatureChance, Tolerance);
        var bw = Rank(goal, dadAdamant5, GameVersion.B).Pairs.Single();
        Assert.Equal(0.5 + (0.5 / 25), bw.NatureChance, Tolerance);
        Assert.Equal("Everstone", bw.PartnerItem);
        Assert.Equal(1.0, Rank(goal, pool5, GameVersion.B2).Pairs.Single().NatureChance, Tolerance);
    }

    [Fact]
    public void PowerItemPassesItsStatInGen4And5Only()
    {
        var goal = Goal(4, -1, (1, 31));
        var pool4 = new[] { Mon4("mum", 4, Female, [0, 31, 0, 0, 0, 0]), Mon4("dad", 4, Male, [0, 0, 0, 0, 0, 0]) };

        var hgss = Rank(goal, pool4, GameVersion.HG).Pairs.Single();
        Assert.Equal("Power Bracer", hgss.EggParentItem);
        Assert.Equal("", hgss.PartnerItem);
        Assert.Equal(1.0, hgss.GoalChance, Tolerance);

        // Platinum: rolls 2 and 3 can still pick Atk and give it the father's (roll 3 1/4 x 1/2, else roll 2 3/4 x 1/5 x 1/2): 1 - 0.2.
        var pt = Rank(goal, pool4, GameVersion.Pt).Pairs.Single();
        Assert.Equal("Power Bracer", pt.EggParentItem);
        Assert.Contains("Power item odds in this game are an estimate", pt.Notes);
        Assert.Equal(0.8, pt.GoalChance, Tolerance);

        // Gen 3 has no power items: Atk from the mother 1/4, from the father (0) 1/4, random 1/2.
        var pool3 = new[] { Mon3("mum", 4, Female, Bold, [0, 31, 0, 0, 0, 0]), Mon3("dad", 4, Male, Bold, [0, 0, 0, 0, 0, 0]) };
        var ruby = Rank(goal, pool3, GameVersion.R).Pairs.Single();
        Assert.Equal("", ruby.EggParentItem);
        Assert.Equal(0.25 + (0.5 / 32), ruby.GoalChance, Tolerance);
    }

    [Fact]
    public void BetterPairsComeFirst()
    {
        var goal = Goal(4, -1, (1, 31), (5, 31));
        var pool = new[]
        {
            Mon4("weak-f", 4, Female, [0, 0, 0, 0, 0, 0]),
            Mon4("dad", 4, Male, [0, 31, 0, 0, 0, 31]),
            Mon4("strong-f", 4, Female, [0, 31, 0, 0, 0, 31]),
        };

        var pairs = Rank(goal, pool, GameVersion.SS).Pairs;

        Assert.Equal(["strong-f+dad", "weak-f+dad"], pairs.Select(Keys));
        Assert.True(pairs[0].GoalChance > pairs[1].GoalChance);
        Assert.True(pairs[0].ExpectedMet > pairs[1].ExpectedMet);
    }

    [Fact]
    public void Distinct5AlwaysPassesFiveStatsEachFiveSixths()
    {
        var outcomes = BreedingPairs.OutcomesFor(EggIvRule.Distinct5, -1, 0);
        Assert.All(outcomes, o => Assert.Equal(5, o.From.Count(f => f != 0)));
        Assert.Equal(1.0, outcomes.Sum(o => o.P), Tolerance);
        Assert.All(PerStat(outcomes), p => Assert.Equal(5.0 / 6, p, Tolerance));

        // A power item on the other parent still takes the first slot.
        var forced = BreedingPairs.OutcomesFor(EggIvRule.Distinct5, 0, 1);
        Assert.All(forced, o => Assert.Equal(1, o.From[0]));
        Assert.All(forced, o => Assert.Equal(5, o.From.Count(f => f != 0)));
        Assert.Equal(1.0, forced.Sum(o => o.P), Tolerance);
    }

    [Fact]
    public void DestinyKnotWithAPowerItemIsPickedForAFiveIvGoalInGen6()
    {
        var goal = Goal(4, -1, (0, 31), (1, 31), (2, 31), (3, 31), (4, 31));
        int[] five = [31, 31, 31, 31, 31, 0];
        var pool = new[] { Mon6("mum", 4, Female, ivs: five), Mon6("dad", 4, Male, ivs: five) };

        var pair = Rank(goal, pool, GameVersion.X).Pairs.Single();

        // The power item's stat comes first, then 4 of the 5 left: all wanted unless Spe is the one left out (1/5), else the missing one is a random 31.
        Assert.Equal(["Destiny Knot", "Power Weight"], new[] { pair.EggParentItem, pair.PartnerItem }.Order());
        Assert.Equal(0.2 + (0.8 / 32), pair.GoalChance, Tolerance);

        // Without a knot (Black 2 / White 2 rules, same IVs) the same goal is far less likely.
        var noKnot = BreedingPairs.OutcomesFor(EggIvRule.Distinct3, 0, 1).Sum(o => o.P * Enumerable.Range(0, 5).Aggregate(1.0, (a, s) => a * (o.From[s] != 0 ? 1 : 1.0 / 32)));
        Assert.True(pair.GoalChance > noKnot * 10);
    }

    [Fact]
    public void EverstoneAlwaysPassesTheNatureInGen6And7()
    {
        var goal = Goal(4, Adamant);
        var pool = new[] { Mon6("mum", 4, Female, Bold), Mon6("dad", 4, Male, Adamant) };

        foreach (var game in new[] { GameVersion.X, GameVersion.AS, GameVersion.SN, GameVersion.UM })
        {
            var pair = Rank(goal, pool, game).Pairs.Single();
            Assert.Equal(1.0, pair.NatureChance, Tolerance);
            Assert.Equal("Everstone", pair.PartnerItem);
        }
    }

    [Fact]
    public void TheEggBallFollowsTheGeneration()
    {
        var goal = Goal(4, -1, (0, 31));
        var mumDive = Mon6("mum", 4, Female, ball: (byte)Ball.Dive);
        var dadLuxury = Mon6("dad", 4, Male, ball: (byte)Ball.Luxury);
        var maleDive = Mon6("male", 4, Male, ball: (byte)Ball.Dive);
        var ditto = Mon6("ditto", 132, 2, ball: (byte)Ball.Luxury);

        Assert.Contains("The egg hatches in a Dive Ball", Rank(goal, [mumDive, dadLuxury], GameVersion.X).Pairs.Single().Notes);
        Assert.Contains("The egg hatches in a Poké Ball", Rank(goal, [maleDive, ditto], GameVersion.OR).Pairs.Single().Notes);
        Assert.Contains("The egg hatches in a Dive Ball", Rank(goal, [maleDive, ditto], GameVersion.SN).Pairs.Single().Notes);
        Assert.Contains("The egg hatches in a Dive Ball or a Luxury Ball (half each)", Rank(goal, [mumDive, dadLuxury], GameVersion.US).Pairs.Single().Notes);

        // A Master Ball is never passed on.
        var mumMaster = Mon6("mum", 4, Female, ball: (byte)Ball.Master);
        Assert.Contains("The egg hatches in a Poké Ball", Rank(goal, [mumMaster, dadLuxury], GameVersion.Y).Pairs.Single().Notes);
    }

    [Fact]
    public void HiddenAbilityPassesFromAMotherInGen6AndAlsoWithDittoInGen7()
    {
        const string note = "Hidden ability passes 60% of the time (Charmander has it)";
        var goal = Goal(4, -1, (0, 31));
        var mum = Mon6("mum", 4, Female, hidden: true);
        var dad = Mon6("dad", 4, Male);
        var maleHidden = Mon6("male", 4, Male, hidden: true);
        var ditto = Mon6("ditto", 132, 2);

        Assert.Contains(note, Rank(goal, [mum, dad], GameVersion.X).Pairs.Single().Notes);
        Assert.DoesNotContain(note, Rank(goal, [maleHidden, ditto], GameVersion.X).Pairs.Single().Notes);
        Assert.Contains(note, Rank(goal, [maleHidden, ditto], GameVersion.SN).Pairs.Single().Notes);
        Assert.DoesNotContain(note, Rank(goal, [Mon6("mum", 4, Female), dad], GameVersion.SN).Pairs.Single().Notes);
    }

    [Theory]
    [InlineData(GameVersion.X, "X / Y", 721)]
    [InlineData(GameVersion.AS, "Omega Ruby / Alpha Sapphire", 721)]
    [InlineData(GameVersion.MN, "Sun / Moon", 802)]
    [InlineData(GameVersion.US, "Ultra Sun / Ultra Moon", 807)]
    public void Gen6And7GamesUseTheirOwnPkhexTables(GameVersion game, string name, int maxSpecies)
    {
        var rules = BreedingRules.For(game)!;
        Assert.Equal(name, rules.Name);
        Assert.Equal(maxSpecies, rules.Personal.MaxSpeciesID);
        Assert.True(rules.DestinyKnot);
        Assert.Equal(EverstoneRule.Either100, rules.Everstone);
    }

    [Theory]
    [InlineData(GameSystem.Nintendo3DS, "EKJA", GameVersion.X)]
    [InlineData(GameSystem.Nintendo3DS, "ECLA", GameVersion.AS)]
    [InlineData(GameSystem.Nintendo3DS, "bnea", GameVersion.MN)]
    [InlineData(GameSystem.Nintendo3DS, "A2AA", GameVersion.US)]
    [InlineData(GameSystem.Nintendo3DS, "ZZZA", null)]
    [InlineData(GameSystem.GameBoyAdvance, "EKJA", null)]
    public void ThreeDsGamesGetTheirVersionFromTheProductCode(GameSystem system, string code, GameVersion? version)
    {
        var entry = new LibraryEntry(system, "Pokemon", code, "USA", 6, "g.3ds", "sha", DateTimeOffset.UtcNow, "g.3ds");
        Assert.Equal(version, DexPlanner.ThreeDsVersionOf(entry));
    }

    [Fact]
    public void LaterGamesAndNewerPokemonAreNotCovered()
    {
        var goal = Goal(4, -1, (0, 31));
        Assert.Equal("Not covered", BreedingRules.NotCovered);
        Assert.Null(BreedingRules.For(GameVersion.C));
        var c = Rank(goal, [Mon3("mum", 4, Female, Bold, [31, 0, 0, 0, 0, 0])], GameVersion.C);
        Assert.Null(c.Rules);
        Assert.Empty(c.Pairs);
        Assert.False(BreedingRules.For(GameVersion.B2)!.DestinyKnot);

        // Rowlet (Gen 7) is not in X / Y.
        var x = Rank(Goal(0, -1, (0, 31)), [Mon6("rowlet", 722, Female), Mon6("ditto", 132, 2)], GameVersion.X);
        Assert.Equal(1, x.Parents);
        Assert.Empty(x.Pairs);

        // A Gen 5 Pokemon cannot go back to Emerald, and an egg is never a parent.
        var egg = Mon3("egg", 4, Male, Bold, [31, 0, 0, 0, 0, 0]);
        egg.Pk.IsEgg = true;
        var pool = new[] { Mon5("mum5", 4, Female, Bold), Mon3("ditto", 132, 2, Bold, [0, 0, 0, 0, 0, 0]), egg };
        var e = Rank(goal, pool, GameVersion.E);
        Assert.Equal(1, e.Parents);
        Assert.Empty(e.Pairs);
        Assert.Equal("Emerald", e.Rules!.Name);
    }

    private static string Keys(BreedingPair p) => $"{p.EggParent.Key}+{p.Partner.Key}";

    private static readonly IEqualityComparer<double> Close = EqualityComparer<double>.Create((a, b) => Math.Abs(a - b) < Tolerance, _ => 0);

    private static double[] PerStat(IReadOnlyList<(byte[] From, double P)> outcomes) =>
        [.. Enumerable.Range(0, 6).Select(s => outcomes.Where(o => o.From[s] != 0).Sum(o => o.P))];

    private static BreedingPairResult Rank(BreedingGoal goal, (TeamPoolMon Mon, PKM Pk)[] pool, GameVersion game) =>
        BreedingPairs.Rank(goal, pool.Select(p => p.Mon), m => pool.Single(p => p.Mon == m).Pk, game);

    private static BreedingGoal Goal(int species, int nature, params (int Stat, int Want)[] ivs)
    {
        var goal = new BreedingGoal();
        goal.SetSpecies(species);
        goal.SetNature(nature);
        foreach (var (stat, want) in ivs)
        {
            goal.SetIv(stat, want);
        }

        return goal;
    }

    /// <summary>A Gen 3 Pokemon: nature and gender both come from the PID, so it walks PIDs until both match.</summary>
    private static (TeamPoolMon Mon, PKM Pk) Mon3(string key, int species, int gender, int nature, int[] ivs)
    {
        var pk = new PK3 { Species = (ushort)species };
        for (var pid = (uint)nature; ; pid += 25)
        {
            pk.PID = pid;
            if (pk.Gender == gender)
            {
                break;
            }
        }

        return (Pool(key, species), Ivs(pk, ivs));
    }

    private static (TeamPoolMon Mon, PKM Pk) Mon4(string key, int species, int gender, int[] ivs)
    {
        var pk = new PK4 { Species = (ushort)species, PID = Bold, Gender = (byte)gender };
        return (Pool(key, species), Ivs(pk, ivs));
    }

    private static (TeamPoolMon Mon, PKM Pk) Mon5(string key, int species, int gender, int nature)
    {
        var pk = new PK5 { Species = (ushort)species, PID = (uint)nature, Nature = (Nature)nature, Gender = (byte)gender };
        return (Pool(key, species), Ivs(pk, [0, 0, 0, 0, 0, 0]));
    }

    /// <summary>A Gen 6 Pokemon: nature, gender, ball and ability slot are stored on their own.</summary>
    private static (TeamPoolMon Mon, PKM Pk) Mon6(string key, int species, int gender, int nature = Bold, int[]? ivs = null, byte ball = (byte)Ball.Poke, bool hidden = false)
    {
        var pk = new PK6 { Species = (ushort)species, Gender = (byte)gender, Nature = (Nature)nature, Ball = ball, AbilityNumber = hidden ? 4 : 1 };
        return (Pool(key, species), Ivs(pk, ivs ?? [0, 0, 0, 0, 0, 0]));
    }

    private static TeamPoolMon Pool(string key, int species) => new(key, new DexHolding(species, false, true, "Test", 5));

    private static PKM Ivs(PKM pk, int[] ivs)
    {
        pk.IV_HP = ivs[0];
        pk.IV_ATK = ivs[1];
        pk.IV_DEF = ivs[2];
        pk.IV_SPA = ivs[3];
        pk.IV_SPD = ivs[4];
        pk.IV_SPE = ivs[5];
        return pk;
    }
}
