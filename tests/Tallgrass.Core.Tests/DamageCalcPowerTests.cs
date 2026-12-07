using System.Text.Json;
using PKHeX.Core;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V173-2 part 2a: with "moves whose power varies" on, the Gen 4-7 calculator works out Low Kick, Grass Knot, Heavy Slam,
/// Heat Crash, Gyro Ball, Stored Power, Power Trip, Return, Frustration, Eruption and Water Spout and reproduces every counted and B-pinned
/// row of plans/V173-1.md (tools/damage-calc/rolls-power-gen4-7.jsonl, all 16 rolls); the NO-GO rows are not counted, and with the flag
/// off nothing changes.</summary>
public class DamageCalcPowerTests
{
    private static string RepoRoot()
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "Tallgrass.sln")))
        {
            dir = Path.GetDirectoryName(dir);
        }

        Assert.NotNull(dir);
        return dir;
    }

    private static List<JsonElement> Rows() =>
        [.. File.ReadAllLines(Path.Combine(RepoRoot(), "tools", "damage-calc", "rolls-power-gen4-7.jsonl")).Where(l => l.StartsWith('{')).Select(l => JsonDocument.Parse(l).RootElement)];

    private static DamageCombatant Side(int generation, string text)
    {
        var at = text.LastIndexOf(" L", StringComparison.Ordinal);
        var species = DamageCalc.FindSpecies(generation, text[..at]);
        Assert.True(species is not null, $"Gen {generation}: no species {text}");
        var side = DamageCalc.FromSpecies(generation, species.Value, int.Parse(text[(at + 2)..], System.Globalization.CultureInfo.InvariantCulture));
        Assert.NotNull(side);
        return side;
    }

    private static string Text(JsonElement opts, string key) => opts.TryGetProperty(key, out var v) ? v.GetString() ?? "" : "";

    private static int Id(string[] names, string name)
    {
        if (name.Length == 0)
        {
            return 0;
        }

        var id = Array.IndexOf(names, name);
        Assert.True(id > 0, $"no id for {name}");
        return id;
    }

    private static bool Flag(JsonElement opts, string key) => opts.TryGetProperty(key, out var v) && v.GetBoolean();

    private static int Number(JsonElement opts, string key) => opts.TryGetProperty(key, out var v) ? v.GetInt32() : 0;

    private static int Stage(JsonElement opts, string table, string key) => opts.TryGetProperty(table, out var t) ? Number(t, key) : 0;

    private static int Staged(int stat, int stage) => stage == 0 ? stat : stage > 0 ? stat * (2 + stage) / 2 : stat * 2 / (2 - stage);

    /// <summary>The Speed as it stands (stage, then the foe's Choice Scarf or Iron Ball, then paralysis): what the app does not count is handed in
    /// as the side's Speed. The user's own Scarf and Iron Ball are left to the calculator (no counted row pairs them with paralysis).</summary>
    private static int SpeedAsItStands(int raw, int stage, string item, bool paralysed, int generation)
    {
        var speed = Staged(raw, stage);
        speed = item == "Choice Scarf" ? speed * 3 / 2 : item == "Iron Ball" ? speed / 2 : speed;
        return paralysed ? speed * (generation >= 7 ? 50 : 25) / 100 : speed;
    }

    private static readonly string[] AllStages = ["atk", "def", "spa", "spd", "spe", "accuracy", "evasion"];

    private sealed record Case(string Label, int Generation, DamageResult Result, int[] Calc, int[] Sim, string Nogo, bool Pinned, int Power);

    private static Case Run(JsonElement row, bool varyingPower = true)
    {
        var strings = GameInfo.Strings;
        var generation = row.GetProperty("gen").GetInt32();
        var opts = row.GetProperty("opts");
        var move = opts.GetProperty("move").GetString()!;
        var atkName = row.GetProperty("atk").GetString()!;
        var defName = row.GetProperty("def").GetString()!;
        var a = row.GetProperty("aStats");
        var d = row.GetProperty("dStats");
        var special = row.GetProperty("cat").GetString() == "Special";
        var attacker = Side(generation, atkName);
        var defender = Side(generation, defName);
        var hp = d.GetProperty("hp").GetInt32();
        var aHp = a.GetProperty("hp").GetInt32();
        var userSpeed = SpeedAsItStands(a.GetProperty("spe").GetInt32(), Stage(opts, "boosts", "spe"), "", Text(opts, "astatus") == "par", generation);
        var foeSpeed = SpeedAsItStands(d.GetProperty("spe").GetInt32(), Stage(opts, "dboosts", "spe"), Text(opts, "ditem"), Text(opts, "dstatus") == "par", generation);
        attacker = attacker with
        {
            Stats = new BattleStats(opts.TryGetProperty("ahp", out var ahp) ? ahp.GetInt32() : aHp, aHp, a.GetProperty("atk").GetInt32(), attacker.Stats.Def,
                a.GetProperty("spa").GetInt32(), attacker.Stats.SpD, userSpeed),
            Ability = Id(strings.abilitylist, Text(opts, "ab")),
            Item = Id(strings.itemlist, Text(opts, "item")),
            Friendship = opts.TryGetProperty("happy", out var happy) ? happy.GetInt32() : 255,
            StatsEstimated = false,
        };
        defender = defender with
        {
            Stats = new BattleStats(hp, hp, d.GetProperty("atk").GetInt32(), d.GetProperty("def").GetInt32(), defender.Stats.SpA, d.GetProperty("spd").GetInt32(), foeSpeed),
            Ability = Id(strings.abilitylist, Text(opts, "dab")),
            Item = Id(strings.itemlist, Text(opts, "ditem")),
        };

        var conditions = new BattleConditions(
            Text(opts, "w") switch { "sun" => BattleWeather.Sun, "rain" => BattleWeather.Rain, _ => BattleWeather.None },
            false, false, false,
            opts.TryGetProperty("boosts", out var b) && b.TryGetProperty(special ? "spa" : "atk", out var st) ? st.GetInt32() : Number(opts, "st"),
            opts.TryGetProperty("dboosts", out var db) && db.TryGetProperty(special ? "spd" : "def", out var dst) ? dst.GetInt32() : Number(opts, "dst"),
            false);
        var positive = AllStages.Sum(k => Math.Max(0, Stage(opts, "boosts", k)));
        var picked = DamageCalc.PickMove(generation, move);
        Assert.True(picked is not null && picked.Name == move, $"Gen {generation}: no move {move}");
        var result = DamageCalc.Move(attacker, defender, picked.Id, picked.Name, counting: true, conditions: conditions, varyingPower: varyingPower, positiveStages: positive);
        int[] Rolls(string key) => [.. row.GetProperty(key).EnumerateArray().Select(r => r.GetInt32())];
        return new Case($"Gen {generation} {atkName} {move} vs {defName} {opts}", generation, Flag(opts, "crit") ? result with { Rolls = result.CritRolls } : result,
            Rolls("calc"), Rolls("sim"), Text(opts, "nogo"), opts.TryGetProperty("pin", out _), result.Power);
    }

    [Fact]
    public void TheMoveAbilityAndItemIdsAreTheNamedOnes()
    {
        var s = GameInfo.Strings;
        Assert.Equal("Low Kick Grass Knot Heavy Slam Heat Crash Gyro Ball Stored Power Power Trip Return Frustration Eruption Water Spout",
            string.Join(" ", new[] { MovePower.LowKick, MovePower.GrassKnot, MovePower.HeavySlam, MovePower.HeatCrash, MovePower.GyroBall, MovePower.StoredPower,
                MovePower.PowerTrip, MovePower.Return, MovePower.Frustration, MovePower.Eruption, MovePower.WaterSpout }.Select(m => s.movelist[m])));
        Assert.Equal("Heavy Metal", s.abilitylist[MovePower.HeavyMetal]);
        Assert.Equal("Light Metal", s.abilitylist[MovePower.LightMetal]);
        Assert.Equal("Float Stone", s.itemlist[MovePower.FloatStone]);
        Assert.Equal("Choice Scarf", s.itemlist[MovePower.ChoiceScarf]);
        Assert.Equal("Iron Ball", s.itemlist[MovePower.IronBall]);
    }

    [Fact]
    public void EveryCountedAndPinnedReferenceRollOfThePlanIsReproduced()
    {
        var rows = Rows();
        var failures = new List<string>();
        var perGeneration = new int[8];
        int pinned = 0, counted = 0;
        foreach (var row in rows)
        {
            var c = Run(row);
            if (c.Nogo.Length > 0)
            {
                continue;
            }

            counted++;
            perGeneration[c.Generation]++;
            pinned += c.Pinned ? 1 : 0;

            // B (Showdown's own battle code) for every row; A (@smogon/calc) as well where the plan does not pin the row to B.
            if (!c.Result.Rolls.SequenceEqual(c.Sim) || (!c.Pinned && !c.Calc.SequenceEqual(c.Sim)))
            {
                failures.Add($"{c.Label}: power {c.Power} rolls {string.Join(",", c.Result.Rolls)}, expected {string.Join(",", c.Sim)} [{string.Join(", ", c.Result.Counted)}] {c.Result.NotCounted}");
            }
        }

        Assert.Equal(493, rows.Count);
        Assert.Equal(465, counted);
        Assert.Equal(18, pinned);
        Assert.Equal(465, perGeneration.Sum());
        Assert.True(failures.Count == 0, $"{failures.Count} failures:{Environment.NewLine}{string.Join(Environment.NewLine, failures)}");
    }

    [Fact]
    public void TheNoGoRowsAreNotCounted()
    {
        var nogo = Rows().Select(r => Run(r)).Where(c => c.Nogo.Length > 0).ToList();
        Assert.Equal(28, nogo.Count);
        var failures = new List<string>();
        foreach (var c in nogo)
        {
            if (c.Nogo == "g4-item-power-round")
            {
                // Gen 4 type item: counted only when the power is a multiple of 5 (where the sources agree), else named as not counted.
                var ok = c.Power % 5 == 0 ? c.Result.Rolls.SequenceEqual(c.Sim) && c.Calc.SequenceEqual(c.Sim)
                    : c.Result.NotCounted.Contains($"is not counted in Gen 4 at power {c.Power}.", StringComparison.Ordinal) && c.Result.Rolls.Count > 0;
                if (!ok)
                {
                    failures.Add($"{c.Label}: power {c.Power} rolls {string.Join(",", c.Result.Rolls)} [{string.Join(", ", c.Result.Counted)}] '{c.Result.NotCounted}'");
                }
            }
            else if (c.Result.Rolls.Count > 0 || !c.Result.Text.Contains("no damage estimate (", StringComparison.Ordinal)
                || c.Result.Text.Contains("its power varies", StringComparison.Ordinal))
            {
                // Gen 4 Gyro Ball (with or without paralysis and the foe's Scarf) and Gen 6 Gyro Ball at user Speed 0.
                failures.Add($"{c.Label}: rolls {string.Join(",", c.Result.Rolls)} '{c.Result.NotCounted}' '{c.Result.Text}'");
            }
        }

        Assert.Equal(7, nogo.Count(c => c.Nogo == "g4-item-power-round"));
        Assert.Equal(5, nogo.Count(c => c.Nogo == "g4-item-power-round" && c.Power % 5 != 0));
        Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures));
        // V173-2 part 2b: the reason sits on the card's one line.
        Assert.Contains(nogo, c => c.Nogo == "g6-gyro-speed-0" && c.Result.Text == "Gyro Ball: no damage estimate (Gyro Ball at your Speed 0 in Gen 6: not counted)");
        Assert.Contains(nogo, c => c.Nogo == "g4-gyro-plus1" && c.Result.Text == "Gyro Ball: no damage estimate (Gen 4 Gyro Ball: sources differ)"
            && c.Result.Lines.Count() == 1);
        Assert.Contains(nogo, c => c.Nogo == "g4-item-power-round" && c.Power % 5 != 0 && c.Result.Lines.Any(l => l.EndsWith($"is not counted in Gen 4 at power {c.Power}.", StringComparison.Ordinal)));
    }

    [Fact]
    public void WithTheFlagOffEveryRowKeepsNoDamageEstimate()
    {
        // Today: Stored Power and Power Trip (20) and Eruption and Water Spout (150) keep the move table's power; the others have none.
        static bool Today(Case c) => DamageCalc.PickMove(c.Generation, c.Result.Move)?.Power is { } table
            ? c.Power == table && table == (c.Result.Move is "Eruption" or "Water Spout" ? 150 : 20) && c.Result.Rolls.Count > 0
            : c.Result.Rolls.Count == 0 && c.Result.Text.EndsWith(": no damage estimate (its power varies)", StringComparison.Ordinal);
        var changed = Rows().Select(r => Run(r, varyingPower: false))
            .Where(c => !Today(c) || c.Result.NotCounted.Length > 0)
            .Select(c => $"{c.Label}: power {c.Power} '{c.Result.Text}'").ToList();
        Assert.True(changed.Count == 0, string.Join(Environment.NewLine, changed));

        // AllMoves passes the flag on; off by default.
        var tauros = DamageCalc.FromSpecies(5, 128, 50)! with { Moves = [MovePower.Return], MoveNames = ["Return"], Friendship = 255 };
        var snorlax = DamageCalc.FromSpecies(5, 143, 50)!;
        Assert.False(DamageCalc.AllMoves(tauros, snorlax).Single().Damages);
        var on = DamageCalc.AllMoves(tauros, snorlax, varyingPower: true).Single();
        Assert.True(on.Damages);
        Assert.Equal(102, on.Power);
    }

    [Fact]
    public void ASpeciesByNameHasNoFriendshipAndAPoolPokemonHasItsOwn()
    {
        var tauros = DamageCalc.FromSpecies(5, 128, 50)!;
        var snorlax = DamageCalc.FromSpecies(5, 143, 50)!;
        Assert.Equal(-1, tauros.Friendship);
        var result = DamageCalc.Move(tauros, snorlax, MovePower.Return, "Return", varyingPower: true);
        Assert.False(result.Damages);
        Assert.Equal("Return: no damage estimate (friendship not known)", result.Text);

        var pk = new PK5 { Species = 128, Move1 = MovePower.Frustration };
        pk.CurrentLevel = 50;
        pk.CurrentFriendship = 200;
        pk.ResetPartyStats();
        var own = DamageCalc.FromPokemon(pk)!;
        Assert.Equal(200, own.Friendship);
        Assert.Equal(pk.Stat_SPE, own.Stats.Spe);
        Assert.True(own.Stats.Spe > 0);
        Assert.Equal(22, DamageCalc.Move(own, snorlax, MovePower.Frustration, "Frustration", varyingPower: true).Power);

        // By name: estimated Speed from the species' base Speed (Tauros 110 at Lv50: (2 x 110 + 15) x 50 / 100 + 5 = 122).
        Assert.Equal(122, tauros.Stats.Spe);
        Assert.Equal(122, BattleHelper.CalcEstimateStats(5, 128, 50)!.Spe);
    }

    [Theory]
    [InlineData(4, 68, 0, 1300)]    // Machamp, a Gen 4 species weighed from B2W2 (HGSS holds no weights)
    [InlineData(4, 401, 0, 22)]     // Kricketot (Gen 4)
    [InlineData(4, 172, 1, 20)]     // Spiky-eared Pichu weighs as Pichu
    [InlineData(5, 11, 0, 99)]      // Metapod
    [InlineData(5, 558, 0, 2000)]   // Crustle
    [InlineData(5, 250, 0, 1990)]   // Ho-Oh
    [InlineData(6, 248, 0, 2020)]   // Tyranitar
    [InlineData(6, 437, 0, 1870)]   // Bronzong
    [InlineData(7, 143, 0, 4600)]   // Snorlax
    [InlineData(7, 385, 0, 11)]     // Jirachi
    [InlineData(7, 774, 7, 3)]      // Minior Core (red): 0.3 kg
    [InlineData(7, 774, 0, 400)]    // Minior Meteor: 40.0 kg
    [InlineData(3, 68, 0, 0)]       // Gens 1-3: not weighed
    public void TheWeightComesFromThePersonalTables(int generation, int species, int form, int hectograms) =>
        Assert.Equal(hectograms, MovePower.SpeciesWeight(generation, species, form));

    private static readonly int[] LowKickEdges = [99, 100, 249, 250, 500, 1000, 2000];

    private static readonly (int User, int Foe)[] HeavySlamEdges = [(66, 22), (65, 22), (55, 11), (43, 22)];

    [Fact]
    public void TheFormulasKeepTheirEdges()
    {
        Assert.Equal("20 40 40 60 80 100 120", string.Join(" ", LowKickEdges.Select(MovePower.LowKickPower)));
        Assert.Equal("80 60 120 40", string.Join(" ", HeavySlamEdges.Select(p => MovePower.HeavySlamPower(p.User, p.Foe))));
        Assert.Null(MovePower.GyroBallPower(4, 45, 142));
        Assert.Null(MovePower.GyroBallPower(6, 0, 142));
        Assert.Equal(150, MovePower.GyroBallPower(5, 0, 142));
        Assert.Equal(1, MovePower.GyroBallPower(7, 0, 142));
        Assert.Equal(79, MovePower.GyroBallPower(6, 45, 142));
        Assert.Equal(67, MovePower.FinalSpeed(5, 45, 0, MovePower.ChoiceScarf, 0, false, false, false, false));
        Assert.Equal(22, MovePower.FinalSpeed(5, 45, 0, MovePower.IronBall, 0, false, false, false, false));
        Assert.Equal(1, MovePower.ReturnPower(0));
        Assert.Equal(1, MovePower.ReturnPower(255, frustration: true));
        Assert.Equal(102, MovePower.ReturnPower(255));
        Assert.Equal(1, MovePower.EruptionPower(1, 300));
        Assert.Equal(148, MovePower.EruptionPower(144, 145));
        Assert.Equal(60, MovePower.StoredPowerPower(2));
        Assert.Equal(20, MovePower.StoredPowerPower(-3));
        Assert.False(MovePower.Varies(4, MovePower.HeavySlam));
        Assert.False(MovePower.Varies(6, MovePower.PowerTrip));
        Assert.False(MovePower.Varies(3, MovePower.LowKick));
    }

    [Fact]
    public void MoldBreakerAgainstAFoesHeavyMetalIsNotCounted()
    {
        var excadrill = DamageCalc.FromSpecies(5, 530, 50)! with { Ability = DamageCalc.MoldBreaker };
        var aggron = DamageCalc.FromSpecies(5, 306, 50)! with { Ability = MovePower.HeavyMetal };
        var result = DamageCalc.Move(excadrill, aggron, MovePower.LowKick, "Low Kick", varyingPower: true);
        Assert.False(result.Damages);
        Assert.Equal("Low Kick: no damage estimate (Mold Breaker against Aggron's Heavy Metal: not counted)", result.Text);
        Assert.True(DamageCalc.Move(excadrill with { Ability = 0 }, aggron, MovePower.LowKick, "Low Kick", varyingPower: true).Damages);
    }

    private static string CountedLine(DamageResult result) => result.Lines.Single(l => l.StartsWith("Counted: ", StringComparison.Ordinal));

    [Fact]
    public void TheCardNamesEachPowerAndWhatItReads()
    {
        // Part 2b: one card line per family (plans/V173-1.md "Build order" 2b).
        var hitmontop = DamageCalc.FromSpecies(5, 237, 50)!;
        var lucario = DamageCalc.FromSpecies(5, 448, 50)!; // 54.0 kg
        var lowKick = DamageCalc.Move(hitmontop, lucario, MovePower.LowKick, "Low Kick", varyingPower: true);
        Assert.Equal(80, lowKick.Power);
        Assert.Equal("Counted: Low Kick 80 power (foe 54.0 kg).", CountedLine(lowKick));
        Assert.Equal("", lowKick.NotCounted);

        var aggron = DamageCalc.FromSpecies(5, 306, 50)! with { Ability = MovePower.HeavyMetal, AbilitySlots = [MovePower.HeavyMetal] };
        var heavySlam = DamageCalc.Move(aggron, lucario, MovePower.HeavySlam, "Heavy Slam", varyingPower: true);
        Assert.Equal("Counted: Heavy Slam 120 power (720.0 kg with Heavy Metal vs foe 54.0 kg).", CountedLine(heavySlam));

        var bronzong = DamageCalc.FromSpecies(6, 437, 50)! with { Stats = new BattleStats(167, 167, 100, 100, 100, 100, 45) };
        var foe = DamageCalc.FromSpecies(6, 445, 50)! with { Stats = new BattleStats(167, 167, 100, 100, 100, 100, 175) };
        var gyro = DamageCalc.Move(bronzong, foe, MovePower.GyroBall, "Gyro Ball", varyingPower: true);
        Assert.Equal(98, gyro.Power);
        Assert.Equal("Counted: Gyro Ball 98 power (Speed 45 vs 175).", CountedLine(gyro));
        Assert.Equal("", gyro.NotCounted); // V175-2: no Speed ability on this pair, so no line
        var scarf = DamageCalc.Move(bronzong with { Item = MovePower.ChoiceScarf }, foe, MovePower.GyroBall, "Gyro Ball", varyingPower: true);
        Assert.Equal("Counted: Gyro Ball 66 power (Speed 67 with Choice Scarf vs 175).", CountedLine(scarf));

        var tauros = DamageCalc.FromSpecies(5, 128, 50)! with { Friendship = 255 };
        var snorlax = DamageCalc.FromSpecies(5, 143, 50)!;
        Assert.Equal("Counted: Return 102 power (friendship 255).", CountedLine(DamageCalc.Move(tauros, snorlax, MovePower.Return, "Return", varyingPower: true)));
        Assert.Equal("Counted: Frustration 1 power (friendship 255).", CountedLine(DamageCalc.Move(tauros, snorlax, MovePower.Frustration, "Frustration", varyingPower: true)));

        var typhlosion = DamageCalc.FromSpecies(5, 157, 50)! with { Stats = DamageCalc.FromSpecies(5, 157, 50)!.Stats with { HpCurrent = 120, HpMax = 167 } };
        Assert.Equal("Counted: Eruption 107 power (at 120/167 HP).", CountedLine(DamageCalc.Move(typhlosion, snorlax, MovePower.Eruption, "Eruption", varyingPower: true)));

        var espeon = DamageCalc.FromSpecies(5, 196, 50)!;
        Assert.Equal("Counted: Stored Power 60 power (+2 boosts; other boosts not counted).",
            CountedLine(DamageCalc.Move(espeon, snorlax, MovePower.StoredPower, "Stored Power", varyingPower: true, positiveStages: 2)));
        Assert.Equal("Counted: Stored Power 20 power (no boosts; other boosts not counted).",
            CountedLine(DamageCalc.Move(espeon, snorlax, MovePower.StoredPower, "Stored Power", varyingPower: true)));

        // Off: the same moves read as before part 2b (no Counted line, no reason).
        Assert.Equal("Low Kick: no damage estimate (its power varies)", DamageCalc.Move(hitmontop, lucario, MovePower.LowKick, "Low Kick").Text);
        Assert.Single(DamageCalc.Move(hitmontop, lucario, MovePower.LowKick, "Low Kick").Lines);
        Assert.Single(DamageCalc.Move(espeon, snorlax, MovePower.StoredPower, "Stored Power").Lines);
        Assert.Single(DamageCalc.Move(bronzong, foe, MovePower.GyroBall, "Gyro Ball").Lines);
    }

    [Fact]
    public void AFoeByNameThatMayHaveHeavyMetalIsNamed()
    {
        // Aggron by name (Gen 5: Sturdy, Rock Head, Heavy Metal): its weight is counted as 360.0 kg and the card names the maybe.
        var hitmontop = DamageCalc.FromSpecies(5, 237, 50)!;
        var aggron = DamageCalc.FromSpecies(5, 306, 50)!;
        Assert.Contains(MovePower.HeavyMetal, aggron.AbilitySlots);
        Assert.NotEqual(MovePower.HeavyMetal, aggron.Ability);
        var result = DamageCalc.Move(hitmontop, aggron, MovePower.LowKick, "Low Kick", varyingPower: true);
        Assert.Equal("Counted: Low Kick 120 power (foe 360.0 kg).", CountedLine(result));
        Assert.Equal("Aggron may have Heavy Metal (doubles its weight); not counted.", result.NotCounted);

        // Heavy Slam names the user's maybe too; a Mold Breaker attacker ignores the foe's, so only its own is named.
        var lucario = DamageCalc.FromSpecies(5, 448, 50)!;
        var bySlam = DamageCalc.Move(aggron, lucario, MovePower.HeavySlam, "Heavy Slam", varyingPower: true);
        Assert.Equal("Counted: Heavy Slam 120 power (360.0 kg vs foe 54.0 kg).", CountedLine(bySlam));
        Assert.Equal("Aggron may have Heavy Metal (doubles its weight); not counted.", bySlam.NotCounted);
        var excadrill = DamageCalc.FromSpecies(5, 530, 50)! with { Ability = DamageCalc.MoldBreaker };
        Assert.Equal("", DamageCalc.Move(excadrill, aggron, MovePower.LowKick, "Low Kick", varyingPower: true).NotCounted);

        // Box off: no note.
        Assert.Equal("", DamageCalc.Move(hitmontop, aggron, MovePower.LowKick, "Low Kick").NotCounted);
    }
}
