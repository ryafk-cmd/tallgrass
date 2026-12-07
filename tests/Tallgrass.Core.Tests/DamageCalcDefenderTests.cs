using System.Text.Json;
using PKHeX.Core;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V169-2: with the defender's stage, its status and the weather abilities set, the Gen 4-7 calculator reproduces every
/// reference roll of plans/V169-1.md (tools/damage-calc/rolls-def-gen4-7.jsonl, 215 rows, all 16 rolls each), and each condition that
/// changes a move's rolls is named on its card.</summary>
public class DamageCalcDefenderTests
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

    private static int Number(JsonElement opts, string key) => opts.TryGetProperty(key, out var v) ? v.GetInt32() : 0;

    private static BattleConditions ConditionsOf(JsonElement opts) => new(
        opts.TryGetProperty("w", out var w) ? w.GetString() switch { "sun" => BattleWeather.Sun, "rain" => BattleWeather.Rain, "sand" => BattleWeather.Sand, _ => BattleWeather.None } : BattleWeather.None,
        Flag(opts, "brn"), Flag(opts, "ref"), Flag(opts, "ls"), Number(opts, "st"), Number(opts, "dst"), opts.TryGetProperty("dstatus", out _));

    [Fact]
    public void TheAbilityIdsAreTheNamedAbilities()
    {
        var abilities = GameInfo.Strings.abilitylist;
        Assert.Equal("Unaware", abilities[DamageCalc.Unaware]);
        Assert.Equal("Simple", abilities[DamageCalc.Simple]);
        Assert.Equal("Solar Power", abilities[DamageCalc.SolarPower]);
        Assert.Equal("Marvel Scale", abilities[DamageCalc.MarvelScale]);
        Assert.Equal("Flower Gift", abilities[DamageCalc.FlowerGift]);
        Assert.Equal("Sand Force", abilities[DamageCalc.SandForce]);
        Assert.Equal("Cloud Nine", abilities[DamageCalc.CloudNine]);
        Assert.Equal("Air Lock", abilities[DamageCalc.AirLock]);
        Assert.Equal("Cherrim", GameInfo.Strings.specieslist[DamageCalc.Cherrim]);
    }

    [Fact]
    public void EveryDefenderReferenceRollOfThePlanIsReproduced()
    {
        var lines = File.ReadAllLines(Path.Combine(RepoRoot(), "tools", "damage-calc", "rolls-def-gen4-7.jsonl")).Where(l => l.StartsWith('{')).ToList();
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

            // plans/V169-1.md left this open: the reference power must be the generation's own move table value.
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
            int[] rolls = [.. crit ? result.CritRolls : result.Rolls];
            if (!rolls.SequenceEqual(expected))
            {
                failures.Add($"{label}: rolls {string.Join(",", rolls)}, expected {string.Join(",", expected)} [{string.Join(", ", result.Counted)}]");
            }

            // Without the "Count abilities and items" box the conditions and the abilities they read still count.
            if (!crit && !opts.TryGetProperty("item", out _) && Id(strings.abilitylist, opts, "dab") != DamageCalc.ThickFat)
            {
                var alone = DamageCalc.Move(attacker, defender, picked.Id, picked.Name, conditions: conditions);
                if (!alone.Rolls.SequenceEqual(expected) || alone.CritRolls.Count != 0)
                {
                    failures.Add($"{label}: box off: rolls {string.Join(",", alone.Rolls)}, expected {string.Join(",", expected)}");
                }
            }

            if (crit)
            {
                continue;
            }

            // A condition that changed the rolls changes what the card names.
            foreach (var (key, cleared) in new (string, BattleConditions)[]
            {
                ("w", conditions with { Weather = BattleWeather.None }),
                ("st", conditions with { Stage = 0 }),
                ("dst", conditions with { DefenderStage = 0 }),
                ("dstatus", conditions with { DefenderStatus = false }),
            })
            {
                if (!opts.TryGetProperty(key, out _))
                {
                    continue;
                }

                var without = DamageCalc.Move(attacker, defender, picked.Id, picked.Name, counting: true, conditions: cleared);
                if (!without.Rolls.SequenceEqual(result.Rolls) && without.Counted.SequenceEqual(result.Counted))
                {
                    failures.Add($"{label}: {key} changed the rolls but not the card [{string.Join(", ", result.Counted)}]");
                }
            }
        }

        Assert.Equal(215, lines.Count);
        Assert.Equal(50, perGeneration[4]);
        for (var g = 5; g <= DamageCalc.MaxGeneration; g++)
        {
            Assert.Equal(55, perGeneration[g]);
        }

        Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures));
    }

    [Fact]
    public void TheDefenderStageIsHeldToSixAndACritIgnoresARise()
    {
        var garchomp = DamageCalc.FromSpecies(6, 445, 50)!;
        var blissey = DamageCalc.FromSpecies(6, 242, 50)!;

        Assert.Equal(6, new BattleConditions(DefenderStage: 9).DefenderStage);
        Assert.Equal(-6, (BattleConditions.Clear with { DefenderStage = -10 }).DefenderStage);
        Assert.Equal(DamageCalc.Move(garchomp, blissey, 89, "Earthquake", conditions: new BattleConditions(DefenderStage: 6)).Rolls,
            DamageCalc.Move(garchomp, blissey, 89, "Earthquake", conditions: new BattleConditions(DefenderStage: 12)).Rolls);

        var plain = DamageCalc.Move(garchomp, blissey, 89, "Earthquake", counting: true);
        var raised = DamageCalc.Move(garchomp, blissey, 89, "Earthquake", counting: true, conditions: new BattleConditions(DefenderStage: 2));
        var dropped = DamageCalc.Move(garchomp, blissey, 89, "Earthquake", counting: true, conditions: new BattleConditions(DefenderStage: -2));
        Assert.True(raised.Max < plain.Max);
        Assert.Equal(plain.CritRolls, raised.CritRolls);
        Assert.True(dropped.CritRolls[^1] > plain.CritRolls[^1]);
        Assert.Equal(["Foe Defence +2"], raised.Counted);
        Assert.Equal("Counted: Foe Defence +2.", raised.Lines.Last());
    }

    [Fact]
    public void SandForceIsIgnoredInGen4AndSimpleIsANoOpFromGen5()
    {
        var garchomp4 = DamageCalc.FromSpecies(4, 445, 50)! with { Ability = DamageCalc.SandForce };
        var blissey4 = DamageCalc.FromSpecies(4, 242, 50)!;
        var sand = new BattleConditions(BattleWeather.Sand);
        Assert.Equal(DamageCalc.Move(garchomp4, blissey4, 89, "Earthquake").Rolls, DamageCalc.Move(garchomp4, blissey4, 89, "Earthquake", conditions: sand).Rolls);
        Assert.Empty(DamageCalc.Move(garchomp4, blissey4, 89, "Earthquake", conditions: sand).Counted);

        var garchomp5 = DamageCalc.FromSpecies(5, 445, 50)!;
        var blissey5 = DamageCalc.FromSpecies(5, 242, 50)!;
        var stages = new BattleConditions(Stage: 2, DefenderStage: 1);
        var simple = DamageCalc.Move(garchomp5 with { Ability = DamageCalc.Simple }, blissey5 with { Ability = DamageCalc.Simple }, 89, "Earthquake", conditions: stages);
        Assert.Equal(DamageCalc.Move(garchomp5, blissey5, 89, "Earthquake", conditions: stages).Rolls, simple.Rolls);
        Assert.DoesNotContain("Simple", simple.Counted);
        Assert.Contains("Sand Force", DamageCalc.Move(garchomp5 with { Ability = DamageCalc.SandForce }, blissey5, 89, "Earthquake", conditions: sand).Counted);
    }

    [Fact]
    public void FlowerGiftIsIgnoredForAnyoneButCherrimAndCloudNineCancelsTheWeather()
    {
        var charizard = DamageCalc.FromSpecies(5, 6, 50)!;
        var blastoise = DamageCalc.FromSpecies(5, 9, 50)!;
        var sun = new BattleConditions(BattleWeather.Sun);

        // Flamethrower is special: a non-Cherrim defender with Flower Gift changes nothing; sun still boosts Fire.
        var gift = DamageCalc.Move(charizard, blastoise with { Ability = DamageCalc.FlowerGift }, 53, "Flamethrower", conditions: sun);
        Assert.Equal(DamageCalc.Move(charizard, blastoise, 53, "Flamethrower", conditions: sun).Rolls, gift.Rolls);
        Assert.Equal(["Sun"], gift.Counted);

        var nine = DamageCalc.Move(charizard, blastoise with { Ability = DamageCalc.CloudNine }, 53, "Flamethrower", conditions: sun);
        Assert.Equal(DamageCalc.Move(charizard, blastoise, 53, "Flamethrower").Rolls, nine.Rolls);
        Assert.Equal(["Cloud Nine: no weather"], nine.Counted);
    }

    [Fact]
    public void UnawareIsNamedInsteadOfTheStageItIgnores()
    {
        var garchomp = DamageCalc.FromSpecies(7, 445, 50)!;
        var clefable = DamageCalc.FromSpecies(7, 36, 50)!;
        var stages = new BattleConditions(Stage: 2, DefenderStage: 2);

        var both = DamageCalc.Move(garchomp with { Ability = DamageCalc.Unaware }, clefable with { Ability = DamageCalc.Unaware }, 89, "Earthquake", conditions: stages);
        Assert.Equal(DamageCalc.Move(garchomp, clefable, 89, "Earthquake").Rolls, both.Rolls);
        Assert.Equal(["Clefable's Unaware", "Unaware"], both.Counted);

        // Clefable picked by name may have Unaware (Gen 7: Cute Charm, Magic Guard, Unaware), so its card says it is not counted.
        Assert.Contains(DamageCalc.Unaware, clefable.AbilitySlots);
        Assert.Equal(["Clefable may have Unaware (ignores the other side's stat changes); not counted."], DamageCalc.ConditionNotes(garchomp, stages, clefable));
        Assert.Empty(DamageCalc.ConditionNotes(garchomp, BattleConditions.Clear, clefable));
    }

    [Fact]
    public void AMarvelScaleDefenderPickedByNameWithAStatusSetIsNamedAsNotCounted()
    {
        var garchomp = DamageCalc.FromSpecies(7, 445, 50)!;
        var milotic = DamageCalc.FromSpecies(7, 350, 50)!;
        var status = new BattleConditions(DefenderStatus: true);

        Assert.Contains(DamageCalc.MarvelScale, milotic.AbilitySlots);
        Assert.Equal(["Milotic may have Marvel Scale (raises Defence with a status problem); not counted."], DamageCalc.ConditionNotes(garchomp, status, milotic));
        Assert.Empty(DamageCalc.ConditionNotes(garchomp, status, milotic with { Ability = DamageCalc.MarvelScale }));
        Assert.Empty(DamageCalc.ConditionNotes(garchomp, BattleConditions.Clear, milotic));
    }

    [Fact]
    public void TheEstimateNoLongerSaysTheDefendersStagesAreNotCounted()
    {
        var set = new BattleConditions(DefenderStage: 1);
        Assert.Equal(DamageCalc.EstimateConditions, DamageCalc.EstimateFor(5, conditions: set));
        Assert.DoesNotContain("stat changes are not counted", DamageCalc.EstimateConditions, StringComparison.Ordinal);
        Assert.DoesNotContain("stat changes are not counted", DamageCalc.EstimateCountedConditions, StringComparison.Ordinal);
        Assert.Equal(DamageCalc.Estimate, DamageCalc.EstimateFor(3, conditions: set));
    }
}
