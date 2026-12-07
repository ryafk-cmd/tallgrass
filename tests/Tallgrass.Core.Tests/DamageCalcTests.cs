using PKHeX.Core;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V111-5: the offline damage calculator (per-roll damage and KO chance on BattleHelper's formulas and BattleMoves' power table).</summary>
public class DamageCalcTests
{
    private const int Fire = 9, Grass = 11;
    private const int Flamethrower = 53;

    private static DamageCombatant Side(int generation, int species, int level, int type1, int type2, int atk, int def, int hp, params int[] moves) =>
        new(generation, species, "Test" + species, level, type1, type2, new BattleStats(hp, hp, atk, def, atk, def, atk), moves, [.. moves.Select(m => "Move" + m)], false);

    private static PKM Mon(SaveFile sav, ushort species, byte level, params ushort[] moves)
    {
        var pk = sav.BlankPKM;
        pk.Species = species;
        pk.CurrentLevel = level;
        pk.SetMoves(moves);
        pk.HealPP();
        pk.OriginalTrainerName = sav.OT;
        pk.TID16 = sav.TID16;
        pk.ClearNickname();
        pk.ResetPartyStats();
        return pk;
    }

    [Fact]
    public void AHandWorkedGen3CaseGivesTheExpectedRollsAndKoChances()
    {
        // Lv50, Flamethrower (power 95): ((22 * 95 * 100 / 100) / 50) + 2 = 43; STAB x1.5 = 64; x2 on Grass = 128. Rolls are 85-100 percent: 108 to 128.
        var attacker = Side(3, 4, 50, Fire, Fire, 100, 100, 200, Flamethrower);
        var rolls = BattleHelper.DamageRolls(3, 50, 95, 100, 100, true, 2);
        Assert.Equal(128, rolls[^1]);
        Assert.Equal(108, rolls[0]);
        Assert.Equal(16, rolls.Count);

        DamageResult Hit(int hp) => DamageCalc.Move(attacker, Side(3, 1, 50, Grass, Grass, 100, 100, hp), Flamethrower, "Flamethrower");

        var always = Hit(108);
        Assert.Equal((108, 128), (always.Min, always.Max));
        Assert.Equal((16, 16, 100), (always.KoRolls, always.TotalRolls, always.KoPercent));
        Assert.Contains("Always a KO", always.Text, StringComparison.Ordinal);
        Assert.Equal(2, always.Multiplier);

        var most = Hit(110);
        Assert.Equal(15, most.KoRolls);
        Assert.Equal(93, most.KoPercent);
        Assert.Contains("15 of 16", most.Text, StringComparison.Ordinal);

        var one = Hit(128);
        Assert.Equal(1, one.KoRolls);

        var hits = Hit(300);
        Assert.Equal(0, hits.KoRolls);
        Assert.Contains("Takes 3 hits", hits.Text, StringComparison.Ordinal);
        Assert.Equal(36, hits.MinPercent);
        Assert.Equal(42, hits.MaxPercent);
    }

    [Fact]
    public void TheHighestRollMatchesDamageAndGen1And2UseThirtyNineRolls()
    {
        foreach (var generation in new[] { 1, 2, 3 })
        {
            var rolls = BattleHelper.DamageRolls(generation, 30, 80, 60, 55, true, 1);
            var (min, max) = BattleHelper.Damage(generation, 30, 80, 60, 55, true, 1);
            Assert.Equal(max, rolls[^1]);
            Assert.Equal(generation == 3 ? 16 : 39, rolls.Count);
            Assert.True(rolls[0] >= min - 1 && rolls[0] <= min + 1);
            Assert.Equal(rolls, rolls.Order().ToList());
        }

        Assert.Empty(BattleHelper.DamageRolls(3, 50, 0, 100, 100, false, 1));
        Assert.Empty(BattleHelper.DamageRolls(3, 50, 95, 100, 100, false, 0));
    }

    [Fact]
    public void AMoveWithoutPowerOrAnImmuneDefenderSaysSoInPlainWords()
    {
        var attacker = Side(3, 4, 50, Fire, Fire, 100, 100, 200, 45 /* Growl */, 1 /* Pound */);
        var status = DamageCalc.Move(attacker, Side(3, 1, 50, Grass, Grass, 100, 100, 100), 45, "Growl");
        Assert.False(status.Damages);
        Assert.Contains("status move", status.Text, StringComparison.Ordinal);

        var ghost = DamageCalc.Move(attacker, Side(3, 92, 50, 7, 3, 100, 100, 100), 1, "Pound");
        Assert.False(ghost.Damages);
        Assert.Contains("no effect", ghost.Text, StringComparison.Ordinal);
    }

    [Fact]
    public void KoTextCoversNoDamageAlwaysSomeAndHitCounts()
    {
        Assert.Equal("No damage.", DamageCalc.KoText(0, 0, 0, 0, 50));
        Assert.Equal("Always a KO in one hit.", DamageCalc.KoText(50, 60, 16, 16, 50));
        Assert.Equal("A KO on 4 of 16 rolls (25%).", DamageCalc.KoText(40, 60, 4, 16, 55));
        Assert.Equal("Takes 2-3 hits.", DamageCalc.KoText(40, 60, 0, 16, 100));
        Assert.Equal("Takes 2 hits.", DamageCalc.KoText(50, 60, 0, 16, 100));
    }

    [Fact]
    public void MixedGenerationsGiveNoMoveLines()
    {
        var gen3 = Side(3, 4, 50, Fire, Fire, 100, 100, 100, Flamethrower);
        var gen1 = Side(1, 1, 50, Grass, Grass, 100, 100, 100);
        Assert.Empty(DamageCalc.AllMoves(gen3, gen1));
        Assert.Single(DamageCalc.AllMoves(gen3, gen3));
    }

    [Fact]
    public void GenEightAndLaterPokemonAreNotCovered()
    {
        Assert.Null(DamageCalc.FromPokemon(new PK8 { Species = 25, CurrentLevel = 20 }));
        Assert.Null(DamageCalc.FromSpecies(8, 25, 20));
        Assert.NotNull(DamageCalc.FromPokemon(new PK4 { Species = 25, CurrentLevel = 20 }));
        Assert.NotNull(DamageCalc.FromSpecies(7, 25, 20));
        Assert.Contains("Gen 1-7", DamageCalc.Unsupported, StringComparison.Ordinal);
    }

    [Fact]
    public void FindSpeciesTakesTheExactNameFirstThenAPrefixAndStaysInTheGeneration()
    {
        Assert.Equal(25, DamageCalc.FindSpecies(1, " pikachu "));
        Assert.Equal(4, DamageCalc.FindSpecies(1, "Charm")); // Charmander before Charmeleon
        Assert.Equal(1, DamageCalc.FindSpecies(3, "bulbasaur"));
        Assert.Null(DamageCalc.FindSpecies(1, "Chikorita")); // Gen 2
        Assert.Equal(152, DamageCalc.FindSpecies(2, "Chikorita"));
        Assert.Null(DamageCalc.FindSpecies(1, ""));
        Assert.Null(DamageCalc.FindSpecies(1, null));
        Assert.Null(DamageCalc.FindSpecies(1, "zzzz"));
        Assert.Equal(25, DamageCalc.FindSpecies(5, "Pikachu"));
        Assert.Null(DamageCalc.FindSpecies(3, "Garchomp")); // Gen 4
        Assert.Equal(445, DamageCalc.FindSpecies(4, "Garchomp"));
        Assert.Null(DamageCalc.FindSpecies(8, "Pikachu"));
    }

    [Fact]
    public void ASpeciesAtALevelHasEstimatedStatsAndNoMoves()
    {
        var squirtle = DamageCalc.FromSpecies(1, 7, 20);
        Assert.NotNull(squirtle);
        Assert.Equal("Squirtle", squirtle.Name);
        Assert.Equal("Water", squirtle.Types);
        Assert.True(squirtle.StatsEstimated);
        Assert.Empty(squirtle.Moves);
        Assert.Contains("estimated stats", squirtle.Label, StringComparison.Ordinal);
        Assert.Equal(100, DamageCalc.FromSpecies(1, 7, 500)!.Level);
        Assert.Null(DamageCalc.FromSpecies(1, 200, 20)); // not a Gen 1 species
    }

    [Fact]
    public void APokemonWrittenByPkhexKeepsItsMovesAndOwnStatsAndFightsASpeciesDefender()
    {
        var sav = new SAV1(LanguageID.English, GameVersion.RD) { OT = "RED", TID16 = 17088 };
        var charmander = Mon(sav, 4, 12, 52 /* Ember */, 10 /* Scratch */);

        var attacker = DamageCalc.FromPokemon(charmander);

        Assert.NotNull(attacker);
        Assert.False(attacker.StatsEstimated);
        Assert.Equal("Charmander", attacker.Name);
        Assert.Equal(12, attacker.Level);
        Assert.Equal(["Ember", "Scratch"], attacker.MoveNames);
        Assert.Equal(charmander.Stat_ATK, attacker.Stats.Atk);

        var results = DamageCalc.AllMoves(attacker, DamageCalc.FromSpecies(1, 1, 12)!);
        Assert.Equal(2, results.Count);
        Assert.Equal(2, results[0].Multiplier); // Fire on Grass/Poison
        Assert.True(results[0].Damages);
        Assert.True(results[1].Damages);
        Assert.Equal(1, results[1].Multiplier);
    }

    [Theory]
    [InlineData(1, "Wing Attack", 17, 35)] // Red's own table (V164-1)
    [InlineData(3, "wing attack", 17, 60)]
    [InlineData(2, "Surf", 57, 95)]
    [InlineData(1, "Bite", 44, 60)]
    [InlineData(3, "flameth", 53, 95)] // a name start picks the move
    [InlineData(3, "Doom", 353, 120)] // Doom Desire, a Gen 3 move
    [InlineData(4, "Close Combat", 370, 120)] // V166-2: Gens 4-7
    [InlineData(6, "Moonblast", 585, 95)]
    [InlineData(7, "Spirit Shackle", 662, 80)]
    public void APickedMoveTakesItsPowerFromTheGenerationsOwnMoveTable(int generation, string text, int id, int power)
    {
        var picked = DamageCalc.PickMove(generation, text);

        Assert.NotNull(picked);
        Assert.Equal(id, picked.Id);
        Assert.Equal(power, picked.Power);
        Assert.Equal($"Power {power} from the Gen {generation} move table.", picked.PowerNote);
    }

    [Theory]
    [InlineData(1, "Thunder Wave", "Thunder Wave")] // a status move
    [InlineData(2, "Return", "Return")] // power varies
    public void AMoveWithNoSetPowerStaysBlankAndSaysSo(int generation, string text, string name)
    {
        var picked = DamageCalc.PickMove(generation, text);

        Assert.NotNull(picked);
        Assert.Null(picked.Power);
        Assert.Equal($"{name} has no set power in Gen {generation} (a status move, or its power varies); type a power to try it.", picked.PowerNote);
    }

    [Theory]
    [InlineData(4, "Thunder Wave")]
    [InlineData(7, "Swords Dance")]
    public void AGenFourOnStatusMoveSaysItDoesNoDamageEvenWithATypedPower(int generation, string text)
    {
        var picked = DamageCalc.PickMove(generation, text);

        Assert.NotNull(picked);
        Assert.True(picked.Status);
        Assert.Equal($"{text} is a status move in Gen {generation}: it does no damage.", picked.PowerNote);
        var pikachu = DamageCalc.FromSpecies(generation, 25, 50)!;
        Assert.False(DamageCalc.Move(pikachu, pikachu, picked.Id, picked.Name, 80).Damages);
    }

    [Theory]
    [InlineData(1, "Shadow Ball")] // a Gen 2 move
    [InlineData(2, "Doom Desire")] // a Gen 3 move
    [InlineData(3, "Close Combat")] // a Gen 4 move
    [InlineData(3, "zzz")]
    [InlineData(3, "  ")]
    [InlineData(8, "Surf")] // the calculator is Gen 1-7
    [InlineData(4, "Moonblast")] // a Gen 6 move
    [InlineData(7, "Breakneck Blitz")] // Z-moves are not counted
    public void AMoveTheGenerationDoesNotHaveIsNotPicked(int generation, string text) =>
        Assert.Null(DamageCalc.PickMove(generation, text));

    [Fact]
    public void ATypedPowerOverridesTheTableAndSizesAStatusMove()
    {
        var attacker = Side(3, 4, 50, Fire, Fire, 100, 100, 200, Flamethrower);
        var defender = Side(3, 1, 50, Grass, Grass, 100, 100, 300);

        var table = DamageCalc.Move(attacker, defender, Flamethrower, "Flamethrower");
        var typed = DamageCalc.Move(attacker, defender, Flamethrower, "Flamethrower", 150);
        Assert.Equal(95, table.Power);
        Assert.Equal(150, typed.Power);
        Assert.True(typed.Max > table.Max);

        const int ThunderWave = 86;
        Assert.False(DamageCalc.Move(attacker, defender, ThunderWave, "Thunder Wave").Damages);
        Assert.True(DamageCalc.Move(attacker, defender, ThunderWave, "Thunder Wave", 80).Damages);
    }
}
