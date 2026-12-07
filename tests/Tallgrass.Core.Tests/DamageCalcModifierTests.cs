using System.Text.Json;
using PKHeX.Core;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V167-2: with abilities and items counted, the Gen 4-7 calculator reproduces every reference roll of plans/V167-1.md
/// (tools/damage-calc/rolls-mods-gen4-7.jsonl, 88 rows, all 16 rolls each). The Gen 4 Expert Belt row is NO-GO: it must stay the plain rolls.</summary>
public class DamageCalcModifierTests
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

    [Fact]
    public void EveryModifierReferenceRollOfThePlanIsReproduced()
    {
        var lines = File.ReadAllLines(Path.Combine(RepoRoot(), "tools", "damage-calc", "rolls-mods-gen4-7.jsonl")).Where(l => l.StartsWith('{')).ToList();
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

            int[] expected = [.. row.GetProperty("calc").EnumerateArray().Select(r => r.GetInt32())];
            var result = DamageCalc.Move(attacker, defender, picked.Id, picked.Name, counting: true);
            var crit = opts.TryGetProperty("crit", out var c) && c.GetBoolean();
            perGeneration[generation]++;
            if (generation == 4 && attacker.Item == DamageCalc.ExpertBelt)
            {
                // NO-GO: not counted, so the plain rolls, and the card says so.
                var plain = DamageCalc.Move(attacker, defender, picked.Id, picked.Name);
                if (!result.Rolls.SequenceEqual(plain.Rolls) || result.Counted.Count != 0 || !DamageCalc.Notes(attacker, defender).Contains(DamageCalc.Gen4ExpertBelt))
                {
                    failures.Add($"{label}: Gen 4 Expert Belt was counted: {string.Join(",", result.Rolls)} [{string.Join(", ", result.Counted)}]");
                }

                continue;
            }

            int[] rolls = expected is [0] ? [0] : [.. crit ? result.CritRolls : result.Rolls];
            if (expected is [0] && result.Damages)
            {
                failures.Add($"{label}: expected no effect, got {result.Text}");
            }
            else if (!rolls.SequenceEqual(expected))
            {
                failures.Add($"{label}: rolls {string.Join(",", rolls)}, expected {string.Join(",", expected)}");
            }

            // Every counted modifier changed this card, so each row names at least one (a crit-only row names none).
            var named = opts.EnumerateObject().Count(p => p.Name is "ab" or "item" or "dab");
            if (result.Counted.Count != named)
            {
                failures.Add($"{label}: counted [{string.Join(", ", result.Counted)}], expected {named}");
            }
        }

        Assert.Equal(88, lines.Count);
        for (var g = 4; g <= DamageCalc.MaxGeneration; g++)
        {
            Assert.Equal(22, perGeneration[g]);
        }

        Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures));
    }

    [Fact]
    public void WithoutTheBoxTheRollsAreThePlainOnesAndThereIsNoCritLine()
    {
        var garchomp = DamageCalc.FromSpecies(6, 445, 50)! with { Item = DamageCalc.LifeOrb };
        var blissey = DamageCalc.FromSpecies(6, 242, 50)!;

        var plain = DamageCalc.Move(garchomp, blissey, 89, "Earthquake");
        var counted = DamageCalc.Move(garchomp, blissey, 89, "Earthquake", counting: true);

        Assert.Empty(plain.CritRolls);
        Assert.Equal("", plain.CritText);
        Assert.Empty(plain.Counted);
        Assert.Single(plain.Lines);
        Assert.True(counted.Max > plain.Max);
        Assert.Equal(["Life Orb"], counted.Counted);
        Assert.StartsWith("Critical hit: ", counted.CritText, StringComparison.Ordinal);
        Assert.Equal(3, counted.Lines.Count());
    }

    [Fact]
    public void GensOneToThreeIgnoreTheBox()
    {
        var a = DamageCalc.FromSpecies(3, 6, 50)!;
        var b = DamageCalc.FromSpecies(3, 9, 50)!;

        var plain = DamageCalc.Move(a, b, 53, "Flamethrower");
        var counted = DamageCalc.Move(a, b, 53, "Flamethrower", counting: true);

        Assert.Equal(plain.Rolls, counted.Rolls);
        Assert.Empty(counted.CritRolls);
        Assert.Equal(DamageCalc.Estimate, DamageCalc.EstimateFor(3, counting: true));
        Assert.Equal(DamageCalc.EstimateCounted + " " + DamageCalc.Gen7Note, DamageCalc.EstimateFor(7, counting: true));
    }

    [Fact]
    public void ASpeciesHasLevitateForSureOnlyWhenEverySlotHoldsIt()
    {
        // Gengar: Levitate only in Gens 4-6, Cursed Body in Gen 7; Bronzong: Levitate, Heatproof or Heavy Metal.
        Assert.Equal(DamageCalc.Levitate, DamageCalc.FromSpecies(6, 94, 50)!.Ability);
        Assert.NotEqual(DamageCalc.Levitate, DamageCalc.FromSpecies(7, 94, 50)!.Ability);
        var bronzong = DamageCalc.FromSpecies(5, 437, 50)!;
        Assert.Equal(0, bronzong.Ability);

        var garchomp = DamageCalc.FromSpecies(5, 445, 50)!;
        var notes = DamageCalc.Notes(garchomp, bronzong);
        Assert.Equal(["Bronzong may have Levitate (Ground moves do nothing); not counted."], notes);
        Assert.Equal(["Snorlax may have Thick Fat (halves Fire and Ice damage); not counted."], DamageCalc.Notes(garchomp, DamageCalc.FromSpecies(5, 143, 50)!));

        // A sure Levitate is counted: Earthquake does nothing to Gen 6 Gengar.
        var gengar = DamageCalc.FromSpecies(6, 94, 50)!;
        var quake = DamageCalc.Move(DamageCalc.FromSpecies(6, 445, 50)!, gengar, 89, "Earthquake", counting: true);
        Assert.False(quake.Damages);
        Assert.Equal(["Gengar's Levitate"], quake.Counted);
        Assert.True(DamageCalc.Move(DamageCalc.FromSpecies(6, 445, 50)!, gengar, 89, "Earthquake").Damages);
    }

    [Fact]
    public void ThousandArrowsHitsALevitateHolderAndTheEstimateNamesWhatIsNotCounted()
    {
        Assert.Equal("Thousand Arrows", GameInfo.Strings.movelist[DamageCalc.ThousandArrows]);
        var attacker = DamageCalc.FromSpecies(7, 445, 50)!;
        var levitator = DamageCalc.FromSpecies(7, 94, 50)! with { Ability = DamageCalc.Levitate };

        var quake = DamageCalc.Move(attacker, levitator, 89, "Earthquake", counting: true);
        var arrows = DamageCalc.Move(attacker, levitator, DamageCalc.ThousandArrows, "Thousand Arrows", counting: true);

        Assert.False(quake.Damages);
        Assert.True(arrows.Damages);
        Assert.DoesNotContain("Gengar's Levitate", arrows.Counted);
        Assert.Contains("Mold Breaker", DamageCalc.EstimateCounted);
        Assert.Contains("Gravity", DamageCalc.EstimateCounted);
    }

    [Fact]
    public void TechnicianIsCountedAtPowerSixtyOrLessAndNotAbove()
    {
        var attacker = DamageCalc.FromSpecies(6, 212, 50)! with { Ability = DamageCalc.Technician };
        var defender = DamageCalc.FromSpecies(6, 143, 50)!;

        var weak = DamageCalc.Move(attacker, defender, 98, "Quick Attack", power: 60, counting: true);
        var strong = DamageCalc.Move(attacker, defender, 98, "Quick Attack", power: 61, counting: true);

        Assert.Contains("Technician", weak.Counted);
        Assert.DoesNotContain("Technician", strong.Counted);
    }

    [Fact]
    public void ADefenderLineNamesTheAbilityButNotTheItem()
    {
        var defender = DamageCalc.FromSpecies(6, 94, 50)! with { Item = DamageCalc.LifeOrb };

        Assert.Equal("Ability Levitate.", defender.AbilityText);
        Assert.Equal("Ability Levitate, holds Life Orb.", defender.AbilityItemText);
    }

    [Fact]
    public void APoolPokemonBringsItsOwnAbilityAndItemFromGenFour()
    {
        var pk = new PK7 { Species = 445, CurrentLevel = 50, Ability = DamageCalc.HugePower, HeldItem = DamageCalc.ChoiceBand, Move1 = 89 };
        var side = DamageCalc.FromPokemon(pk)!;

        Assert.Equal(DamageCalc.HugePower, side.Ability);
        Assert.Equal(DamageCalc.ChoiceBand, side.Item);
        Assert.Equal("Ability Huge Power, holds Choice Band.", side.AbilityItemText);
        var gen3 = DamageCalc.FromPokemon(new PK3 { Species = 6, CurrentLevel = 50, HeldItem = 1, Move1 = 53 })!;
        Assert.Equal(0, gen3.Item);
        Assert.Equal("", gen3.AbilityItemText);
    }
}
