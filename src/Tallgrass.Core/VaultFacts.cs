using PKHeX.Core;

namespace Tallgrass.Core;

/// <summary>Task V142-2: Pokerus state of a Vault Pokemon. <see cref="NotInGame"/> means the generation has no Pokerus (Gen 1), which a filter
/// greys out with a reason instead of showing "none".</summary>
public enum VaultPokerus
{
    NotInGame,
    None,
    Carrying,
    Cured,
}

/// <summary>Task V142-2: the three fields the Vault filters read from the Pokemon file, one value per field or null where the
/// Pokemon's generation does not have the field (never a guess). <see cref="HiddenPowerType"/> is the type name, <see cref="RibbonCount"/>
/// counts the ribbons and marks the Pokemon holds, <see cref="Pokerus"/> is the state.</summary>
public sealed record VaultFacts(VaultPokerus Pokerus, string? HiddenPowerType, int? RibbonCount)
{
    public const string PokerusReason = "Pokerus first appears in Gen 2 (Gold, Silver, Crystal).";
    public const string HiddenPowerReason = "Hidden Power first appears in Gen 2 (Gold, Silver, Crystal).";
    public const string RibbonReason = "Ribbons first appear in Gen 3 (Ruby, Sapphire, Emerald and later).";

    /// <summary>Reads the facts of one Pokemon. Gen 1 has none of the three; Gen 2 has Pokerus and Hidden Power but no ribbons.</summary>
    public static VaultFacts From(PKM pk)
    {
        var format = pk.Format;
        var pokerus = format < 2 ? VaultPokerus.NotInGame
            : pk.PokerusStrain == 0 ? VaultPokerus.None
            : pk.PokerusDays > 0 ? VaultPokerus.Carrying
            : VaultPokerus.Cured;
        string? hp = format < 2 ? null : HiddenPowerName(pk.HPType);
        int? ribbons = format < 3 ? null : RibbonInfo.GetRibbonInfo(pk).Count(r => (r.Type == RibbonValueType.Byte ? r.RibbonCount : r.HasRibbon ? 1 : 0) > 0);
        return new VaultFacts(pokerus, hp, ribbons);
    }

    /// <summary>Reads the facts of a Vault entry from its file; null when the file is missing or unreadable (the row then matches no
    /// filter that needs a fact, and shows no wrong value).</summary>
    public static VaultFacts? Read(string libraryRoot, VaultEntry entry)
    {
        try
        {
            var data = File.ReadAllBytes(new VaultStore(libraryRoot).PathFor(entry));
            var pk = EntityFormat.GetFromBytes(data, EntityFileExtension.GetContextFromExtension(entry.Format, EntityContext.None));
            return pk is null ? null : From(pk);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return null;
        }
    }

    private static string? HiddenPowerName(int type) => type is >= 0 and < 16 ? BattleHelper.TypeNames[type + 1] : null;
}

/// <summary>Task V142-2: the Vault filter chosen on the page. Null / 0 / <see cref="VaultPokerusFilter.Any"/> mean "do not filter".</summary>
public enum VaultPokerusFilter
{
    Any,
    None,
    Carrying,
    Cured,
}

public sealed record VaultFilter(VaultPokerusFilter Pokerus = VaultPokerusFilter.Any, string? HiddenPower = null, int MinRibbons = 0)
{
    public bool IsEmpty => Pokerus == VaultPokerusFilter.Any && HiddenPower is null && MinRibbons <= 0;

    /// <summary>True when the Pokemon passes. A Pokemon whose generation lacks a field the filter asks about does NOT pass (it is not
    /// "none", it is "not in that game"), and so does one whose file could not be read.</summary>
    public bool Matches(VaultFacts? facts)
    {
        if (IsEmpty)
        {
            return true;
        }

        if (facts is null)
        {
            return false;
        }

        if (Pokerus != VaultPokerusFilter.Any && !PokerusMatches(facts.Pokerus))
        {
            return false;
        }

        if (HiddenPower is not null && !string.Equals(facts.HiddenPowerType, HiddenPower, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return MinRibbons <= 0 || (facts.RibbonCount is { } n && n >= MinRibbons);
    }

    /// <summary>True when the Pokemon is hidden by this filter only because its game has no such field (Gen 1 has no Pokerus or
    /// Hidden Power, Gen 1 and 2 no ribbons); the page says so instead of hiding it silently.</summary>
    public bool LacksField(VaultFacts? facts) =>
        facts is not null
        && ((Pokerus != VaultPokerusFilter.Any && facts.Pokerus == VaultPokerus.NotInGame)
            || (HiddenPower is not null && facts.HiddenPowerType is null)
            || (MinRibbons > 0 && facts.RibbonCount is null));

    private bool PokerusMatches(VaultPokerus state) => Pokerus switch
    {
        VaultPokerusFilter.None => state == VaultPokerus.None,
        VaultPokerusFilter.Carrying => state == VaultPokerus.Carrying,
        VaultPokerusFilter.Cured => state == VaultPokerus.Cured,
        _ => true,
    };
}
