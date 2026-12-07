using PKHeX.Core;

namespace Tallgrass.Core;

/// <summary>One row of the reference card's abilities: its slot label ("Ability 1", "Ability 2", "Hidden ability", or "Ability" when the species has only one) and name.</summary>
public sealed record AbilityFactsRow(string Slot, string Name);

/// <summary>Task V153-2: the abilities a species can have, as the reference card shows them.</summary>
public sealed record AbilityFactsCard(int Generation, IReadOnlyList<AbilityFactsRow> Rows);

/// <summary>Task V153-2 (plans/V153-2.md): Ability 1, Ability 2 and the hidden ability of a species from the generation's own personal table in
/// PKHeX (Generation 3 to 7; hidden abilities from Generation 5), named from PKHeX's English ability list. Offline. Generations 1 and 2 have no abilities.</summary>
public static class AbilityFacts
{
    /// <summary>The card for a species number, or null for Generation 1 or 2 or when the generation does not have the species.</summary>
    public static AbilityFactsCard? Card(int generation, int species)
    {
        if (PokemonReference.AbilityIds(generation, species) is not { } ids)
        {
            return null;
        }

        var (first, second, hidden) = ids;

        var names = GameInfo.GetStrings("en").abilitylist;
        string Name(int id) => id > 0 && id < names.Length ? names[id] : "";

        var rows = new List<AbilityFactsRow>();
        void Add(string slot, int id, bool skipRepeat = true)
        {
            var name = Name(id);
            if (name.Length > 0 && (!skipRepeat || rows.All(r => r.Name != name)))
            {
                rows.Add(new AbilityFactsRow(slot, name));
            }
        }

        // One regular ability is stored as the same id twice (Gen 3 and 4) or with a zero second slot: show it once, as "Ability".
        var single = second == 0 || second == first;
        Add(single ? "Ability" : "Ability 1", first);
        if (!single)
        {
            Add("Ability 2", second);
        }

        // The hidden row always shows, even when it names the same ability as slot 1 (the card says so rather than hide a slot).
        Add("Hidden ability", hidden, skipRepeat: false);
        return rows.Count == 0 ? null : new AbilityFactsCard(generation, rows);
    }
}
