using PKHeX.Core;

namespace Tallgrass.Core;

/// <summary>Held: the ribbon is at its top value. InProgress: a counted ribbon part-way (Gen 3 contest rank 2 of 4). CanEarn: not held yet
/// and awarded in the games of the Pokemon's own generation (later generations need a transfer first: see LaterNote).</summary>
public enum RibbonStatus
{
    Held,
    InProgress,
    CanEarn,
}

/// <summary>One checklist line. <see cref="Value"/>/<see cref="Max"/> are 0/1 for plain ribbons, the rank or count for counted ones.
/// <see cref="How"/> is the authored "how to earn" text for the games it can still reach; empty for a held ribbon that can't be
/// earned again.</summary>
public sealed record RibbonCheck(string Name, string Label, RibbonStatus Status, int Value, int Max, string How);

/// <summary>Task V145-5: ribbons a Gen 3+ Pokemon holds and can still earn. <see cref="Missed"/> counts ribbons PKHeX says it could
/// hold but no game of its generation awards (games it has already left, or event-only; never listed). <see cref="LaterNote"/> names the next generation that opens more ribbons.</summary>
public sealed record RibbonChecklist(string PokemonName, int Format, IReadOnlyList<RibbonCheck> Ribbons, int Missed, string? LaterNote)
{
    public int HeldCount => Ribbons.Count(r => r.Status == RibbonStatus.Held);

    public int ToEarnCount => Ribbons.Count(r => r.Status != RibbonStatus.Held);

    public IEnumerable<RibbonCheck> Held => Ribbons.Where(r => r.Status == RibbonStatus.Held);

    public IEnumerable<RibbonCheck> ToEarn => Ribbons.Where(r => r.Status != RibbonStatus.Held);
}

public static class RibbonChecklists
{
    public const int LastGeneration = 7;
    public const string Gen1Or2Reason = "Ribbons first appear in Gen 3 (Ruby, Sapphire, Emerald and later).";

    /// <summary>The checklist for one Pokemon; null for Gen 1 and 2 (no ribbons). Read only: works on a clone.</summary>
    public static RibbonChecklist? For(PKM pk)
    {
        if (pk.Format < 3 || pk.Species == 0)
        {
            return null;
        }

        var giveable = Giveable(pk);
        var rows = new List<RibbonCheck>();
        var missed = 0;
        foreach (var info in RibbonInfo.GetRibbonInfo(pk))
        {
            var value = ValueOf(info);
            var top = Math.Max(value, giveable.GetValueOrDefault(info.Name));
            if (top == 0)
            {
                continue;
            }

            var how = RibbonHow.For(info.Name, pk.Format);
            var reachable = how.Length > 0;
            var max = info.Type == RibbonValueType.Byte ? top : 1;
            if (value >= top)
            {
                rows.Add(new RibbonCheck(info.Name, RibbonHow.Label(info.Name), RibbonStatus.Held, value, max, ""));
            }
            else if (reachable)
            {
                rows.Add(new RibbonCheck(info.Name, RibbonHow.Label(info.Name), value > 0 ? RibbonStatus.InProgress : RibbonStatus.CanEarn, value, max, how));
            }
            else if (value > 0)
            {
                rows.Add(new RibbonCheck(info.Name, RibbonHow.Label(info.Name), RibbonStatus.Held, value, value, ""));
            }
            else
            {
                missed++;
            }
        }

        var ordered = rows.OrderBy(r => r.Status == RibbonStatus.Held ? 1 : 0).ThenBy(r => RibbonHow.Order(r.Name)).ToList();
        return new RibbonChecklist(SpeciesName.GetSpeciesName(pk.Species, (int)LanguageID.English), pk.Format, ordered, missed, LaterNote(pk.Format));
    }

    /// <summary>The checklist of one Vault Pokemon, read from its file like <see cref="VaultFacts.Read"/>; null when the file can't be
    /// read or the Pokemon is from Gen 1 or 2.</summary>
    public static RibbonChecklist? ForVault(string libraryRoot, VaultEntry entry)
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

    /// <summary>Gen 3 to 6 Pokemon can move on to newer games inside Tallgrass, where more ribbons wait.</summary>
    private static string? LaterNote(int format) => format switch
    {
        3 => "More ribbons open in Gen 4 after Pal Park.",
        4 => "More ribbons open in Gen 6, through Gen 5 and Poke Transporter.",
        5 => "Gen 5 games award no ribbons; more open in Gen 6 after Poke Transporter.",
        6 => "More ribbons open in Sun and Moon (Gen 7).",
        _ => null,
    };

    /// <summary>Name -> top value PKHeX allows this Pokemon to hold (its origin and format), from a clone; empty if PKHeX can't say.</summary>
    private static Dictionary<string, int> Giveable(PKM pk)
    {
        var clone = pk.Clone();
        try
        {
            RibbonApplicator.SetAllValidRibbons(clone);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or IndexOutOfRangeException or NullReferenceException)
        {
            return new Dictionary<string, int>(StringComparer.Ordinal);
        }

        return RibbonInfo.GetRibbonInfo(clone).Where(r => ValueOf(r) > 0).ToDictionary(r => r.Name, ValueOf, StringComparer.Ordinal);
    }

    private static int ValueOf(RibbonInfo info) => info.Type == RibbonValueType.Byte ? info.RibbonCount : info.HasRibbon ? 1 : 0;
}
