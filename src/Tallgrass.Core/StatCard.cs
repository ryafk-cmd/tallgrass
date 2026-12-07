using System.Globalization;
using PKHeX.Core;

namespace Tallgrass.Core;

/// <summary>Task V147-3: a plain word for one stat's IV (DV in Gen 1 and 2): the top value, at least two thirds of it, or below.</summary>
public enum StatVerdict
{
    Max,
    Good,
    Low,
}

/// <summary>Task V147-3: one stat of a Pokemon at its level. <see cref="Min"/> and <see cref="Max"/> are what the stat would be with the
/// lowest and the highest IV, keeping its level, nature and EVs. <see cref="Nature"/> is +1 when its nature raises the stat, -1 when it
/// lowers it, else 0 (always 0 before Gen 3). V149-2: <see cref="HyperTrained"/> is a Gen 7 Bottle Cap flag; the stat then counts its
/// IV as the top value (<see cref="Value"/> already does), while <see cref="Iv"/> stays the Pokemon's own IV.</summary>
public sealed record StatLine(string Name, int Value, int Min, int Max, int Iv, int MaxIv, int Effort, int Nature, StatVerdict Verdict, bool HyperTrained = false)
{
    /// <summary>How far the stat sits below its best at this level.</summary>
    public int BelowBest => Max - Value;

    /// <summary>The IV the stat uses: the top value when hyper trained, else its own IV.</summary>
    public int EffectiveIv => HyperTrained ? MaxIv : Iv;

    /// <summary>The IV out of its top value, 0 to 1. V147-6: was the stat between its lowest and best at this level, which at low levels
    /// spans 1 or 2 points, so a 24 of 31 bar drew full and a 9 of 31 bar empty beside the IV column.</summary>
    public double Fill => MaxIv == 0 ? 0 : EffectiveIv / (double)MaxIv;

    public string VerdictText => HyperTrained ? "Trained" : Verdict switch
    {
        StatVerdict.Max => "Max",
        StatVerdict.Good => "Good",
        _ => "Low",
    };
}

/// <summary>Task V147-3: the stat and IV card of one Pokemon. Gen 1 has five stats (one Special); Gen 1 and 2 call IVs DVs (0 to 15) and
/// EVs stat experience. V149-2: <see cref="HyperTrainable"/> is true for a Pokemon that keeps Bottle Cap flags (Gen 7).</summary>
public sealed record StatCard(string PokemonName, int Level, int Generation, string? NatureName, IReadOnlyList<StatLine> Lines, bool HyperTrainable = false)
{
    /// <summary>V151-2: the in-game Characteristic line ("Likes to thrash about"); null before Gen 4, where the games have none.</summary>
    public string? Characteristic { get; init; }

    /// <summary>Gen 7 lets a Bottle Cap be used only on a level 100 Pokemon.</summary>
    public const int BottleCapLevel = 100;

    /// <summary>V149-2: stats a Bottle Cap could still lift (below the top IV and not hyper trained); empty before Gen 7.</summary>
    public IReadOnlyList<StatLine> Liftable => HyperTrainable ? Lines.Where(l => l.EffectiveIv < l.MaxIv).ToList() : [];

    /// <summary>V149-2: "Hyper trained: Attack counts as 31. A Bottle Cap could lift HP and Speed to 31 once it reaches level 100." Null
    /// when the Pokemon cannot be hyper trained.</summary>
    public string? BottleCapNote
    {
        get
        {
            if (!HyperTrainable)
            {
                return null;
            }

            var trained = Lines.Where(l => l.HyperTrained).Select(l => l.Name).ToList();
            var lift = Liftable.Select(l => l.Name).ToList();
            var top = N(Lines.Count == 0 ? 31 : Lines[0].MaxIv);
            var parts = new List<string>();
            if (trained.Count > 0)
            {
                parts.Add($"Hyper trained: {Join(trained)} {(trained.Count == 1 ? "counts" : "count")} as {top}.");
            }

            parts.Add(lift.Count == 0 ? $"No stat left for a Bottle Cap: every {IvWord} is {top} or hyper trained."
                : $"A Bottle Cap could lift {Join(lift)} to {top}{(Level < BottleCapLevel ? $" once it reaches level {N(BottleCapLevel)}" : "")}.");
            return string.Join(" ", parts);
        }
    }

    public bool OldStyle => Generation < 3;

    public string IvWord => OldStyle ? "DV" : "IV";

    public string EffortWord => OldStyle ? "stat exp" : "EVs";

    public int Count(StatVerdict verdict) => Lines.Count(l => l.Verdict == verdict);

    /// <summary>"2 at max, 3 good, 1 low" (parts with none left out).</summary>
    public string Summary => string.Join(", ", new[]
    {
        Count(StatVerdict.Max) is var m and > 0 ? $"{N(m)} at max" : null,
        Count(StatVerdict.Good) is var g and > 0 ? $"{N(g)} good" : null,
        Count(StatVerdict.Low) is var l and > 0 ? $"{N(l)} low" : null,
    }.OfType<string>());

    /// <summary>A line under the stats that says what the range means and the generation's quirks.</summary>
    public string Note => Generation switch
    {
        1 => "Range: the stat with DVs 0 to 15 at this level and stat exp. Gen 1 has one Special stat; the HP DV comes from the other four.",
        2 => "Range: the stat with DVs 0 to 15 at this level and stat exp. Sp. Atk and Sp. Def share one DV; the HP DV comes from the others.",
        _ => "Range: the stat with IVs 0 to 31 at this level, with its nature and EVs.",
    };

    private static string N(int value) => value.ToString(CultureInfo.InvariantCulture);

    /// <summary>"HP", "HP and Speed", "HP, Attack and Speed".</summary>
    private static string Join(List<string> names) =>
        names.Count == 1 ? names[0] : string.Join(", ", names.Take(names.Count - 1)) + " and " + names[^1];
}

public static class StatCards
{
    private static readonly string[] Names = ["HP", "Attack", "Defense", "Sp. Atk", "Sp. Def", "Speed"];

    /// <summary>Nature table order (Attack, Defense, Speed, Sp. Atk, Sp. Def) as indexes into <see cref="Names"/>.</summary>
    private static readonly int[] NatureOrder = [1, 2, 5, 3, 4];

    /// <summary>The verdict for an IV out of <paramref name="maxIv"/> (31, or 15 for a Gen 1/2 DV).</summary>
    public static StatVerdict Verdict(int iv, int maxIv) =>
        iv >= maxIv ? StatVerdict.Max : iv * 3 >= maxIv * 2 ? StatVerdict.Good : StatVerdict.Low;

    /// <summary>+1, -1 or 0 for what a Gen 3+ nature (0-24) does to stat <paramref name="index"/> (0 HP to 5 Speed).</summary>
    public static int NatureEffect(int nature, int index)
    {
        if (nature is < 0 or > 24)
        {
            return 0;
        }

        int up = NatureOrder[nature / 5], down = NatureOrder[nature % 5];
        return up == down ? 0 : index == up ? 1 : index == down ? -1 : 0;
    }

    /// <summary>The card for a Pokemon read from a save or the Vault; null for an egg or an empty slot. Read only: every stat comes
    /// from PKHeX's own formula on a copy (ResetPartyStats), once as it is and once each with all IVs at 0 and at the top.</summary>
    public static StatCard? For(PKM pk)
    {
        if (pk.Species == 0 || pk.IsEgg)
        {
            return null;
        }

        var maxIv = pk.MaxIV;
        var now = StatsOf(pk, null);
        var low = StatsOf(pk, 0);
        var high = StatsOf(pk, maxIv);
        int[] ivs = [pk.IV_HP, pk.IV_ATK, pk.IV_DEF, pk.IV_SPA, pk.IV_SPD, pk.IV_SPE];
        int[] evs = [pk.EV_HP, pk.EV_ATK, pk.EV_DEF, pk.EV_SPA, pk.EV_SPD, pk.EV_SPE];
        var ht = pk as IHyperTrain;
        bool[] trained = ht is null ? new bool[6] : [ht.HT_HP, ht.HT_ATK, ht.HT_DEF, ht.HT_SPA, ht.HT_SPD, ht.HT_SPE];
        var nature = pk.Format >= 3 ? (int)pk.Nature : -1;
        var lines = new List<StatLine>();
        for (var i = 0; i < 6; i++)
        {
            if (pk.Format == 1 && i == 4)
            {
                continue; // Gen 1: Sp. Atk and Sp. Def are the one Special stat
            }

            var name = pk.Format == 1 && i == 3 ? "Special" : Names[i];
            lines.Add(new StatLine(name, now[i], low[i], high[i], ivs[i], maxIv, evs[i], NatureEffect(nature, i),
                Verdict(trained[i] ? maxIv : ivs[i], maxIv), trained[i]));
        }

        var natureName = nature >= 0 && nature < GameInfo.Strings.natures.Length ? GameInfo.Strings.natures[nature] : null;
        return new StatCard(SpeciesName.GetSpeciesName(pk.Species, (int)LanguageID.English), pk.CurrentLevel, pk.Format, natureName, lines,
            ht is not null && pk.Format == 7) // V150-1: Bottle Caps are planned for Gen 7 only, not every IHyperTrain format
        {
            Characteristic = Characteristic(pk),
        };
    }

    /// <summary>The five Characteristic lines for each stat in the order the games use for ties: HP, Attack, Defense, Speed, Sp. Atk, Sp. Def.
    /// The line is chosen by the highest IV modulo 5 (the row for a stat is its IV's remainder).</summary>
    private static readonly string[][] CharacteristicLines =
    [
        ["Loves to eat", "Often dozes off", "Often scatters things", "Scatters things often", "Likes to relax"],
        ["Proud of its power", "Likes to thrash about", "A little quick tempered", "Likes to fight", "Quick tempered"],
        ["Sturdy body", "Capable of taking hits", "Highly persistent", "Good endurance", "Good perseverance"],
        ["Likes to run", "Alert to sounds", "Impetuous and silly", "Somewhat of a clown", "Quick to flee"],
        ["Highly curious", "Mischievous", "Thoroughly cunning", "Often lost in thought", "Very finicky"],
        ["Strong willed", "Somewhat vain", "Strongly defiant", "Hates to lose", "Somewhat stubborn"],
    ];

    /// <summary>V151-2: the Characteristic of a Gen 4+ Pokemon, or null before Gen 4. Rule (Bulbapedia "Characteristic", same as PKHeX's
    /// PKM.Characteristic): find the highest IV; when several tie, start at the stat numbered (PID, or the encryption constant from Gen 6)
    /// modulo 6 in the order HP, Attack, Defense, Speed, Sp. Atk, Sp. Def and take the first tied stat on the way round; the line is that
    /// stat's row at (its IV modulo 5). Real IVs are used: a Bottle Cap does not change it.</summary>
    public static string? Characteristic(PKM pk)
    {
        if (pk.Format < 4)
        {
            return null;
        }

        int[] ivs = [pk.IV_HP, pk.IV_ATK, pk.IV_DEF, pk.IV_SPE, pk.IV_SPA, pk.IV_SPD];
        var top = ivs.Max();
        var start = (int)((pk.Format >= 6 ? pk.EncryptionConstant : pk.PID) % 6);
        for (var i = 0; i < 6; i++)
        {
            var stat = (start + i) % 6;
            if (ivs[stat] == top)
            {
                return CharacteristicLines[stat][top % 5];
            }
        }

        return null;
    }

    /// <summary>The card for a Vault Pokemon; null when its file cannot be read.</summary>
    public static StatCard? ForVault(string libraryRoot, VaultEntry entry)
    {
        try
        {
            var data = File.ReadAllBytes(new VaultStore(libraryRoot).PathFor(entry));
            var pk = EntityFormat.GetFromBytes(data, EntityFileExtension.GetContextFromExtension(entry.Format, EntityContext.None));
            return pk is null ? null : For(pk);
        }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException)
        {
            return null;
        }
    }

    /// <summary>The six stats (HP max first) PKHeX computes for a copy, with every IV set to <paramref name="iv"/> when given. V149-2: the
    /// range copies drop the Bottle Cap flags, so the range is what the IVs allow and a trained stat's value sits at its top.</summary>
    private static int[] StatsOf(PKM pk, int? iv)
    {
        var copy = pk.Clone();
        if (iv is { } v)
        {
            if (copy is IHyperTrain ht)
            {
                ht.HyperTrainClear();
            }

            // Gen 1/2 derive the HP DV from the others and ignore its setter; Sp. Atk and Sp. Def share the Special DV there.
            copy.IV_ATK = v;
            copy.IV_DEF = v;
            copy.IV_SPE = v;
            copy.IV_SPA = v;
            copy.IV_SPD = v;
            copy.IV_HP = v;
        }

        copy.ResetPartyStats();
        return [copy.Stat_HPMax, copy.Stat_ATK, copy.Stat_DEF, copy.Stat_SPA, copy.Stat_SPD, copy.Stat_SPE];
    }
}
