using System.Globalization;
using PKHeX.Core;

namespace Tallgrass.Core;

/// <summary>Task V17-4e1: what the Collection page filters on. Empty <see cref="Generations"/> means every generation (1 to 5); a null
/// <see cref="Save"/> means every save and the Vault. Shiny only keeps species held as a shiny; missing only keeps species not held.</summary>
public sealed record CollectionFilter(IReadOnlySet<int> Generations, string? Save, bool ShinyOnly, bool MissingOnly)
{
    public static CollectionFilter None { get; } = new(new HashSet<int>(), null, false, false);

    /// <summary>True when any filter narrows the list (the page shows "Reset filters").</summary>
    public bool Active => Generations.Count is > 0 and < 5 || Save is not null || ShinyOnly || MissingOnly;
}

/// <summary>One species on the Collection page. <see cref="Holdings"/> are the matching Pokemon (shiny first, then highest level);
/// <see cref="State"/> follows the save filter.</summary>
public sealed record CollectionEntry(int Species, string Name, int Generation, IReadOnlyList<string> Types, DexState State, IReadOnlyList<DexHolding> Holdings)
{
    public bool Held => State == DexState.Owned;

    public bool Shiny => Holdings.Any(h => h.Shiny);

    public string Number => Species.ToString("000", CultureInfo.InvariantCulture);

    /// <summary>The detail panel's "Also in X, Y" line: the other games (or the Vault) holding it; empty when only one place does.</summary>
    public string Others
    {
        get
        {
            if (Holdings.Count == 0)
            {
                return "";
            }

            var rest = Holdings.Select(h => h.Where).Where(w => w != Holdings[0].Where).Distinct(StringComparer.Ordinal).ToList();
            return rest.Count == 0 ? "" : "Also in " + string.Join(", ", rest);
        }
    }
}

/// <summary>One box of the grid: up to 30 species.</summary>
public sealed record CollectionPage(int Index, int PageCount, IReadOnlyList<CollectionEntry> Entries)
{
    public string Name => "Box " + (Index + 1).ToString(CultureInfo.InvariantCulture);

    /// <summary>"#001 to #030", or "Empty" when the filters match nothing.</summary>
    public string Range => Entries.Count == 0 ? "Empty" : $"#{Entries[0].Number} to #{Entries[^1].Number}";

    public string Of => $"{Index + 1} of {PageCount}";
}

/// <summary>The result of <see cref="CollectionDex.Build"/>: the scope (generation and save filters), how many of it are held (the header
/// ring) and the list the filters leave, cut into boxes of 30.</summary>
public sealed record CollectionView(int Caught, int Total, IReadOnlyList<CollectionEntry> List)
{
    public const int BoxSize = 30;

    public int PageCount => Math.Max(1, (List.Count + BoxSize - 1) / BoxSize);

    /// <summary>Box <paramref name="index"/> (clamped into range).</summary>
    public CollectionPage Page(int index)
    {
        var i = Math.Clamp(index, 0, PageCount - 1);
        return new CollectionPage(i, PageCount, [.. List.Skip(i * BoxSize).Take(BoxSize)]);
    }
}

/// <summary>Task V17-4e1: the Collection page's read model over the Living Dex input: the whole National Dex (1 to 649) across every
/// save and the Vault, with the Hub board's filters (generation, one save, shiny only, missing only). Pure; nothing is written.</summary>
public static class CollectionDex
{
    /// <summary>The generation (1 to 5) a species number belongs to.</summary>
    public static int GenerationOf(int species) => species switch { <= 151 => 1, <= 251 => 2, <= 386 => 3, <= 493 => 4, _ => 5 };

    /// <summary>The save names the picker offers: every game whose save was read, sorted by name.</summary>
    public static IReadOnlyList<string> Saves(LivingDexInput input) =>
        [.. input.Caught.Select(c => c.Where).Distinct(StringComparer.Ordinal).Order(StringComparer.OrdinalIgnoreCase)];

    public static CollectionView Build(LivingDexInput input, CollectionFilter filter)
    {
        var maxSpecies = 649;
        if (filter.Save is not null)
        {
            var one = input.Caught.FirstOrDefault(c => c.Where == filter.Save);
            maxSpecies = one is null ? 649 : Math.Min(649, one.MaxSpecies);
        }

        var held = input.Holdings
            .Where(h => filter.Save is null || h.Where == filter.Save)
            .GroupBy(h => h.Species)
            .ToDictionary(g => g.Key, g => (IReadOnlyList<DexHolding>)[.. g.OrderByDescending(h => h.Shiny).ThenByDescending(h => h.Level)]);
        var caught = input.Caught.Where(c => filter.Save is null || c.Where == filter.Save).SelectMany(c => c.Species).ToHashSet();

        var scope = new List<CollectionEntry>();
        for (var species = 1; species <= maxSpecies; species++)
        {
            var generation = GenerationOf(species);
            if (filter.Generations.Count > 0 && !filter.Generations.Contains(generation))
            {
                continue;
            }

            var holdings = held.GetValueOrDefault(species) ?? [];
            var state = holdings.Count > 0 ? DexState.Owned : caught.Contains(species) ? DexState.CaughtGone : DexState.Missing;
            scope.Add(new CollectionEntry(species, SpeciesName.GetSpeciesName((ushort)species, (int)LanguageID.English), generation, TypesOf(species), state, holdings));
        }

        var list = scope
            .Where(e => (!filter.ShinyOnly || e.Shiny) && (!filter.MissingOnly || !e.Held))
            .ToList();
        return new CollectionView(scope.Count(e => e.Held), scope.Count, list);
    }

    /// <summary>The species' modern type names, one or two ("Fire", "Flying").</summary>
    public static IReadOnlyList<string> TypesOf(int species)
    {
        var info = PersonalTable.B2W2.GetFormEntry((ushort)species, 0);
        var one = BattleHelper.TypeNames[info.Type1];
        return info.Type1 == info.Type2 ? [one] : [one, BattleHelper.TypeNames[info.Type2]];
    }
}
