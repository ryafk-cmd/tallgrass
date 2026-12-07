using PKHeX.Core;

namespace Tallgrass.Core;

/// <summary>Task V173-2 part 2a (plans/V173-1.md "Verdict"): the power of the Gen 4-7 moves whose power varies, worked out before the
/// damage chain so Technician and the items read it. Weight comes from PKHeX's personal tables in whole hectograms (Gens 4-5 from
/// B2W2, as HGSS holds no weights; Gen 6 AO; Gen 7 USUM; form-aware). A power the sources do not agree on is "not counted".</summary>
public static class MovePower
{
    public const int LowKick = 67, GrassKnot = 447, HeavySlam = 484, HeatCrash = 535, GyroBall = 360, StoredPower = 500, PowerTrip = 681,
        Return = 216, Frustration = 218, Eruption = 284, WaterSpout = 323;

    /// <summary>V174-2 (plans/V174-1.md "Verdict").</summary>
    public const int ElectroBall = 486, Punishment = 386, Flail = 175, Reversal = 179;

    public const int HeavyMetal = 134, LightMetal = 135, FloatStone = 539, ChoiceScarf = 287, IronBall = 278;

    /// <summary>The move's power varies and V173-2 works it out in this generation (Gens 4-7; Heavy Slam, Heat Crash and Stored Power from
    /// Gen 5, Power Trip in Gen 7). Gen 4 Gyro Ball is one: it is shown as not counted. V174-2: Punishment, Flail and Reversal (Gens 4-7),
    /// Electro Ball (Gens 5-7).</summary>
    public static bool Varies(int generation, int moveId) => generation is >= 4 and <= 7 && moveId switch
    {
        LowKick or GrassKnot or GyroBall or Return or Frustration or Eruption or WaterSpout or Punishment or Flail or Reversal => true,
        HeavySlam or HeatCrash or StoredPower or ElectroBall => generation >= 5,
        PowerTrip => generation >= 7,
        _ => false,
    };

    /// <summary>The species' weight in hectograms (Gen 4-7, form-aware), or 0 when the table has none. Spiky-eared Pichu has no weight of
    /// its own and weighs as Pichu.</summary>
    public static int SpeciesWeight(int generation, int species, int form = 0)
    {
        IPersonalTable? table = generation switch { 4 or 5 => PersonalTable.B2W2, 6 => PersonalTable.AO, 7 => PersonalTable.USUM, _ => null };
        if (table is null || species < 1 || species > BattleHelper.MaxSpecies(generation))
        {
            return 0;
        }

        var info = form > 0 && species != (int)PKHeX.Core.Species.Pichu ? table.GetFormEntry((ushort)species, (byte)form) : table[species];
        return info is IPersonalMisc misc ? misc.Weight : 0;
    }

    /// <summary>The weight a move reads: Heavy Metal doubles it, Light Metal and Float Stone halve it (truncated), at least 1 (Gens 5-7;
    /// Gen 4 has none of them). 0 when the species' weight is not known.</summary>
    public static int Weight(DamageCombatant side)
    {
        ArgumentNullException.ThrowIfNull(side);
        var weight = SpeciesWeight(side.Generation, side.Species, side.Form);
        if (weight <= 0 || side.Generation < 5)
        {
            return weight;
        }

        weight = side.Ability == HeavyMetal ? weight * 2 : side.Ability == LightMetal ? weight / 2 : weight;
        weight = side.Item == FloatStone ? weight / 2 : weight;
        return Math.Max(1, weight);
    }

    /// <summary>Low Kick and Grass Knot: the foe's weight in bands (>= 200.0 kg 120, 100.0 kg 100, 50.0 kg 80, 25.0 kg 60, 10.0 kg 40, else 20).</summary>
    public static int LowKickPower(int foeWeight) =>
        foeWeight >= 2000 ? 120 : foeWeight >= 1000 ? 100 : foeWeight >= 500 ? 80 : foeWeight >= 250 ? 60 : foeWeight >= 100 ? 40 : 20;

    /// <summary>Heavy Slam and Heat Crash: the user at least 5, 4, 3 or 2 times the foe's weight gives 120, 100, 80 or 60, else 40 (whole hectograms).</summary>
    public static int HeavySlamPower(int userWeight, int foeWeight) =>
        userWeight >= foeWeight * 5 ? 120 : userWeight >= foeWeight * 4 ? 100 : userWeight >= foeWeight * 3 ? 80 : userWeight >= foeWeight * 2 ? 60 : 40;

    /// <summary>V175-2: the Speed abilities (V176-2: Slush Rush doubles in hail in Gen 7 only, the one game that has it; plans/V176-1.md).</summary>
    public const int SwiftSwim = 33, Chlorophyll = 34, QuickFeet = 95, SandRush = 146, SlushRush = 202,
        Unburden = 84, SlowStart = 112, SurgeSurfer = 207;

    /// <summary>V175-2: Swift Swim in rain, Chlorophyll in sun, Sand Rush in a sandstorm (Gen 5+) or Slush Rush in hail (Gen 7) doubles the side's Speed; the weather is the
    /// effective one (none with Cloud Nine or Air Lock on either side).</summary>
    public static bool WeatherDoublesSpeed(int generation, int ability, BattleWeather weather) => (ability, weather) switch
    {
        (SwiftSwim, BattleWeather.Rain) or (Chlorophyll, BattleWeather.Sun) => true,
        (SandRush, BattleWeather.Sand) => generation >= 5,
        (SlushRush, BattleWeather.Hail) => generation >= 7,
        _ => false,
    };

    /// <summary>V175-2 (plans/V175-1.md "Speed formula", Gens 5-7): the stage on the plain Speed, floored; one 4096-based chain M = (M x m + 2048)
    /// >> 12 of Tailwind x2, the weather ability x2, Quick Feet x1.5 with any status, Choice Scarf x1.5 and Iron Ball x0.5, applied once
    /// rounding half down; then paralysis, floored, x25/100 in Gens 5-6 and x50/100 in Gen 7, skipped with Quick Feet.</summary>
    public static int FinalSpeed(int generation, int speed, int stage, int item, int ability, bool weatherDoubles, bool tailwind, bool paralysed, bool hasStatus)
    {
        stage = Math.Clamp(stage, -6, 6);
        speed = stage >= 0 ? speed * (2 + stage) / 2 : speed * 2 / (2 - stage);
        var m = 4096;
        foreach (var (on, by) in new[] { (tailwind, 8192), (weatherDoubles, 8192), (ability == QuickFeet && hasStatus, 6144), (item == ChoiceScarf, 6144), (item == IronBall, 2048) })
        {
            m = on ? ((m * by) + 2048) >> 12 : m;
        }

        speed = (int)((((long)speed * m) + 2047) >> 12);
        return paralysed && ability != QuickFeet ? speed * (generation >= 7 ? 50 : 25) / 100 : speed;
    }

    /// <summary>V175-2: both final Speeds as Gyro Ball and Electro Ball read them: the attacker's from its own item and the row's Speed stage,
    /// paralysis, burn and Tailwind; the foe's from "Foe holds", its Speed stage, paralysis, status problem and Tailwind.</summary>
    public static (int User, int Foe) Speeds(DamageCombatant attacker, DamageCombatant defender, BattleConditions? conditions)
    {
        ArgumentNullException.ThrowIfNull(attacker);
        ArgumentNullException.ThrowIfNull(defender);
        var c = conditions ?? BattleConditions.Clear;
        var generation = attacker.Generation;
        var weather = DamageCalc.WeatherIn(conditions, attacker, defender);
        return (FinalSpeed(generation, attacker.Stats.Spe, c.SpeedStage, attacker.Item, attacker.Ability, WeatherDoublesSpeed(generation, attacker.Ability, weather),
                c.Tailwind, c.Paralysed, c.Burned || c.Paralysed),
            FinalSpeed(generation, defender.Stats.Spe, c.DefenderSpeedStage, c.DefenderItem, defender.Ability, WeatherDoublesSpeed(generation, defender.Ability, weather),
                c.DefenderTailwind, c.DefenderParalysed, c.DefenderStatus || c.DefenderParalysed));
    }

    /// <summary>Gyro Ball, Gens 5-7: min(150, floor(25 x foe Speed / user Speed) + 1); a user Speed of 0 counts as 1 in Gen 5 and gives 1 in Gen 7.
    /// Null (not counted) in Gen 4 and for a Gen 6 user Speed of 0, where the sources differ.</summary>
    public static int? GyroBallPower(int generation, int userSpeed, int foeSpeed)
    {
        if (generation < 5 || (generation == 6 && userSpeed <= 0))
        {
            return null;
        }

        return generation >= 7 && userSpeed <= 0 ? 1 : Math.Min(150, (25 * foeSpeed / Math.Max(1, userSpeed)) + 1);
    }

    /// <summary>Stored Power and Power Trip: 20 + 20 x the sum of the user's positive stages.</summary>
    public static int StoredPowerPower(int positiveStages) => 20 + (20 * Math.Max(0, positiveStages));

    /// <summary>Return: max(1, floor(friendship x 10 / 25)); Frustration reads 255 - friendship.</summary>
    public static int ReturnPower(int friendship, bool frustration = false) =>
        Math.Max(1, (frustration ? 255 - friendship : friendship) * 10 / 25);

    /// <summary>Eruption and Water Spout: max(1, floor(150 x HP / max HP)).</summary>
    public static int EruptionPower(int hp, int maxHp) => Math.Max(1, 150 * hp / Math.Max(1, maxHp));

    /// <summary>V174-2: Electro Ball, Gens 5-7: r = floor(user Speed / foe Speed) gives 40 (0), 60 (1), 80 (2), 120 (3) or 150 (4 and up).
    /// Null (not counted) before Gen 5 and when either Speed is below 1 (the sources differ in Gen 6; a reader gap elsewhere).</summary>
    public static int? ElectroBallPower(int generation, int userSpeed, int foeSpeed)
    {
        if (generation < 5 || userSpeed < 1 || foeSpeed < 1)
        {
            return null;
        }

        var r = userSpeed / foeSpeed;
        return r >= 4 ? 150 : r == 3 ? 120 : r == 2 ? 80 : r == 1 ? 60 : 40;
    }

    /// <summary>V174-2: Punishment: min(200, 60 + 20 x the foe's positive stages).</summary>
    public static int PunishmentPower(int positiveStages) => Math.Min(200, 60 + (20 * Math.Max(0, positiveStages)));

    /// <summary>V174-2: Flail and Reversal: r = max(1, floor(S x HP / max HP)), S = 64 in Gen 4 and 48 in Gens 5-7, in six bands from 200
    /// (r 1) to 20. Null (not counted) when the user has no HP left.</summary>
    public static int? FlailPower(int generation, int hp, int maxHp)
    {
        if (hp < 1)
        {
            return null;
        }

        var r = Math.Max(1, (generation == 4 ? 64 : 48) * hp / Math.Max(1, maxHp));
        return generation == 4
            ? (r <= 1 ? 200 : r <= 5 ? 150 : r <= 12 ? 100 : r <= 21 ? 80 : r <= 42 ? 40 : 20)
            : (r <= 1 ? 200 : r <= 4 ? 150 : r <= 9 ? 100 : r <= 16 ? 80 : r <= 32 ? 40 : 20);
    }

    /// <summary>The power of <paramref name="moveId"/> for this attacker and defender, or 0 with the reason it is not counted.
    /// <paramref name="positiveStages"/> is the sum of the user's positive stages (Stored Power, Power Trip); <paramref name="foePositiveStages"/>
    /// the foe's (Punishment: the picked Def stage when positive). V175-2: Gyro Ball and Electro Ball read both final Speeds (<see cref="Speeds"/>).</summary>
    public static (int Power, string NotCounted) For(DamageCombatant attacker, DamageCombatant defender, int moveId, int positiveStages, int foePositiveStages = 0,
        BattleConditions? conditions = null)
    {
        ArgumentNullException.ThrowIfNull(attacker);
        ArgumentNullException.ThrowIfNull(defender);
        var generation = attacker.Generation;
        if (moveId is LowKick or GrassKnot or HeavySlam or HeatCrash)
        {
            if (DamageCalc.BreaksAbilities(attacker) && defender.Ability is HeavyMetal or LightMetal)
            {
                return (0, $"{GameInfo.Strings.abilitylist[attacker.Ability]} against {defender.Name}'s {GameInfo.Strings.abilitylist[defender.Ability]}: not counted");
            }

            var foe = Weight(defender);
            var user = Weight(attacker);
            return foe <= 0 || (user <= 0 && moveId is HeavySlam or HeatCrash) ? (0, "weight not known")
                : (moveId is LowKick or GrassKnot ? LowKickPower(foe) : HeavySlamPower(user, foe), "");
        }

        var (userSpeed, foeSpeed) = moveId is GyroBall or ElectroBall ? Speeds(attacker, defender, conditions) : (0, 0);
        return moveId switch
        {
            GyroBall => GyroBallPower(generation, userSpeed, foeSpeed) is { } p ? (p, "")
                : (0, generation == 4 ? "Gen 4 Gyro Ball: sources differ" : "Gyro Ball at your Speed 0 in Gen 6: not counted"),
            StoredPower or PowerTrip => (StoredPowerPower(positiveStages), ""),
            Return or Frustration => attacker.Friendship < 0 ? (0, "friendship not known") : (ReturnPower(attacker.Friendship, moveId == Frustration), ""),
            Eruption or WaterSpout => (EruptionPower(attacker.Stats.HpCurrent, attacker.Stats.HpMax), ""),
            ElectroBall => ElectroBallPower(generation, userSpeed, foeSpeed) is { } e ? (e, "")
                : (0, "Electro Ball at a Speed of 0: not counted"),
            Punishment => PunishmentWithSimpleOrUnaware(attacker, defender) is { Length: > 0 } why ? (0, why) : (PunishmentPower(foePositiveStages), ""),
            Flail or Reversal => FlailPower(generation, attacker.Stats.HpCurrent, attacker.Stats.HpMax) is { } f ? (f, "")
                : (0, $"{GameInfo.Strings.movelist[moveId]} at 0 HP: not counted"),
            _ => (0, ""),
        };
    }

    /// <summary>V174-2 (plans/V174-1.md "Not counted"): Punishment is not counted when either side has Simple or the attacker has Unaware
    /// (no reference row checks how they touch the counted stages); the reason names the ability, or "" when neither applies.</summary>
    private static string PunishmentWithSimpleOrUnaware(DamageCombatant attacker, DamageCombatant defender)
    {
        var side = attacker.Ability is DamageCalc.Simple or DamageCalc.Unaware ? attacker : defender.Ability == DamageCalc.Simple ? defender : null;
        return side is null ? "" : $"Punishment with {side.Name}'s {GameInfo.Strings.abilitylist[side.Ability]}: not counted";
    }
}
