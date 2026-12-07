using System.Text.Json;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V166-2: the Gen 4-7 calculator reproduces every reference roll of plans/V166-1.md (tools/damage-calc/rolls-gen4-7.jsonl, agreed by
/// @smogon/calc and the Showdown simulator). A row whose options name only the move also pins the estimated stats (IV 15, no EVs, neutral nature).</summary>
public class DamageCalcGen4To7Tests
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

    [Fact]
    public void EveryReferenceRollOfThePlanIsReproduced()
    {
        var lines = File.ReadAllLines(Path.Combine(RepoRoot(), "tools", "damage-calc", "rolls-gen4-7.jsonl")).Where(l => l.Length > 0).ToList();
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
            var label = $"Gen {generation} {row.GetProperty("atk").GetString()} {opts.GetProperty("move").GetString()} vs {row.GetProperty("def").GetString()}";
            var attacker = Side(generation, row.GetProperty("atk").GetString()!);
            var defender = Side(generation, row.GetProperty("def").GetString()!);
            (int Atk, int SpA, int Hp, int Def, int SpD) want = (a.GetProperty("atk").GetInt32(), a.GetProperty("spa").GetInt32(),
                d.GetProperty("hp").GetInt32(), d.GetProperty("def").GetInt32(), d.GetProperty("spd").GetInt32());
            if (opts.EnumerateObject().Count() == 1)
            {
                var got = (attacker.Stats.Atk, attacker.Stats.SpA, defender.Stats.HpMax, defender.Stats.Def, defender.Stats.SpD);
                if (got != want)
                {
                    failures.Add($"{label}: estimated stats {got}, expected {want}");
                }
            }
            else
            {
                attacker = attacker with { Stats = attacker.Stats with { Atk = want.Atk, SpA = want.SpA } };
                defender = defender with { Stats = new BattleStats(want.Hp, want.Hp, defender.Stats.Atk, want.Def, defender.Stats.SpA, want.SpD, defender.Stats.Spe) };
            }

            var picked = DamageCalc.PickMove(generation, opts.GetProperty("move").GetString());
            if (picked is null || picked.Power != row.GetProperty("bp").GetInt32())
            {
                failures.Add($"{label}: picked {picked?.Name ?? "nothing"} power {picked?.Power}, expected {row.GetProperty("bp").GetInt32()}");
                continue;
            }

            int[] expected = [.. row.GetProperty("calc").EnumerateArray().Select(r => r.GetInt32())];
            var result = DamageCalc.Move(attacker, defender, picked.Id, picked.Name);
            int[] rolls = expected is [0] ? [0] : [.. result.Rolls];
            if (expected is [0] && result.Damages)
            {
                failures.Add($"{label}: expected no effect, got {result.Text}");
            }
            else if (!rolls.SequenceEqual(expected))
            {
                failures.Add($"{label}: rolls {string.Join(",", result.Rolls)}, expected {string.Join(",", expected)}");
            }

            perGeneration[generation]++;
        }

        Assert.Equal(70, lines.Count);
        for (var g = 4; g <= DamageCalc.MaxGeneration; g++)
        {
            Assert.True(perGeneration[g] >= 10, $"Gen {g}: {perGeneration[g]} rows");
        }

        Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures));
    }
}
