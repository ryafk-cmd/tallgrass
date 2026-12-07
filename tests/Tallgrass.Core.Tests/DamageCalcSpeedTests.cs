using System.Text.Json;
using PKHeX.Core;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V175-2 part 2a: Gyro Ball and Electro Ball read both final Speeds (plans/V175-1.md "Speed formula") and reproduce every counted
/// Gens 5-7 row of tools/damage-calc/rolls-speed-gen4-7.jsonl (all 16 rolls, both Speeds). Rows the card cannot express (a poisoned user) go
/// through MovePower.FinalSpeed directly; the hail rows go through the card since V176-2; the Gen 4 Gyro Ball rows stay not counted.</summary>
public class DamageCalcSpeedTests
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
        [.. File.ReadAllLines(Path.Combine(RepoRoot(), "tools", "damage-calc", "rolls-speed-gen4-7.jsonl")).Where(l => l.StartsWith('{')).Select(l => JsonDocument.Parse(l).RootElement)];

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

    private static BattleWeather Weather(string sim) => sim switch
    {
        "" => BattleWeather.None,
        "raindance" => BattleWeather.Rain,
        "sunnyday" => BattleWeather.Sun,
        "sandstorm" => BattleWeather.Sand,
        "hail" => BattleWeather.Hail,
        _ => throw new InvalidOperationException($"weather {sim}"),
    };

    private static int[] Ints(JsonElement array) => [.. array.EnumerateArray().Select(r => r.GetInt32())];

    private sealed record Case(string Label, int Generation, string Move, string Nogo, DamageCombatant Attacker, DamageCombatant Defender, int MoveId,
        BattleConditions Conditions, int FoeItem, string[] Status, bool[] Tailwind, int[] Boosts, string SimWeather, string EffectiveWeather,
        int[] Speeds, int[] Calc, int[] Sim, int CalcPower, int SimPower, bool SpeedsAgree);

    private static Case Read(JsonElement row)
    {
        var strings = GameInfo.Strings;
        var generation = row.GetProperty("gen").GetInt32();
        var opts = row.GetProperty("opts");
        var check = row.GetProperty("simCheck");
        var move = row.GetProperty("move").GetString()!;
        var a = row.GetProperty("aStats");
        var d = row.GetProperty("dStats");
        var attacker = Side(generation, row.GetProperty("atk").GetString()!);
        var defender = Side(generation, row.GetProperty("def").GetString()!);
        var hp = d.GetProperty("hp").GetInt32();
        var aHp = a.GetProperty("hp").GetInt32();
        attacker = attacker with
        {
            Stats = new BattleStats(aHp, aHp, a.GetProperty("atk").GetInt32(), attacker.Stats.Def, a.GetProperty("spa").GetInt32(), attacker.Stats.SpD,
                a.GetProperty("spe").GetInt32()),
            Ability = Id(strings.abilitylist, Text(opts, "ab")),
            Item = Id(strings.itemlist, Text(opts, "item")),
            StatsEstimated = false,
        };
        defender = defender with
        {
            Stats = new BattleStats(hp, hp, d.GetProperty("atk").GetInt32(), d.GetProperty("def").GetInt32(), defender.Stats.SpA, d.GetProperty("spd").GetInt32(),
                d.GetProperty("spe").GetInt32()),
            Ability = Id(strings.abilitylist, Text(opts, "dab")),
        };

        // The foe's item is the "Foe holds" pick (Choice Scarf, Iron Ball); the defender itself holds nothing.
        var foeItem = Id(strings.itemlist, Text(opts, "ditem"));
        string[] status = [.. check.GetProperty("status").EnumerateArray().Select(s => s.GetString()!)];
        bool[] tailwind = [.. check.GetProperty("tailwind").EnumerateArray().Select(t => t.GetBoolean())];
        var boosts = Ints(check.GetProperty("boosts"));
        var simWeather = check.GetProperty("weather").GetString()!;
        var conditions = new BattleConditions(Weather(simWeather), Burned: status[0] == "brn", DefenderStatus: status[1] is "brn" or "psn", DefenderItem: foeItem,
            SpeedStage: boosts[0], DefenderSpeedStage: boosts[1], Paralysed: status[0] == "par", DefenderParalysed: status[1] == "par",
            Tailwind: tailwind[0], DefenderTailwind: tailwind[1]);
        var picked = DamageCalc.PickMove(generation, move);
        Assert.True(picked is not null && picked.Name == move, $"Gen {generation}: no move {move}");
        var speeds = row.GetProperty("speeds");
        return new Case($"Gen {generation} {row.GetProperty("atk").GetString()} {move} vs {row.GetProperty("def").GetString()} {opts}", generation, move,
            Text(opts, "nogo"), attacker, defender, picked.Id, conditions, foeItem, status, tailwind, boosts, simWeather,
            check.GetProperty("effectiveWeather").GetString()!, Ints(speeds.GetProperty("B")), Ints(row.GetProperty("calc")), Ints(row.GetProperty("sim")),
            row.GetProperty("calcUsed").GetProperty("bp").GetInt32(), row.GetProperty("simUsed").GetProperty("simBp").GetInt32(),
            Ints(speeds.GetProperty("A")).SequenceEqual(Ints(speeds.GetProperty("B"))));
    }

    /// <summary>A poisoned user (the card has only "burned" and "paralysed" for the user) cannot be put on the card.</summary>
    private static bool Direct(Case c) => c.Status[0] == "psn";

    /// <summary>Both final Speeds straight from the formula, in the effective weather.</summary>
    private static (int User, int Foe) DirectSpeeds(Case c)
    {
        var weather = Weather(c.EffectiveWeather);
        bool Doubles(int ability) => MovePower.WeatherDoublesSpeed(c.Generation, ability, weather);
        return (MovePower.FinalSpeed(c.Generation, c.Attacker.Stats.Spe, c.Boosts[0], c.Attacker.Item, c.Attacker.Ability, Doubles(c.Attacker.Ability), c.Tailwind[0],
                c.Status[0] == "par", c.Status[0].Length > 0),
            MovePower.FinalSpeed(c.Generation, c.Defender.Stats.Spe, c.Boosts[1], c.FoeItem, c.Defender.Ability, Doubles(c.Defender.Ability), c.Tailwind[1],
                c.Status[1] == "par", c.Status[1].Length > 0));
    }

    private static string CountedLine(DamageResult result) => result.Lines.Single(l => l.StartsWith("Counted: ", StringComparison.Ordinal));

    [Fact]
    public void TheAbilityAndItemIdsAreTheNamedOnes()
    {
        var s = GameInfo.Strings;
        Assert.Equal("Swift Swim Chlorophyll Quick Feet Sand Rush Slush Rush",
            string.Join(" ", new[] { MovePower.SwiftSwim, MovePower.Chlorophyll, MovePower.QuickFeet, MovePower.SandRush, MovePower.SlushRush }.Select(a => s.abilitylist[a])));
        Assert.Equal("Choice Scarf Iron Ball", $"{s.itemlist[MovePower.ChoiceScarf]} {s.itemlist[MovePower.IronBall]}");
    }

    [Fact]
    public void EveryCountedRowIsReproduced()
    {
        var rows = Rows();
        var failures = new List<string>();
        var perMoveGen = new Dictionary<string, int>();
        int card = 0, direct = 0, gen4 = 0;
        foreach (var row in rows)
        {
            var c = Read(row);
            if (c.Generation == 4)
            {
                gen4++;
                var r4 = DamageCalc.Move(c.Attacker, c.Defender, c.MoveId, c.Move, counting: true, conditions: c.Conditions, varyingPower: true);
                if (c.Nogo.Length == 0 || c.Move != "Gyro Ball" || r4.Rolls.Count > 0
                    || !r4.Text.EndsWith("no damage estimate (Gen 4 Gyro Ball: sources differ)", StringComparison.Ordinal))
                {
                    failures.Add($"{c.Label}: Gen 4 rolls {string.Join(",", r4.Rolls)} '{r4.Text}'");
                }

                continue;
            }

            perMoveGen[$"{c.Move} G{c.Generation}"] = perMoveGen.GetValueOrDefault($"{c.Move} G{c.Generation}") + 1;
            if (c.Nogo.Length > 0 || !c.SpeedsAgree || c.CalcPower != c.SimPower || !c.Calc.SequenceEqual(c.Sim))
            {
                failures.Add($"{c.Label}: the sources do not agree");
                continue;
            }

            if (Direct(c))
            {
                direct++;
                var (user, foe) = DirectSpeeds(c);
                var power = c.Move == "Gyro Ball" ? MovePower.GyroBallPower(c.Generation, user, foe) : MovePower.ElectroBallPower(c.Generation, user, foe);
                var given = DamageCalc.Move(c.Attacker, c.Defender, c.MoveId, c.Move, power: power, counting: true);
                if (user != c.Speeds[0] || foe != c.Speeds[1] || power != c.SimPower || !given.Rolls.SequenceEqual(c.Sim))
                {
                    failures.Add($"{c.Label}: direct Speeds {user}/{foe} power {power} rolls {string.Join(",", given.Rolls)}, expected {c.Speeds[0]}/{c.Speeds[1]} {c.SimPower} {string.Join(",", c.Sim)}");
                }

                continue;
            }

            card++;
            var result = DamageCalc.Move(c.Attacker, c.Defender, c.MoveId, c.Move, counting: true, conditions: c.Conditions, varyingPower: true);
            var (u, f) = MovePower.Speeds(c.Attacker, c.Defender, c.Conditions);
            var line = result.Rolls.Count > 0 ? CountedLine(result) : "";
            if (u != c.Speeds[0] || f != c.Speeds[1] || result.Power != c.SimPower || !result.Rolls.SequenceEqual(c.Sim)
                || !line.Contains($"(Speed {u}", StringComparison.Ordinal) || !(line.Contains($" vs {f})", StringComparison.Ordinal) || line.Contains($" vs {f};", StringComparison.Ordinal)))
            {
                failures.Add($"{c.Label}: Speeds {u}/{f} power {result.Power} rolls {string.Join(",", result.Rolls)}, expected {c.Speeds[0]}/{c.Speeds[1]} {c.SimPower} {string.Join(",", c.Sim)} '{line}' {result.NotCounted}");
            }
        }

        Assert.True(failures.Count == 0, $"{failures.Count} failures:{Environment.NewLine}{string.Join(Environment.NewLine, failures)}");
        Assert.Equal(557, rows.Count);
        Assert.Equal(74, gen4);
        Assert.Equal(483, card + direct);
        Assert.Equal(6, direct);
        Assert.Equal("Electro Ball G5 81, Electro Ball G6 81, Electro Ball G7 84, Gyro Ball G5 78, Gyro Ball G6 78, Gyro Ball G7 81",
            string.Join(", ", perMoveGen.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => $"{p.Key} {p.Value}")));
    }

    [Fact]
    public void TheFormulaKeepsItsEdges()
    {
        // Bronzong 45 with Iron Ball and Quick Feet: 45 x 3072 / 4096 = 33.75 -> 34 (one rounding at the end; floors in turn give 33).
        Assert.Equal(34, MovePower.FinalSpeed(5, 45, 0, MovePower.IronBall, MovePower.QuickFeet, false, false, true, true));
        // Paralysis last, floored: x1/4 in Gens 5-6, x1/2 in Gen 7; none with Quick Feet.
        Assert.Equal(43, MovePower.FinalSpeed(5, 172, 0, 0, 0, false, false, true, true));
        Assert.Equal(86, MovePower.FinalSpeed(7, 172, 0, 0, 0, false, false, true, true));
        // Stages floored: 45 at -6 is 11, at +1 is 67.
        Assert.Equal(11, MovePower.FinalSpeed(6, 45, -6, 0, 0, false, false, false, false));
        Assert.Equal(67, MovePower.FinalSpeed(6, 45, 1, 0, 0, false, false, false, false));
        // Sand Rush is a Gen 5 ability; the wrong weather does nothing.
        Assert.True(MovePower.WeatherDoublesSpeed(5, MovePower.SandRush, BattleWeather.Sand));
        Assert.False(MovePower.WeatherDoublesSpeed(4, MovePower.SandRush, BattleWeather.Sand));
        Assert.False(MovePower.WeatherDoublesSpeed(7, MovePower.SwiftSwim, BattleWeather.Sun));

        // The new inputs are clear by default and held to -6..+6.
        Assert.True(new BattleConditions().IsClear);
        Assert.False(new BattleConditions(Tailwind: true).IsClear);
        Assert.Equal(6, new BattleConditions(SpeedStage: 9).SpeedStage);
        Assert.Equal(-6, (BattleConditions.Clear with { DefenderSpeedStage = -8 }).DefenderSpeedStage);

        // Cloud Nine on the foe cancels the attacker's Swift Swim in rain.
        var bronzong = DamageCalc.FromSpecies(5, 437, 50)! with { Stats = new BattleStats(134, 134, 101, 100, 91, 100, 45), Ability = MovePower.SwiftSwim };
        var ninjask = DamageCalc.FromSpecies(5, 291, 50)! with { Stats = new BattleStats(128, 128, 102, 57, 50, 62, 172) };
        var rain = new BattleConditions(BattleWeather.Rain);
        Assert.Equal((90, 172), MovePower.Speeds(bronzong, ninjask, rain));
        Assert.Equal((45, 172), MovePower.Speeds(bronzong, ninjask with { Ability = DamageCalc.CloudNine }, rain));
    }

    [Fact]
    public void TheCardNamesTheSpeedModifiersCountedAndOnlyTheInputsThePairLeavesOut()
    {
        // V175-2 part 2b. Bronzong Speed 45 vs Ninjask 172, Gen 5.
        var bronzong = DamageCalc.FromSpecies(5, 437, 50)! with { Stats = new BattleStats(134, 134, 101, 100, 91, 100, 45), Ability = 0 };
        var ninjask = DamageCalc.FromSpecies(5, 291, 50)! with { Stats = new BattleStats(128, 128, 102, 57, 50, 62, 172), Ability = 0 };
        var plain = DamageCalc.Move(bronzong, ninjask, MovePower.GyroBall, "Gyro Ball", varyingPower: true);
        Assert.Equal("Counted: Gyro Ball 96 power (Speed 45 vs 172).", CountedLine(plain));
        Assert.Equal("", plain.NotCounted); // nothing this pair leaves out: no line at all

        // A counted modifier is named, on the side that has it.
        var tailwind = DamageCalc.Move(bronzong, ninjask, MovePower.GyroBall, "Gyro Ball", conditions: new BattleConditions(DefenderTailwind: true), varyingPower: true);
        Assert.Equal("Counted: Gyro Ball 150 power (Speed 45 vs 344; foe Tailwind).", CountedLine(tailwind));
        var stage = DamageCalc.Move(bronzong, ninjask, MovePower.ElectroBall, "Electro Ball", conditions: new BattleConditions(SpeedStage: 1, Paralysed: true), varyingPower: true);
        Assert.Contains("(Speed 16 vs 172; your Speed +1, you paralysed).", CountedLine(stage), StringComparison.Ordinal);

        // Not counted: only the names that apply, either side, and Quick Feet from poison only while the card has no burn or paralysis for the user.
        // V176-2: Slush Rush is counted in Gen 7 hail (the only game that has it), so it is no longer named.
        var slow = DamageCalc.Move(bronzong with { Ability = MovePower.SlowStart }, ninjask with { Ability = MovePower.Unburden }, MovePower.GyroBall, "Gyro Ball", varyingPower: true);
        Assert.Equal("Gyro Ball uses both Speeds with stages, paralysis, Tailwind, items and abilities: Unburden and Slow Start not counted.", slow.NotCounted);
        Assert.Equal("", DamageCalc.Move(bronzong with { Ability = MovePower.SlushRush }, ninjask, MovePower.GyroBall, "Gyro Ball", varyingPower: true).NotCounted);
        var quickFeet = bronzong with { Ability = MovePower.QuickFeet };
        Assert.Equal("Electro Ball uses both Speeds with stages, paralysis, Tailwind, items and abilities: Quick Feet from poison not counted.",
            DamageCalc.Move(quickFeet, ninjask, MovePower.ElectroBall, "Electro Ball", varyingPower: true).NotCounted);
        Assert.Equal("", DamageCalc.Move(quickFeet, ninjask, MovePower.ElectroBall, "Electro Ball", conditions: new BattleConditions(Burned: true), varyingPower: true).NotCounted);
    }

    [Fact]
    public void AFoeIronBallNamesTheGroundingItLeavesOut()
    {
        // V175-2 part 2c: Earthquake (89) on a Flying Ninjask stays "no effect", and with the foe's Iron Ball picked the card says the grounding is left out.
        var bronzong = DamageCalc.FromSpecies(5, 437, 50)! with { Stats = new BattleStats(134, 134, 101, 100, 91, 100, 45), Ability = 0 };
        var ninjask = DamageCalc.FromSpecies(5, 291, 50)! with { Stats = new BattleStats(128, 128, 102, 57, 50, 62, 172), Ability = 0 };
        var ironBall = new BattleConditions(DefenderItem: MovePower.IronBall);
        var grounded = DamageCalc.Move(bronzong, ninjask, 89, "Earthquake", 100, counting: true, conditions: ironBall);
        Assert.Equal(0, grounded.Max);
        Assert.Equal(DamageCalc.IronBallGroundNotCounted, grounded.NotCounted);
        Assert.Equal("", DamageCalc.Move(bronzong, ninjask, 89, "Earthquake", 100, counting: true).NotCounted);
        // A move the foe is not immune to has no such line.
        Assert.DoesNotContain(DamageCalc.IronBallGroundNotCounted, DamageCalc.Move(bronzong, ninjask, 157, "Rock Slide", 75, counting: true, conditions: ironBall).Lines);
    }
}
