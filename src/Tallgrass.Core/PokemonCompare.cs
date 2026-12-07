using System.Globalization;
using PKHeX.Core;

namespace Tallgrass.Core;

/// <summary>Task V145-3: one line of a side-by-side compare. <see cref="Left"/>/<see cref="Right"/> are display text; a field the
/// Pokemon's generation does not hold reads "Not in Gen N" (never a guess). <see cref="Differs"/> is true only when both sides hold
/// the field and the values differ, so a Gen 1 Pokemon is not "different" for lacking a nature.</summary>
public sealed record CompareRow(string Group, string Label, string Left, string Right, bool Differs);

/// <summary>Task V145-3: two Pokemon side by side, rows in display order (Pokemon, Stats, IVs, EVs, Moves, Ribbons).</summary>
public sealed record PokemonComparison(string LeftName, string RightName, IReadOnlyList<CompareRow> Rows)
{
    public int Differences => Rows.Count(r => r.Differs);

    public IEnumerable<IGrouping<string, CompareRow>> Groups => Rows.GroupBy(r => r.Group);
}

public static class PokemonCompare
{
    public const string Pokemon = "Pokemon";
    public const string Ivs = "IVs";
    public const string Evs = "EVs";
    public const string Moves = "Moves";
    public const string Ribbons = "Ribbons";

    private static readonly string[] StatLabels = ["HP", "Attack", "Defense", "Sp. Atk", "Sp. Def", "Speed"];

    /// <summary>Compares two Pokemon read from saves or the Vault. Read only. Ribbons: one row per ribbon either Pokemon holds.</summary>
    public static PokemonComparison Compare(PKM left, PKM right)
    {
        var strings = GameInfo.Strings;
        var lf = VaultFacts.From(left);
        var rf = VaultFacts.From(right);
        var rows = new List<CompareRow>
        {
            Row(Pokemon, "Species", NameOf(left), NameOf(right)),
            Row(Pokemon, "Level", Num(left.CurrentLevel), Num(right.CurrentLevel)),
            Row(Pokemon, "Shiny", left.IsShiny ? "Yes" : "No", right.IsShiny ? "Yes" : "No"),
            Field(Pokemon, "Nature", left, right, 3, pk => Pick(strings.natures, (int)pk.Nature)),
            Field(Pokemon, "Ability", left, right, 3, pk => Pick(strings.abilitylist, pk.Ability)),
            Field(Pokemon, "Held item", left, right, 2, pk => pk.HeldItem == 0 ? "None" : Pick(strings.itemlist, pk.HeldItem)),
            Field(Pokemon, "Ball", left, right, 3, pk => Pick(strings.balllist, pk.Ball)),
            Row(Pokemon, "Original trainer", OtOf(left), OtOf(right)),
            Row(Pokemon, "Trainer ID", left.TID16.ToString("D5", CultureInfo.InvariantCulture), right.TID16.ToString("D5", CultureInfo.InvariantCulture)),
            Field(Pokemon, "Friendship", left, right, 2, pk => Num(pk.CurrentFriendship)),
            Facts("Pokerus", lf.Pokerus == VaultPokerus.NotInGame ? null : lf.Pokerus.ToString(), rf.Pokerus == VaultPokerus.NotInGame ? null : rf.Pokerus.ToString(), left, right),
            Facts("Hidden Power", lf.HiddenPowerType, rf.HiddenPowerType, left, right),
        };

        int[] li = IvsOf(left), ri = IvsOf(right), le = EvsOf(left), re = EvsOf(right);
        for (var i = 0; i < 6; i++)
        {
            rows.Add(Row(Ivs, StatLabels[i], Num(li[i]), Num(ri[i])));
        }

        for (var i = 0; i < 6; i++)
        {
            rows.Add(Row(Evs, StatLabels[i], Num(le[i]), Num(re[i])));
        }

        rows.AddRange(MoveRows(left, right, strings));
        rows.Add(Facts("Ribbon count", lf.RibbonCount is { } a ? Num(a) : null, rf.RibbonCount is { } b ? Num(b) : null, left, right, Ribbons));
        rows.AddRange(RibbonRows(left, right));
        return new PokemonComparison(NameOf(left), NameOf(right), rows);
    }

    /// <summary>One row per move slot; a slot differs when its move is not anywhere in the other Pokemon's moves, so the same four
    /// moves in another order are not marked.</summary>
    private static IEnumerable<CompareRow> MoveRows(PKM left, PKM right, GameStrings strings)
    {
        ushort[] lm = [left.Move1, left.Move2, left.Move3, left.Move4], rm = [right.Move1, right.Move2, right.Move3, right.Move4];
        for (var i = 0; i < 4; i++)
        {
            var differs = (lm[i] != 0 && !rm.Contains(lm[i])) || (rm[i] != 0 && !lm.Contains(rm[i]));
            yield return new CompareRow(Moves, $"Move {i + 1}", MoveName(strings, lm[i]), MoveName(strings, rm[i]), differs);
        }
    }

    /// <summary>A row per ribbon either Pokemon holds (Gen 3+), "Yes"/"No" or the count for counted ribbons.</summary>
    private static IEnumerable<CompareRow> RibbonRows(PKM left, PKM right)
    {
        var l = HeldRibbons(left);
        var r = HeldRibbons(right);
        if (l is null && r is null)
        {
            yield break;
        }

        var names = (l?.Keys ?? Enumerable.Empty<string>()).Concat(r?.Keys ?? Enumerable.Empty<string>()).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal);
        foreach (var name in names)
        {
            var lt = l is null ? NotIn(left) : l.TryGetValue(name, out var lv) ? RibbonText(lv) : "No";
            var rt = r is null ? NotIn(right) : r.TryGetValue(name, out var rv) ? RibbonText(rv) : "No";
            yield return new CompareRow(Ribbons, RibbonLabel(name), lt, rt, l is not null && r is not null && lt != rt);
        }
    }

    private static Dictionary<string, int>? HeldRibbons(PKM pk) => pk.Format < 3 ? null
        : RibbonInfo.GetRibbonInfo(pk).Select(i => (i.Name, Value: i.Type == RibbonValueType.Byte ? i.RibbonCount : i.HasRibbon ? 1 : 0))
            .Where(i => i.Value > 0).ToDictionary(i => i.Name, i => i.Value, StringComparer.Ordinal);

    private static string RibbonText(int value) => value == 1 ? "Yes" : Num(value);

    private static string RibbonLabel(string name) =>
        GameInfo.Strings.Ribbons.GetNameSafe(name, out var label) && label.Length > 0 ? label : name.Replace("Ribbon", "", StringComparison.Ordinal);

    private static CompareRow Row(string group, string label, string left, string right) =>
        new(group, label, left, right, !string.Equals(left, right, StringComparison.Ordinal));

    /// <summary>A field first held in generation <paramref name="since"/>; older Pokemon read "Not in Gen N".</summary>
    private static CompareRow Field(string group, string label, PKM left, PKM right, int since, Func<PKM, string> read)
    {
        var l = left.Format >= since ? read(left) : null;
        var r = right.Format >= since ? read(right) : null;
        return Facts(label, l, r, left, right, group);
    }

    private static CompareRow Facts(string label, string? l, string? r, PKM left, PKM right, string group = Pokemon) =>
        new(group, label, l ?? NotIn(left), r ?? NotIn(right), l is not null && r is not null && !string.Equals(l, r, StringComparison.Ordinal));

    private static string NotIn(PKM pk) => "Not in Gen " + Num(pk.Format);

    private static string NameOf(PKM pk) => SpeciesName.GetSpeciesName(pk.Species, (int)LanguageID.English);

    private static string OtOf(PKM pk) => pk.OriginalTrainerName.Trim() is { Length: > 0 } ot ? ot : "Unnamed";

    private static string MoveName(GameStrings strings, ushort move) => move == 0 ? "None" : Pick(strings.movelist, move);

    private static string Pick(string[] list, int index) => index >= 0 && index < list.Length && list[index].Length > 0 ? list[index] : "Unknown";

    private static string Num(int value) => value.ToString(CultureInfo.InvariantCulture);

    private static int[] IvsOf(PKM pk) => [pk.IV_HP, pk.IV_ATK, pk.IV_DEF, pk.IV_SPA, pk.IV_SPD, pk.IV_SPE];

    private static int[] EvsOf(PKM pk) => [pk.EV_HP, pk.EV_ATK, pk.EV_DEF, pk.EV_SPA, pk.EV_SPD, pk.EV_SPE];
}
