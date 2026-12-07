using PKHeX.Core;

namespace Tallgrass.Core;

/// <summary>One item a wild Pokémon may hold. <see cref="Percent"/> is null where the chance is not shown (Generation 2, see knowledge/wild-held-items.md).</summary>
public sealed record WildHeldItem(string Name, int? Percent);

/// <summary>Task V158-3: what the reference card says about the items a wild species may hold. <see cref="Items"/> is empty for a species that holds
/// nothing in the wild.</summary>
public sealed record WildHeldItemsCard(int Generation, IReadOnlyList<WildHeldItem> Items)
{
    /// <summary>True when at least one item carries a percentage.</summary>
    public bool HasPercent => Items.Any(i => i.Percent is not null);
}

/// <summary>Task V158-3 (plans/V158-3.md): the wild held items of a species from the generation's own personal table. Generations 3 to 7 follow the
/// 50% (first slot), 5% (second slot), same item in both = 100% rule; Generation 2 shows names only because its chances differ (23% / 2%).
/// Generation 5's third slot (1%, dark grass, Black and White only) is left out. Offline. Generation 1 has no held items.</summary>
public static class WildHeldItems
{
    private const int FirstSlotPercent = 50;
    private const int SecondSlotPercent = 5;

    /// <summary>The card for a species number, or null for Generation 1 or when the generation does not have the species.</summary>
    public static WildHeldItemsCard? Card(int generation, int species)
    {
        if (PokemonReference.WildItemIds(generation, species) is not { } ids)
        {
            return null;
        }

        var names = GameInfo.Strings.GetItemStrings(Context(generation), GameVersion.Any);
        var showPercent = generation >= 3;
        var items = new List<WildHeldItem>();
        if (ids.First > 0 && ids.First == ids.Second)
        {
            items.Add(new WildHeldItem(Name(names, ids.First), showPercent ? 100 : null));
        }
        else
        {
            if (ids.First > 0)
            {
                items.Add(new WildHeldItem(Name(names, ids.First), showPercent ? FirstSlotPercent : null));
            }

            if (ids.Second > 0)
            {
                items.Add(new WildHeldItem(Name(names, ids.Second), showPercent ? SecondSlotPercent : null));
            }
        }

        return new WildHeldItemsCard(generation, items);
    }

    /// <summary>The card's sentence value: "Lucky Punch (50%), Lucky Egg (5%)", names only for Generation 2, "Nothing" when the list is empty.</summary>
    public static string Show(WildHeldItemsCard card) => card.Items.Count == 0
        ? "Nothing"
        : string.Join(", ", card.Items.Select(i => i.Percent is { } p ? $"{i.Name} ({p}%)" : i.Name));

    /// <summary>V159-1: the items any wild species of the generation may hold as (item id, name), sorted by name; empty for Generation 1.</summary>
    public static IReadOnlyList<(int Id, string Name)> ItemOptions(int generation)
    {
        if (generation < 2 || generation > PokemonReference.LastGeneration)
        {
            return [];
        }

        var names = GameInfo.Strings.GetItemStrings(Context(generation), GameVersion.Any);
        var ids = new SortedSet<int>();
        for (var species = 1; species <= PokemonReference.MaxSpecies(generation); species++)
        {
            if (PokemonReference.WildItemIds(generation, species) is { } held)
            {
                ids.Add(held.First);
                ids.Add(held.Second);
            }
        }

        ids.Remove(0);
        return [.. ids.Select(id => (id, Name(names, id))).OrderBy(o => o.Item2, StringComparer.Ordinal)];
    }

    /// <summary>V159-1: every species that may hold this item in the wild, lowest number first. The note is the chance (50%, 5%, 100% when both slots
    /// hold it) for Generations 3 to 7 and empty for Generation 2, the same rule as the card.</summary>
    public static IReadOnlyList<FinderHit> Holders(int generation, int itemId)
    {
        var hits = new List<FinderHit>();
        if (itemId <= 0)
        {
            return hits;
        }

        var names = GameInfo.GetStrings("en").specieslist;
        for (var species = 1; species <= PokemonReference.MaxSpecies(generation); species++)
        {
            if (PokemonReference.WildItemIds(generation, species) is not { } held || (held.First != itemId && held.Second != itemId))
            {
                continue;
            }

            var percent = held.First == held.Second ? 100 : held.First == itemId ? FirstSlotPercent : SecondSlotPercent;
            hits.Add(new FinderHit(species, names[species], generation >= 3 ? $"{percent}%" : ""));
        }

        return hits;
    }

    private static string Name(string[] names, int id) => id > 0 && id < names.Length ? names[id] : $"Item {id}";

    private static EntityContext Context(int generation) => generation switch
    {
        2 => EntityContext.Gen2,
        3 => EntityContext.Gen3,
        4 => EntityContext.Gen4,
        5 => EntityContext.Gen5,
        6 => EntityContext.Gen6,
        _ => EntityContext.Gen7,
    };
}
