namespace Tallgrass.Core;

/// <summary>Task V15-6: the text of one Vault page row (name, level, legality flag, origin game), kept in Core so it is testable.</summary>
public static class VaultPage
{
    /// <summary>"Pikachu Lv7 - from Pokémon Red Version (Gen 1) - legal"; a nickname is shown after the species, a shiny is marked, and a
    /// Pokemon PKHeX does not call legal shows "flag" instead (the reason is the row's tooltip, never a block). V200-11: the game is its
    /// catalogue title (<see cref="VaultService.FromGameTitle"/>), never the ROM file stem or header name.</summary>
    public static string Row(VaultEntry e, IEnumerable<LibraryEntry>? games = null)
    {
        var name = e.SpeciesName
            + (e.Nickname.Length > 0 && !string.Equals(e.Nickname, e.SpeciesName, StringComparison.OrdinalIgnoreCase) ? $" \"{e.Nickname}\"" : "")
            + $" Lv{e.Level}" + (e.IsShiny ? " shiny" : "");
        var origin = e.FromGame.Length == 0 ? $"Gen {e.Generation}" : $"from {VaultService.FromGameTitle(e.FromGame, games ?? [])} (Gen {e.Generation})";
        return $"{name} - {origin} - {(e.Legal ? "legal" : "flag: " + e.LegalityNote)}";
    }

    /// <summary>Task V149-3: the Starred filter (vault-stars): only starred Pokemon when it is on, every one otherwise, order kept.</summary>
    public static List<VaultEntry> Starred(IEnumerable<VaultEntry> entries, bool starredOnly) => [.. entries.Where(e => !starredOnly || e.Starred)];

    /// <summary>Task V115-13b: the type chips on a Vault card, one or two names. Gen 1-3 use that generation's own table (Gen 1 has no
    /// Fairy or Steel); later ones use the modern table. Empty for a slot with no species.</summary>
    public static IReadOnlyList<string> Types(int generation, int species)
    {
        if (species < 1)
        {
            return [];
        }

        if (generation is >= 1 and <= 3)
        {
            if (species > (generation == 1 ? 151 : generation == 2 ? 251 : 386))
            {
                return [];
            }

            var (a, b) = BattleHelper.SpeciesTypes(generation, species);
            var one = BattleHelper.TypeNames[a];
            return a == b ? [one] : [one, BattleHelper.TypeNames[b]];
        }

        try
        {
            return CollectionDex.TypesOf(species);
        }
        catch (Exception ex) when (ex is ArgumentException or IndexOutOfRangeException)
        {
            return [];
        }
    }
}
