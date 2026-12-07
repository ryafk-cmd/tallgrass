using System.Text.Json;
using PKHeX.Core;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V176-2 part 2a: with "Hail" in the weather pick the card reproduces every counted row of tools/damage-calc/rolls-hail-gen4-7.jsonl
/// (plans/V176-1.md: Weather Ball Ice 100, Solar Beam / Solar Blade halved, nothing else in hail, Cloud Nine / Air Lock cancel it, Slush Rush x2 Speed
/// in Gen 7), all 16 rolls and both final Speeds; the nogo rows (Slush Rush Gens 5-6, Forecast, Aurora Veil) stay not counted.</summary>
public class DamageCalcHailTests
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
        [.. File.ReadAllLines(Path.Combine(RepoRoot(), "tools", "damage-calc", "rolls-hail-gen4-7.jsonl")).Where(l => l.StartsWith('{')).Select(l => JsonDocument.Parse(l).RootElement)];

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
        "hail" => BattleWeather.Hail,
        _ => throw new InvalidOperationException($"weather {sim}"),
    };

    private static int[] Ints(JsonElement array) => [.. array.EnumerateArray().Select(r => r.GetInt32())];

    [Fact]
    public void EveryCountedHailRowIsReproducedThroughTheCard()
    {
        var strings = GameInfo.Strings;
        var rows = Rows();
        var failures = new List<string>();
        var perMove = new Dictionary<string, int>();
        var nogo = new Dictionary<string, int>();
        foreach (var row in rows)
        {
            var generation = row.GetProperty("gen").GetInt32();
            var opts = row.GetProperty("opts");
            var move = row.GetProperty("move").GetString()!;
            var label = $"Gen {generation} {row.GetProperty("atk").GetString()} {move} vs {row.GetProperty("def").GetString()} {opts}";
            if (Text(opts, "nogo").Length > 0)
            {
                nogo[Text(opts, "nogo")] = nogo.GetValueOrDefault(Text(opts, "nogo")) + 1;
                continue;
            }

            var check = row.GetProperty("simCheck");
            int[] calc = Ints(row.GetProperty("calc")), sim = Ints(row.GetProperty("sim"));
            var speeds = row.GetProperty("speeds");
            int[] speedsB = Ints(speeds.GetProperty("B"));
            if (!calc.SequenceEqual(sim) || !Ints(speeds.GetProperty("A")).SequenceEqual(speedsB))
            {
                failures.Add($"{label}: the sources do not agree");
                continue;
            }

            perMove[$"{move} G{generation}"] = perMove.GetValueOrDefault($"{move} G{generation}") + 1;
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

            // As in DamageCalcSpeedTests: the foe's item is the "Foe holds" pick; status, Tailwind and Speed stages come from the simulator's check.
            string[] status = [.. check.GetProperty("status").EnumerateArray().Select(s => s.GetString()!)];
            bool[] tailwind = [.. check.GetProperty("tailwind").EnumerateArray().Select(t => t.GetBoolean())];
            var boosts = Ints(check.GetProperty("boosts"));
            var simWeather = check.GetProperty("weather").GetString()!;
            var conditions = new BattleConditions(Weather(simWeather), DefenderItem: Id(strings.itemlist, Text(opts, "ditem")),
                SpeedStage: boosts[0], DefenderSpeedStage: boosts[1], Paralysed: status[0] == "par", DefenderParalysed: status[1] == "par",
                Tailwind: tailwind[0], DefenderTailwind: tailwind[1]);
            var picked = DamageCalc.PickMove(generation, move);
            if (picked is null || picked.Name != move)
            {
                failures.Add($"{label}: no move");
                continue;
            }

            var result = DamageCalc.Move(attacker, defender, picked.Id, picked.Name, counting: true, conditions: conditions, varyingPower: true);
            var crit = opts.TryGetProperty("crit", out var c) && c.GetBoolean();
            int[] rolls = [.. crit ? result.CritRolls : result.Rolls];
            if (sim.SequenceEqual([0]))
            {
                // [0] is "no effect" (knowledge/damage-calc.md): Normal Weather Ball on Gengar with no weather or with it cancelled.
                if (result.Max != 0 || rolls.Any(r => r != 0))
                {
                    failures.Add($"{label}: rolls {string.Join(",", rolls)}, expected no effect");
                }

                continue;
            }

            if (!rolls.SequenceEqual(sim))
            {
                failures.Add($"{label}: rolls {string.Join(",", rolls)}, expected {string.Join(",", sim)} [{string.Join(", ", result.Counted)}] {result.NotCounted}");
                continue;
            }

            var hail = check.GetProperty("effectiveWeather").GetString() == "hail";
            if (move is "Gyro Ball" or "Electro Ball")
            {
                var (u, f) = MovePower.Speeds(attacker, defender, conditions);
                if (u != speedsB[0] || f != speedsB[1] || result.Power != row.GetProperty("simUsed").GetProperty("simBp").GetInt32()
                    || (hail && generation >= 7 && (attacker.Ability == MovePower.SlushRush || defender.Ability == MovePower.SlushRush)
                        && !result.Lines.Any(l => l.StartsWith("Counted: ", StringComparison.Ordinal) && l.Contains(" Slush Rush", StringComparison.Ordinal))))
                {
                    failures.Add($"{label}: Speeds {u}/{f} power {result.Power}, expected {speedsB[0]}/{speedsB[1]} [{string.Join(" | ", result.Lines)}]");
                }
            }
            else if (move is "Weather Ball" or "Solar Beam" or "Solar Blade" && simWeather == "hail")
            {
                // Hail is named when it counts; Cloud Nine or Air Lock is named when it cancels it.
                var nine = attacker.Ability is DamageCalc.CloudNine or DamageCalc.AirLock ? attacker.Ability : defender.Ability;
                var name = hail ? "Hail" : $"{strings.abilitylist[nine]}: no weather";
                var rule = !hail ? "" : move == "Weather Ball" ? "Weather Ball (Ice 100)" : $"{move} halved";
                if (!result.Counted.Contains(name) || (rule.Length > 0 && !result.Lines.Any(l => l.Contains(rule, StringComparison.Ordinal))
                    && !result.Counted.Contains(rule)))
                {
                    failures.Add($"{label}: expected '{name}' and '{rule}' [{string.Join(", ", result.Counted)}] [{string.Join(" | ", result.Lines)}]");
                }
            }
        }

        Assert.True(failures.Count == 0, $"{failures.Count} failures:{Environment.NewLine}{string.Join(Environment.NewLine, failures)}");
        Assert.Equal(256, rows.Count);
        Assert.Equal(245, perMove.Values.Sum());
        Assert.Equal("aurora-veil 1, forecast 4, slush-rush-gen5-6 6", string.Join(", ", nogo.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => $"{p.Key} {p.Value}")));
        Assert.Equal(96, perMove.Where(p => p.Key.StartsWith("Weather Ball", StringComparison.Ordinal)).Sum(p => p.Value));
        Assert.Equal(48, perMove.Where(p => p.Key.StartsWith("Gyro Ball G7", StringComparison.Ordinal) || p.Key.StartsWith("Electro Ball G7", StringComparison.Ordinal)).Sum(p => p.Value));
    }

    [Fact]
    public void SlushRushDoublesSpeedInHailInGen7Only()
    {
        Assert.True(MovePower.WeatherDoublesSpeed(7, MovePower.SlushRush, BattleWeather.Hail));
        Assert.False(MovePower.WeatherDoublesSpeed(6, MovePower.SlushRush, BattleWeather.Hail));
        Assert.False(MovePower.WeatherDoublesSpeed(7, MovePower.SlushRush, BattleWeather.Sand));
        Assert.False(MovePower.WeatherDoublesSpeed(7, MovePower.SandRush, BattleWeather.Hail));
        Assert.Equal(4, (int)BattleWeather.Hail);
    }

    // V176-2 part 2b: the card lines a player reads in hail, pinned by name (the rows test above checks them row by row).
    private static DamageResult Hit(DamageCombatant attacker, DamageCombatant defender, string move, BattleWeather weather = BattleWeather.Hail)
    {
        var picked = DamageCalc.PickMove(attacker.Generation, move);
        Assert.NotNull(picked);
        return DamageCalc.Move(attacker, defender, picked.Id, picked.Name, counting: true, conditions: new BattleConditions(weather), varyingPower: true);
    }

    private static string[] Text(DamageResult result) => [.. result.Counted, .. result.Lines, result.NotCounted];

    [Fact]
    public void HailIsNamedOnTheCardWithWeatherBallIceAndSolarBeamHalved()
    {
        var glalie = Side(7, "Glalie L50");
        var dragonair = Side(7, "Dragonair L50");

        var ball = Hit(glalie, dragonair, "Weather Ball");
        Assert.Contains("Hail", ball.Counted);
        Assert.Contains(Text(ball), l => l.Contains("Weather Ball (Ice 100)", StringComparison.Ordinal));
        Assert.Equal(100, ball.Power);

        var solar = Hit(glalie, dragonair, "Solar Beam");
        Assert.Contains("Hail", solar.Counted);
        Assert.Contains(Text(solar), l => l.Contains("Solar Beam halved", StringComparison.Ordinal));
    }

    [Fact]
    public void CloudNineCancelsHailAndWeatherBallStaysNormal50()
    {
        var glalie = Side(7, "Glalie L50");
        var dragonair = Side(7, "Dragonair L50") with { Ability = DamageCalc.CloudNine };

        var ball = Hit(glalie, dragonair, "Weather Ball");
        Assert.Contains("Cloud Nine: no weather", ball.Counted);
        Assert.DoesNotContain("Hail", ball.Counted);
        Assert.DoesNotContain(Text(ball), l => l.Contains("Weather Ball (Ice", StringComparison.Ordinal));
        Assert.Equal("Normal", ball.TypeName);
        Assert.Equal(50, ball.Power);
        Assert.Equal(Hit(glalie, dragonair with { Ability = 0 }, "Weather Ball", BattleWeather.None).Rolls, ball.Rolls);
    }

    [Fact]
    public void AGen7SlushRushGyroBallPairInHailLeavesSlushRushOffTheNotCountedLine()
    {
        var glalie = Side(7, "Glalie L50") with { Ability = MovePower.SlushRush };
        var dragonair = Side(7, "Dragonair L50") with { Ability = MovePower.Unburden };

        var gyro = Hit(glalie, dragonair, "Gyro Ball");
        var line = DamageCalc.SpeedMoveNotCounted("Gyro Ball", glalie, dragonair, new BattleConditions(BattleWeather.Hail));
        Assert.Equal("Gyro Ball uses both Speeds with stages, paralysis, Tailwind, items and abilities: Unburden not counted.", line);
        Assert.DoesNotContain(Text(gyro), l => l.Contains("not counted", StringComparison.Ordinal) && l.Contains("Slush Rush", StringComparison.Ordinal));
        Assert.Contains(gyro.Lines, l => l.StartsWith("Counted: ", StringComparison.Ordinal) && l.Contains(" Slush Rush", StringComparison.Ordinal));
        Assert.Equal("", DamageCalc.SpeedMoveNotCounted("Gyro Ball", glalie, dragonair with { Ability = 0 }, new BattleConditions(BattleWeather.Hail)));
    }
}
