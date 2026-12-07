using PKHeX.Core;
using Tallgrass.Core;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V147-4: the egg move planner on hand-made Pokemon. Gen 3 to 5 pass egg moves from the father only: a male sharing an egg group
/// with the egg's species (the same family for a male-only species), never Ditto, the mother or a Pokemon from a later generation. From Gen 6
/// (V147-5) a mother of the egg's own family passes them too.</summary>
public sealed class EggMovePlannerTests
{
    private const int Male = 0;
    private const int Female = 1;
    private const int Machop = 66;
    private const int Meditite = 307;
    private const int Pidgey = 16;
    private const ushort Counter = 68;
    private const ushort Meditate = 96;
    private const ushort MachPunch = 183;

    public static TheoryData<GameVersion> Covered => new()
    {
        GameVersion.R, GameVersion.S, GameVersion.E, GameVersion.FR, GameVersion.LG, GameVersion.D, GameVersion.P, GameVersion.Pt,
        GameVersion.HG, GameVersion.SS, GameVersion.B, GameVersion.W, GameVersion.B2, GameVersion.W2,
        GameVersion.X, GameVersion.Y, GameVersion.OR, GameVersion.AS, GameVersion.SN, GameVersion.MN, GameVersion.US, GameVersion.UM,
    };

    [Theory]
    [MemberData(nameof(Covered))]
    public void EveryGen3To7GameListsMachopsEggMoves(GameVersion game)
    {
        var plan = EggMovePlanner.Plan(Machop, [], _ => null, game);

        Assert.NotNull(plan.Rules);
        Assert.Null(plan.Problem);
        Assert.Equal(Machop, plan.EggSpecies);
        Assert.Contains(plan.Moves, m => m.Move == Counter && m.Name == "Counter");
    }

    [Theory]
    [InlineData(GameVersion.E)]
    [InlineData(GameVersion.HG)]
    [InlineData(GameVersion.B2)]
    public void OnlyAMaleOfASharedEggGroupInTheGamesEraPassesTheMove(GameVersion game)
    {
        var pool = new[]
        {
            Mon("mum", Gen(game, Machop, Female, Counter)),
            Mon("bird", Gen(game, Pidgey, Male, Counter)),
            Mon("ditto", Gen(game, BreedingGoal.Ditto, 2, Counter)),
            Mon("later", Pk5(Machop, Male, Counter)),
            Mon("dad", Gen(game, Machop, Male, Counter)),
        };

        var plan = EggMovePlanner.Plan(Machop, pool.Select(p => p.Mon), Read(pool), game);
        var counter = plan.Moves.Single(m => m.Move == Counter);

        Assert.True(counter.Ready);
        var expected = game is GameVersion.B2 ? new[] { "later", "dad" } : ["dad"];
        Assert.Equal(expected, counter.Knows.Select(f => f.Mon.Key));
        Assert.Equal(0, counter.Knows[0].Level);
        Assert.Same(counter, plan.Moves[0]);
    }

    [Fact]
    public void AFatherThatLearnsTheMoveByLevelUpIsOfferedThenUnownedBreeders()
    {
        var pool = new[] { Mon("medi", Gen(GameVersion.E, Meditite, Male)) };

        var owned = EggMovePlanner.Plan(Machop, pool.Select(p => p.Mon), Read(pool), GameVersion.E).Moves.Single(m => m.Move == Meditate);
        Assert.False(owned.Ready);
        Assert.Equal("medi", owned.CanLearn.Single().Mon.Key);
        Assert.True(owned.CanLearn[0].Level > 0);
        Assert.Empty(owned.Breeders);

        var none = EggMovePlanner.Plan(Machop, [], _ => null, GameVersion.E).Moves.Single(m => m.Move == Meditate);
        Assert.Empty(none.CanLearn);
        // One breeder per family at its lowest level (Medicham knows Meditate from Lv 1, so it stands for Meditite's family).
        Assert.Contains(none.Breeders, b => BreedingTracker.FamilyOf(b.Species) == Meditite && b.Level > 0);
        Assert.Equal(none.Breeders.Count, none.Breeders.Select(b => BreedingTracker.FamilyOf(b.Species)).Distinct().Count());
        Assert.True(none.Breeders.Count <= EggMovePlanner.MaxBreeders);
    }

    [Fact]
    public void AMaleOnlySpeciesTakesEggMovesOnlyFromItsOwnFamily()
    {
        // Hitmonlee is male only, so its egg comes from Ditto and a Hitmon father; a Human-Like Machop cannot be that father.
        var pool = new[]
        {
            Mon("machop", Gen(GameVersion.E, Machop, Male, MachPunch)),
            Mon("chan", Gen(GameVersion.E, 107, Male, MachPunch)),
        };

        var plan = EggMovePlanner.Plan(106, pool.Select(p => p.Mon), Read(pool), GameVersion.E);

        Assert.Equal(236, plan.EggSpecies);
        Assert.Equal(["chan"], plan.Moves.Single(m => m.Move == MachPunch).Knows.Select(f => f.Mon.Key));
    }

    [Theory]
    [InlineData(GameVersion.E, 143, 143, null)]
    [InlineData(GameVersion.HG, 143, 143, null)]
    [InlineData(GameVersion.HG, 446, 446, "Full Incense")]
    [InlineData(GameVersion.E, 183, 183, null)]
    [InlineData(GameVersion.E, 298, 298, "Sea Incense")]
    [InlineData(GameVersion.HG, 25, 172, null)]
    public void TheEggIsTheBabyOnlyWhenNoIncenseIsNeededOrTheGoalIsTheBaby(GameVersion game, int goal, int egg, string? incense)
    {
        var plan = EggMovePlanner.Plan(goal, [], _ => null, game);

        Assert.Null(plan.Problem);
        Assert.Equal(egg, plan.EggSpecies);
        Assert.Equal(incense, plan.Incense);
        Assert.NotEmpty(plan.Moves);
    }

    [Theory]
    [InlineData(GameVersion.X)]
    [InlineData(GameVersion.US)]
    public void FromGen6AMotherOfTheEggsFamilyPassesTheMoveToo(GameVersion game)
    {
        var pool = new[]
        {
            Mon("mum", Pk6(Machop, Female, Counter)),
            Mon("bird-f", Pk6(Pidgey, Female, Counter)),
            Mon("ditto", Pk6(BreedingGoal.Ditto, 2, Counter)),
            Mon("dad", Pk6(Machop, Male, Counter)),
        };

        var counter = EggMovePlanner.Plan(Machop, pool.Select(p => p.Mon), Read(pool), game).Moves.Single(m => m.Move == Counter);

        Assert.Equal(["mum", "dad"], counter.Knows.Select(f => f.Mon.Key));
    }

    [Fact]
    public void UncoveredGamesAndSpeciesSayWhy()
    {
        Assert.Null(EggMovePlanner.Plan(Machop, [], _ => null, GameVersion.C).Rules);
        Assert.Contains("is not in X / Y", EggMovePlanner.Plan(722, [], _ => null, GameVersion.X).Problem);
        Assert.Contains("is not in Emerald", EggMovePlanner.Plan(448, [], _ => null, GameVersion.E).Problem);
        Assert.Contains("cannot breed", EggMovePlanner.Plan(150, [], _ => null, GameVersion.E).Problem);
        Assert.Contains("no gender", EggMovePlanner.Plan(81, [], _ => null, GameVersion.E).Problem);
    }

    private static (TeamPoolMon Mon, PKM Pk) Mon(string key, PKM pk) => (new(key, new DexHolding(pk.Species, false, true, "Test", 5)), pk);

    private static Func<TeamPoolMon, PKM?> Read((TeamPoolMon Mon, PKM Pk)[] pool) => m => pool.First(p => p.Mon.Key == m.Key).Pk;

    private static PKM Gen(GameVersion game, int species, int gender, ushort move = 0) => game switch
    {
        GameVersion.E => Pk3(species, gender, move),
        GameVersion.HG => Moves(new PK4 { Species = (ushort)species, Gender = (byte)gender }, move),
        _ => Pk5(species, gender, move),
    };

    /// <summary>A Gen 3 Pokemon's gender comes from its PID, so it walks PIDs until the gender matches.</summary>
    private static PKM Pk3(int species, int gender, ushort move)
    {
        var pk = new PK3 { Species = (ushort)species };
        for (var pid = 0u; pk.Gender != gender && pid < 256; pid++)
        {
            pk.PID = pid;
        }

        return Moves(pk, move);
    }

    private static PKM Pk5(int species, int gender, ushort move) => Moves(new PK5 { Species = (ushort)species, Gender = (byte)gender }, move);

    private static PKM Pk6(int species, int gender, ushort move) => Moves(new PK6 { Species = (ushort)species, Gender = (byte)gender }, move);

    private static PKM Moves(PKM pk, ushort move)
    {
        pk.Move1 = move;
        return pk;
    }
}
