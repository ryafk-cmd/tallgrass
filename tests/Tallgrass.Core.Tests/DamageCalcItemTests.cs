using System.Text.Json;
using PKHeX.Core;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V170-2: with the attacker's type item, Muscle Band or Wise Glasses, Sniper and Tinted Lens, the foe's picked Eviolite or
/// Assault Vest and its Filter, Solid Rock or Multiscale, the Gen 4-7 calculator reproduces every counted reference roll of plans/V170-1.md
/// (tools/damage-calc/rolls-item-gen4-7.jsonl, 244 counted rows, all 16 rolls each), and what it leaves out is named on the card.</summary>
public class DamageCalcItemTests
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
        Flag(opts, "brn"), Flag(opts, "ref"), Flag(opts, "ls"), Number(opts, "st"), Number(opts, "dst"), opts.TryGetProperty("dstatus", out _),
        Id(GameInfo.Strings.itemlist, opts, "ditem"), !Flag(opts, "hurt"));

    private static DamageResult Hit(int generation, int attacker, int defender, string move, int ability = 0, int item = 0, int defenderAbility = 0,
        BattleConditions? conditions = null, bool counting = true)
    {
        var picked = DamageCalc.PickMove(generation, move);
        Assert.NotNull(picked);
        return DamageCalc.Move(DamageCalc.FromSpecies(generation, attacker, 50)! with { Ability = ability, Item = item },
            DamageCalc.FromSpecies(generation, defender, 50)! with { Ability = defenderAbility }, picked.Id, picked.Name, counting: counting, conditions: conditions);
    }

    private static int Item(string name) => Array.IndexOf(GameInfo.Strings.itemlist, name);

    [Fact]
    public void TheAbilityAndItemIdsAreTheNamedOnes()
    {
        var abilities = GameInfo.Strings.abilitylist;
        var items = GameInfo.Strings.itemlist;
        Assert.Equal("Sniper", abilities[DamageCalc.Sniper]);
        Assert.Equal("Tinted Lens", abilities[DamageCalc.TintedLens]);
        Assert.Equal("Filter", abilities[DamageCalc.Filter]);
        Assert.Equal("Solid Rock", abilities[DamageCalc.SolidRock]);
        Assert.Equal("Multiscale", abilities[DamageCalc.Multiscale]);
        Assert.Equal("Muscle Band", items[DamageCalc.MuscleBand]);
        Assert.Equal("Wise Glasses", items[DamageCalc.WiseGlasses]);
        Assert.Equal("Eviolite", items[DamageCalc.Eviolite]);
        Assert.Equal("Assault Vest", items[DamageCalc.AssaultVest]);
        Assert.Equal(39, DamageCalc.TypeItems.Count);
        Assert.Equal(DamageCalc.TypeItems[Item("Charcoal")], DamageCalc.TypeItems[Item("Flame Plate")]);
        Assert.Equal(DamageCalc.TypeItems[Item("Mystic Water")], DamageCalc.TypeItems[Item("Wave Incense")]);
    }

    [Fact]
    public void EveryCountedItemReferenceRollOfThePlanIsReproduced()
    {
        var lines = File.ReadAllLines(Path.Combine(RepoRoot(), "tools", "damage-calc", "rolls-item-gen4-7.jsonl")).Where(l => l.StartsWith('{')).ToList();
        var strings = GameInfo.Strings;
        var failures = new List<string>();
        var perGeneration = new int[8];
        var nogo = 0;
        foreach (var line in lines)
        {
            using var document = JsonDocument.Parse(line);
            var row = document.RootElement;
            var generation = row.GetProperty("gen").GetInt32();
            var opts = row.GetProperty("opts");
            if (opts.TryGetProperty("nogo", out _))
            {
                nogo++;
                continue;
            }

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

            // The reference's own "not fully evolved" flag is the species' evolution data.
            if (row.GetProperty("simCheck").GetProperty("nfe").GetBoolean() != DamageCalc.CanEvolve(generation, defender.Species))
            {
                failures.Add($"{label}: CanEvolve differs from the reference's nfe");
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

            if (result.NotCounted.Length > 0)
            {
                failures.Add($"{label}: counted row names '{result.NotCounted}'");
            }

            // The defender's item is under the abilities box: an item that changed the rolls is named, and with the box off nothing new counts.
            if (!crit && opts.TryGetProperty("ditem", out _))
            {
                var without = DamageCalc.Move(attacker, defender, picked.Id, picked.Name, counting: true, conditions: conditions with { DefenderItem = 0 });
                if (!without.Rolls.SequenceEqual(result.Rolls) && without.Counted.SequenceEqual(result.Counted))
                {
                    failures.Add($"{label}: ditem changed the rolls but not the card [{string.Join(", ", result.Counted)}]");
                }

                var off = DamageCalc.Move(attacker, defender, picked.Id, picked.Name, conditions: conditions);
                var offClear = DamageCalc.Move(attacker, defender, picked.Id, picked.Name, conditions: conditions with { DefenderItem = 0 });
                if (!off.Rolls.SequenceEqual(offClear.Rolls))
                {
                    failures.Add($"{label}: box off: the foe's item still changed the rolls");
                }
            }
        }

        Assert.Equal(248, lines.Count);
        Assert.Equal(4, nogo);
        Assert.Equal(40, perGeneration[4]);
        Assert.Equal(64, perGeneration[5]);
        Assert.Equal(70, perGeneration[6]);
        Assert.Equal(70, perGeneration[7]);
        Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures));
    }

    [Fact]
    public void Gen4SniperIsNotCountedAndIsNamed()
    {
        var kingdra = DamageCalc.FromSpecies(4, 230, 50)!;
        var snorlax = DamageCalc.FromSpecies(4, 143, 50)!;
        var sniper = Hit(4, 230, 143, "Surf", ability: DamageCalc.Sniper);
        Assert.Equal(Hit(4, 230, 143, "Surf").CritRolls, sniper.CritRolls);
        Assert.DoesNotContain("Sniper", sniper.Counted);
        Assert.Contains(DamageCalc.Gen4Sniper, DamageCalc.Notes(kingdra with { Ability = DamageCalc.Sniper }, snorlax));
        Assert.DoesNotContain(DamageCalc.Gen4Sniper, DamageCalc.Notes(kingdra, snorlax));

        var sniper5 = Hit(5, 230, 143, "Surf", ability: DamageCalc.Sniper);
        Assert.True(sniper5.CritRolls[^1] > Hit(5, 230, 143, "Surf").CritRolls[^1]);
        Assert.Equal(Hit(5, 230, 143, "Surf").Rolls, sniper5.Rolls);
        Assert.Contains("Sniper", sniper5.Counted);
    }

    [Fact]
    public void Gen4TechnicianWithAnItemCountsTheItemOnlyWhereBothOrdersAgree()
    {
        // Peck (35): 35 x 1.5 x 1.2 = 62, 35 x 1.2 x 1.5 = 63, so Sharp Beak is left out and named.
        var peck = Hit(4, 424, 143, "Peck", ability: DamageCalc.Technician, item: Item("Sharp Beak"));
        Assert.Equal(Hit(4, 424, 143, "Peck", ability: DamageCalc.Technician).Rolls, peck.Rolls);
        Assert.DoesNotContain("Sharp Beak", peck.Counted);
        Assert.Equal("Sharp Beak is not counted with Technician in Gen 4 at power 35.", peck.NotCounted);
        Assert.Equal(peck.NotCounted, peck.Lines.Last());

        // Bullet Punch (40): 72 either way, so Metal Coat counts with Technician.
        var punch = Hit(4, 212, 143, "Bullet Punch", ability: DamageCalc.Technician, item: Item("Metal Coat"));
        Assert.Equal(["Technician", "Metal Coat"], punch.Counted);
        Assert.Equal("", punch.NotCounted);
        Assert.True(punch.Max > Hit(4, 212, 143, "Bullet Punch", ability: DamageCalc.Technician).Max);

        // From Gen 5 the item always counts with Technician.
        Assert.Contains("Sharp Beak", Hit(5, 424, 143, "Peck", ability: DamageCalc.Technician, item: Item("Sharp Beak")).Counted);
    }

    [Fact]
    public void EvioliteOnASpeciesThatCannotEvolveDoesNothingAndIsNamed()
    {
        var eviolite = new BattleConditions(DefenderItem: DamageCalc.Eviolite);
        Assert.True(DamageCalc.CanEvolve(5, 113));
        Assert.False(DamageCalc.CanEvolve(5, 143));
        Assert.False(DamageCalc.CanEvolve(4, 113));

        var chansey = Hit(5, 445, 113, "Earthquake", conditions: eviolite);
        Assert.True(chansey.Max < Hit(5, 445, 113, "Earthquake").Max);
        Assert.Contains("Foe Eviolite", chansey.Counted);

        var snorlax = Hit(5, 445, 143, "Earthquake", conditions: eviolite);
        Assert.Equal(Hit(5, 445, 143, "Earthquake").Rolls, snorlax.Rolls);
        Assert.DoesNotContain("Foe Eviolite", snorlax.Counted);
        Assert.Equal(["Eviolite does nothing: Snorlax cannot evolve."],
            DamageCalc.Notes(DamageCalc.FromSpecies(5, 445, 50)!, DamageCalc.FromSpecies(5, 143, 50)!, eviolite).Where(n => n.StartsWith("Eviolite", StringComparison.Ordinal)));
        Assert.DoesNotContain(DamageCalc.Notes(DamageCalc.FromSpecies(5, 445, 50)!, DamageCalc.FromSpecies(5, 113, 50)!, eviolite), n => n.StartsWith("Eviolite", StringComparison.Ordinal));

        // Gen 4 has no Eviolite.
        Assert.Equal(Hit(4, 445, 113, "Earthquake").Rolls, Hit(4, 445, 113, "Earthquake", conditions: eviolite).Rolls);
    }

    [Fact]
    public void AssaultVestCountsOnlyOnSpecialMovesFromGen6()
    {
        var vest = new BattleConditions(DefenderItem: DamageCalc.AssaultVest);
        Assert.Equal(Hit(5, 6, 143, "Flamethrower").Rolls, Hit(5, 6, 143, "Flamethrower", conditions: vest).Rolls);
        Assert.Empty(Hit(5, 6, 143, "Flamethrower", conditions: vest).Counted);

        var special = Hit(6, 6, 143, "Flamethrower", conditions: vest);
        Assert.True(special.Max < Hit(6, 6, 143, "Flamethrower").Max);
        Assert.Equal(["Foe Assault Vest"], special.Counted);

        var physical = Hit(6, 445, 143, "Earthquake", conditions: vest);
        Assert.Equal(Hit(6, 445, 143, "Earthquake").Rolls, physical.Rolls);
        Assert.Empty(physical.Counted);

        // The foe's item alone does not mark the conditions row as set.
        Assert.True(vest.IsClear);
        Assert.Equal(DamageCalc.Estimate, DamageCalc.EstimateFor(6, conditions: vest));
    }

    [Fact]
    public void MultiscaleCountsAtFullHpWithTheBoxOnOnly()
    {
        var full = Hit(5, 6, 149, "Flamethrower", defenderAbility: DamageCalc.Multiscale);
        var plain = Hit(5, 6, 149, "Flamethrower");
        Assert.True(full.Max < plain.Max);
        Assert.Equal(["Dragonite's Multiscale"], full.Counted);

        var hurt = Hit(5, 6, 149, "Flamethrower", defenderAbility: DamageCalc.Multiscale, conditions: new BattleConditions(DefenderFullHp: false));
        Assert.Equal(plain.Rolls, hurt.Rolls);
        Assert.Empty(hurt.Counted);

        var off = Hit(5, 6, 149, "Flamethrower", defenderAbility: DamageCalc.Multiscale, counting: false);
        Assert.Equal(Hit(5, 6, 149, "Flamethrower", counting: false).Rolls, off.Rolls);
        Assert.Empty(off.Counted);

        // Gen 4 has no Multiscale.
        Assert.Equal(Hit(4, 6, 149, "Flamethrower").Rolls, Hit(4, 6, 149, "Flamethrower", defenderAbility: DamageCalc.Multiscale).Rolls);
    }

    [Fact]
    public void TintedLensAndFilterReadTheTypeMatchup()
    {
        // Flamethrower into Blastoise is not very effective: Tinted Lens doubles it; into Scizor it is super effective: Filter softens it.
        var lens = Hit(6, 6, 9, "Flamethrower", ability: DamageCalc.TintedLens);
        Assert.Equal(["Tinted Lens"], lens.Counted);
        Assert.True(lens.Max > Hit(6, 6, 9, "Flamethrower").Max);
        Assert.Empty(Hit(6, 6, 212, "Flamethrower", ability: DamageCalc.TintedLens).Counted);

        // V170-RL: a move that does nothing (Tackle into Gengar, a Ghost) is multiplier 0, not "not very effective": Tinted Lens is not named.
        var immune = Hit(6, 6, 94, "Tackle", ability: DamageCalc.TintedLens);
        Assert.Equal(0, immune.Max);
        Assert.DoesNotContain("Tinted Lens", immune.Counted);

        var filter = Hit(6, 6, 212, "Flamethrower", defenderAbility: DamageCalc.SolidRock);
        Assert.Equal(["Scizor's Solid Rock"], filter.Counted);
        Assert.True(filter.Max < Hit(6, 6, 212, "Flamethrower").Max);
        Assert.Empty(Hit(6, 6, 9, "Flamethrower", defenderAbility: DamageCalc.Filter).Counted);
    }

    [Fact]
    public void PixiePlateCountsFromGen6()
    {
        var plate = Item("Pixie Plate");
        Assert.Contains("Pixie Plate", Hit(6, 36, 143, "Moonblast", item: plate).Counted);
        Assert.Equal(17, DamageCalc.TypeItems[plate]);
    }
}
