using System.Text.Json;
using PKHeX.Core;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V171-2: with Weather Ball and Solar Beam / Blade in weather, Psyshock kin, Foul Play, Chip Away kin, Knock Off and Acrobatics,
/// the Gen 4-7 calculator reproduces every counted reference roll of plans/V171-1.md (tools/damage-calc/rolls-moves-gen4-7.jsonl, 228 counted
/// rows, all 16 rolls each), and what it leaves out is named on the card.</summary>
public class DamageCalcMoveTests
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
        BattleConditions? conditions = null, bool counting = true, bool own = false)
    {
        var picked = DamageCalc.PickMove(generation, move);
        Assert.NotNull(picked);
        return DamageCalc.Move(DamageCalc.FromSpecies(generation, attacker, 50)! with { Ability = ability, Item = item, StatsEstimated = !own },
            DamageCalc.FromSpecies(generation, defender, 50)! with { Ability = defenderAbility }, picked.Id, picked.Name, counting: counting, conditions: conditions);
    }

    private static int Item(string name) => Array.IndexOf(GameInfo.Strings.itemlist, name);

    [Fact]
    public void TheMoveIdsAreTheNamedOnes()
    {
        var moves = GameInfo.Strings.movelist;
        Assert.Equal("Weather Ball", moves[DamageCalc.WeatherBall]);
        Assert.Equal("Solar Beam", moves[DamageCalc.SolarBeam]);
        Assert.Equal("Solar Blade", moves[DamageCalc.SolarBlade]);
        Assert.Equal("Psyshock", moves[DamageCalc.Psyshock]);
        Assert.Equal("Psystrike", moves[DamageCalc.Psystrike]);
        Assert.Equal("Secret Sword", moves[DamageCalc.SecretSword]);
        Assert.Equal("Foul Play", moves[DamageCalc.FoulPlay]);
        Assert.Equal("Chip Away", moves[DamageCalc.ChipAway]);
        Assert.Equal("Sacred Sword", moves[DamageCalc.SacredSword]);
        Assert.Equal("Darkest Lariat", moves[DamageCalc.DarkestLariat]);
        Assert.Equal("Knock Off", moves[DamageCalc.KnockOff]);
        Assert.Equal("Acrobatics", moves[DamageCalc.Acrobatics]);
    }

    [Fact]
    public void EveryCountedMoveReferenceRollOfThePlanIsReproduced()
    {
        var lines = File.ReadAllLines(Path.Combine(RepoRoot(), "tools", "damage-calc", "rolls-moves-gen4-7.jsonl")).Where(l => l.StartsWith('{')).ToList();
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
            var move = opts.GetProperty("move").GetString()!;
            var label = $"Gen {generation} {row.GetProperty("atk").GetString()} {move} vs {row.GetProperty("def").GetString()} {opts}";
            var attacker = Side(generation, row.GetProperty("atk").GetString()!);
            var defender = Side(generation, row.GetProperty("def").GetString()!);
            var hp = d.GetProperty("hp").GetInt32();
            attacker = attacker with
            {
                Stats = attacker.Stats with { Atk = a.GetProperty("atk").GetInt32(), SpA = a.GetProperty("spa").GetInt32() },
                Ability = Id(strings.abilitylist, opts, "ab"),
                Item = Id(strings.itemlist, opts, "item"),
                StatsEstimated = false,
            };
            defender = defender with
            {
                Stats = new BattleStats(hp, hp, d.GetProperty("atk").GetInt32(), d.GetProperty("def").GetInt32(), defender.Stats.SpA, d.GetProperty("spd").GetInt32(), defender.Stats.Spe),
                Ability = Id(strings.abilitylist, opts, "dab"),
            };

            var picked = DamageCalc.PickMove(generation, move);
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

            // The reference gives one 0 for no effect (Normal Weather Ball against a Ghost type); the card says "no effect" and has no rolls.
            if (expected is [0] ? rolls.Length > 0 || result.Multiplier != 0 : !rolls.SequenceEqual(expected))
            {
                failures.Add($"{label}: rolls {string.Join(",", rolls)}, expected {string.Join(",", expected)} [{string.Join(", ", result.Counted)}]");
            }

            // Knock Off with "Foe holds: None" (Gens 6-7) and Foul Play with the user's stage set name what they leave out; every other row names nothing.
            var named = (generation >= 6 && picked.Id == DamageCalc.KnockOff && !opts.TryGetProperty("ditem", out _))
                || (picked.Id == DamageCalc.FoulPlay && Number(opts, "st") != 0);
            if (result.NotCounted.Length > 0 != named)
            {
                failures.Add($"{label}: NotCounted '{result.NotCounted}'");
            }
        }

        Assert.Equal(231, lines.Count);
        Assert.Equal(3, nogo);
        Assert.Equal(26, perGeneration[4]);
        Assert.Equal(61, perGeneration[5]);
        Assert.Equal(68, perGeneration[6]);
        Assert.Equal(73, perGeneration[7]);
        Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures));
    }

    [Fact]
    public void WeatherBallDoublesOnlyTheTablePowerNotOneTheOwnerTyped()
    {
        var picked = DamageCalc.PickMove(6, "Weather Ball")!;
        var sun = new BattleConditions(BattleWeather.Sun);
        DamageResult Try(int? power) => DamageCalc.Move(DamageCalc.FromSpecies(6, 38, 50)!, DamageCalc.FromSpecies(6, 143, 50)!, picked.Id, picked.Name, power, false, sun);
        Assert.Equal(100, Try(null).Power);
        Assert.Equal(100, Try(picked.Power).Power);
        var typed = Try(70);
        Assert.Equal(70, typed.Power);
        Assert.Equal("Fire", typed.TypeName);
        Assert.Contains("Fire 100 in sun", picked.PowerNote, StringComparison.Ordinal);
        Assert.DoesNotContain("in sun", DamageCalc.PickMove(3, "Weather Ball")!.PowerNote, StringComparison.Ordinal);
    }

    [Fact]
    public void WeatherBallTakesTheWeathersTypeAndPowerAndCloudNineIsNamed()
    {
        var sun = new BattleConditions(BattleWeather.Sun);
        var plain = Hit(6, 38, 143, "Weather Ball", counting: false);
        var fire = Hit(6, 38, 143, "Weather Ball", counting: false, conditions: sun);
        Assert.Equal("Fire", fire.TypeName);
        Assert.Equal(100, fire.Power);
        Assert.Contains("Weather Ball (Fire 100)", fire.Counted);
        Assert.True(fire.Max > plain.Max * 2);
        Assert.Equal("Rock", Hit(6, 38, 143, "Weather Ball", conditions: new BattleConditions(BattleWeather.Sand)).TypeName);

        var nine = Hit(6, 38, 143, "Weather Ball", defenderAbility: DamageCalc.CloudNine, conditions: sun);
        Assert.Equal("Normal", nine.TypeName);
        Assert.Equal(50, nine.Power);
        Assert.Contains("Cloud Nine: no weather", nine.Counted);
    }

    [Fact]
    public void SolarBeamIsHalvedInRainAndNamed()
    {
        var clear = Hit(4, 3, 143, "Solar Beam", conditions: new BattleConditions(BattleWeather.Sun));
        var rain = Hit(4, 3, 143, "Solar Beam", conditions: new BattleConditions(BattleWeather.Rain));
        Assert.Contains("Solar Beam halved", rain.Counted);
        Assert.True(rain.Max < clear.Max * 6 / 10);
    }

    [Fact]
    public void KnockOffCountsTheFoesPickedItemFromGen6AndNamesFoeHoldsNone()
    {
        var none = Hit(6, 215, 143, "Knock Off");
        Assert.Equal(65, none.Power);
        Assert.Equal(DamageCalc.KnockOffNotCounted, none.NotCounted);
        var vest = Hit(6, 215, 143, "Knock Off", conditions: new BattleConditions(DefenderItem: Item("Assault Vest")));
        Assert.Contains("Knock Off x1.5 (foe's item)", vest.Counted);
        Assert.True(vest.Max > none.Max);

        var gen5 = Hit(5, 215, 143, "Knock Off", conditions: new BattleConditions(DefenderItem: Item("Eviolite")));
        Assert.Equal(20, gen5.Power);
        Assert.DoesNotContain("Knock Off x1.5 (foe's item)", gen5.Counted);
        Assert.Equal("", gen5.NotCounted);
    }

    [Fact]
    public void AcrobaticsDoublesForTheirOwnPokemonWithNoItemOnly()
    {
        var own = Hit(5, 277, 143, "Acrobatics", own: true);
        Assert.Equal(110, own.Power);
        Assert.Contains("Acrobatics 110 (no item)", own.Counted);
        Assert.Equal(55, Hit(5, 277, 143, "Acrobatics", item: Item("Leftovers"), own: true).Power);

        var named = Hit(5, 277, 143, "Acrobatics");
        Assert.Equal(55, named.Power);
        Assert.Equal(DamageCalc.AcrobaticsNotCounted, named.NotCounted);
        Assert.Equal(55, Hit(5, 277, 143, "Acrobatics", counting: false, own: true).Power);
    }

    [Fact]
    public void FoulPlayAndPsyshockUseTheFoesStatsAndChipAwayIgnoresTheFoesStage()
    {
        var foul = Hit(5, 302, 143, "Foul Play", counting: false);
        Assert.Contains("uses Snorlax's Attack", foul.Counted);
        var staged = Hit(5, 302, 143, "Foul Play", conditions: new BattleConditions(Stage: 2));
        Assert.Equal(DamageCalc.FoulPlayNotCounted, staged.NotCounted);
        Assert.Equal(Hit(5, 302, 143, "Foul Play").Rolls, staged.Rolls);

        var psyshock = Hit(5, 65, 143, "Psyshock", counting: false);
        Assert.Contains("hits Defence", psyshock.Counted);
        Assert.Contains("Foe Defence +2", Hit(5, 65, 143, "Psyshock", conditions: new BattleConditions(DefenderStage: 2)).Counted);

        var chip = Hit(5, 143, 143, "Chip Away", conditions: new BattleConditions(DefenderStage: 6));
        Assert.Contains("ignores the foe's Defence stage", chip.Counted);
        Assert.Equal(Hit(5, 143, 143, "Chip Away").Rolls, chip.Rolls);
    }

    [Fact]
    public void Gen3WeatherBallIsUnchanged()
    {
        var picked = DamageCalc.PickMove(3, "Weather Ball");
        Assert.NotNull(picked);
        var side = DamageCalc.FromSpecies(3, 38, 50)!;
        var foe = DamageCalc.FromSpecies(3, 143, 50)!;
        var sun = DamageCalc.Move(side, foe, picked.Id, picked.Name, conditions: new BattleConditions(BattleWeather.Sun));
        Assert.Equal(DamageCalc.Move(side, foe, picked.Id, picked.Name).Rolls, sun.Rolls);
        Assert.Equal(50, sun.Power);
    }
}
