using System.Text.Json;
using PKHeX.Core;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V168-2: with battle conditions set, the Gen 4-7 calculator reproduces every reference roll of plans/V168-1.md
/// (tools/damage-calc/rolls-cond-gen4-7.jsonl, 152 rows, all 16 rolls each). A burned Fire-type attacker cannot be burned: its card keeps
/// the unburned rolls, and the Flare Blitz rows pin the chain order through BattleHelper directly.</summary>
public class DamageCalcConditionTests
{
    private const int Fire = 9;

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

    private static DamageCombatant Side(int generation, string text)
    {
        var at = text.LastIndexOf(" L", StringComparison.Ordinal);
        var species = DamageCalc.FindSpecies(generation, text[..at]);
        Assert.True(species is not null, $"Gen {generation}: no species {text}");
        var side = DamageCalc.FromSpecies(generation, species.Value, int.Parse(text[(at + 2)..], System.Globalization.CultureInfo.InvariantCulture));
        Assert.NotNull(side);
        return side;
    }

    private static int Id(string[] names, JsonElement opts, string key)
    {
        if (!opts.TryGetProperty(key, out var value))
        {
            return 0;
        }

        var id = Array.IndexOf(names, value.GetString());
        Assert.True(id > 0, $"no id for {value.GetString()}");
        return id;
    }

    private static bool Flag(JsonElement opts, string key) => opts.TryGetProperty(key, out var v) && v.GetBoolean();

    private static BattleConditions ConditionsOf(JsonElement opts) => new(
        opts.TryGetProperty("w", out var w) ? w.GetString() switch { "sun" => BattleWeather.Sun, "rain" => BattleWeather.Rain, "sand" => BattleWeather.Sand, _ => BattleWeather.None } : BattleWeather.None,
        Flag(opts, "brn"), Flag(opts, "ref"), Flag(opts, "ls"), opts.TryGetProperty("st", out var st) ? st.GetInt32() : 0);

    [Fact]
    public void EveryConditionReferenceRollOfThePlanIsReproduced()
    {
        var lines = File.ReadAllLines(Path.Combine(RepoRoot(), "tools", "damage-calc", "rolls-cond-gen4-7.jsonl")).Where(l => l.StartsWith('{')).ToList();
        var strings = GameInfo.Strings;
        var failures = new List<string>();
        var perGeneration = new int[8];
        foreach (var line in lines)
        {
            using var document = JsonDocument.Parse(line);
            var row = document.RootElement;
            var generation = row.GetProperty("gen").GetInt32();
            var opts = row.GetProperty("opts");
            var a = row.GetProperty("aStats");
            var d = row.GetProperty("dStats");
            var label = $"Gen {generation} {row.GetProperty("atk").GetString()} {opts.GetProperty("move").GetString()} vs {row.GetProperty("def").GetString()} {opts}";
            var attacker = Side(generation, row.GetProperty("atk").GetString()!);
            var defender = Side(generation, row.GetProperty("def").GetString()!);
            var hp = d.GetProperty("hp").GetInt32();
            attacker = attacker with
            {
                Stats = attacker.Stats with { Atk = a.GetProperty("atk").GetInt32(), SpA = a.GetProperty("spa").GetInt32() },
                Ability = Id(strings.abilitylist, opts, "ab"),
                Item = Id(strings.itemlist, opts, "item"),
            };
            defender = defender with
            {
                Stats = new BattleStats(hp, hp, defender.Stats.Atk, d.GetProperty("def").GetInt32(), defender.Stats.SpA, d.GetProperty("spd").GetInt32(), defender.Stats.Spe),
                Ability = Id(strings.abilitylist, opts, "dab"),
            };

            var picked = DamageCalc.PickMove(generation, opts.GetProperty("move").GetString());
            if (picked is null || picked.Power != row.GetProperty("bp").GetInt32())
            {
                failures.Add($"{label}: picked {picked?.Name ?? "nothing"} power {picked?.Power}, expected {row.GetProperty("bp").GetInt32()}");
                continue;
            }

            perGeneration[generation]++;
            int[] expected = [.. row.GetProperty("calc").EnumerateArray().Select(r => r.GetInt32())];
            var conditions = ConditionsOf(opts);
            var crit = Flag(opts, "crit");
            var result = DamageCalc.Move(attacker, defender, picked.Id, picked.Name, counting: true, conditions: conditions);
            if (conditions.Burned && !DamageCalc.CanBeBurned(attacker))
            {
                // The card ignores the burn and says why; the chain order itself is pinned with the burn forced on.
                var unburned = DamageCalc.Move(attacker, defender, picked.Id, picked.Name, counting: true, conditions: conditions with { Burned = false });
                var physical = row.GetProperty("cat").GetString() == "Physical";
                var forced = BattleHelper.DamageRolls(generation, attacker.Level, picked.Power.Value, physical ? attacker.Stats.Atk : attacker.Stats.SpA,
                    physical ? defender.Stats.Def : defender.Stats.SpD, true, 1, new DamageModifiers
                    {
                        Burn = physical,
                        Screen = (conditions.Reflect && physical) || (conditions.LightScreen && !physical),
                        Weather = conditions.Weather == BattleWeather.Sun ? 1 : conditions.Weather == BattleWeather.Rain ? -1 : 0,
                        Stage = conditions.Stage,
                    });
                if (!result.Rolls.SequenceEqual(unburned.Rolls) || result.Counted.Contains("Burn") || !forced.SequenceEqual(expected)
                    || !DamageCalc.ConditionNotes(attacker, conditions).SequenceEqual([DamageCalc.CannotBeBurned]))
                {
                    failures.Add($"{label}: Fire-type burn: card {string.Join(",", result.Rolls)} [{string.Join(", ", result.Counted)}], forced {string.Join(",", forced)}, expected {string.Join(",", expected)}");
                }

                continue;
            }

            int[] rolls = [.. crit ? result.CritRolls : result.Rolls];
            if (!rolls.SequenceEqual(expected))
            {
                failures.Add($"{label}: rolls {string.Join(",", rolls)}, expected {string.Join(",", expected)}");
            }

            // Without the "Count abilities and items" box the conditions still count (Guts is read whenever burn is set).
            if (!crit && !opts.TryGetProperty("item", out _) && !opts.TryGetProperty("dab", out _) && (Id(strings.abilitylist, opts, "ab") is 0 or DamageCalc.Guts))
            {
                var alone = DamageCalc.Move(attacker, defender, picked.Id, picked.Name, conditions: conditions);
                if (!alone.Rolls.SequenceEqual(expected) || alone.CritRolls.Count != 0)
                {
                    failures.Add($"{label}: box off: rolls {string.Join(",", alone.Rolls)}, expected {string.Join(",", expected)}");
                }
            }

            // A condition that changed the rolls is named; a named condition was set.
            if (crit)
            {
                continue;
            }

            foreach (var (key, cleared, name) in new (string, BattleConditions, string)[]
            {
                ("w", conditions with { Weather = BattleWeather.None }, conditions.Weather == BattleWeather.Sand ? "Sandstorm" : conditions.Weather.ToString()),
                ("brn", conditions with { Burned = false }, "Burn"),
                ("ref", conditions with { Reflect = false }, "Reflect"),
                ("ls", conditions with { LightScreen = false }, "Light Screen"),
                ("st", conditions with { Stage = 0 }, (row.GetProperty("cat").GetString() == "Special" ? "Sp. Atk " : "Attack ") + conditions.Stage.ToString("+0;-0", System.Globalization.CultureInfo.InvariantCulture)),
            })
            {
                var set = opts.TryGetProperty(key, out _);
                var changed = set && !DamageCalc.Move(attacker, defender, picked.Id, picked.Name, counting: true, conditions: cleared).Rolls.SequenceEqual(result.Rolls);
                var named = result.Counted.Contains(name);
                if ((changed && !named) || (named && !set))
                {
                    failures.Add($"{label}: {key} changed={changed} named={named} [{string.Join(", ", result.Counted)}]");
                }
            }
        }

        Assert.Equal(152, lines.Count);
        for (var g = 4; g <= DamageCalc.MaxGeneration; g++)
        {
            Assert.Equal(38, perGeneration[g]);
        }

        Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures));
    }

    [Fact]
    public void ABurnedFireTypeAttackerKeepsItsUnburnedRolls()
    {
        var charizard = DamageCalc.FromSpecies(5, 6, 50)!;
        var snorlax = DamageCalc.FromSpecies(5, 143, 50)!;
        Assert.Equal(Fire, charizard.Type1);

        var plain = DamageCalc.Move(charizard, snorlax, 394, "Flare Blitz");
        var burned = DamageCalc.Move(charizard, snorlax, 394, "Flare Blitz", conditions: new BattleConditions(Burned: true));

        Assert.Equal(plain.Rolls, burned.Rolls);
        Assert.Empty(burned.Counted);
        Assert.Equal([DamageCalc.CannotBeBurned], DamageCalc.ConditionNotes(charizard, new BattleConditions(Burned: true)));
        Assert.Empty(DamageCalc.ConditionNotes(snorlax, new BattleConditions(Burned: true)));
        Assert.Equal(["Snorlax's Water Veil stops a burn."], DamageCalc.ConditionNotes(snorlax with { Ability = DamageCalc.WaterVeil }, new BattleConditions(Burned: true)));
    }

    [Fact]
    public void GensOneToThreeIgnoreTheConditions()
    {
        var charizard = DamageCalc.FromSpecies(3, 6, 50)!;
        var blastoise = DamageCalc.FromSpecies(3, 9, 50)!;
        var set = new BattleConditions(BattleWeather.Sun, Burned: true, Reflect: true, LightScreen: true, Stage: 2);

        var plain = DamageCalc.Move(charizard, blastoise, 53, "Flamethrower");
        var conditioned = DamageCalc.Move(charizard, blastoise, 53, "Flamethrower", conditions: set);

        Assert.Equal(plain.Rolls, conditioned.Rolls);
        Assert.Empty(conditioned.Counted);
        Assert.Equal(DamageCalc.Estimate, DamageCalc.EstimateFor(3, conditions: set));
        Assert.Empty(DamageCalc.ConditionNotes(DamageCalc.FromSpecies(3, 6, 50)!, set));
    }

    [Fact]
    public void ClearConditionsChangeNothingAndTheStageIsHeldToSixEitherWay()
    {
        var garchomp = DamageCalc.FromSpecies(6, 445, 50)!;
        var blissey = DamageCalc.FromSpecies(6, 242, 50)!;

        Assert.Equal(DamageCalc.Move(garchomp, blissey, 89, "Earthquake").Rolls, DamageCalc.Move(garchomp, blissey, 89, "Earthquake", conditions: BattleConditions.Clear).Rolls);
        Assert.True(new BattleConditions().IsClear);
        Assert.Equal(6, new BattleConditions(Stage: 9).Stage);
        Assert.Equal(-6, (BattleConditions.Clear with { Stage = -10 }).Stage);
        Assert.Equal(DamageCalc.Move(garchomp, blissey, 89, "Earthquake", conditions: new BattleConditions(Stage: 6)).Rolls,
            DamageCalc.Move(garchomp, blissey, 89, "Earthquake", conditions: new BattleConditions(Stage: 12)).Rolls);
    }

    [Fact]
    public void TheCardNamesTheConditionsAndTheEstimateSaysTheyAreCounted()
    {
        var gyarados = DamageCalc.FromSpecies(5, 130, 50)!;
        var garchomp = DamageCalc.FromSpecies(5, 445, 50)!;
        var set = new BattleConditions(BattleWeather.Rain, Burned: true, LightScreen: true, Stage: 2);

        var waterfall = DamageCalc.Move(gyarados, garchomp, 127, "Waterfall", conditions: set);

        // Light Screen does nothing to a physical move, so it is not named.
        Assert.Equal(["Rain", "Burn", "Attack +2"], waterfall.Counted);
        Assert.Equal("Counted: Rain, Burn, Attack +2.", waterfall.Lines.Last());
        Assert.Equal(DamageCalc.EstimateConditions, DamageCalc.EstimateFor(5, conditions: set));
        Assert.Equal(DamageCalc.EstimateCountedConditions + " " + DamageCalc.Gen7Note, DamageCalc.EstimateFor(7, counting: true, conditions: set));
        Assert.Equal(DamageCalc.Estimate, DamageCalc.EstimateFor(5, conditions: BattleConditions.Clear));
        Assert.DoesNotContain("weather", DamageCalc.EstimateConditions, StringComparison.Ordinal);
        Assert.DoesNotContain("the defender's stat changes are not counted", DamageCalc.EstimateConditions, StringComparison.Ordinal);
    }
}
