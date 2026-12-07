using System.Text.Json;
using PKHeX.Core;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V172-2 part 2a: with Mold Breaker, Teravolt and Turboblaze on the attacker, Prism Armor and Shadow Shield on the defender, and
/// Gen 4 Thick Fat on the power, the Gen 4-7 calculator reproduces every counted ability row of plans/V172-1.md
/// (tools/damage-calc/rolls-last-gen4-7.jsonl). Part 2b pins the attacker item rows, part 2c the foe's item rows.</summary>
public class DamageCalcLastTests
{
    private static readonly string[] Breakers = ["Mold Breaker", "Teravolt", "Turboblaze"];

    private static readonly string[] Shields = ["Prism Armor", "Shadow Shield"];

    /// <summary>Attacker items the ability rows may carry (the five Weavile Crunch rows vs Prism Armor / Shadow Shield); earlier phases pin them on their own.</summary>
    private static readonly string[] AbilityRowItems = ["Life Orb", "Expert Belt", "Black Glasses"];

    private static bool IsAbilityRow(JsonElement row)
    {
        var opts = row.GetProperty("opts");
        var generation = row.GetProperty("gen").GetInt32();
        var ab = Text(opts, "ab");
        var dab = Text(opts, "dab");
        var item = Text(opts, "item");
        var abilityRow = Breakers.Contains(ab) || Shields.Contains(dab);
        var thickFatFix = generation == 4 && ab.Length == 0 && dab == "Thick Fat" && row.GetProperty("atk").GetString() == "Pinsir L50" && opts.GetProperty("move").GetString() == "Fire Punch";
        return !opts.TryGetProperty("nogo", out _) && !opts.TryGetProperty("ditem", out _) && (item.Length == 0 || AbilityRowItems.Contains(item)) && (abilityRow || thickFatFix);
    }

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

    private static BattleConditions ConditionsOf(JsonElement opts) => new(
        Text(opts, "w") switch { "sun" => BattleWeather.Sun, "rain" => BattleWeather.Rain, "sand" => BattleWeather.Sand, _ => BattleWeather.None },
        Flag(opts, "brn"), Flag(opts, "ref"), Flag(opts, "ls"), Number(opts, "st"), Number(opts, "dst"), opts.TryGetProperty("dstatus", out _),
        0, !Flag(opts, "hurt"));

    [Fact]
    public void TheAbilityIdsAreTheNamedOnes()
    {
        var abilities = GameInfo.Strings.abilitylist;
        Assert.Equal("Mold Breaker", abilities[DamageCalc.MoldBreaker]);
        Assert.Equal("Teravolt", abilities[DamageCalc.Teravolt]);
        Assert.Equal("Turboblaze", abilities[DamageCalc.Turboblaze]);
        Assert.Equal("Shadow Shield", abilities[DamageCalc.ShadowShield]);
        Assert.Equal("Prism Armor", abilities[DamageCalc.PrismArmor]);
    }

    [Fact]
    public void EveryCountedAbilityReferenceRollOfThePlanIsReproduced()
    {
        var lines = File.ReadAllLines(Path.Combine(RepoRoot(), "tools", "damage-calc", "rolls-last-gen4-7.jsonl")).Where(l => l.StartsWith('{')).ToList();
        var strings = GameInfo.Strings;
        var failures = new List<string>();
        var perGeneration = new int[8];
        foreach (var line in lines)
        {
            using var document = JsonDocument.Parse(line);
            var row = document.RootElement;
            var generation = row.GetProperty("gen").GetInt32();
            var opts = row.GetProperty("opts");
            var ab = Text(opts, "ab");
            var dab = Text(opts, "dab");
            var move = opts.GetProperty("move").GetString()!;
            var atkName = row.GetProperty("atk").GetString()!;
            var defName = row.GetProperty("def").GetString()!;

            // Part 2a: the ability rows with no item or a non-orb attacker item (the orbs and foe items are 2b and 2c), and the Gen 4 Thick Fat fix row.
            if (!IsAbilityRow(row))
            {
                continue;
            }

            var a = row.GetProperty("aStats");
            var d = row.GetProperty("dStats");
            var label = $"Gen {generation} {atkName} {move} vs {defName} {opts}";
            var attacker = Side(generation, atkName);
            var defender = Side(generation, defName);
            var hp = d.GetProperty("hp").GetInt32();
            attacker = attacker with
            {
                Stats = attacker.Stats with { Atk = a.GetProperty("atk").GetInt32(), SpA = a.GetProperty("spa").GetInt32() },
                Ability = Id(strings.abilitylist, ab),
                Item = Id(strings.itemlist, Text(opts, "item")),
                StatsEstimated = false,
            };
            defender = defender with
            {
                Stats = new BattleStats(hp, hp, d.GetProperty("atk").GetInt32(), d.GetProperty("def").GetInt32(), defender.Stats.SpA, d.GetProperty("spd").GetInt32(), defender.Stats.Spe),
                Ability = Id(strings.abilitylist, dab),
            };

            var picked = DamageCalc.PickMove(generation, move);
            if (picked is null || picked.Power != row.GetProperty("bp").GetInt32())
            {
                failures.Add($"{label}: picked {picked?.Name ?? "nothing"} power {picked?.Power}, expected {row.GetProperty("bp").GetInt32()}");
                continue;
            }

            perGeneration[generation]++;
            int[] expected = [.. row.GetProperty("calc").EnumerateArray().Select(r => r.GetInt32())];
            var crit = Flag(opts, "crit");
            var result = DamageCalc.Move(attacker, defender, picked.Id, picked.Name, counting: true, conditions: ConditionsOf(opts));
            int[] rolls = [.. crit ? result.CritRolls : result.Rolls];
            if (expected is [0] ? rolls.Length > 0 || result.Multiplier != 0 : !rolls.SequenceEqual(expected))
            {
                failures.Add($"{label}: rolls {string.Join(",", rolls)}, expected {string.Join(",", expected)} [{string.Join(", ", result.Counted)}]");
            }

            // The card names what changed: "Mold Breaker ignores Snorlax's Thick Fat", or the foe's Prism Armor / Shadow Shield when it applies.
            var applies = dab == "Prism Armor" ? result.Multiplier > 1 : !Flag(opts, "hurt");
            var shown = Shields.Contains(dab) ? (applies ? $"{defender.Name}'s {dab}" : null)
                : Breakers.Contains(ab) ? $"{ab} ignores {defender.Name}'s {dab}" : $"{defender.Name}'s {dab}";
            if (shown is not null && !result.Counted.Contains(shown))
            {
                failures.Add($"{label}: Counted [{string.Join(", ", result.Counted)}] lacks '{shown}'");
            }
        }

        Assert.Equal(595, lines.Count);
        Assert.Equal(8, perGeneration[4]);
        Assert.Equal(24, perGeneration[5]);
        Assert.Equal(24, perGeneration[6]);
        Assert.Equal(42, perGeneration[7]);
        Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures));
    }

    [Fact]
    public void EveryCountedRowIsOwnedByOneRowTest()
    {
        var rows = File.ReadAllLines(Path.Combine(RepoRoot(), "tools", "damage-calc", "rolls-last-gen4-7.jsonl")).Where(l => l.StartsWith('{')).Select(l => JsonDocument.Parse(l).RootElement).ToList();
        var counted = rows.Where(r => !r.GetProperty("opts").TryGetProperty("nogo", out _)).ToList();
        var ability = counted.Count(IsAbilityRow);
        var attackerItem = counted.Count(r => !IsAbilityRow(r) && IsAttackerItemRow(r.GetProperty("opts")));
        var defenderItem = counted.Count(r => !IsAbilityRow(r) && Text(r.GetProperty("opts"), "ditem").Length > 0);
        var plainBaseline = counted.Count - ability - attackerItem - defenderItem;

        Assert.Equal(595, rows.Count);
        Assert.Equal(572, counted.Count);
        Assert.Equal("98 253 191 30", $"{ability} {attackerItem} {defenderItem} {plainBaseline}");
        Assert.Equal(0, counted.Count(r => IsAbilityRow(r) && (IsAttackerItemRow(r.GetProperty("opts")) || Text(r.GetProperty("opts"), "ditem").Length > 0)));
    }

    private static bool IsAttackerItemRow(JsonElement opts)
    {
        var item = Text(opts, "item");
        return !opts.TryGetProperty("ditem", out _) && (AttackerItems.Contains(item) || item.EndsWith(" Gem", StringComparison.Ordinal));
    }

    [Fact]
    public void MoldBreakerDropsTheMayHaveThickFatNote()
    {
        var snorlax = DamageCalc.FromSpecies(4, 143, 50)!;
        Assert.Equal(0, snorlax.Ability);
        var pinsir = DamageCalc.FromSpecies(4, 127, 50)!;

        Assert.Contains(DamageCalc.Notes(pinsir, snorlax), n => n.Contains("may have Thick Fat", StringComparison.Ordinal));
        Assert.DoesNotContain(DamageCalc.Notes(pinsir with { Ability = DamageCalc.MoldBreaker }, snorlax), n => n.Contains("may have", StringComparison.Ordinal));

        // Teravolt and Turboblaze do the same from Gen 5; Gen 4 has neither.
        var zekrom = DamageCalc.FromSpecies(5, 644, 50)!;
        Assert.Equal(DamageCalc.Teravolt, zekrom.Ability);
        Assert.DoesNotContain(DamageCalc.Notes(zekrom, DamageCalc.FromSpecies(5, 143, 50)!), n => n.Contains("Thick Fat", StringComparison.Ordinal));
    }

    [Fact]
    public void ShadowShieldReadsTheFoeAtFullHpBox()
    {
        var picked = DamageCalc.PickMove(7, "Crunch")!;
        var pinsir = DamageCalc.FromSpecies(7, 127, 50)!;
        var lunala = DamageCalc.FromSpecies(7, 792, 50)!;
        Assert.Equal(DamageCalc.ShadowShield, lunala.Ability);
        var full = DamageCalc.Move(pinsir, lunala, picked.Id, picked.Name, counting: true);
        var hurt = DamageCalc.Move(pinsir, lunala, picked.Id, picked.Name, counting: true, conditions: new BattleConditions(DefenderFullHp: false));
        Assert.Contains("Lunala's Shadow Shield", full.Counted);
        Assert.DoesNotContain("Lunala's Shadow Shield", hurt.Counted);
        Assert.True(full.Max < hurt.Max);
    }

    // Part 2b: the attacker items (plans/V172-1.md "Verdict"); defender items come in 2c.
    private static readonly string[] AttackerItems = ["Adamant Orb", "Lustrous Orb", "Griseous Orb", "Soul Dew", "Light Ball", "Thick Club", "Deep Sea Tooth", "Metronome"];

    /// <summary>"Giratina-Origin L50", "Marowak-Alola L50": the species in its form, with that form's types.</summary>
    private static DamageCombatant FormSide(int generation, string text)
    {
        var dash = text.IndexOf('-', StringComparison.Ordinal);
        if (dash < 0)
        {
            return Side(generation, text);
        }

        var level = text[text.LastIndexOf(" L", StringComparison.Ordinal)..];
        var side = Side(generation, text[..dash] + level);
        var form = text[(dash + 1)..text.LastIndexOf(' ')] switch { "Origin" => 1, "Alola" => side.Species == DamageCalc.Pikachu ? 6 : 1, var f => throw new InvalidOperationException(f) };
        var (t1, t2) = BattleHelper.CalcSpeciesTypes(generation, side.Species, form);
        return side with { Form = form, Type1 = t1, Type2 = t2 };
    }

    [Fact]
    public void TheItemIdsAreTheNamedOnes()
    {
        var items = GameInfo.Strings.itemlist;
        Assert.Equal("Adamant Orb", items[DamageCalc.AdamantOrb]);
        Assert.Equal("Lustrous Orb", items[DamageCalc.LustrousOrb]);
        Assert.Equal("Griseous Orb", items[DamageCalc.GriseousOrb]);
        Assert.Equal("Soul Dew", items[DamageCalc.SoulDew]);
        Assert.Equal("Light Ball", items[DamageCalc.LightBall]);
        Assert.Equal("Thick Club", items[DamageCalc.ThickClub]);
        Assert.Equal("Deep Sea Tooth", items[DamageCalc.DeepSeaTooth]);
        Assert.Equal("Metronome", items[DamageCalc.Metronome]);
        foreach (var (gem, type) in DamageCalc.Gems)
        {
            Assert.Equal(TypeChart.Name(type) + " Gem", items[gem]);
        }
    }

    [Fact]
    public void EveryCountedAttackerItemReferenceRollOfThePlanIsReproduced()
    {
        var lines = File.ReadAllLines(Path.Combine(RepoRoot(), "tools", "damage-calc", "rolls-last-gen4-7.jsonl")).Where(l => l.StartsWith('{')).ToList();
        var strings = GameInfo.Strings;
        var failures = new List<string>();
        var perGeneration = new int[8];
        var namedNotCounted = 0;
        foreach (var line in lines)
        {
            using var document = JsonDocument.Parse(line);
            var row = document.RootElement;
            var generation = row.GetProperty("gen").GetInt32();
            var opts = row.GetProperty("opts");
            var item = Text(opts, "item");
            if (opts.TryGetProperty("nogo", out _) || opts.TryGetProperty("ditem", out _) || !(AttackerItems.Contains(item) || item.EndsWith(" Gem", StringComparison.Ordinal)))
            {
                continue;
            }

            var move = opts.GetProperty("move").GetString()!;
            var atkName = row.GetProperty("atk").GetString()!;
            var defName = row.GetProperty("def").GetString()!;
            var a = row.GetProperty("aStats");
            var d = row.GetProperty("dStats");
            var label = $"Gen {generation} {atkName} {move} vs {defName} {opts}";
            var attacker = FormSide(generation, atkName);
            var defender = Side(generation, defName);
            var hp = d.GetProperty("hp").GetInt32();
            attacker = attacker with
            {
                Stats = attacker.Stats with { Atk = a.GetProperty("atk").GetInt32(), SpA = a.GetProperty("spa").GetInt32() },
                Ability = Id(strings.abilitylist, Text(opts, "ab")),
                Item = Id(strings.itemlist, item),
                StatsEstimated = false,
            };
            defender = defender with
            {
                Stats = new BattleStats(hp, hp, d.GetProperty("atk").GetInt32(), d.GetProperty("def").GetInt32(), defender.Stats.SpA, d.GetProperty("spd").GetInt32(), defender.Stats.Spe),
                Ability = Id(strings.abilitylist, Text(opts, "dab")),
            };

            var picked = DamageCalc.PickMove(generation, move);
            if (picked is null || picked.Power != row.GetProperty("bp").GetInt32())
            {
                failures.Add($"{label}: picked {picked?.Name ?? "nothing"} power {picked?.Power}, expected {row.GetProperty("bp").GetInt32()}");
                continue;
            }

            perGeneration[generation]++;
            var crit = Flag(opts, "crit");
            var result = DamageCalc.Move(attacker, defender, picked.Id, picked.Name, counting: true, conditions: ConditionsOf(opts));
            int[] rolls = [.. crit ? result.CritRolls : result.Rolls];

            // Gen 4 Light Ball / Thick Club / Deep Sea Tooth with Guts or Solar Power in effect is named, not counted (plans/V172-1.md "Not counted").
            if (generation == 4 && result.NotCounted.Contains($"{item} is not counted with ", StringComparison.Ordinal))
            {
                namedNotCounted++;
                if (result.Counted.Contains(item))
                {
                    failures.Add($"{label}: {item} both counted and not counted");
                }

                continue;
            }

            int[] expected = [.. row.GetProperty("calc").EnumerateArray().Select(r => r.GetInt32())];
            if (expected is [0] ? rolls.Length > 0 || result.Multiplier != 0 : !rolls.SequenceEqual(expected))
            {
                failures.Add($"{label}: rolls {string.Join(",", rolls)}, expected {string.Join(",", expected)} [{string.Join(", ", result.Counted)}] {result.NotCounted}");
            }

            // The card names an item that changed the numbers: "Fire Gem (first hit)", "Adamant Orb", "Light Ball".
            var plain = DamageCalc.Move(attacker with { Item = 0 }, defender, picked.Id, picked.Name, counting: true, conditions: ConditionsOf(opts));
            var shown = item.EndsWith(" Gem", StringComparison.Ordinal) ? item + " (first hit)" : item;
            if (!plain.Rolls.SequenceEqual(result.Rolls) && !result.Counted.Contains(shown))
            {
                failures.Add($"{label}: Counted [{string.Join(", ", result.Counted)}] lacks '{shown}'");
            }

            if (item == "Metronome" && !result.NotCounted.Contains("Metronome: later uses not counted.", StringComparison.Ordinal))
            {
                failures.Add($"{label}: NotCounted '{result.NotCounted}' lacks the Metronome line");
            }
        }

        Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures));
        Assert.Equal(53, perGeneration[4]);
        Assert.Equal(65, perGeneration[5]);
        Assert.Equal(66, perGeneration[6]);
        Assert.Equal(69, perGeneration[7]);
        Assert.Equal(7, namedNotCounted);
    }

    [Fact]
    public void TheDefenderItemIdsAreTheNamedOnes()
    {
        var items = GameInfo.Strings.itemlist;
        Assert.Equal("Deep Sea Scale", items[DamageCalc.DeepSeaScale]);
        Assert.Equal("Metal Powder", items[DamageCalc.MetalPowder]);
        string[] berries = ["Occa", "Passho", "Wacan", "Rindo", "Yache", "Chople", "Kebia", "Shuca", "Coba", "Payapa", "Tanga", "Charti", "Kasib", "Haban", "Colbur", "Babiri", "Chilan"];
        for (var i = 0; i < berries.Length; i++)
        {
            Assert.Equal(berries[i] + " Berry", items[184 + i]);
        }

        Assert.Equal("Roseli Berry", items[686]);
        Assert.Equal(18, DamageCalc.Berries.Values.Distinct().Count());
    }

    /// <summary>Part 2c: every row with a foe's item (Soul Dew, Deep Sea Scale, Metal Powder, a resist berry; Eviolite and Leftovers for Knock Off),
    /// with the row's own attacker item and abilities, as the "Foe holds" pick passes it.</summary>
    [Fact]
    public void EveryCountedDefenderItemReferenceRollOfThePlanIsReproduced()
    {
        var lines = File.ReadAllLines(Path.Combine(RepoRoot(), "tools", "damage-calc", "rolls-last-gen4-7.jsonl")).Where(l => l.StartsWith('{')).ToList();
        var strings = GameInfo.Strings;
        var failures = new List<string>();
        var perGeneration = new int[8];
        var namedNotCounted = 0;
        foreach (var line in lines)
        {
            using var document = JsonDocument.Parse(line);
            var row = document.RootElement;
            var generation = row.GetProperty("gen").GetInt32();
            var opts = row.GetProperty("opts");
            var foeItem = Text(opts, "ditem");
            if (opts.TryGetProperty("nogo", out _) || foeItem.Length == 0)
            {
                continue;
            }

            var move = opts.GetProperty("move").GetString()!;
            var atkName = row.GetProperty("atk").GetString()!;
            var defName = row.GetProperty("def").GetString()!;
            var a = row.GetProperty("aStats");
            var d = row.GetProperty("dStats");
            var label = $"Gen {generation} {atkName} {move} vs {defName} {opts}";
            var attacker = FormSide(generation, atkName);
            var defender = Side(generation, defName);
            var hp = d.GetProperty("hp").GetInt32();
            attacker = attacker with
            {
                Stats = attacker.Stats with { Atk = a.GetProperty("atk").GetInt32(), SpA = a.GetProperty("spa").GetInt32() },
                Ability = Id(strings.abilitylist, Text(opts, "ab")),
                Item = Id(strings.itemlist, Text(opts, "item")),
                StatsEstimated = false,
            };
            defender = defender with
            {
                Stats = new BattleStats(hp, hp, d.GetProperty("atk").GetInt32(), d.GetProperty("def").GetInt32(), defender.Stats.SpA, d.GetProperty("spd").GetInt32(), defender.Stats.Spe),
                Ability = Id(strings.abilitylist, Text(opts, "dab")),
            };

            var picked = DamageCalc.PickMove(generation, move);
            if (picked is null || picked.Power != row.GetProperty("bp").GetInt32())
            {
                failures.Add($"{label}: picked {picked?.Name ?? "nothing"} power {picked?.Power}, expected {row.GetProperty("bp").GetInt32()}");
                continue;
            }

            perGeneration[generation]++;
            var conditions = ConditionsOf(opts) with { DefenderItem = Id(strings.itemlist, foeItem) };
            var result = DamageCalc.Move(attacker, defender, picked.Id, picked.Name, counting: true, conditions: conditions);
            int[] rolls = [.. Flag(opts, "crit") ? result.CritRolls : result.Rolls];

            // Gen 4 Deep Sea Scale / Metal Powder with Marvel Scale, or a berry with Filter, Solid Rock or Tinted Lens, is named, not counted.
            if (generation == 4 && result.NotCounted.Contains($"Foe {foeItem} is not counted with ", StringComparison.Ordinal))
            {
                namedNotCounted++;
                if (result.Counted.Any(c => c.StartsWith("Foe " + foeItem, StringComparison.Ordinal)))
                {
                    failures.Add($"{label}: {foeItem} both counted and not counted");
                }

                continue;
            }

            int[] expected = [.. row.GetProperty("calc").EnumerateArray().Select(r => r.GetInt32())];
            if (expected is [0] ? rolls.Length > 0 || result.Multiplier != 0 : !rolls.SequenceEqual(expected))
            {
                failures.Add($"{label}: rolls {string.Join(",", rolls)}, expected {string.Join(",", expected)} [{string.Join(", ", result.Counted)}] {result.NotCounted}");
            }

            // The card names the foe's item that changed the numbers: "Foe Occa Berry (first hit)", "Foe Metal Powder".
            var plain = DamageCalc.Move(attacker, defender, picked.Id, picked.Name, counting: true, conditions: conditions with { DefenderItem = 0 });
            var shown = foeItem.EndsWith(" Berry", StringComparison.Ordinal) ? $"Foe {foeItem} (first hit)" : "Foe " + foeItem;
            if (!plain.Rolls.SequenceEqual(result.Rolls) && !result.Counted.Contains(shown) && !result.Counted.Contains("Knock Off x1.5 (foe's item)"))
            {
                failures.Add($"{label}: Counted [{string.Join(", ", result.Counted)}] lacks '{shown}'");
            }
        }

        Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures));
        Assert.Equal("35 49 51 56 1", $"{perGeneration[4]} {perGeneration[5]} {perGeneration[6]} {perGeneration[7]} {namedNotCounted}");
    }

    /// <summary>The pick's "Resist berry" counts whichever berry fits each move and names it; Gen 4 with Filter it is named, not counted.</summary>
    [Fact]
    public void TheResistBerryPickNamesTheBerryThatFits()
    {
        var conditions = new BattleConditions(DefenderItem: DamageCalc.ResistBerry);
        var flamethrower = DamageCalc.PickMove(5, "Flamethrower")!;
        var surf = DamageCalc.PickMove(5, "Surf")!;
        var arcanine = DamageCalc.FromSpecies(5, 59, 50)!;
        var scizor = DamageCalc.FromSpecies(5, 212, 50)!;

        var fire = DamageCalc.Move(arcanine, scizor, flamethrower.Id, flamethrower.Name, counting: true, conditions: conditions);
        var plain = DamageCalc.Move(arcanine, scizor, flamethrower.Id, flamethrower.Name, counting: true);
        var neutral = DamageCalc.Move(arcanine, scizor, surf.Id, surf.Name, counting: true, conditions: conditions);

        Assert.Contains("Foe Occa Berry (first hit)", fire.Counted);
        Assert.True(fire.Max < plain.Max);
        Assert.DoesNotContain(neutral.Counted, c => c.Contains("Berry", StringComparison.Ordinal));

        var punch = DamageCalc.PickMove(4, "Close Combat")!;
        var machamp = DamageCalc.FromSpecies(4, 68, 50)!;
        var snorlax = DamageCalc.FromSpecies(4, 143, 50)! with { Ability = DamageCalc.Filter };
        var gen4 = DamageCalc.Move(machamp, snorlax, punch.Id, punch.Name, counting: true, conditions: conditions);
        Assert.Equal("Foe Chople Berry is not counted with Filter in Gen 4.", gen4.NotCounted);
        Assert.DoesNotContain("Foe Chople Berry (first hit)", gen4.Counted);
    }

    [Fact]
    public void GriseousOrbOnAlteredGiratinaIsNamedNotCounted()
    {
        var picked = DamageCalc.PickMove(4, "Shadow Ball")!;
        var giratina = DamageCalc.FromSpecies(4, DamageCalc.Giratina, 50)! with { Item = DamageCalc.GriseousOrb, StatsEstimated = false };
        var alakazam = DamageCalc.FromSpecies(4, 65, 50)!;

        var altered = DamageCalc.Move(giratina, alakazam, picked.Id, picked.Name, counting: true);
        var origin = DamageCalc.Move(giratina with { Form = 1 }, alakazam, picked.Id, picked.Name, counting: true);
        var none = DamageCalc.Move(giratina with { Item = 0 }, alakazam, picked.Id, picked.Name, counting: true);

        Assert.Equal("Griseous Orb is not counted on Altered Giratina.", altered.NotCounted);
        Assert.DoesNotContain("Griseous Orb", altered.Counted);
        Assert.Equal(none.Rolls, altered.Rolls);
        Assert.Contains("Griseous Orb", origin.Counted);
        Assert.True(origin.Max > altered.Max);
    }

    [Fact]
    public void Gen4TechnicianLustrousOrbClampIsNamedNotCounted()
    {
        var picked = DamageCalc.PickMove(4, "Clamp")!;
        var palkia = DamageCalc.FromSpecies(4, DamageCalc.Palkia, 50)! with { Ability = DamageCalc.Technician, Item = DamageCalc.LustrousOrb, StatsEstimated = false };
        var snorlax = DamageCalc.FromSpecies(4, 143, 50)!;

        var result = DamageCalc.Move(palkia, snorlax, picked.Id, picked.Name, counting: true);
        var none = DamageCalc.Move(palkia with { Item = 0 }, snorlax, picked.Id, picked.Name, counting: true);

        Assert.Equal("Lustrous Orb is not counted with Technician in Gen 4 at power 35.", result.NotCounted);
        Assert.DoesNotContain("Lustrous Orb", result.Counted);
        Assert.Contains("Technician", result.Counted);
        Assert.Equal(none.Rolls, result.Rolls);
    }

    [Fact]
    public void MetronomeNamesItsLaterUses()
    {
        var picked = DamageCalc.PickMove(5, "Body Slam")!;
        var tauros = DamageCalc.FromSpecies(5, 128, 50)! with { Item = DamageCalc.Metronome, StatsEstimated = false };
        var snorlax = DamageCalc.FromSpecies(5, 143, 50)!;

        var result = DamageCalc.Move(tauros, snorlax, picked.Id, picked.Name, counting: true);
        var none = DamageCalc.Move(tauros with { Item = 0 }, snorlax, picked.Id, picked.Name, counting: true);

        Assert.Equal("Metronome: later uses not counted.", result.NotCounted);
        Assert.Contains("Metronome: later uses not counted.", result.Lines);
        Assert.Equal(none.Rolls, result.Rolls);
    }

    [Fact]
    public void ASpeciesPickedByNameHoldsNothing()
    {
        var picked = DamageCalc.PickMove(5, "Thunderbolt")!;
        var pikachu = DamageCalc.FromSpecies(5, DamageCalc.Pikachu, 50)!;
        var snorlax = DamageCalc.FromSpecies(5, 143, 50)!;
        Assert.Equal(0, pikachu.Item);

        var result = DamageCalc.Move(pikachu, snorlax, picked.Id, picked.Name, counting: true);
        var held = DamageCalc.Move(pikachu with { Item = DamageCalc.LightBall }, snorlax, picked.Id, picked.Name, counting: true);

        Assert.DoesNotContain("Light Ball", result.Counted);
        Assert.Contains("Light Ball", held.Counted);
        Assert.True(held.Max > result.Max);
    }
}
