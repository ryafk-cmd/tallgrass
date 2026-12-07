using PKHeX.Core;

namespace Tallgrass.Core;

/// <summary>Task V111-5: one side of the damage calculator: a Pokemon from the pool (real stats and moves) or a species at a level
/// (middling estimated stats, no moves). Gen 1-7 (V166-2 added Gens 4-7).</summary>
public sealed record DamageCombatant(int Generation, int Species, string Name, int Level, int Type1, int Type2, BattleStats Stats,
    int[] Moves, string[] MoveNames, bool StatsEstimated)
{
    public string Types => Type1 == Type2 ? TypeChart.Name(Type1) : TypeChart.Name(Type1) + "/" + TypeChart.Name(Type2);

    public string Label => $"{Name} Lv{Level} ({Types}; {(StatsEstimated ? "estimated stats" : "its own stats")})";

    /// <summary>V167-2: the ability (PKHeX id, 0 = not known): a pool Pokémon's own from Gen 4, a species' only when every slot holds it.</summary>
    public int Ability { get; init; }

    /// <summary>V167-2: the held item (PKHeX id, 0 = none): a pool Pokémon's own from Gen 4; a species picked by name holds none.</summary>
    public int Item { get; init; }

    /// <summary>V172-2: a pool Pokémon's form (Griseous Orb needs Origin Giratina, form 1; Thick Club fits Alolan Marowak, form 1, in Gen 7).</summary>
    public int Form { get; init; }

    /// <summary>V173-2: a pool Pokémon's friendship (Return, Frustration), Gens 4-7; -1 when not known (a species picked by name).</summary>
    public int Friendship { get; init; } = -1;

    /// <summary>V167-2: for a species picked by name, every ability it can have (empty for a pool Pokémon).</summary>
    public IReadOnlyList<int> AbilitySlots { get; init; } = [];

    /// <summary>V167-2: "Ability Huge Power, holds Choice Band." for a Gen 4-7 side, or "" when neither is known.</summary>
    public string AbilityItemText => Describe(withItem: true);

    /// <summary>V167-RL: "Ability Levitate." for a defender: its item is never counted, so the card does not name it.</summary>
    public string AbilityText => Describe(withItem: false);

    private string Describe(bool withItem)
    {
        var strings = GameInfo.Strings;
        var parts = new List<string>();
        if (Ability > 0 && Ability < strings.abilitylist.Length)
        {
            parts.Add("ability " + strings.abilitylist[Ability]);
        }

        if (withItem && Item > 0 && Item < strings.itemlist.Length)
        {
            parts.Add("holds " + strings.itemlist[Item]);
        }

        return parts.Count == 0 ? "" : char.ToUpperInvariant(parts[0][0]) + string.Join(", ", parts)[1..] + ".";
    }
}

/// <summary>V167-2: what the "Count abilities and items" box adds to one Gen 4-7 move, each flag already checked for that move (Choice Band
/// only on a physical move, Technician only at power 60 or less, Thick Fat only on Fire and Ice). plans/V167-1.md "Verdict".
/// V168-2 adds the "Battle conditions" row, each flag already checked for the move as well: <see cref="Burn"/> only on a physical move of
/// an attacker that can be burned and not Guts, nor Facade from Gen 6; <see cref="Screen"/> only the matching Reflect or Light Screen;
/// <see cref="Weather"/> +1 boosts (sun Fire, rain Water), -1 weakens (sun Water, rain Fire); <see cref="SandDefence"/> a special move
/// against a Rock-type defender. A critical hit drops the screen and a negative <see cref="Stage"/> by itself. plans/V168-1.md.</summary>
public sealed record DamageModifiers(bool Technician = false, bool DoubleAttack = false, bool Choice = false, bool ThickFat = false,
    bool Adaptability = false, bool LifeOrb = false, bool ExpertBelt = false, bool Crit = false)
{
    public bool Guts { get; init; }

    public bool Facade { get; init; }

    public bool Burn { get; init; }

    public bool Screen { get; init; }

    public int Weather { get; init; }

    public bool SandDefence { get; init; }

    public int Stage { get; init; }

    /// <summary>V169-2: the defender's stage on the stat the move hits, already zeroed for Unaware and doubled for Gen 4 Simple; a critical
    /// hit drops a rise by itself. plans/V169-1.md.</summary>
    public int DefenderStage { get; init; }

    public bool SolarPower { get; init; }

    public bool FlowerGiftAttack { get; init; }

    public bool FlowerGiftDefence { get; init; }

    public bool MarvelScale { get; init; }

    public bool SandForce { get; init; }

    /// <summary>V170-2: the attacker's type item, plate or incense matches the move's type (x1.2 on the power). plans/V170-1.md.</summary>
    public bool TypeItem { get; init; }

    /// <summary>V170-2: Muscle Band on a physical move or Wise Glasses on a special one (x1.1 on the power).</summary>
    public bool PowerBand { get; init; }

    /// <summary>V170-2: the defender's Eviolite (Gens 5-7, a species that can still evolve) and Assault Vest (Gens 6-7, special moves).</summary>
    public bool Eviolite { get; init; }

    public bool AssaultVest { get; init; }

    /// <summary>V170-2: Sniper (Gens 5-7; read only on a critical hit), Tinted Lens (a not very effective move), the defender's Filter or
    /// Solid Rock (a super effective move) and Multiscale (Gens 5-7, the defender at full HP).</summary>
    public bool Sniper { get; init; }

    public bool TintedLens { get; init; }

    public bool Filter { get; init; }

    public bool Multiscale { get; init; }

    /// <summary>V171-2: Solar Beam or Solar Blade in rain, sand or hail (V176-2) (half power) and Knock Off against a foe holding an item (Gens 6-7, x1.5),
    /// first in the power chain. plans/V171-1.md.</summary>
    public bool SolarHalf { get; init; }

    public bool KnockOff { get; init; }

    /// <summary>V172-2: the defender's Prism Armor (Gen 7, a super effective move; Filter's place) and Shadow Shield (Gen 7, the defender at
    /// full HP; Multiscale's place). plans/V172-1.md.</summary>
    public bool PrismArmor { get; init; }

    public bool ShadowShield { get; init; }

    /// <summary>V172-2 (plans/V172-1.md "Where each rule sits"): the attacker's gem of the move's type (Gens 5-7, first hit; the type item's
    /// place), Soul Dew on Sp. Atk (Gens 4-6, Latias / Latios; Choice's place) and Light Ball, Thick Club or Deep Sea Tooth (x2, after Soul
    /// Dew; Gen 4 the last Attack step). The orbs and Gen 7 Soul Dew are <see cref="TypeItem"/> (x1.2 in the same place).</summary>
    public bool Gem { get; init; }

    public bool SoulDew { get; init; }

    public bool StatDoubler { get; init; }

    /// <summary>V172-2 part 2c: the defender's Soul Dew on Sp. Def (Gens 4-6, Latias / Latios; after Assault Vest, Gen 4 after Flower Gift), its
    /// Deep Sea Scale (Clamperl, Sp. Def) or Metal Powder (Ditto, Defence) x2 after it, and its resist berry (x0.5 last in the final chain,
    /// Gen 4 floored last).</summary>
    public bool DefenderSoulDew { get; init; }

    public bool DefenderDoubler { get; init; }

    public bool ResistBerry { get; init; }
}

/// <summary>V168-2: the weather the "Battle conditions" row can set. V176-2: hail (Gens 4-7) changes Weather Ball and the Solar moves only
/// (plans/V176-1.md), and Slush Rush's Speed in Gen 7.</summary>
public enum BattleWeather
{
    None,
    Sun,
    Rain,
    Sand,
    Hail,
}

/// <summary>V168-2: what the player set on the calculator's "Battle conditions" row (Gens 4-7): weather, the attacker burned, Reflect or
/// Light Screen on the defender's side, and the attacker's stage on the stat the move uses, -6 to +6. V169-2: the defender's stage on the
/// stat the move hits, -6 to +6, and whether the defender has a status problem (only Marvel Scale reads it). V170-2: the "Foe holds" pick
/// (<see cref="DefenderItem"/> 0, Eviolite or Assault Vest) and "Foe at full HP" (only Multiscale and, V172-2, Shadow Shield read it) sit under the "Count abilities and
/// items" box, so they count only with the box on and leave <see cref="IsClear"/> as it is. V175-2 (plans/V175-1.md "Inputs V175-2 adds"):
/// both sides' Speed stage, paralysis and Tailwind, read only by Gyro Ball and Electro Ball (<see cref="MovePower.Speeds"/>).</summary>
public sealed record BattleConditions(BattleWeather Weather = BattleWeather.None, bool Burned = false, bool Reflect = false, bool LightScreen = false, int Stage = 0,
    int DefenderStage = 0, bool DefenderStatus = false, int DefenderItem = 0, bool DefenderFullHp = true, int SpeedStage = 0, int DefenderSpeedStage = 0,
    bool Paralysed = false, bool DefenderParalysed = false, bool Tailwind = false, bool DefenderTailwind = false)
{
    public static BattleConditions Clear { get; } = new();

    /// <summary>The stage held to -6..+6.</summary>
    public int Stage { get; init => field = Math.Clamp(value, -6, 6); } = Math.Clamp(Stage, -6, 6);

    /// <summary>V169-2: the defender's stage held to -6..+6.</summary>
    public int DefenderStage { get; init => field = Math.Clamp(value, -6, 6); } = Math.Clamp(DefenderStage, -6, 6);

    /// <summary>V175-2: the attacker's Speed stage held to -6..+6.</summary>
    public int SpeedStage { get; init => field = Math.Clamp(value, -6, 6); } = Math.Clamp(SpeedStage, -6, 6);

    /// <summary>V175-2: the defender's Speed stage held to -6..+6.</summary>
    public int DefenderSpeedStage { get; init => field = Math.Clamp(value, -6, 6); } = Math.Clamp(DefenderSpeedStage, -6, 6);

    public bool IsClear => this with { DefenderItem = 0, DefenderFullHp = true } == Clear;
}

/// <summary>One move's damage against the other side: lowest and highest roll, as a share of the defender's full HP, and the chance to KO.</summary>
public sealed record DamageResult(string Move, string TypeName, int Power, double Multiplier, int Min, int Max, int MinPercent, int MaxPercent,
    int KoRolls, int TotalRolls, string Text)
{
    public bool Damages => Max > 0;

    /// <summary>V166-2: every damage roll, lowest first (16 from Gen 3, 39 in Gens 1-2); empty when the move does no damage.</summary>
    public IReadOnlyList<int> Rolls { get; init; } = [];

    /// <summary>Share of the random rolls that reach the defender's HP in one hit, 0 to 100.</summary>
    public int KoPercent => TotalRolls == 0 ? 0 : KoRolls * 100 / TotalRolls;

    /// <summary>V167-2: the 16 critical-hit rolls when abilities and items are counted (Gen 4-7), else empty.</summary>
    public IReadOnlyList<int> CritRolls { get; init; } = [];

    /// <summary>V167-2: "Critical hit: 729-858 damage, ..." or "".</summary>
    public string CritText { get; init; } = "";

    /// <summary>V167-2: the abilities and items that changed this move's numbers, for example "Huge Power", "Choice Band", "Snorlax's Thick Fat".</summary>
    public IReadOnlyList<string> Counted { get; init; } = [];

    /// <summary>V170-2: a held item left out of this move only, for example "Sharp Beak is not counted with Technician in Gen 4 at power 35."</summary>
    public string NotCounted { get; init; } = "";

    /// <summary>V167-2: the result as card lines: <see cref="Text"/>, then the critical hit and "Counted: ..." when there are any.
    /// V170-2: then <see cref="NotCounted"/>.</summary>
    public IEnumerable<string> Lines
    {
        get
        {
            yield return Text;
            if (CritText.Length > 0)
            {
                yield return CritText;
            }

            if (Counted.Count > 0)
            {
                yield return "Counted: " + string.Join(", ", Counted) + ".";
            }

            if (NotCounted.Length > 0)
            {
                yield return NotCounted;
            }
        }
    }
}

/// <summary>V165-1: a move picked by name for the calculator's "Try a move" row. <see cref="Power"/> is the generation's own move table
/// value (<see cref="MoveStats"/>), null for status, variable-power and fixed-damage moves. V166-2: <see cref="Status"/> marks a Gen 4-7 status
/// move, which does no damage whatever power is typed (from Gen 4 each move is physical, special or status; Gens 1-3 split by type).</summary>
public sealed record PickedMove(int Id, string Name, int Generation, int? Power, bool Status = false)
{
    /// <summary>"Power 95 from the Gen 3 move table." or why there is none.</summary>
    public string PowerNote => Power is { } power ? $"Power {power} from the Gen {Generation} move table." + (Id == DamageCalc.WeatherBall && Generation >= 4 ? $" (Fire {power * 2} in sun)" : "")
        : Status ? $"{Name} is a status move in Gen {Generation}: it does no damage."
        : $"{Name} has no set power in Gen {Generation} (a status move, or its power varies); type a power to try it.";
}

public static class DamageCalc
{
    public const string Estimate = "An estimate: no critical hits, abilities, items, weather or stat changes, and a multi-hit move counts one hit.";

    /// <summary>V166-2: added after <see cref="Estimate"/> when the calculator compares Gen 7 Pokémon.</summary>
    public const string Gen7Note = "Z-moves and Mega forms are not counted.";

    public const string Unsupported = "The damage calculator covers Pokémon from Gen 1-7. Later generations are not included.";

    /// <summary>The highest generation the calculator sizes.</summary>
    public const int MaxGeneration = 7;

    /// <summary>V167-2: <see cref="Estimate"/> when the "Count abilities and items" box is on and the Pokémon are Gen 4-7.</summary>
    public const string EstimateCounted = "An estimate: counts the abilities and items named under each move, and shows a critical hit; no weather or stat changes set, and a multi-hit move counts one hit. Mold Breaker-type abilities count only when the attacker's ability is known; Gravity is not counted.";

    /// <summary>V167-2: the card line when a Gen 4 attacker holds an Expert Belt (the two sources differ by 1 on 7 of 16 rolls; plans/V167-1.md).</summary>
    public const string Gen4ExpertBelt = "Expert Belt is not counted in Gen 4.";

    /// <summary>V167-2: PKHeX ability and item ids the box counts (GameInfo.Strings "en"; tools/damage-calc/pkhex-abilities-out.txt).</summary>
    public const int Adaptability = 91, HugePower = 37, PurePower = 74, Technician = 101, Levitate = 26, ThickFat = 47;

    /// <summary>V167-RL: Thousand Arrows (Gen 7) hits a Levitate holder, so Levitate does not stop it.</summary>
    public const int ThousandArrows = 614;

    public const int LifeOrb = 270, ChoiceBand = 220, ChoiceSpecs = 297, ExpertBelt = 268;

    /// <summary>V168-2: Guts and Water Veil (abilities) and Facade (a move) change what a burn does (plans/V168-1.md).</summary>
    public const int Guts = 62, WaterVeil = 41, Facade = 263;

    /// <summary>V169-2: the abilities the "Battle conditions" row reads for stages and weather (plans/V169-1.md "Verdict"), and Cherrim, the
    /// only Flower Gift species.</summary>
    public const int Unaware = 109, Simple = 86, SolarPower = 94, MarvelScale = 63, FlowerGift = 122, SandForce = 159, CloudNine = 13, AirLock = 76, Cherrim = 421;

    /// <summary>V170-2: the abilities and items plans/V170-1.md "Verdict" counts (PKHeX ids; the item ids equal Showdown's item numbers).</summary>
    public const int Sniper = 97, TintedLens = 110, Filter = 111, SolidRock = 116, Multiscale = 136;

    public const int MuscleBand = 266, WiseGlasses = 267, Eviolite = 538, AssaultVest = 640;

    /// <summary>V172-2: Mold Breaker (Gens 4-7), Teravolt and Turboblaze (Gens 5-7) on the attacker, Shadow Shield and Prism Armor (Gen 7) on the
    /// defender (plans/V172-1.md "Verdict").</summary>
    public const int MoldBreaker = 104, Turboblaze = 163, Teravolt = 164, ShadowShield = 231, PrismArmor = 232;

    /// <summary>V171-2: the moves plans/V171-1.md "Verdict" counts (PKHeX move ids).</summary>
    public const int WeatherBall = 311, SolarBeam = 76, SolarBlade = 669, Psyshock = 473, Psystrike = 540, SecretSword = 548, FoulPlay = 492,
        ChipAway = 498, SacredSword = 533, DarkestLariat = 663, KnockOff = 282, Acrobatics = 512;

    /// <summary>V171-2: the card lines for what a move's rule cannot count (plans/V171-1.md "Not counted").</summary>
    public const string AcrobaticsNotCounted = "Acrobatics doubles with no item: not counted.";

    public const string KnockOffNotCounted = "Knock Off x1.5 if the foe holds an item: not counted.";

    /// <summary>Named when the row sets the user's Attack stage: Foul Play reads the foe's stage instead, which has no pick.</summary>
    public const string FoulPlayNotCounted = "Foul Play uses the foe's Attack stage, not yours: not counted.";

    /// <summary>V174-2: Punishment counts only the picked Def stage (plans/V174-1.md "Not counted").</summary>
    public const string PunishmentNotCounted = "Punishment uses the foe's picked Def stage: its other stat boosts not counted.";

    /// <summary>V175-2 part 2c: named on a Ground move's "no effect" line when the foe's picked Iron Ball would ground it (plans/V175-1.md "Inputs").</summary>
    public const string IronBallGroundNotCounted = "Foe Iron Ball lets Ground moves hit it: not counted.";

    /// <summary>V175-2 (plans/V175-1.md "Not counted"): Gyro Ball and Electro Ball read both final Speeds; the line names only what this pair
    /// leaves out (Unburden, Slow Start or Surge Surfer on either side, Quick Feet from poison on the user), or "" when nothing applies.</summary>
    public static string SpeedMoveNotCounted(string moveName, DamageCombatant attacker, DamageCombatant defender, BattleConditions? conditions)
    {
        ArgumentNullException.ThrowIfNull(attacker);
        ArgumentNullException.ThrowIfNull(defender);
        var left = new List<string>();
        foreach (var ability in new[] { MovePower.Unburden, MovePower.SlowStart, MovePower.SurgeSurfer })
        {
            if (attacker.Ability == ability || defender.Ability == ability)
            {
                left.Add(GameInfo.Strings.abilitylist[ability]);
            }
        }

        if (attacker.Ability == MovePower.QuickFeet && conditions is not { Burned: true } and not { Paralysed: true })
        {
            left.Add(GameInfo.Strings.abilitylist[MovePower.QuickFeet] + " from poison");
        }

        return left.Count == 0 ? ""
            : $"{moveName} uses both Speeds with stages, paralysis, Tailwind, items and abilities: "
              + (left.Count == 1 ? left[0] : string.Join(", ", left.Take(left.Count - 1)) + " and " + left[^1]) + " not counted.";
    }

    /// <summary>V170-2: the type-boosting items, plates and incenses (x1.2 to moves of their type), item id to PKHeX type id
    /// (tools/damage-calc/item-table.js; Pixie Plate from Gen 6).</summary>
    public static IReadOnlyDictionary<int, int> TypeItems { get; } = new Dictionary<int, int>
    {
        [241] = 1, [240] = 16, [249] = 9, [250] = 15, [238] = 5, [242] = 12, [233] = 8, [239] = 11, [243] = 10, [246] = 14,
        [245] = 3, [244] = 2, [251] = 0, [222] = 6, [237] = 4, [247] = 7, [248] = 13,
        [314] = 13, [315] = 5, [318] = 11, [254] = 10, [317] = 10,
        [298] = 9, [299] = 10, [300] = 12, [301] = 11, [302] = 14, [303] = 1, [304] = 3, [305] = 4, [306] = 2, [307] = 13,
        [308] = 6, [309] = 5, [310] = 7, [311] = 15, [312] = 16, [313] = 8, [644] = 17,
    };

    /// <summary>V172-2: the attacker items plans/V172-1.md "Verdict" counts (PKHeX ids; names checked against GameInfo.Strings.itemlist by the
    /// tests) and the species they fit.</summary>
    public const int AdamantOrb = 135, LustrousOrb = 136, GriseousOrb = 112, SoulDew = 225, LightBall = 236, ThickClub = 258, DeepSeaTooth = 226, Metronome = 277;

    public const int Pikachu = 25, Cubone = 104, Marowak = 105, Clamperl = 366, Latias = 380, Latios = 381, Dialga = 483, Palkia = 484, Giratina = 487;

    /// <summary>V172-2: the gems (Gens 5-7; Fairy Gem from Gen 6), item id to PKHeX type id (plans/V172-1.md "Data").</summary>
    public static IReadOnlyDictionary<int, int> Gems { get; } = new Dictionary<int, int>
    {
        [548] = 9, [549] = 10, [550] = 12, [551] = 11, [552] = 14, [553] = 1, [554] = 3, [555] = 4, [556] = 2, [557] = 13,
        [558] = 6, [559] = 5, [560] = 7, [561] = 15, [562] = 16, [563] = 8, [564] = 0, [715] = 17,
    };

    /// <summary>V172-2 part 2c: the defender items the "Foe holds" pick adds (plans/V172-1.md "Verdict"); <see cref="ResistBerry"/> is the pick's
    /// "Resist berry", which counts whichever berry fits the move.</summary>
    public const int DeepSeaScale = 227, MetalPowder = 257, Ditto = 132, ResistBerry = -1;

    /// <summary>V172-2 part 2c: the resist berries, item id to PKHeX type id (Chilan Berry: Normal; Roseli Berry: Fairy, from Gen 6).</summary>
    public static IReadOnlyDictionary<int, int> Berries { get; } = new Dictionary<int, int>
    {
        [184] = 9, [185] = 10, [186] = 12, [187] = 11, [188] = 14, [189] = 1, [190] = 3, [191] = 4, [192] = 2, [193] = 13,
        [194] = 6, [195] = 5, [196] = 7, [197] = 15, [198] = 16, [199] = 8, [200] = 0, [686] = 17,
    };

    /// <summary>V170-2: the card line for a Gen 4 Sniper attacker (the two sources disagree on its critical hit; plans/V170-1.md).</summary>
    public const string Gen4Sniper = "Sniper is not counted in Gen 4.";

    /// <summary>V168-2: <see cref="Estimate"/> when the "Battle conditions" row has something set (Gen 4-7), the box off.
    /// V169-2: the defender's stage is set on the row now, so the text no longer says it is not counted.</summary>
    public const string EstimateConditions = "An estimate: counts the battle conditions you set and the abilities named under each move; no critical hits or items, and a multi-hit move counts one hit.";

    /// <summary>V168-2: <see cref="EstimateCounted"/> when the "Battle conditions" row has something set as well.</summary>
    public const string EstimateCountedConditions = "An estimate: counts the abilities and items named under each move and the battle conditions you set that apply to the move, and shows a critical hit; a multi-hit move counts one hit. Mold Breaker-type abilities count only when the attacker's ability is known; Gravity is not counted.";

    /// <summary>V168-2: the card line when the row burns a Fire-type attacker.</summary>
    public const string CannotBeBurned = "Fire-type Pokémon cannot be burned.";

    private const int Ground = 4, Rock = 5, Ghost = 7, Steel = 8, Fire = 9, Water = 10, Psychic = 13, Ice = 14, Dragon = 15;

    /// <summary>The note under the calculator for a generation: <see cref="Estimate"/>, plus <see cref="Gen7Note"/> for Gen 7. V167-2: with
    /// <paramref name="counting"/> (the box on) Gens 4-7 say what is counted; Gens 1-3 keep today's text. V168-2: with battle
    /// <paramref name="conditions"/> set, Gens 4-7 say those are counted too.</summary>
    public static string EstimateFor(int generation, bool counting = false, BattleConditions? conditions = null)
    {
        var set = generation >= 4 && conditions is { IsClear: false };
        var estimate = generation < 4 ? Estimate
            : counting ? (set ? EstimateCountedConditions : EstimateCounted)
            : set ? EstimateConditions : Estimate;
        return generation == 7 ? estimate + " " + Gen7Note : estimate;
    }

    /// <summary>V167-2: card lines that belong to the pair rather than one move, when the box is on: the Gen 4 Expert Belt line, and
    /// "Snorlax may have Thick Fat ...; not counted." for a species picked by name that can have Levitate or Thick Fat but not for sure.
    /// V170-2: the Gen 4 Sniper line, and "Eviolite does nothing: Snorlax cannot evolve." when the "Foe holds" pick in
    /// <paramref name="conditions"/> is an Eviolite on a species that cannot evolve.</summary>
    public static IReadOnlyList<string> Notes(DamageCombatant attacker, DamageCombatant defender, BattleConditions? conditions = null)
    {
        ArgumentNullException.ThrowIfNull(attacker);
        ArgumentNullException.ThrowIfNull(defender);
        var notes = new List<string>();
        if (attacker.Generation != defender.Generation || attacker.Generation < 4)
        {
            return notes;
        }

        if (attacker.Generation == 4 && attacker.Item == ExpertBelt)
        {
            notes.Add(Gen4ExpertBelt);
        }

        if (attacker.Generation == 4 && attacker.Ability == Sniper)
        {
            notes.Add(Gen4Sniper);
        }

        if (attacker.Generation >= 5 && conditions?.DefenderItem == Eviolite && !CanEvolve(defender.Generation, defender.Species))
        {
            notes.Add($"{GameInfo.Strings.itemlist[Eviolite]} does nothing: {defender.Name} cannot evolve.");
        }

        // V172-2: a Mold Breaker-type attacker ignores both, so the foe's possible ability does not matter.
        foreach (var (ability, does) in new[] { (Levitate, "Ground moves do nothing"), (ThickFat, "halves Fire and Ice damage") })
        {
            if (defender.Ability != ability && defender.AbilitySlots.Contains(ability) && !BreaksAbilities(attacker))
            {
                notes.Add($"{defender.Name} may have {GameInfo.Strings.abilitylist[ability]} ({does}); not counted.");
            }
        }

        return notes;
    }

    /// <summary>V167-2: the ability a species has for sure in a Gen 4-7 game (every slot holds it), or 0.</summary>
    public static int SureAbility(IReadOnlyList<int> slots) => slots.Count > 0 && slots.All(a => a == slots[0]) ? slots[0] : 0;

    /// <summary>V172-2: the attacker's known ability is Mold Breaker (Gens 4-7), Teravolt or Turboblaze (Gens 5-7).</summary>
    public static bool BreaksAbilities(DamageCombatant attacker)
    {
        ArgumentNullException.ThrowIfNull(attacker);
        return attacker.Ability == MoldBreaker || (attacker.Generation >= 5 && attacker.Ability is Teravolt or Turboblaze);
    }

    /// <summary>V172-2: the attacker <see cref="BreaksAbilities"/> and the defender's known ability is one it stops: Levitate, Thick Fat, Filter,
    /// Solid Rock, Multiscale, Marvel Scale, Unaware or Flower Gift (not Prism Armor or Shadow Shield; plans/V172-1.md "Verdict").</summary>
    public static bool IgnoresAbility(DamageCombatant attacker, DamageCombatant defender)
    {
        ArgumentNullException.ThrowIfNull(defender);
        return BreaksAbilities(attacker) && defender.Ability is Levitate or ThickFat or Filter or SolidRock or Multiscale or MarvelScale or Unaware or FlowerGift;
    }

    /// <summary>V172-2: "Mold Breaker ignores Snorlax's Thick Fat", named when the ignored ability would have changed the move.</summary>
    private static string IgnoredText(DamageCombatant attacker, DamageCombatant defender) =>
        $"{GameInfo.Strings.abilitylist[attacker.Ability]} ignores {defender.Name}'s {GameInfo.Strings.abilitylist[defender.Ability]}";

    /// <summary>The Pokemon as a combatant with its own stats and moves, or null for a Pokemon outside Gen 1-7.</summary>
    public static DamageCombatant? FromPokemon(PKM pk)
    {
        ArgumentNullException.ThrowIfNull(pk);
        var generation = pk.Format;
        if (generation is < 1 or > MaxGeneration || pk.Species < 1 || pk.Species > BattleHelper.MaxSpecies(generation))
        {
            return null;
        }

        var (t1, t2) = BattleHelper.CalcSpeciesTypes(generation, pk.Species, pk.Form);

        var copy = pk.Clone();
        if (!copy.PartyStatsPresent)
        {
            copy.ResetPartyStats();
        }

        var stats = LiveGameReader.StatsOf(copy);
        var level = Math.Max(1, (int)copy.CurrentLevel);
        var estimated = stats is null;
        stats ??= BattleHelper.CalcEstimateStats(generation, pk.Species, level, pk.Form);
        if (stats is null)
        {
            return null;
        }

        var strings = GameInfo.Strings;
        int[] moves = [.. new[] { pk.Move1, pk.Move2, pk.Move3, pk.Move4 }.Where(m => m != 0)];
        return new DamageCombatant(generation, pk.Species, SpeciesNameOf(strings, pk.Species), level, t1, t2, stats,
            moves, [.. moves.Select(m => m < strings.movelist.Length ? strings.movelist[m] : "#" + m)], estimated)
        {
            // V167-2: Gen 4+ formats share one item numbering; Gens 1-3 are not counted.
            Ability = generation >= 4 ? pk.Ability : 0,
            Item = generation >= 4 ? pk.HeldItem : 0,
            Form = pk.Form,
            Friendship = generation >= 4 ? pk.CurrentFriendship : -1,
        };
    }

    /// <summary>A species at a level in the given generation (1-7) with middling stats and no moves, or null when the species does not exist there.</summary>
    public static DamageCombatant? FromSpecies(int generation, int species, int level)
    {
        var lv = Math.Clamp(level, 1, 100);
        if (generation is < 1 or > MaxGeneration || BattleHelper.CalcEstimateStats(generation, species, lv) is not { } stats)
        {
            return null;
        }

        var (t1, t2) = BattleHelper.CalcSpeciesTypes(generation, species);
        var slots = BattleHelper.CalcAbilitySlots(generation, species);
        return new DamageCombatant(generation, species, SpeciesNameOf(GameInfo.Strings, species), lv, t1, t2, stats, [], [], true)
        {
            Ability = SureAbility(slots),
            AbilitySlots = slots,
        };
    }

    /// <summary>The species numbered 1 to the generation's last whose English name matches <paramref name="text"/>: the exact name first, then a name that starts with it.</summary>
    public static int? FindSpecies(int generation, string? text)
    {
        var wanted = (text ?? "").Trim();
        var max = generation <= MaxGeneration ? BattleHelper.MaxSpecies(generation) : 0;
        if (wanted.Length == 0 || max == 0)
        {
            return null;
        }

        var names = GameInfo.Strings.specieslist;
        int? Pick(Func<string, bool> match) => Enumerable.Range(1, Math.Min(max, names.Length - 1)).Where(i => match(names[i])).Select(i => (int?)i).FirstOrDefault();
        return Pick(n => string.Equals(n, wanted, StringComparison.OrdinalIgnoreCase)) ?? Pick(n => n.StartsWith(wanted, StringComparison.OrdinalIgnoreCase));
    }

    private static string SpeciesNameOf(GameStrings strings, int species) => species < strings.specieslist.Length ? strings.specieslist[species] : "#" + species;

    /// <summary>The damage of every move of <paramref name="attacker"/> against <paramref name="defender"/> at full HP. Empty when either has no
    /// moves or they are from different generations (the type chart and formula differ).</summary>
    public static IReadOnlyList<DamageResult> AllMoves(DamageCombatant attacker, DamageCombatant defender, bool counting = false, BattleConditions? conditions = null,
        bool varyingPower = false, int? positiveStages = null)
    {
        ArgumentNullException.ThrowIfNull(attacker);
        ArgumentNullException.ThrowIfNull(defender);
        if (attacker.Generation != defender.Generation)
        {
            return [];
        }

        return [.. attacker.Moves.Select((id, i) => Move(attacker, defender, id, i < attacker.MoveNames.Length ? attacker.MoveNames[i] : "#" + id, counting: counting, conditions: conditions, varyingPower: varyingPower,
            positiveStages: positiveStages))];
    }

    /// <summary>V165-1: the Gen 1-7 move called <paramref name="text"/> (the exact English name first, then the first name that starts with it),
    /// with its power in that generation, or null when no move of the generation matches. V166-2: Z-moves are not offered.</summary>
    public static PickedMove? PickMove(int generation, string? text)
    {
        var wanted = (text ?? "").Trim();
        if (generation is < 1 or > MaxGeneration || wanted.Length == 0)
        {
            return null;
        }

        var names = GameInfo.Strings.movelist;
        var last = MoveCategory.MaxMove(generation);
        bool InGeneration(int id) => id > 0 && id <= last && MoveFacts.For(generation, id) is not null
            && (generation < 4 || MoveCategory.Of(generation, id) != MoveKind.None);
        var exact = TeachableMoves.FindMove(wanted);
        var id = InGeneration(exact) ? exact
            : Enumerable.Range(1, Math.Min(last, names.Length - 1))
                .Where(i => InGeneration(i) && names[i].StartsWith(wanted, StringComparison.OrdinalIgnoreCase))
                .OrderBy(i => names[i], StringComparer.Ordinal).FirstOrDefault();
        return id == 0 ? null : new PickedMove(id, names[id], generation, MoveStats.Get(generation, id)?.Power, MoveCategory.Of(generation, id) == MoveKind.Status);
    }

    private static EntityContext ContextOf(int generation) => generation switch
    {
        1 => EntityContext.Gen1,
        2 => EntityContext.Gen2,
        4 => EntityContext.Gen4,
        5 => EntityContext.Gen5,
        6 => EntityContext.Gen6,
        7 => EntityContext.Gen7,
        _ => EntityContext.Gen3,
    };

    /// <summary>V166-2: how hard a move of <paramref name="type"/> hits the defender's types in the generation (Gen 6+ chart with Fairy from Gen 6).</summary>
    private static double Effectiveness(int generation, int type, int type1, int type2)
    {
        if (generation <= 3)
        {
            return BattleHelper.Effectiveness(generation, type, type1, type2);
        }

        var era = TypeChart.EraFor(generation);
        var result = TypeChart.Multiplier(era, type, type1);
        return type2 == type1 ? result : result * TypeChart.Multiplier(era, type, type2);
    }

    /// <summary>The damage of one move; <paramref name="power"/> (V165-1: the "Try a move" row's power box) replaces the estimate's own power table when given.
    /// V167-2: <paramref name="counting"/> (the "Count abilities and items" box) adds the plan's GO abilities and items and a critical-hit line in Gens 4-7.
    /// V168-2: <paramref name="conditions"/> (the "Battle conditions" row) adds weather, burn, screens and the attacker's stage in Gens 4-7, box on or off.
    /// V173-2: <paramref name="varyingPower"/> (off by default) works out the power of a Gen 4-7 move whose power varies (<see cref="MovePower"/>);
    /// <paramref name="positiveStages"/> is the sum of the user's positive stages for Stored Power (default: the attacker's stage when positive).</summary>
    public static DamageResult Move(DamageCombatant attacker, DamageCombatant defender, int moveId, string moveName, int? power = null, bool counting = false,
        BattleConditions? conditions = null, bool varyingPower = false, int? positiveStages = null)
    {
        ArgumentNullException.ThrowIfNull(attacker);
        ArgumentNullException.ThrowIfNull(defender);
        var generation = attacker.Generation;
        var type = moveId is > 0 and < 65535 ? MoveInfo.GetType((ushort)moveId, ContextOf(generation)) : 0;
        if (type >= (generation >= 6 ? 18 : BattleHelper.TypeNames.Length))
        {
            type = 0;
        }

        // V166-2: from Gen 4 the move itself is physical, special or status (MoveCategory) and its power comes from the generation's own table.
        var kind = generation >= 4 ? MoveCategory.Of(generation, moveId) : BattleHelper.IsSpecialType(type) ? MoveKind.Special : MoveKind.Physical;
        var tablePower = generation >= 4 ? MoveStats.Get(generation, moveId)?.Power ?? 0 : BattleMoves.Power(moveId, generation);
        var usedPower = power ?? tablePower;
        // V171-RL: Weather Ball and Acrobatics double the game's table power only; a power the player typed over it stays as typed.
        var tableUsed = power is null || power == tablePower;
        var special = kind == MoveKind.Special;
        var damaging = generation >= 4 && kind is MoveKind.Physical or MoveKind.Special;
        counting = counting && damaging;

        // V173-2 (plans/V173-1.md "Where the power sits in the chain"): the formula's power replaces the table power (none for these moves)
        // before anything reads it; a power the sources do not agree on is named instead and the move keeps "no damage estimate".
        var varying = varyingPower && power is null && damaging && MovePower.Varies(generation, moveId);
        var varyingNotCounted = "";
        var positive = positiveStages ?? Math.Max(0, conditions?.Stage ?? 0);
        // V174-2: Punishment counts the foe's picked Def stage when positive (plans/V174-1.md "How each rule gets its input").
        var foePositive = Math.Max(0, conditions?.DefenderStage ?? 0);
        if (varying)
        {
            (usedPower, varyingNotCounted) = MovePower.For(attacker, defender, moveId, positive, foePositive, conditions);
        }

        // V171-2 (plans/V171-1.md "Where each rule sits"): Weather Ball's type and power and Acrobatics' power come before STAB, effectiveness
        // and Technician read them; Foul Play uses the foe's Attack and a Psyshock kin the foe's Defence (Gens 5-7, box on or off).
        var rules = new List<string>();
        var ruleNotCounted = new List<string>();
        if (varying && varyingNotCounted.Length == 0)
        {
            // V173-2 part 2b: the card names the power and what it was worked out from, and what it leaves out (plans/V173-1.md "Not counted").
            rules.Add(VaryingText(attacker, defender, moveId, moveName, usedPower, positive, foePositive, conditions));
            ruleNotCounted.AddRange(VaryingNotCountedLines(attacker, defender, moveId, conditions));
        }
        var weather = damaging ? WeatherIn(conditions, attacker, defender) : BattleWeather.None;
        if (moveId == WeatherBall && weather != BattleWeather.None)
        {
            type = weather switch { BattleWeather.Sun => Fire, BattleWeather.Rain => Water, BattleWeather.Hail => Ice, _ => Rock };
            usedPower = tableUsed ? usedPower * 2 : usedPower;
            rules.Add($"Weather Ball ({TypeChart.Name(type)} {usedPower})");
        }

        if (counting && generation >= 5 && moveId == Acrobatics)
        {
            if (attacker.StatsEstimated)
            {
                ruleNotCounted.Add(AcrobaticsNotCounted);
            }
            else if (attacker.Item == 0)
            {
                usedPower = tableUsed ? usedPower * 2 : usedPower;
                rules.Add($"Acrobatics {usedPower} (no item)");
            }
        }

        var foulPlay = generation >= 5 && moveId == FoulPlay;
        var hitsDefence = generation >= 5 && special && moveId is Psyshock or Psystrike or SecretSword;
        var hitsSpDef = special && !hitsDefence;
        if (foulPlay)
        {
            rules.Add($"uses {defender.Name}'s Attack");
            if (damaging && conditions is { Stage: not 0 })
            {
                ruleNotCounted.Add(FoulPlayNotCounted);
            }
        }

        if (hitsDefence)
        {
            rules.Add("hits Defence");
        }

        var multiplier = Effectiveness(generation, type, defender.Type1, defender.Type2);
        var typeName = TypeChart.Name(type);
        var stab = type == attacker.Type1 || type == attacker.Type2;
        var levitates = counting && defender.Ability == Levitate && type == Ground && multiplier > 0 && moveId != ThousandArrows;
        if (levitates && IgnoresAbility(attacker, defender))
        {
            // V172-2: Mold Breaker kin hit a Levitate holder with Ground moves.
            levitates = false;
            rules.Add(IgnoredText(attacker, defender));
        }

        multiplier = levitates ? 0 : multiplier;
        var (modifiers, counted, notCounted) = counting
            ? ModifiersFor(attacker, defender, generation, moveId, usedPower, type, special, hitsSpDef, stab, multiplier, conditions, varying) : (null, [], "");
        if (damaging && conditions is { IsClear: false })
        {
            (modifiers, counted) = WithConditions(modifiers ?? new DamageModifiers(), counted, conditions, attacker, defender, generation, moveId, type, special, hitsSpDef);
            if (generation == 4 && modifiers is { StatDoubler: true } && (modifiers.Guts || modifiers.SolarPower || modifiers.FlowerGiftAttack))
            {
                // V172-2: Gen 4 x2 items with a x1.5 Attack ability differ between the sources on odd stats (plans/V172-1.md "Verdict").
                var item = GameInfo.Strings.itemlist[attacker.Item];
                var boost = modifiers.Guts ? Guts : modifiers.SolarPower ? SolarPower : FlowerGift;
                modifiers = modifiers with { StatDoubler = false };
                counted = [.. counted.Where(c => c != item)];
                notCounted = string.Join(" ", new[] { notCounted, $"{item} is not counted with {GameInfo.Strings.abilitylist[boost]} in Gen 4." }.Where(n => n.Length > 0));
            }

            if (generation == 4 && modifiers is { DefenderDoubler: true } && (modifiers.MarvelScale || modifiers.FlowerGiftDefence))
            {
                // V172-2 part 2c: the same split for the foe's Deep Sea Scale or Metal Powder with Marvel Scale or Flower Gift.
                var item = "Foe " + GameInfo.Strings.itemlist[conditions.DefenderItem];
                var boost = modifiers.MarvelScale ? MarvelScale : FlowerGift;
                modifiers = modifiers with { DefenderDoubler = false };
                counted = [.. counted.Where(c => c != item)];
                notCounted = string.Join(" ", new[] { notCounted, $"{item} is not counted with {GameInfo.Strings.abilitylist[boost]} in Gen 4." }.Where(n => n.Length > 0));
            }
        }

        counted = [.. rules, .. counted];
        notCounted = string.Join(" ", ruleNotCounted.Prepend(notCounted).Where(n => n.Length > 0));
        int Attack() => foulPlay ? defender.Stats.Atk : special ? attacker.Stats.SpA : attacker.Stats.Atk;
        int Defence() => hitsSpDef ? defender.Stats.SpD : defender.Stats.Def;
        IReadOnlyList<int> rolls = kind is MoveKind.Status or MoveKind.None ? [] : BattleHelper.DamageRolls(generation, attacker.Level, usedPower,
            Attack(), Defence(), stab, multiplier, modifiers);
        var hp = Math.Max(1, defender.Stats.HpMax);
        if (rolls.Count == 0)
        {
            // From Gen 4 the move table knows a status move from one whose power varies, so the line says which.
            var why = multiplier <= 0 && kind is not (MoveKind.Status or MoveKind.None) ? $"{moveName}: no effect on {defender.Name}"
                : generation >= 4 && kind == MoveKind.Status ? $"{moveName}: no damage (a status move)"
                : varyingNotCounted.Length > 0 ? $"{moveName}: no damage estimate ({varyingNotCounted})"
                : generation >= 4 && kind != MoveKind.None ? $"{moveName}: no damage estimate (its power varies)"
                : $"{moveName}: no damage estimate (a status move or one whose power varies)";
            return new DamageResult(moveName, typeName, usedPower, multiplier, 0, 0, 0, 0, 0, 0, why)
            {
                Counted = levitates ? [defender.Name + "'s Levitate"] : [],
                // V175-2 part 2c: the foe's Iron Ball pick is there for Gyro Ball / Electro Ball; its grounding is left out (plans/V175-1.md).
                NotCounted = type == Ground && multiplier <= 0 && conditions is { DefenderItem: MovePower.IronBall } ? IronBallGroundNotCounted : "",
            };
        }

        var min = rolls[0];
        var max = rolls[^1];
        var ko = rolls.Count(r => r >= hp);
        IReadOnlyList<int> crits = !counting || modifiers is null ? []
            : BattleHelper.DamageRolls(generation, attacker.Level, usedPower, Attack(), Defence(), stab, multiplier, modifiers with { Crit = true });
        var critKo = crits.Count(r => r >= hp);
        return new DamageResult(moveName, typeName, usedPower, multiplier, min, max, min * 100 / hp, max * 100 / hp, ko, rolls.Count,
            $"{moveName} ({typeName}, {Effect(multiplier)}): {min}-{max} damage, {min * 100 / hp}-{max * 100 / hp}% of {defender.Name}'s {hp} HP. {KoText(min, max, ko, rolls.Count, hp)}")
        {
            Rolls = rolls,
            CritRolls = crits,
            CritText = crits.Count == 0 ? ""
                : $"Critical hit: {crits[0]}-{crits[^1]} damage, {crits[0] * 100 / hp}-{crits[^1] * 100 / hp}%. {KoText(crits[0], crits[^1], critKo, crits.Count, hp)}",
            Counted = counted,
            NotCounted = notCounted,
        };
    }

    /// <summary>V173-2: the counted line for a move whose power varies, for example "Low Kick 80 power (foe 55.0 kg)", "Gyro Ball 98 power
    /// (Speed 45 vs 175)", "Return 102 power (friendship 255)", "Eruption 107 power (at 120/167 HP)" or "Stored Power 60 power (+2 boosts;
    /// other boosts not counted)". V174-2: "Electro Ball 120 power (Speed 175 vs 55)", "Punishment 100 power (foe +2 Def)", "Flail 150 power
    /// (at 9/145 HP)".</summary>
    private static string VaryingText(DamageCombatant attacker, DamageCombatant defender, int moveId, string moveName, int power, int positive, int foePositive,
        BattleConditions? conditions)
    {
        var item = attacker.Item is MovePower.ChoiceScarf or MovePower.IronBall ? " with " + GameInfo.Strings.itemlist[attacker.Item] : "";
        var (userSpeed, foeSpeed) = MovePower.Speeds(attacker, defender, conditions);
        var from = moveId switch
        {
            MovePower.LowKick or MovePower.GrassKnot => "foe " + Kg(defender),
            MovePower.HeavySlam or MovePower.HeatCrash => $"{Kg(attacker)} vs foe {Kg(defender)}",
            MovePower.GyroBall or MovePower.ElectroBall => $"Speed {userSpeed}{item} vs {foeSpeed}" + SpeedChanges(attacker, defender, conditions),
            MovePower.StoredPower or MovePower.PowerTrip => (positive > 0 ? $"+{positive} boost{(positive == 1 ? "" : "s")}" : "no boosts") + "; other boosts not counted",
            MovePower.Punishment => foePositive > 0 ? $"foe +{foePositive} Def" : "foe has no Def boost",
            MovePower.Return or MovePower.Frustration => $"friendship {attacker.Friendship}",
            _ => $"at {attacker.Stats.HpCurrent}/{attacker.Stats.HpMax} HP",
        };
        return $"{moveName} {power} power ({from})";
    }

    /// <summary>V175-2: "; foe Tailwind, you paralysed" for the Speed modifiers that changed a side's Speed (the user's own item is already in the
    /// Speed clause), or "" when none did.</summary>
    private static string SpeedChanges(DamageCombatant attacker, DamageCombatant defender, BattleConditions? conditions)
    {
        var c = conditions ?? BattleConditions.Clear;
        var weather = WeatherIn(conditions, attacker, defender);
        var changes = new List<string>();
        SideChanges("your", "you", attacker, c.SpeedStage, c.Tailwind, c.Paralysed, c.Burned || c.Paralysed, 0);
        SideChanges("foe", "foe", defender, c.DefenderSpeedStage, c.DefenderTailwind, c.DefenderParalysed, c.DefenderStatus || c.DefenderParalysed, c.DefenderItem);
        return changes.Count == 0 ? "" : "; " + string.Join(", ", changes);

        void SideChanges(string owner, string subject, DamageCombatant side, int stage, bool tailwind, bool paralysed, bool hasStatus, int foeItem)
        {
            if (stage != 0)
            {
                changes.Add($"{owner} Speed {Math.Clamp(stage, -6, 6):+0;-0}");
            }

            if (tailwind)
            {
                changes.Add($"{owner} Tailwind");
            }

            if (MovePower.WeatherDoublesSpeed(side.Generation, side.Ability, weather))
            {
                changes.Add($"{owner} {GameInfo.Strings.abilitylist[side.Ability]}");
            }

            if (side.Ability == MovePower.QuickFeet && hasStatus)
            {
                changes.Add($"{owner} {GameInfo.Strings.abilitylist[MovePower.QuickFeet]}");
            }

            if (paralysed && side.Ability != MovePower.QuickFeet)
            {
                changes.Add($"{subject} paralysed");
            }

            if (foeItem is MovePower.ChoiceScarf or MovePower.IronBall)
            {
                changes.Add($"{owner} {GameInfo.Strings.itemlist[foeItem]}");
            }
        }
    }

    /// <summary>V173-2: "55.0 kg", or "220.0 kg with Heavy Metal" when the side's ability or Float Stone changed it (Gens 5-7).</summary>
    private static string Kg(DamageCombatant side)
    {
        var kg = (MovePower.Weight(side) / 10.0).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " kg";
        var changers = new List<string>();
        if (side.Generation >= 5 && side.Ability is MovePower.HeavyMetal or MovePower.LightMetal)
        {
            changers.Add(GameInfo.Strings.abilitylist[side.Ability]);
        }

        if (side.Generation >= 5 && side.Item == MovePower.FloatStone)
        {
            changers.Add(GameInfo.Strings.itemlist[side.Item]);
        }

        return changers.Count == 0 ? kg : kg + " with " + string.Join(" and ", changers);
    }

    /// <summary>V173-2: what a counted varying power leaves out (V175-2 counts Gyro Ball's Speed stages and paralysis in Gens 5-7): a side picked by name that may have
    /// Heavy Metal or Light Metal (not every slot; the foe for every weight move, the user too for Heavy Slam and Heat Crash), like the V169
    /// Thick Fat note. A Mold Breaker-type attacker ignores the foe's, so its note is left out.</summary>
    private static IEnumerable<string> VaryingNotCountedLines(DamageCombatant attacker, DamageCombatant defender, int moveId, BattleConditions? conditions)
    {
        // V175-2: Gyro Ball and Electro Ball name only the Speed inputs this pair leaves out; Punishment sees only the picked Def stage (V174-2).
        if (moveId is MovePower.GyroBall or MovePower.ElectroBall)
        {
            var line = SpeedMoveNotCounted(moveId == MovePower.GyroBall ? "Gyro Ball" : "Electro Ball", attacker, defender, conditions);
            if (line.Length > 0)
            {
                yield return line;
            }
        }

        if (moveId == MovePower.Punishment)
        {
            yield return PunishmentNotCounted;
        }

        if (moveId is not (MovePower.LowKick or MovePower.GrassKnot or MovePower.HeavySlam or MovePower.HeatCrash))
        {
            yield break;
        }

        var sides = new List<DamageCombatant>();
        if (!BreaksAbilities(attacker))
        {
            sides.Add(defender);
        }

        if (moveId is MovePower.HeavySlam or MovePower.HeatCrash)
        {
            sides.Add(attacker);
        }

        foreach (var side in sides.Where(s => s.Generation >= 5))
        {
            foreach (var (ability, does) in new[] { (MovePower.HeavyMetal, "doubles its weight"), (MovePower.LightMetal, "halves its weight") })
            {
                if (side.Ability != ability && side.AbilitySlots.Contains(ability))
                {
                    yield return $"{side.Name} may have {GameInfo.Strings.abilitylist[ability]} ({does}); not counted.";
                }
            }
        }
    }

    /// <summary>V167-2: the plan's GO modifiers that apply to this move (plans/V167-1.md "Verdict"), and their names for the card.
    /// Expert Belt is not counted in Gen 4 (the sources disagree); Levitate is handled by the caller (no effect).
    /// V170-2 (plans/V170-1.md "Verdict"): the attacker's type item or Muscle Band / Wise Glasses (left out of a Gen 4 Technician move when the
    /// two orders give a different power, named in NotCounted), Sniper (Gens 5-7), Tinted Lens, the foe's picked Eviolite or Assault Vest,
    /// and its Filter, Solid Rock or Multiscale. V172-2 (plans/V172-1.md): its Prism Armor and Shadow Shield (Gen 7), and Mold Breaker kin ignoring
    /// its Thick Fat, Filter, Solid Rock and Multiscale.</summary>
    private static (DamageModifiers? Modifiers, IReadOnlyList<string> Counted, string NotCounted) ModifiersFor(DamageCombatant attacker, DamageCombatant defender,
        int generation, int moveId, int power, int type, bool special, bool hitsSpDef, bool stab, double multiplier, BattleConditions? conditions,
        bool varyingPower = false)
    {
        var abilities = GameInfo.Strings.abilitylist;
        var items = GameInfo.Strings.itemlist;
        var counted = new List<string>();
        bool Count(bool applies, string name)
        {
            if (applies)
            {
                counted.Add(name);
            }

            return applies;
        }

        // V172-2: the defender's ability counts unless a Mold Breaker-type attacker ignores it, which is named instead.
        var ignored = IgnoresAbility(attacker, defender);
        bool Foe(bool applies)
        {
            if (applies && ignored)
            {
                counted.Add(IgnoredText(attacker, defender));
                return false;
            }

            return Count(applies, defender.Name + "'s " + abilities[defender.Ability]);
        }

        var modifiers = new DamageModifiers(
            Technician: Count(attacker.Ability == Technician && power <= 60, abilities[Technician]),
            DoubleAttack: Count(attacker.Ability is HugePower or PurePower && !special, abilities[attacker.Ability is HugePower or PurePower ? attacker.Ability : HugePower]),
            Choice: Count((attacker.Item == ChoiceBand && !special) || (attacker.Item == ChoiceSpecs && special), items[special ? ChoiceSpecs : ChoiceBand]),
            ThickFat: Foe(defender.Ability == ThickFat && type is Fire or Ice),
            Adaptability: Count(attacker.Ability == Adaptability && stab, abilities[Adaptability]),
            LifeOrb: Count(attacker.Item == LifeOrb, items[LifeOrb]),
            ExpertBelt: Count(generation >= 5 && attacker.Item == ExpertBelt && multiplier > 1, items[ExpertBelt]));

        var typeItem = TypeItems.TryGetValue(attacker.Item, out var itemType) && itemType == type && (itemType != 17 || generation >= 6);
        var band = (attacker.Item == MuscleBand && !special) || (attacker.Item == WiseGlasses && special);
        var notCounted = "";

        // V172-2 (plans/V172-1.md): the orbs on their own species' two types and Gen 7 Soul Dew on Psychic and Dragon moves are x1.2 in the type
        // item's place, so they are the type item (and share its Gen 4 two-order check with Technician). Altered Giratina's orb is not counted.
        var (orbSpecies, orbType) = attacker.Item switch { AdamantOrb => (Dialga, Steel), LustrousOrb => (Palkia, Water), GriseousOrb => (Giratina, Ghost), _ => (0, -1) };
        var orb = attacker.Species == orbSpecies && (type == Dragon || type == orbType);
        var lati = attacker.Species is Latias or Latios && attacker.Item == SoulDew;
        if (orb && attacker.Item == GriseousOrb && attacker.Form != 1)
        {
            (orb, notCounted) = (false, $"{items[GriseousOrb]} is not counted on Altered {attacker.Name}.");
        }

        typeItem = typeItem || orb || (lati && generation >= 7 && type is Psychic or Dragon);
        if (generation == 4 && varyingPower && typeItem && power % 5 != 0)
        {
            // V173-2: Gen 4 x1.2 on a varying power that is not a multiple of 5 differs between the sources (plans/V173-1.md "Verdict").
            typeItem = false;
            notCounted = string.Join(" ", new[] { notCounted, $"{items[attacker.Item]} is not counted in Gen 4 at power {power}." }.Where(n => n.Length > 0));
        }
        var gem = generation >= 5 && Gems.TryGetValue(attacker.Item, out var gemType) && gemType == type;
        var doubler = attacker.Item switch
        {
            LightBall => attacker.Species == Pikachu,
            ThickClub => !special && (attacker.Species == Cubone || (attacker.Species == Marowak && (attacker.Form == 0 || (attacker.Form == 1 && generation >= 7)))),
            DeepSeaTooth => special && attacker.Species == Clamperl,
            _ => false,
        };

        if (generation == 4 && modifiers.Technician && (typeItem || band))
        {
            // Gen 4: the two sources apply Technician and the item in opposite orders; the item counts only where both give the same power.
            var tenths = typeItem ? 12 : 11;
            if (power * 3 / 2 * tenths / 10 != power * tenths / 10 * 3 / 2)
            {
                (typeItem, band) = (false, false);
                notCounted = $"{items[attacker.Item]} is not counted with {abilities[Technician]} in Gen 4 at power {power}.";
            }
        }

        var defenderItem = conditions?.DefenderItem ?? 0;

        // V172-2 part 2c: a resist berry of the move's type on a super effective hit (Chilan Berry: any Normal hit; Roseli Berry from Gen 6).
        var berry = defenderItem == ResistBerry ? Berries.FirstOrDefault(b => b.Value == type).Key
            : Berries.TryGetValue(defenderItem, out var berryType) && berryType == type ? defenderItem : 0;
        var berryCounts = berry != 0 && (berry != 686 || generation >= 6) && (type == 0 ? multiplier > 0 : multiplier > 1);
        var foeLati = defender.Species is Latias or Latios && defenderItem == SoulDew;
        var foeDoubler = (defenderItem == DeepSeaScale && hitsSpDef && defender.Species == Clamperl) || (defenderItem == MetalPowder && !hitsSpDef && defender.Species == Ditto);
        modifiers = modifiers with
        {
            TypeItem = Count(typeItem, items[attacker.Item]),
            PowerBand = Count(band, items[attacker.Item]),
            Gem = Count(gem, items[attacker.Item] + " (first hit)"),
            SoulDew = Count(lati && generation <= 6 && special, items[SoulDew]),
            StatDoubler = Count(doubler, items[attacker.Item]),
            Sniper = Count(generation >= 5 && attacker.Ability == Sniper, abilities[Sniper]),
            TintedLens = Count(attacker.Ability == TintedLens && multiplier is > 0 and < 1, abilities[TintedLens]),
            Eviolite = Count(generation >= 5 && defenderItem == Eviolite && CanEvolve(generation, defender.Species), "Foe " + items[Eviolite]),
            AssaultVest = Count(generation >= 6 && defenderItem == AssaultVest && hitsSpDef, "Foe " + items[AssaultVest]),
            DefenderSoulDew = Count(foeLati && generation <= 6 && hitsSpDef, "Foe " + items[SoulDew]),
            DefenderDoubler = Count(foeDoubler, "Foe " + items[defenderItem is DeepSeaScale or MetalPowder ? defenderItem : MetalPowder]),
            KnockOff = Count(generation >= 6 && moveId == KnockOff && defenderItem != 0, "Knock Off x1.5 (foe's item)"),
            Filter = Foe(defender.Ability is Filter or SolidRock && multiplier > 1),
            Multiscale = Foe(generation >= 5 && defender.Ability == Multiscale && conditions?.DefenderFullHp != false),
            PrismArmor = Count(generation >= 7 && defender.Ability == PrismArmor && multiplier > 1, defender.Name + "'s " + abilities[PrismArmor]),
            ShadowShield = Count(generation >= 7 && defender.Ability == ShadowShield && conditions?.DefenderFullHp != false, defender.Name + "'s " + abilities[ShadowShield]),
        };

        // Gen 4: the two sources chain a resist berry with Filter, Solid Rock or Tinted Lens differently (plans/V172-1.md "Verdict").
        if (berryCounts && generation == 4 && (modifiers.Filter || modifiers.TintedLens))
        {
            var with = modifiers.Filter ? abilities[defender.Ability] : abilities[TintedLens];
            (berryCounts, notCounted) = (false, string.Join(" ", new[] { notCounted, $"Foe {items[berry]} is not counted with {with} in Gen 4." }.Where(n => n.Length > 0)));
        }

        modifiers = modifiers with { ResistBerry = Count(berryCounts, $"Foe {items[berry]} (first hit)") };

        // V171-2: with "Foe holds: None" the foe's item is unknown, so Knock Off keeps its power and says so.
        if (generation >= 6 && moveId == KnockOff && defenderItem == 0)
        {
            notCounted = notCounted.Length == 0 ? KnockOffNotCounted : notCounted + " " + KnockOffNotCounted;
        }

        // V172-2: the estimate is Metronome's first use (no change); later uses need the battle's history.
        if (attacker.Item == Metronome)
        {
            notCounted = string.Join(" ", new[] { notCounted, $"{items[Metronome]}: later uses not counted." }.Where(n => n.Length > 0));
        }

        return (modifiers, counted, notCounted);
    }

    /// <summary>V170-2: true when the species can still evolve in that generation's games (Eviolite reads it; PKHeX's evolution data, as
    /// EvolveFinder). Gens 1-4 have no Eviolite.</summary>
    public static bool CanEvolve(int generation, int species)
    {
        if (generation < 5 || species <= 0)
        {
            return false;
        }

        var tree = EvolutionTree.GetEvolutionTree(ContextOf(generation));
        return !tree.Forward.GetForward((ushort)species, 0).IsEmpty;
    }

    /// <summary>V168-2: the battle conditions that apply to this move (plans/V168-1.md "Verdict") added to <paramref name="modifiers"/>, and their
    /// names after <paramref name="counted"/>: "Rain", "Burn" (with "Guts" when it turns the burn into a boost), "Reflect", "Attack +2".
    /// A Fire-type or Water Veil attacker cannot be burned, so its burn changes nothing. V169-2 (plans/V169-1.md "Verdict"): the defender's stage
    /// ("Foe Defence +2"), Unaware, Gen 4 Simple, Solar Power, Marvel Scale, Cherrim's Flower Gift, Sand Force (Gens 5-7) and Cloud Nine / Air
    /// Lock ("Cloud Nine: no weather"), each read from the side's known ability. V172-2: Mold Breaker kin ignore the defender's Unaware, Marvel
    /// Scale and Flower Gift ("Mold Breaker ignores Quagsire's Unaware").</summary>
    private static (DamageModifiers Modifiers, IReadOnlyList<string> Counted) WithConditions(DamageModifiers modifiers, IReadOnlyList<string> counted,
        BattleConditions conditions, DamageCombatant attacker, DamageCombatant defender, int generation, int moveId, int type, bool special, bool hitsSpDef)
    {
        var names = new List<string>(counted);
        var abilities = GameInfo.Strings.abilitylist;
        var ignored = IgnoresAbility(attacker, defender);
        (int Weather, bool Sand, bool Solar, bool GiftAttack, bool GiftDefence, bool SandForce, bool Move) WeatherFor(BattleWeather w) => (
            (w, type) switch
            {
                (BattleWeather.Sun, Fire) or (BattleWeather.Rain, Water) => 1,
                (BattleWeather.Sun, Water) or (BattleWeather.Rain, Fire) => -1,
                _ => 0,
            },
            w == BattleWeather.Sand && hitsSpDef && (defender.Type1 == Rock || defender.Type2 == Rock),
            w == BattleWeather.Sun && special && attacker.Ability == SolarPower,
            w == BattleWeather.Sun && !special && attacker.Species == Cherrim && attacker.Ability == FlowerGift,
            w == BattleWeather.Sun && hitsSpDef && defender.Species == Cherrim && defender.Ability == FlowerGift,
            w == BattleWeather.Sand && generation >= 5 && attacker.Ability == SandForce && type is Rock or Ground or Steel,
            (moveId == WeatherBall && w != BattleWeather.None) || (moveId is SolarBeam or SolarBlade && w is BattleWeather.Rain or BattleWeather.Sand or BattleWeather.Hail));

        // Cloud Nine or Air Lock on either side: the weather counts as none, named only when it would have changed the move.
        static bool Acts((int Weather, bool Sand, bool Solar, bool GiftAttack, bool GiftDefence, bool SandForce, bool Move) w) =>
            w.Weather != 0 || w.Sand || w.Solar || w.GiftAttack || w.GiftDefence || w.SandForce || w.Move;
        var nine = attacker.Ability is CloudNine or AirLock ? attacker.Ability : defender.Ability is CloudNine or AirLock ? defender.Ability : 0;
        var counts = WeatherFor(nine == 0 ? conditions.Weather : BattleWeather.None);
        var (weather, sand, solar, giftAttack, giftDefence, sandForce, _) = counts;
        if (Acts(counts))
        {
            names.Add(conditions.Weather == BattleWeather.Sand ? "Sandstorm" : conditions.Weather.ToString());
        }
        else if (nine != 0 && Acts(WeatherFor(conditions.Weather)))
        {
            names.Add(abilities[nine] + ": no weather");
        }

        // V171-2: Solar Beam and Solar Blade lose half their power in rain, sand or hail (plans/V171-1.md, V176-1.md).
        var solarHalf = counts.Move && moveId is SolarBeam or SolarBlade;
        if (solarHalf)
        {
            names.Add($"{GameInfo.Strings.movelist[moveId]} halved");
        }

        if (solar)
        {
            names.Add(abilities[SolarPower]);
        }

        if (giftAttack)
        {
            names.Add(abilities[FlowerGift]);
        }

        if (sandForce)
        {
            names.Add(abilities[SandForce]);
        }

        var burned = conditions.Burned && CanBeBurned(attacker);
        var guts = burned && !special && attacker.Ability == Guts;
        var facade = burned && moveId == Facade;
        var burn = burned && !special && attacker.Ability != Guts && !(facade && generation >= 6);
        if (guts || facade || burn)
        {
            names.Add("Burn");
        }

        if (guts)
        {
            names.Add(GameInfo.Strings.abilitylist[Guts]);
        }

        var screen = (conditions.Reflect && !special) || (conditions.LightScreen && special);
        if (screen)
        {
            names.Add(special ? "Light Screen" : "Reflect");
        }

        // V169-2: Unaware ignores the other side's stage; Gen 4 Simple doubles its own (Gens 5-7 double it as it changes, so the entered stage is the real one).
        var stage = 0;
        if (conditions.Stage != 0 && !(generation >= 5 && moveId == FoulPlay))
        {
            var simple = generation == 4 && attacker.Ability == Simple;
            stage = defender.Ability == Unaware && !ignored ? 0 : Math.Clamp(simple ? conditions.Stage * 2 : conditions.Stage, -6, 6);
            names.Add(stage == 0 ? $"{defender.Name}'s {abilities[Unaware]}" : $"{(special ? "Sp. Atk" : "Attack")} {conditions.Stage:+0;-0}");
            if (stage != 0 && simple)
            {
                names.Add(abilities[Simple]);
            }

            if (defender.Ability == Unaware && ignored)
            {
                names.Add(IgnoredText(attacker, defender));
            }
        }

        // V171-2: Chip Away, Sacred Sword and Darkest Lariat ignore the foe's Defence stage both ways.
        var defenderStage = 0;
        if (conditions.DefenderStage != 0 && moveId is ChipAway or SacredSword or DarkestLariat)
        {
            names.Add("ignores the foe's Defence stage");
        }
        else if (conditions.DefenderStage != 0)
        {
            var simple = generation == 4 && defender.Ability == Simple;
            defenderStage = attacker.Ability == Unaware ? 0 : Math.Clamp(simple ? conditions.DefenderStage * 2 : conditions.DefenderStage, -6, 6);
            names.Add(defenderStage == 0 ? abilities[Unaware] : $"Foe {(hitsSpDef ? "Sp. Def" : "Defence")} {conditions.DefenderStage:+0;-0}");
            if (defenderStage != 0 && simple)
            {
                names.Add($"{defender.Name}'s {abilities[Simple]}");
            }
        }

        var marvel = conditions.DefenderStatus && !hitsSpDef && defender.Ability == MarvelScale;
        if (marvel || giftDefence)
        {
            names.Add(ignored ? IgnoredText(attacker, defender) : $"{defender.Name}'s {abilities[defender.Ability]}");
            (marvel, giftDefence) = ignored ? (false, false) : (marvel, giftDefence);
        }

        return (modifiers with
        {
            Guts = guts, Facade = facade, Burn = burn, Screen = screen, Weather = weather, SandDefence = sand, Stage = stage, DefenderStage = defenderStage,
            SolarPower = solar, FlowerGiftAttack = giftAttack, FlowerGiftDefence = giftDefence, MarvelScale = marvel, SandForce = sandForce,
            SolarHalf = solarHalf,
        }, names);
    }

    /// <summary>V171-2: the row's weather as the move meets it: none when either side's known ability is Cloud Nine or Air Lock (V168-1's rule).</summary>
    internal static BattleWeather WeatherIn(BattleConditions? conditions, DamageCombatant attacker, DamageCombatant defender) =>
        conditions is null || attacker.Ability is CloudNine or AirLock || defender.Ability is CloudNine or AirLock ? BattleWeather.None : conditions.Weather;

    /// <summary>V168-2: false for a Fire-type attacker or one with Water Veil: a burn set on the row changes nothing for it.</summary>
    public static bool CanBeBurned(DamageCombatant attacker)
    {
        ArgumentNullException.ThrowIfNull(attacker);
        return attacker.Type1 != Fire && attacker.Type2 != Fire && attacker.Ability != WaterVeil;
    }

    /// <summary>V168-2: card lines the battle conditions add for the pair: "Fire-type Pokémon cannot be burned." (or the Water Veil line) when the
    /// row burns an attacker that cannot be burned. Empty for Gens 1-3 and when nothing is set. V169-2: with the <paramref name="defender"/>,
    /// "Clefable may have Unaware (ignores the other side's stat changes); not counted." for a species picked by name that can have an ability
    /// the set conditions read, but not for sure.</summary>
    public static IReadOnlyList<string> ConditionNotes(DamageCombatant attacker, BattleConditions? conditions, DamageCombatant? defender = null)
    {
        ArgumentNullException.ThrowIfNull(attacker);
        if (attacker.Generation < 4 || conditions is not { IsClear: false })
        {
            return [];
        }

        var notes = new List<string>();
        if (conditions.Burned && !CanBeBurned(attacker))
        {
            notes.Add(attacker.Type1 == Fire || attacker.Type2 == Fire ? CannotBeBurned : $"{attacker.Name}'s {GameInfo.Strings.abilitylist[WaterVeil]} stops a burn.");
        }

        if (defender is null || defender.Generation != attacker.Generation)
        {
            return notes;
        }

        const string unaware = "ignores the other side's stat changes", simple = "doubles its stat changes", nine = "cancels the weather";
        var gen4 = attacker.Generation == 4;
        var weather = conditions.Weather != BattleWeather.None;
        // V172-2: a Mold Breaker-type attacker ignores the foe's Unaware and Marvel Scale, so their notes go.
        var breaks = BreaksAbilities(attacker);
        foreach (var (side, ability, does, set) in new (DamageCombatant, int, string, bool)[]
        {
            (attacker, Unaware, unaware, conditions.DefenderStage != 0),
            (defender, Unaware, unaware, conditions.Stage != 0 && !breaks),
            (attacker, Simple, simple, gen4 && conditions.Stage != 0),
            (defender, Simple, simple, gen4 && conditions.DefenderStage != 0),
            (attacker, SolarPower, "boosts special moves in sun", conditions.Weather == BattleWeather.Sun),
            (attacker, SandForce, "boosts Rock, Ground and Steel moves in a sandstorm", !gen4 && conditions.Weather == BattleWeather.Sand),
            (attacker, CloudNine, nine, weather),
            (attacker, AirLock, nine, weather),
            (defender, CloudNine, nine, weather),
            (defender, AirLock, nine, weather),
            (defender, MarvelScale, "raises Defence with a status problem", conditions.DefenderStatus && !breaks),
        })
        {
            if (set && side.Ability != ability && side.AbilitySlots.Contains(ability))
            {
                notes.Add($"{side.Name} may have {GameInfo.Strings.abilitylist[ability]} ({does}); not counted.");
            }
        }

        return notes;
    }

    private static string Effect(double multiplier) => multiplier switch
    {
        >= 4 => "x4",
        >= 2 => "x2",
        <= 0.25 => "x1/4",
        < 1 => "x1/2",
        _ => "x1",
    };

    /// <summary>"Always a KO", "KO on 6 of 16 rolls (37%)" or "Takes 2-3 hits".</summary>
    public static string KoText(int min, int max, int koRolls, int totalRolls, int hp)
    {
        if (max <= 0)
        {
            return "No damage.";
        }

        if (koRolls == totalRolls)
        {
            return "Always a KO in one hit.";
        }

        if (koRolls > 0)
        {
            return $"A KO on {koRolls} of {totalRolls} rolls ({koRolls * 100 / totalRolls}%).";
        }

        var fewest = (hp + max - 1) / max;
        var most = (hp + min - 1) / min;
        return fewest == most ? $"Takes {fewest} hits." : $"Takes {fewest}-{most} hits.";
    }
}
