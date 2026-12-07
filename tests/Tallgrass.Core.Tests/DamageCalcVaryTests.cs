using System.Text.Json;
using PKHeX.Core;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V174-2 part 2a: with "moves whose power varies" on, the Gen 4-7 calculator works out Electro Ball, Punishment, Flail and
/// Reversal and reproduces every row of plans/V174-1.md (tools/damage-calc/rolls-vary-gen4-7.jsonl, all 16 rolls) that the card can express;
/// rows with foe stages other than the Def pick prove the Punishment formula directly, the NO-GO row and the Speed-0 rows are not counted,
/// and with the flag off nothing changes.</summary>
public class DamageCalcVaryTests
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
        [.. File.ReadAllLines(Path.Combine(RepoRoot(), "tools", "damage-calc", "rolls-vary-gen4-7.jsonl")).Where(l => l.StartsWith('{')).Select(l => JsonDocument.Parse(l).RootElement)];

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

    /// <summary>The Speed as it stands (stage, then the foe's Choice Scarf or Iron Ball, then paralysis), as DamageCalcPowerTests does: what the
    /// app does not count is handed in as the side's Speed; the user's own Scarf and Iron Ball are left to the calculator.</summary>
    private static int SpeedAsItStands(int raw, int stage, string item, bool paralysed, int generation)
    {
        var speed = Staged(raw, stage);
        speed = item == "Choice Scarf" ? speed * 3 / 2 : item == "Iron Ball" ? speed / 2 : speed;
        return paralysed ? speed * (generation >= 7 ? 50 : 25) / 100 : speed;
    }

    private static readonly string[] AllStages = ["atk", "def", "spa", "spd", "spe", "accuracy", "evasion"];

    private sealed record Case(string Label, int Generation, string Move, DamageResult Result, int[] Calc, int[] Sim, string Nogo, bool Pinned, int Power,
        bool OneFoeStage, int FoeStages, int UserSpeed, int FoeSpeed, int CalcPower, DamageCombatant Attacker, DamageCombatant Defender, BattleConditions Conditions,
        int MoveId, bool Crit);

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
            Friendship = 255,
            StatsEstimated = false,
        };
        defender = defender with
        {
            Stats = new BattleStats(hp, hp, d.GetProperty("atk").GetInt32(), d.GetProperty("def").GetInt32(), defender.Stats.SpA, d.GetProperty("spd").GetInt32(), foeSpeed),
            Ability = Id(strings.abilitylist, Text(opts, "dab")),
            Item = Id(strings.itemlist, Text(opts, "ditem")),
        };

        var conditions = new BattleConditions(BattleWeather.None, false, false, false,
            opts.TryGetProperty("boosts", out var b) && b.TryGetProperty(special ? "spa" : "atk", out var st) ? st.GetInt32() : 0,
            opts.TryGetProperty("dboosts", out var db) && db.TryGetProperty(special ? "spd" : "def", out var dst) ? dst.GetInt32() : 0,
            false);
        var positive = AllStages.Sum(k => Math.Max(0, Stage(opts, "boosts", k)));
        // The card's one foe pick is the Def stage (Punishment is physical); any other foe stage cannot be put on the card. Electro Ball's foe
        // Speed stage is handed in as the Speed as it stands.
        var oneFoeStage = !opts.TryGetProperty("dboosts", out var foeBoosts) || foeBoosts.EnumerateObject().All(p => p.Name == (move == "Electro Ball" ? "spe" : "def"));
        var foeStages = AllStages.Sum(k => Math.Max(0, Stage(opts, "dboosts", k)));
        var picked = DamageCalc.PickMove(generation, move);
        Assert.True(picked is not null && picked.Name == move, $"Gen {generation}: no move {move}");
        var result = DamageCalc.Move(attacker, defender, picked.Id, picked.Name, counting: true, conditions: conditions, varyingPower: varyingPower, positiveStages: positive);
        int[] Rolls(string key) => [.. row.GetProperty(key).EnumerateArray().Select(r => r.GetInt32())];
        var crit = Flag(opts, "crit");
        return new Case($"Gen {generation} {atkName} {move} vs {defName} {opts}", generation, move, crit ? result with { Rolls = result.CritRolls } : result,
            Rolls("calc"), Rolls("sim"), Text(opts, "nogo"), opts.TryGetProperty("pin", out _), result.Power, oneFoeStage, foeStages,
            MovePower.FinalSpeed(generation, userSpeed, 0, attacker.Item, 0, false, false, false, false), foeSpeed, row.GetProperty("calcUsed").GetProperty("bp").GetInt32(), attacker, defender, conditions, picked.Id, crit);
    }

    private static bool SpeedZero(Case c) => c.Move == "Electro Ball" && (c.UserSpeed < 1 || c.FoeSpeed < 1);

    [Fact]
    public void TheMoveIdsAreTheNamedOnes()
    {
        var s = GameInfo.Strings;
        Assert.Equal("Electro Ball Punishment Flail Reversal",
            string.Join(" ", new[] { MovePower.ElectroBall, MovePower.Punishment, MovePower.Flail, MovePower.Reversal }.Select(m => s.movelist[m])));
        Assert.Equal("Simple", s.abilitylist[DamageCalc.Simple]);
        Assert.Equal("Unaware", s.abilitylist[DamageCalc.Unaware]);
    }

    [Fact]
    public void EveryRowTheCardCanExpressIsReproduced()
    {
        var rows = Rows();
        var failures = new List<string>();
        var perMove = new Dictionary<string, int>();
        int counted = 0, direct = 0, pinnedDirect = 0, speedZero = 0;
        foreach (var row in rows)
        {
            var c = Run(row);
            if (c.Nogo.Length > 0)
            {
                continue;
            }

            if (SpeedZero(c))
            {
                // Paralysis at -6 Speed only (no card pick reaches it): the sources agree (Gen 5 foe 0: 150, else 40), but V174-2 counts Electro Ball
                // only when both Speeds are at least 1.
                speedZero++;
                if (c.Result.Rolls.Count > 0 || !c.Result.Text.EndsWith("no damage estimate (Electro Ball at a Speed of 0: not counted)", StringComparison.Ordinal))
                {
                    failures.Add($"{c.Label}: rolls {string.Join(",", c.Result.Rolls)} '{c.Result.Text}'");
                }

                continue;
            }

            if (!c.OneFoeStage)
            {
                // Foe stages the card has no pick for (incl. the B-pinned accuracy and evasion rows): the formula over all seven gives B's power,
                // and that power through the chain gives B's rolls.
                direct++;
                pinnedDirect += c.Pinned ? 1 : 0;
                var power = MovePower.PunishmentPower(c.FoeStages);
                var given = DamageCalc.Move(c.Attacker, c.Defender, c.MoveId, c.Move, power: power, counting: true, conditions: c.Conditions);
                var rolls = c.Crit ? given.CritRolls : given.Rolls;
                if (c.Move != "Punishment" || !rolls.SequenceEqual(c.Sim) || (!c.Pinned && (power != c.CalcPower || !c.Calc.SequenceEqual(c.Sim))))
                {
                    failures.Add($"{c.Label}: direct power {power} (A {c.CalcPower}) rolls {string.Join(",", rolls)}, expected {string.Join(",", c.Sim)}");
                }

                continue;
            }

            counted++;
            perMove[c.Move] = perMove.GetValueOrDefault(c.Move) + 1;
            // B for every row; A as well (no card-expressible row is pinned to B).
            if (c.Pinned || !c.Result.Rolls.SequenceEqual(c.Sim) || !c.Calc.SequenceEqual(c.Sim) || c.Power != c.CalcPower)
            {
                failures.Add($"{c.Label}: power {c.Power} rolls {string.Join(",", c.Result.Rolls)}, expected {string.Join(",", c.Sim)} [{string.Join(", ", c.Result.Counted)}] {c.Result.NotCounted}");
            }
        }

        Assert.True(failures.Count == 0, $"{failures.Count} failures:{Environment.NewLine}{string.Join(Environment.NewLine, failures)}");
        Assert.Equal(574, rows.Count);
        Assert.Equal(573, counted + direct + speedZero);
        Assert.Equal(12, pinnedDirect);
        Assert.Equal(56, direct);
        Assert.Equal(7, speedZero);
        Assert.Equal(510, counted);
        Assert.Equal("Electro Ball 78, Flail 192, Punishment 44, Reversal 196",
            string.Join(", ", perMove.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => $"{p.Key} {p.Value}")));
    }

    [Fact]
    public void TheNoGoRowIsNotCounted()
    {
        var nogo = Rows().Select(r => Run(r)).Where(c => c.Nogo.Length > 0).ToList();
        var c = Assert.Single(nogo);
        Assert.Equal("g6-electro-foe-speed-0", c.Nogo);
        Assert.Equal(0, c.FoeSpeed);
        Assert.Empty(c.Result.Rolls);
        Assert.Equal("Electro Ball: no damage estimate (Electro Ball at a Speed of 0: not counted)", c.Result.Text);
    }

    [Fact]
    public void WithTheFlagOffEveryRowKeepsNoDamageEstimate()
    {
        var changed = Rows().Select(r => Run(r, varyingPower: false))
            .Where(c => c.Result.Rolls.Count > 0 || c.Result.NotCounted.Length > 0
                || !c.Result.Text.EndsWith(": no damage estimate (its power varies)", StringComparison.Ordinal))
            .Select(c => $"{c.Label}: power {c.Power} '{c.Result.Text}'").ToList();
        Assert.True(changed.Count == 0, string.Join(Environment.NewLine, changed));
    }

    private static readonly int[] Gen4FlailHp = [1, 2, 5, 6, 12, 13, 21, 22, 42, 43, 64];

    private static readonly int[] Gen5FlailHp = [1, 2, 4, 5, 9, 10, 16, 17, 32, 33, 48];

    private static readonly int[] ElectroBallUserSpeeds = [99, 100, 199, 200, 299, 300, 399, 400, 1000]; // vs foe Speed 100

    private static readonly int[] PunishmentStages = [-3, 0, 1, 6, 7, 8];

    [Fact]
    public void TheFormulasKeepTheirEdges()
    {
        // Max HP = S, so r is the HP itself: each band's first and last r.
        Assert.Equal("200 150 150 100 100 80 80 40 40 20 20", string.Join(" ", Gen4FlailHp.Select(h => MovePower.FlailPower(4, h, 64))));
        Assert.Equal("200 150 150 100 100 80 80 40 40 20 20", string.Join(" ", Gen5FlailHp.Select(h => MovePower.FlailPower(5, h, 48))));
        Assert.Equal(200, MovePower.FlailPower(7, 1, 300)); // r floors to 0, held at 1
        Assert.Equal(150, MovePower.FlailPower(4, 9, 145));
        Assert.Equal(150, MovePower.FlailPower(6, 9, 145));
        Assert.Equal(100, MovePower.FlailPower(4, 14, 145)); // 64 x 14 / 145 -> r 6: 100 in Gen 4,
        Assert.Equal(150, MovePower.FlailPower(5, 14, 145)); // 48 x 14 / 145 -> r 4: 150 in Gens 5-7
        Assert.Null(MovePower.FlailPower(5, 0, 145));

        Assert.Equal("40 60 60 80 80 120 120 150 150",
            string.Join(" ", ElectroBallUserSpeeds.Select(u => MovePower.ElectroBallPower(5, u, 100))));
        Assert.Equal(120, MovePower.ElectroBallPower(7, 175, 55));
        Assert.Null(MovePower.ElectroBallPower(4, 175, 55));
        Assert.Null(MovePower.ElectroBallPower(5, 100, 0));
        Assert.Null(MovePower.ElectroBallPower(7, 0, 100));

        Assert.Equal("60 60 80 180 200 200", string.Join(" ", PunishmentStages.Select(MovePower.PunishmentPower)));

        Assert.False(MovePower.Varies(4, MovePower.ElectroBall));
        Assert.True(MovePower.Varies(5, MovePower.ElectroBall));
        Assert.True(MovePower.Varies(4, MovePower.Punishment) && MovePower.Varies(4, MovePower.Flail) && MovePower.Varies(7, MovePower.Reversal));
        Assert.False(MovePower.Varies(3, MovePower.Flail));
    }

    private static string CountedLine(DamageResult result) => result.Lines.Single(l => l.StartsWith("Counted: ", StringComparison.Ordinal));

    [Fact]
    public void TheCardNamesEachPowerAndTheCasesItLeavesOut()
    {
        // Pikachu Speed 175 vs Snorlax 55: r 3, 120 power.
        var pikachu = DamageCalc.FromSpecies(5, 25, 50)! with { Stats = new BattleStats(145, 145, 100, 100, 100, 100, 175) };
        var snorlax = DamageCalc.FromSpecies(5, 143, 50)! with { Stats = new BattleStats(220, 220, 100, 100, 100, 100, 55) };
        var electro = DamageCalc.Move(pikachu, snorlax, MovePower.ElectroBall, "Electro Ball", varyingPower: true);
        Assert.Equal(120, electro.Power);
        Assert.Equal("Counted: Electro Ball 120 power (Speed 175 vs 55).", CountedLine(electro));
        Assert.Equal("", electro.NotCounted); // V175-2: no Speed ability on this pair, so no line

        var weavile = DamageCalc.FromSpecies(5, 461, 50)!;
        var punishment = DamageCalc.Move(weavile, snorlax, MovePower.Punishment, "Punishment", conditions: new BattleConditions(DefenderStage: 2), varyingPower: true);
        Assert.Equal(100, punishment.Power);
        Assert.Equal("Counted: Punishment 100 power (foe +2 Def), Foe Defence +2.", CountedLine(punishment));
        Assert.Equal(DamageCalc.PunishmentNotCounted, punishment.NotCounted);
        Assert.Equal(60, DamageCalc.Move(weavile, snorlax, MovePower.Punishment, "Punishment", conditions: new BattleConditions(DefenderStage: -2), varyingPower: true).Power);

        var flail = DamageCalc.Move(pikachu with { Stats = pikachu.Stats with { HpCurrent = 9 } }, snorlax, MovePower.Flail, "Flail", varyingPower: true);
        Assert.Equal("Counted: Flail 150 power (at 9/145 HP).", CountedLine(flail));

        // Not counted: Simple on either side or the attacker's Unaware with Punishment, a fainted user, a Speed of 0.
        Assert.Equal("Punishment: no damage estimate (Punishment with Weavile's Unaware: not counted)",
            DamageCalc.Move(weavile with { Ability = DamageCalc.Unaware }, snorlax, MovePower.Punishment, "Punishment", varyingPower: true).Text);
        Assert.Equal("Punishment: no damage estimate (Punishment with Snorlax's Simple: not counted)",
            DamageCalc.Move(weavile, snorlax with { Ability = DamageCalc.Simple }, MovePower.Punishment, "Punishment", varyingPower: true).Text);
        Assert.True(DamageCalc.Move(weavile, snorlax with { Ability = DamageCalc.Unaware }, MovePower.Punishment, "Punishment", varyingPower: true).Damages);
        Assert.Equal("Reversal: no damage estimate (Reversal at 0 HP: not counted)",
            DamageCalc.Move(pikachu with { Stats = pikachu.Stats with { HpCurrent = 0 } }, snorlax, MovePower.Reversal, "Reversal", varyingPower: true).Text);
        Assert.Equal("Electro Ball: no damage estimate (Electro Ball at a Speed of 0: not counted)",
            DamageCalc.Move(pikachu, snorlax with { Stats = snorlax.Stats with { Spe = 0 } }, MovePower.ElectroBall, "Electro Ball", varyingPower: true).Text);

        // Off: no Counted line, no reason.
        Assert.Equal("Electro Ball: no damage estimate (its power varies)", DamageCalc.Move(pikachu, snorlax, MovePower.ElectroBall, "Electro Ball").Text);
        Assert.Single(DamageCalc.Move(weavile, snorlax, MovePower.Punishment, "Punishment").Lines);
    }
}
