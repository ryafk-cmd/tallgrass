using PKHeX.Core;

namespace Tallgrass.Core;

/// <summary>Task V19-4: the battle helper's on/off setting, stepped from the pause menu and remembered in player-settings.json. Off until the player turns it on.</summary>
public sealed class BattleHelperSetting(bool on = false)
{
    public bool On { get; private set; } = on;

    public void Toggle() => On = !On;

    public string Label => On ? "On" : "Off";
}

/// <summary>A Pokémon's battle stats as the game holds them (or as <see cref="BattleHelper.EstimateStats"/> guesses them). Gen 1 has one Special, used for both SpA and SpD.
/// V173-2: <see cref="Spe"/> (Speed) for Gyro Ball; 0 where the battle struct reader does not read it (Gens 1-2 live foes).</summary>
public sealed record BattleStats(int HpCurrent, int HpMax, int Atk, int Def, int SpA, int SpD, int Spe);

/// <summary>One of the player's moves against the foe: what it would do, in plain numbers.</summary>
public sealed record BattleMoveAdvice(string Move, string TypeName, int Power, double Multiplier, int MinDamage, int MaxDamage, int MinPercent, int MaxPercent, bool Special)
{
    /// <summary>True when the move deals damage at all (a status move, a fixed-damage move or a variable-power one has nothing to estimate).</summary>
    public bool Damages => Power > 0 && Multiplier > 0;
}

/// <summary>What the helper tells the player about one battle (wild, or trainer since V163-2): the foe, its types and each move of the Pokémon out now (V181-2).</summary>
public sealed record BattleAdvice(string FoeName, int FoeLevel, string FoeTypes, string AttackerName, IReadOnlyList<BattleMoveAdvice> Moves, bool FoeStatsEstimated);

/// <summary>Task V178-2: the healthy party member (not the Pokémon out now, V181-2) whose best move hits the foe now out hardest. <see cref="Best"/> is null when no
/// such member has a damaging move; <see cref="BetterThanLead"/> is false when the best move of the Pokémon out now hits at least as hard.</summary>
public sealed record SwitchAdvice(string Name, BattleMoveAdvice? Best, bool BetterThanLead);

/// <summary>
/// Task V19-4: type matchups and a damage estimate for a wild battle, from what the live reader saw. Pure numbers: nothing here touches
/// game memory. Types and base stats come from PKHeX.Core's tables, move power from <see cref="BattleMoves"/>. Gen 1-3 only (the games the live
/// encounter reader covers). The damage is the generation's own formula without critical hits, weather, items or abilities, so it is an estimate.
/// </summary>
public static class BattleHelper
{
    /// <summary>Type names by modern index (0 Normal ... 16 Dark); Gen 1 and 2 tables are converted to this order.</summary>
    public static readonly string[] TypeNames =
        ["Normal", "Fighting", "Flying", "Poison", "Ground", "Rock", "Bug", "Ghost", "Steel", "Fire", "Water", "Grass", "Electric", "Psychic", "Ice", "Dragon", "Dark"];

    private const int Fire = 9, Water = 10, Grass = 11, Electric = 12, Psychic = 13, Ice = 14, Dragon = 15, Dark = 16;

    private static readonly (int Attack, int[] Double, int[] Half, int[] Zero)[] Rules =
    [
        (0, [], [5, 8], [7]),
        (1, [0, 5, 8, Ice, Dark], [2, 3, 6, Psychic], [7]),
        (2, [1, 6, Grass], [5, 8, Electric], []),
        (3, [Grass], [3, 4, 5, 7], [8]),
        (4, [3, 5, 8, Fire, Electric], [6, Grass], [2]),
        (5, [2, 6, Fire, Ice], [1, 4, 8], []),
        (6, [Grass, Psychic, Dark], [1, 2, 3, 7, 8, Fire], []),
        (7, [7, Psychic], [8, Dark], [0]),
        (8, [5, Ice], [8, Fire, Water, Electric], []),
        (Fire, [6, 8, Grass, Ice], [5, Fire, Water, Dragon], []),
        (Water, [4, 5, Fire], [Water, Grass, Dragon], []),
        (Grass, [4, 5, Water], [2, 3, 6, 8, Fire, Grass, Dragon], []),
        (Electric, [2, Water], [Grass, Electric, Dragon], [4]),
        (Psychic, [1, 3], [8, Psychic], [Dark]),
        (Ice, [2, 4, Grass, Dragon], [8, Fire, Water, Ice], []),
        (Dragon, [Dragon], [8], []),
        (Dark, [7, Psychic], [1, 8, Dark], []),
    ];

    /// <summary>How hard a move of <paramref name="attackType"/> hits a Pokémon of the given types: 0, 0.25, 0.5, 1, 2 or 4.</summary>
    public static double Effectiveness(int generation, int attackType, int defenderType1, int defenderType2)
    {
        var result = Against(generation, attackType, defenderType1);
        if (defenderType2 != defenderType1)
        {
            result *= Against(generation, attackType, defenderType2);
        }

        return result;
    }

    private static double Against(int generation, int attack, int defend)
    {
        if (attack is < 0 or > Dark || defend is < 0 or > Dark)
        {
            return 1;
        }

        // Gen 1 has no Dark or Steel. Its chart also differs from Gen 2's in four places: Ghost cannot hurt Psychic, Bug and Poison are
        // super effective on each other, and Ice is neutral against Fire.
        if (generation == 1)
        {
            if (attack is 8 or Dark || defend is 8 or Dark)
            {
                return 1;
            }

            switch (attack, defend)
            {
                case (7, Psychic):
                    return 0;
                case (6, 3) or (3, 6):
                    return 2;
                case (Ice, Fire):
                    return 1;
            }
        }

        var rule = Rules[attack];
        return rule.Zero.Contains(defend) ? 0 : rule.Double.Contains(defend) ? 2 : rule.Half.Contains(defend) ? 0.5 : 1;
    }

    /// <summary>Gen 1-3 split moves into physical and special by type alone: these are the special ones.</summary>
    public static bool IsSpecialType(int type) => type is >= Fire and <= Dark;

    /// <summary>The foe's or ally's two types in modern numbering (equal when it has one type). PKHeX's Gen 1 and Gen 2 tables use the old game numbering.</summary>
    public static (int Type1, int Type2) SpeciesTypes(int generation, int species)
    {
        var info = Info(generation, species);
        return info is null ? (0, 0) : (ModernType(generation, info.Type1), ModernType(generation, info.Type2));
    }

    internal static int ModernType(int generation, int type) => generation >= 3 ? type : type switch
    {
        <= 5 => type,
        7 => 6,
        8 => 7,
        9 => 8,
        >= 20 and <= 27 => type - 11,
        _ => 0,
    };

    private static PersonalInfo? Info(int generation, int species)
    {
        IPersonalTable table = generation switch { 1 => PersonalTable.RB, 2 => PersonalTable.C, _ => PersonalTable.E };
        var max = generation switch { 1 => 151, 2 => 251, _ => 386 };
        return species < 1 || species > max ? null : table[species];
    }

    /// <summary>V166-2: the last species number of a generation (Gen 1-7), 0 for anything else.</summary>
    public static int MaxSpecies(int generation) => generation switch
    {
        1 => 151,
        2 => 251,
        3 => 386,
        4 => 493,
        5 => 649,
        6 => 721,
        7 => 807,
        _ => 0,
    };

    // V166-2: the damage calculator's species tables for Gens 4-7 (HGSS, B2W2, AO, USUM; plans/V166-1.md). Gens 1-3 are Info's. Kept apart from
    // SpeciesTypes and EstimateStats, which other screens call for any later game and which only know types 0-16 (Gen 6+ tables hold Fairy, 17).
    // V166-RL: a form other than 0 (Alolan, Rotom, Wormadam, Giratina, Deoxys) reads its own table entry, so its own types and stats count.
    private static PersonalInfo? CalcInfo(int generation, int species, int form = 0)
    {
        IPersonalTable? table = generation switch { 3 => PersonalTable.E, 4 => PersonalTable.HGSS, 5 => PersonalTable.B2W2, 6 => PersonalTable.AO, 7 => PersonalTable.USUM, _ => null };
        if (table is null || form <= 0 || species < 1 || species > MaxSpecies(generation))
        {
            return generation <= 3 ? Info(generation, species) : table is null || species < 1 || species > MaxSpecies(generation) ? null : table[species];
        }

        return table.GetFormEntry((ushort)species, (byte)form);
    }

    /// <summary>V166-2: <see cref="SpeciesTypes"/> for the damage calculator, Gens 1-7; Gen 6-7 types can be Fairy (17, <see cref="TypeChart.Name"/>).</summary>
    public static (int Type1, int Type2) CalcSpeciesTypes(int generation, int species, int form = 0)
    {
        var info = CalcInfo(generation, species, form);
        return info is null ? (0, 0) : (ModernType(generation, info.Type1), ModernType(generation, info.Type2));
    }

    /// <summary>V166-2: <see cref="EstimateStats"/> for the damage calculator, Gens 1-7, each generation from its own table (Alakazam's Sp. Def 97 in Gen 5, 107 in Gen 6).</summary>
    public static BattleStats? CalcEstimateStats(int generation, int species, int level, int form = 0) =>
        CalcInfo(generation, species, form) is { } info ? Estimate(generation, info, level) : null;

    /// <summary>The stats a wild Pokémon of this species and level has, assuming middling genes (Gen 3 IV 15, Gen 1-2 DV 8), no training and a neutral nature.</summary>
    public static BattleStats? EstimateStats(int generation, int species, int level) =>
        Info(generation, species) is { } info ? Estimate(generation, info, level) : null;

    private static BattleStats Estimate(int generation, PersonalInfo info, int level)
    {
        int Stat(int b) => generation >= 3 ? (((2 * b) + 15) * level / 100) + 5 : (((b + 8) * 2) * level / 100) + 5;
        var hp = generation >= 3 ? (((2 * info.HP) + 15) * level / 100) + level + 10 : (((info.HP + 8) * 2) * level / 100) + level + 10;
        var spa = generation == 1 ? ((PersonalInfo1)info).SPC : info.SPA;
        var spd = generation == 1 ? spa : info.SPD;
        return new BattleStats(hp, hp, Stat(info.ATK), Stat(info.DEF), Stat(spa), Stat(spd), Stat(info.SPE));
    }

    /// <summary>The damage range of one move: the generation's formula with STAB and type effectiveness, no critical hit, lowest to highest random roll.</summary>
    public static (int Min, int Max) Damage(int generation, int level, int power, int attack, int defence, bool stab, double effectiveness)
    {
        if (power <= 0 || effectiveness <= 0 || defence <= 0)
        {
            return (0, 0);
        }

        if (generation >= 4)
        {
            var rolls = DamageRolls(generation, level, power, attack, defence, stab, effectiveness);
            return (rolls[0], rolls[^1]);
        }

        var damage = BaseDamage(level, power, attack, defence, stab, effectiveness);
        var low = generation >= 3 ? 85 : 217 * 100 / 255;
        return (Math.Max(1, damage * low / 100), Math.Max(1, damage));
    }

    private static int BaseDamage(int level, int power, int attack, int defence, bool stab, double effectiveness)
    {
        var damage = (((((2 * level) / 5) + 2) * power * attack / defence) / 50) + 2;
        if (stab)
        {
            damage = damage * 3 / 2;
        }

        return (int)(damage * effectiveness);
    }

    /// <summary>Task V111-5: the damage of every random roll, lowest first (Gen 3-7: 85 to 100 percent in 16 steps; Gen 1-2: 217 to 255 of 255 in 39 steps).
    /// Empty when the move cannot be sized. The highest roll equals the maximum of <see cref="Damage"/>.</summary>
    public static IReadOnlyList<int> DamageRolls(int generation, int level, int power, int attack, int defence, bool stab, double effectiveness)
    {
        if (power <= 0 || effectiveness <= 0 || defence <= 0)
        {
            return [];
        }

        // V166-2: Gens 4-7 apply the roll before STAB and type, each step floored; type is the combined multiplier, applied once (plans/V166-1.md).
        // Gen 5+ round x1.5 STAB half down, the same as a floor, so one order serves all four.
        if (generation >= 4)
        {
            var baseDamage = ((((2 * level / 5) + 2) * power * attack / defence) / 50) + 2;
            return [.. Enumerable.Range(85, 16).Select(r =>
            {
                var d = baseDamage * r / 100;
                d = stab ? d * 3 / 2 : d;
                return Math.Max(1, (int)(d * effectiveness));
            })];
        }

        var damage = BaseDamage(level, power, attack, defence, stab, effectiveness);
        return generation >= 3
            ? [.. Enumerable.Range(85, 16).Select(r => Math.Max(1, damage * r / 100))]
            : [.. Enumerable.Range(217, 39).Select(r => Math.Max(1, damage * r / 255))];
    }

    /// <summary>V167-2: <see cref="DamageRolls(int, int, int, int, int, bool, double)"/> with the abilities, items and critical hit the
    /// "Count abilities and items" box counts, Gens 4-7 (plans/V167-1.md "Modifier chain": Gens 5-7 4096-based, Gen 4 each step floored).
    /// Null modifiers, or Gens 1-3, give the plain rolls.</summary>
    public static IReadOnlyList<int> DamageRolls(int generation, int level, int power, int attack, int defence, bool stab, double effectiveness, DamageModifiers? modifiers)
    {
        if (modifiers is not { } m || generation < 4)
        {
            return DamageRolls(generation, level, power, attack, defence, stab, effectiveness);
        }

        if (power <= 0 || effectiveness <= 0 || defence <= 0)
        {
            return [];
        }

        // V168-2: the battle conditions sit in the V167 chain as plans/V168-1.md "Where each condition sits" (NEW steps there).
        var modern = generation >= 5;
        var screen = m.Screen && !m.Crit;
        power = m.Facade ? power * 2 : power;
        if (modern)
        {
            // V169-2: Sand Force chains with Technician on the power (plans/V169-1.md).
            // V170-2: the type item and Muscle Band / Wise Glasses chain after them (plans/V170-1.md).
            // V171-2: Solar Beam's weather halving and Knock Off's item boost come first in the chain (plans/V171-1.md).
            var powerChain = m.SolarHalf ? 2048 : 4096;
            powerChain = m.KnockOff ? Chain(powerChain, 6144) : powerChain;
            powerChain = m.Technician ? Chain(powerChain, 6144) : powerChain;
            powerChain = m.SandForce ? Chain(powerChain, 5325) : powerChain;
            powerChain = m.TypeItem ? Chain(powerChain, 4915) : powerChain;
            powerChain = m.PowerBand ? Chain(powerChain, 4505) : powerChain;

            // V172-2: a gem in the type item's place, x1.5 in Gen 5 and x1.3 from Gen 6 (plans/V172-1.md).
            powerChain = m.Gem ? Chain(powerChain, generation == 5 ? 6144 : 5325) : powerChain;
            power = powerChain == 4096 ? power : Mod(power, powerChain);
        }
        else
        {
            power = m.SolarHalf ? power / 2 : power;
            power = m.Technician ? power * 3 / 2 : power;
            power = m.TypeItem ? power * 12 / 10 : power;
            power = m.PowerBand ? power * 11 / 10 : power;

            // V172-2 FIX: Gen 4 Thick Fat halves the power after the items, not the attacker's stat (both sources; plans/V172-1.md).
            power = m.ThickFat ? power / 2 : power;
        }

        // A stage comes first, on the plain stat; a critical hit ignores the attacker's drop and keeps its rise, and (V169-2) ignores the
        // defender's rise and keeps its drop.
        attack = Staged(attack, m.Crit && m.Stage < 0 ? 0 : m.Stage);
        defence = Math.Max(1, Staged(defence, m.Crit && m.DefenderStage > 0 ? 0 : m.DefenderStage));

        if (modern)
        {
            var chain = 4096;
            chain = m.DoubleAttack ? Chain(chain, 8192) : chain;
            chain = m.Guts ? Chain(chain, 6144) : chain;
            chain = m.SolarPower ? Chain(chain, 6144) : chain;
            chain = m.FlowerGiftAttack ? Chain(chain, 6144) : chain;
            chain = m.Choice ? Chain(chain, 6144) : chain;

            // V172-2: Soul Dew (Gens 5-6) in Choice's place, then Light Ball / Thick Club / Deep Sea Tooth (plans/V172-1.md).
            chain = m.SoulDew ? Chain(chain, 6144) : chain;
            chain = m.StatDoubler ? Chain(chain, 8192) : chain;
            chain = m.ThickFat ? Chain(chain, 2048) : chain;
            attack = Mod(attack, chain);

            // V170-2: sandstorm is its own step first; Marvel Scale, Flower Gift, Eviolite and Assault Vest chain into one (plans/V170-1.md).
            defence = m.SandDefence ? Mod(defence, 6144) : defence;
            var defenceChain = m.MarvelScale ? 6144 : 4096;
            defenceChain = m.FlowerGiftDefence ? Chain(defenceChain, 6144) : defenceChain;
            defenceChain = m.Eviolite ? Chain(defenceChain, 6144) : defenceChain;
            defenceChain = m.AssaultVest ? Chain(defenceChain, 6144) : defenceChain;
            defenceChain = m.DefenderSoulDew ? Chain(defenceChain, 6144) : defenceChain;
            defenceChain = m.DefenderDoubler ? Chain(defenceChain, 8192) : defenceChain;
            defence = Mod(defence, defenceChain);
        }
        else
        {
            // Gen 4 Thick Fat is on the power (V172-2); Flower Gift and Solar Power come after Choice (pinned).
            attack = m.DoubleAttack ? attack * 2 : attack;
            attack = m.Guts ? attack * 3 / 2 : attack;
            attack = m.Choice ? attack * 3 / 2 : attack;
            attack = m.SoulDew ? attack * 3 / 2 : attack;
            attack = m.FlowerGiftAttack ? attack * 3 / 2 : attack;
            attack = m.SolarPower ? attack * 3 / 2 : attack;

            // V172-2: Light Ball / Thick Club / Deep Sea Tooth x2 as the last Attack step (Soul Dew sits in Choice's place above).
            attack = m.StatDoubler ? attack * 2 : attack;
            defence = m.MarvelScale ? defence * 3 / 2 : defence;
            defence = m.FlowerGiftDefence ? defence * 3 / 2 : defence;
            defence = m.DefenderSoulDew ? defence * 3 / 2 : defence;
            defence = m.DefenderDoubler ? defence * 2 : defence;
            defence = m.SandDefence ? defence * 3 / 2 : defence;
        }

        var baseDamage = (((2 * level / 5) + 2) * power * attack / defence) / 50;
        if (modern)
        {
            baseDamage += 2;
            baseDamage = m.Weather == 0 ? baseDamage : Mod(baseDamage, m.Weather > 0 ? 6144 : 2048);
        }
        else
        {
            // Gen 4: burn, screen, then weather, each floored, all before the +2 (moving any after it breaks reference rows).
            baseDamage = m.Burn ? baseDamage / 2 : baseDamage;
            baseDamage = screen ? baseDamage / 2 : baseDamage;
            baseDamage = m.Weather == 0 ? baseDamage : m.Weather > 0 ? baseDamage * 3 / 2 : baseDamage / 2;
            baseDamage += 2;
        }

        if (m.Crit)
        {
            baseDamage = generation >= 6 ? baseDamage * 3 / 2 : baseDamage * 2;
        }

        // Gen 4 Life Orb comes before the roll; Gens 5-7 chain it with Expert Belt after type.
        if (!modern && m.LifeOrb)
        {
            baseDamage = baseDamage * 13 / 10;
        }

        // V170-2: Multiscale, Filter / Solid Rock, Sniper (critical hit) and Tinted Lens sit after the screen in the final chain; Gen 4 floors
        // Filter then Tinted Lens after type.
        var filter = m.Filter && effectiveness > 1;
        var tinted = m.TintedLens && effectiveness < 1;
        var final = 4096;
        final = modern && screen ? Chain(final, 2048) : final;
        // V172-2: Shadow Shield in Multiscale's place, Prism Armor in Filter's (Gen 7 only, so never both with them).
        final = modern && (m.Multiscale || m.ShadowShield) ? Chain(final, 2048) : final;
        final = modern && (filter || (m.PrismArmor && effectiveness > 1)) ? Chain(final, 3072) : final;
        final = modern && m.Sniper && m.Crit ? Chain(final, 6144) : final;
        final = modern && tinted ? Chain(final, 8192) : final;
        final = modern && m.ExpertBelt && effectiveness > 1 ? Chain(final, 4915) : final;
        final = modern && m.LifeOrb ? Chain(final, 5324) : final;
        // V172-2 part 2c: the foe's resist berry is the last step (Gen 4 floored after Tinted Lens).
        final = modern && m.ResistBerry ? Chain(final, 2048) : final;
        return [.. Enumerable.Range(85, 16).Select(r =>
        {
            var d = baseDamage * r / 100;
            d = !stab ? d : m.Adaptability ? d * 2 : modern ? Mod(d, 6144) : d * 3 / 2;
            d = (int)(d * effectiveness);
            d = modern && m.Burn ? Mod(d, 2048) : d;
            d = generation == 5 && d == 0 ? 1 : d;
            d = !modern && filter ? d * 3 / 4 : d;
            d = !modern && tinted ? d * 2 : d;
            d = !modern && m.ResistBerry ? d / 2 : d;
            return Math.Max(1, modern ? Mod(d, final) : d);
        })];
    }

    // Gens 5-7 apply a 4096-based modifier with halves rounding down; two modifiers chain with halves rounding up.
    private static int Mod(int value, int modifier) => (int)((((long)value * modifier) + 2047) / 4096);

    private static int Chain(int a, int b) => ((a * b) + 2048) >> 12;

    private static int Staged(int stat, int stage) => stage == 0 ? stat : stage > 0 ? stat * (2 + stage) / 2 : stat * 2 / (2 - stage);

    /// <summary>V167-2: every ability the species can have in a Gen 4-7 game (two slots in Gen 4, plus the hidden one from Gen 5); empty for Gens 1-3.</summary>
    public static IReadOnlyList<int> CalcAbilitySlots(int generation, int species, int form = 0)
    {
        if (generation < 4)
        {
            return [];
        }

        return CalcInfo(generation, species, form) switch
        {
            IPersonalAbility12H h => [.. new int[] { h.Ability1, h.Ability2, h.AbilityH }.Where(a => a > 0)],
            IPersonalAbility12 a => [.. new int[] { a.Ability1, a.Ability2 }.Where(x => x > 0)],
            _ => [],
        };
    }

    /// <summary>Advice for the lead Pokémon <paramref name="mine"/> against a wild <paramref name="foe"/>; null when either is not believable for this generation.</summary>
    public static BattleAdvice? Advise(int generation, LivePartyMon mine, LiveFoe foe)
    {
        ArgumentNullException.ThrowIfNull(mine);
        ArgumentNullException.ThrowIfNull(foe);
        if (generation is < 1 or > 3 || Info(generation, foe.Species) is null || Info(generation, mine.Species) is null)
        {
            return null;
        }

        var (f1, f2) = SpeciesTypes(generation, foe.Species);
        var (m1, m2) = SpeciesTypes(generation, mine.Species);
        var estimated = foe.Stats is null;
        var foeStats = foe.Stats ?? EstimateStats(generation, foe.Species, foe.Level);
        var myStats = mine.Stats ?? EstimateStats(generation, mine.Species, mine.Level);
        if (foeStats is null || myStats is null)
        {
            return null;
        }

        var context = generation switch { 1 => EntityContext.Gen1, 2 => EntityContext.Gen2, _ => EntityContext.Gen3 };
        var moves = new List<BattleMoveAdvice>();
        for (var i = 0; i < mine.Moves.Length; i++)
        {
            var id = mine.Moves[i];
            var name = i < mine.MoveNames.Length ? mine.MoveNames[i] : "#" + id;
            var type = id is > 0 and < 65535 ? MoveInfo.GetType((ushort)id, context) : 0;
            var power = BattleMoves.Power(id, generation);
            var multiplier = Effectiveness(generation, type, f1, f2);
            var special = IsSpecialType(type);
            var (min, max) = Damage(
                generation,
                mine.Level,
                power,
                special ? myStats.SpA : myStats.Atk,
                special ? foeStats.SpD : foeStats.Def,
                type == m1 || type == m2,
                multiplier);
            var hp = Math.Max(1, foeStats.HpCurrent);
            moves.Add(new BattleMoveAdvice(name, TypeNames[type], power, multiplier, min, max, min * 100 / hp, max * 100 / hp, special));
        }

        var foeTypes = f1 == f2 ? TypeNames[f1] : TypeNames[f1] + "/" + TypeNames[f2];
        return new BattleAdvice(foe.SpeciesName, foe.Level, foeTypes, mine.SpeciesName, moves, estimated);
    }

    /// <summary>Task V181-RL: true when <paramref name="current"/> is advice the play report has not logged yet: there was none before, or it is for
    /// another Pokémon of yours (a switch or a faint). Only your Pokémon is compared, not the foe: same Pokémon of yours = not new, so the report gets one line
    /// per switch, not one per frame.</summary>
    public static bool IsNewAdvice(BattleAdvice? previous, BattleAdvice? current) =>
        current is not null && (previous is null || previous.AttackerName != current.AttackerName);

    /// <summary>The Pokémon out now: party slot <paramref name="activeSlot"/> (task V181-2, the slot the game says is out, plans/V181-1.md) when it is
    /// set, in the party, not fainted and not an egg; otherwise the first one that has not fainted (the game sends it out first).</summary>
    public static LivePartyMon? Lead(LiveSnapshot? snapshot, int? activeSlot = null) =>
        snapshot is null ? null : ActiveSlot(snapshot.Party, activeSlot) is var i and >= 0 ? snapshot.Party[i] : null;

    /// <summary>Task V181-2: the index of the Pokémon out now (rules of <see cref="Lead"/>), or -1 when nobody can be.</summary>
    private static int ActiveSlot(IReadOnlyList<LivePartyMon> party, int? activeSlot)
    {
        static bool Healthy(LivePartyMon m) => m.Hp > 0 && !m.Egg;
        if (activeSlot is { } s && s >= 0 && s < party.Count && Healthy(party[s]))
        {
            return s;
        }

        for (var i = 0; i < party.Count; i++)
        {
            if (Healthy(party[i]))
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>Task V180-2: the last generation whose trainer-battle foe read is proven live (Gen 2 Crystal and Gen 3 FireRed rivals, plans/V180-1.md).</summary>
    public const int SwitchAdviceLastGeneration = 3;

    /// <summary>Task V180-2: true for the generations switch advice runs in (1 to <see cref="SwitchAdviceLastGeneration"/>).</summary>
    public static bool SwitchAdviceGeneration(int generation) => generation is >= 1 and <= SwitchAdviceLastGeneration;

    /// <summary>Task V178-2 (plans/V178-1.md): scores each healthy non-lead member of <paramref name="party"/> by its best move against <paramref name="foe"/>
    /// (the <see cref="Advise"/> numbers, min plus max share of the foe's HP, each capped at a KO) and returns the best one; ties go to the earlier slot.
    /// Matchup numbers only, no prediction. Gens 1 to <see cref="SwitchAdviceLastGeneration"/> only (task V180-2: the generations whose trainer read is
    /// proven live, plans/V180-1.md); null when nobody else can switch in, or in a double battle (<paramref name="doubles"/>: two of the player's
    /// Pokémon are out and either can be hit, so one switch-in against one foe would mislead; the lead lines stay). Task V181-2: the Pokémon out
    /// is party slot <paramref name="activeSlot"/> by the <see cref="Lead"/> rules, and every other healthy member, earlier slots too, can switch in.</summary>
    public static SwitchAdvice? AdviseSwitch(int generation, IReadOnlyList<LivePartyMon> party, LiveFoe foe, bool doubles = false, int? activeSlot = null)
    {
        ArgumentNullException.ThrowIfNull(party);
        ArgumentNullException.ThrowIfNull(foe);
        var leadSlot = ActiveSlot(party, activeSlot);
        if (!SwitchAdviceGeneration(generation) || doubles || leadSlot < 0 || Advise(generation, party[leadSlot], foe) is not { } leadAdvice)
        {
            return null;
        }

        SwitchAdvice? best = null;
        var bestScore = -1;
        for (var i = 0; i < party.Count; i++)
        {
            var mon = party[i];
            if (i == leadSlot || mon.Hp <= 0 || mon.Egg || Advise(generation, mon, foe) is not { } advice)
            {
                continue;
            }

            var move = BestMove(advice.Moves);
            var score = Score(move);
            if (best is null || score > bestScore)
            {
                best = new SwitchAdvice(mon.SpeciesName, move, false);
                bestScore = score;
            }
        }

        return best is null ? null : best with { BetterThanLead = best.Best is not null && bestScore > Score(BestMove(leadAdvice.Moves)) };
    }

    private static BattleMoveAdvice? BestMove(IReadOnlyList<BattleMoveAdvice> moves)
    {
        BattleMoveAdvice? best = null;
        foreach (var m in moves.Where(m => m.Damages))
        {
            if (best is null || Score(m) > Score(best) || (Score(m) == Score(best) && m.Multiplier > best.Multiplier))
            {
                best = m;
            }
        }

        return best;
    }

    private static int Score(BattleMoveAdvice? m) => m is null ? -1 : Math.Min(m.MinPercent, 100) + Math.Min(m.MaxPercent, 100);
}

/// <summary>Turns <see cref="BattleAdvice"/> into the short text lines the Player draws (29 characters of the 8x8 font fit one panel column).</summary>
public static class BattleHelperPanelModel
{
    public const int MaxChars = 29;

    /// <summary>The panel lines for a battle: a title, the foe, then one line per move. <paramref name="advice"/> null means no battle with a readable foe is on.</summary>
    public static IReadOnlyList<string> Lines(BattleAdvice? advice) => Lines(advice, null);

    /// <summary>Task V178-2: <see cref="Lines(BattleAdvice?)"/> plus the switch advice after the move lines (<paramref name="swap"/> null: no switch line).</summary>
    public static IReadOnlyList<string> Lines(BattleAdvice? advice, SwitchAdvice? swap)
    {
        if (advice is null)
        {
            return ["BATTLE HELPER", "Waiting for a battle", "(link battles: not read)"];
        }

        var lines = new List<string>
        {
            "BATTLE HELPER",
            Fit($"{advice.FoeName} Lv{advice.FoeLevel}"),
            Fit(advice.FoeTypes),
            Fit($"{advice.AttackerName} moves:"),
        };
        foreach (var m in advice.Moves)
        {
            lines.Add(Fit(MoveLine(m)));
        }

        if (swap is not null)
        {
            lines.AddRange(SwitchLines(swap).Select(Fit));
        }

        if (advice.FoeStatsEstimated)
        {
            lines.Add("Damage is an estimate");
        }

        return lines;
    }

    /// <summary>"Surf x2 45-53%": the move, how effective it is and the damage as a share of the foe's HP.
    /// Task V180-2 part 2c: the move keeps its whole name ("Quick Attac" read as cut off on FireRed); only a name too long for the line is cut.</summary>
    public static string MoveLine(BattleMoveAdvice m)
    {
        string Line(string tail) => (m.Move.Length + tail.Length <= MaxChars ? m.Move : m.Move[..(MaxChars - tail.Length)]) + tail;
        if (m.Multiplier == 0)
        {
            return Line(" no effect");
        }

        if (!m.Damages)
        {
            return Line(" -");
        }

        var effect = m.Multiplier switch { 4 => "x4", 2 => "x2", 0.5 => "x1/2", 0.25 => "x1/4", _ => "x1" };
        var share = m.MinPercent >= 100 ? "KO" : m.MaxPercent >= 100 ? $"{m.MinPercent}%-KO" : $"{m.MinPercent}-{m.MaxPercent}%";
        return Line($" {effect} {share}");
    }

    /// <summary>Task V178-2: "Best switch-in: PIKACHU" and "Thunder Shock x2 about 45%", or "No better switch-in" when the lead hits at least as hard.
    /// The move keeps its whole name (2c: "Thunder Sho" read as cut off); only a name too long for the line is cut.</summary>
    public static IReadOnlyList<string> SwitchLines(SwitchAdvice swap)
    {
        ArgumentNullException.ThrowIfNull(swap);
        if (!swap.BetterThanLead || swap.Best is not { } m)
        {
            return ["No better switch-in"];
        }

        var effect = m.Multiplier switch { 4 => "x4", 2 => "x2", 0.5 => "x1/2", 0.25 => "x1/4", _ => "x1" };
        var share = m.MinPercent >= 100 ? "KO" : m.MaxPercent >= 100 ? "may KO" : $"about {(m.MinPercent + m.MaxPercent) / 2}%";
        var tail = $" {effect} {share}";
        var name = m.Move.Length + tail.Length <= MaxChars ? m.Move : m.Move[..(MaxChars - tail.Length)];
        return [$"Best switch-in: {swap.Name}", name + tail];
    }

    private static string Fit(string text) => text.Length <= MaxChars ? text : text[..MaxChars];
}
