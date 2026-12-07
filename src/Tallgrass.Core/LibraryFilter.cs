namespace Tallgrass.Core;

/// <summary>Official / ROM hack facet of <see cref="LibraryFilter"/>.</summary>
public enum HackFacet
{
    Any,
    OfficialOnly,
    HacksOnly,
}

/// <summary>Task D1-7: the library's filter chips and search box, UI-framework-agnostic. Immutable: every change
/// returns a new filter. Chips combine the way shopping filters do: choices inside one facet (two systems, two
/// regions) are OR, different facets are AND, and the search text must match too. Facets so far come from what the
/// manifest already records (system, generation, region, official / hack) plus one save-derived fact ("has a
/// save"); the richer catalogue facets (features, badges, play time) arrive with their data files.</summary>
public sealed record LibraryFilter
{
    public static readonly LibraryFilter None = new();

    public string Search { get; init; } = "";

    public IReadOnlySet<GameSystem> Systems { get; init; } = new HashSet<GameSystem>();

    public IReadOnlySet<int> Generations { get; init; } = new HashSet<int>();

    public IReadOnlySet<string> Regions { get; init; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

    public HackFacet Hack { get; init; } = HackFacet.Any;

    public bool HasSaveOnly { get; init; }

    /// <summary>Task V12-4: chosen hack facet values. Values of one facet are OR, different facets AND; any choice also means
    /// "hacks only" (an official game has no hack facets).</summary>
    public IReadOnlySet<HackFacetValue> HackChoices { get; init; } = new HashSet<HackFacetValue>();

    /// <summary>True when nothing narrows the library (the "Clear filters" button hides itself).</summary>
    public bool IsEmpty =>
        Search.Trim().Length == 0 && Systems.Count == 0 && Generations.Count == 0 && Regions.Count == 0
        && Hack == HackFacet.Any && !HasSaveOnly && HackChoices.Count == 0;

    /// <summary>How many chips are on (the search text is not a chip); the Filter button says "Filter · N on".</summary>
    public int ActiveCount =>
        Systems.Count + Generations.Count + Regions.Count + HackChoices.Count + (Hack == HackFacet.Any ? 0 : 1) + (HasSaveOnly ? 1 : 0);

    public LibraryFilter WithSearch(string? text) => this with { Search = text ?? "" };

    public LibraryFilter ToggleSystem(GameSystem system) => this with { Systems = Toggle(Systems, system) };

    public LibraryFilter ToggleGeneration(int generation) => this with { Generations = Toggle(Generations, generation) };

    public LibraryFilter ToggleRegion(string region) =>
        this with { Regions = Toggle(Regions, region, StringComparer.OrdinalIgnoreCase) };

    /// <summary>Selecting the facet's active value again clears it (the chip toggles off).</summary>
    public LibraryFilter WithHack(HackFacet facet) => this with { Hack = Hack == facet ? HackFacet.Any : facet };

    public LibraryFilter ToggleHasSave() => this with { HasSaveOnly = !HasSaveOnly };

    public LibraryFilter ToggleHackChoice(HackFacetValue value) => this with { HackChoices = Toggle(HackChoices, value) };

    /// <param name="hasSave">Whether the game has real progress on disk; only asked when "has a save" is on.</param>
    /// <param name="hackFacets">The facet values of a hack (<see cref="HackFacets.For"/>); only asked when a hack facet is chosen.</param>
    public bool Matches(LibraryEntry entry, Func<LibraryEntry, bool> hasSave, Func<LibraryEntry, IReadOnlyList<HackFacetValue>>? hackFacets = null)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(hasSave);

        if (Systems.Count > 0 && !Systems.Contains(entry.System))
        {
            return false;
        }

        if (Generations.Count > 0 && !Generations.Contains(entry.Generation))
        {
            return false;
        }

        if (Regions.Count > 0 && !Regions.Contains(entry.Region))
        {
            return false;
        }

        if ((Hack == HackFacet.OfficialOnly && entry.IsHack) || (Hack == HackFacet.HacksOnly && !entry.IsHack))
        {
            return false;
        }

        if (HasSaveOnly && !hasSave(entry))
        {
            return false;
        }

        if (HackChoices.Count > 0)
        {
            var have = hackFacets?.Invoke(entry) ?? [];
            foreach (var facet in HackChoices.Select(c => c.Key).Distinct())
            {
                if (!have.Any(v => HackChoices.Contains(v) && v.Key == facet))
                {
                    return false;
                }
            }
        }

        return SearchMatches(entry);
    }

    /// <summary>Every whitespace-separated word must appear (any case) in the title, region, system name or
    /// generation ("gen 4" and "gen4" both work), so "gold usa" and "ds platinum" find what they say.</summary>
    private bool SearchMatches(LibraryEntry entry)
    {
        var words = Search.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0)
        {
            return true;
        }

        var hay = $"{entry.Title} {entry.Region} {entry.System.DisplayName()} gen {entry.Generation} gen{entry.Generation} {(entry.IsHack ? "rom hack" : "official")}";
        return words.All(w => hay.Contains(w, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Filters shelves, dropping shelves left empty.</summary>
    public IReadOnlyList<LibraryShelf> Apply(IEnumerable<LibraryShelf> shelves, Func<LibraryEntry, bool> hasSave, Func<LibraryEntry, IReadOnlyList<HackFacetValue>>? hackFacets = null)
    {
        ArgumentNullException.ThrowIfNull(shelves);
        if (IsEmpty)
        {
            return shelves.ToList();
        }

        return shelves
            .Select(s => new LibraryShelf(s.System, s.Games.Where(g => Matches(g, hasSave, hackFacets)).ToList()))
            .Where(s => s.Games.Count > 0)
            .ToList();
    }

    private static HashSet<T> Toggle<T>(IReadOnlySet<T> set, T value, IEqualityComparer<T>? comparer = null)
    {
        var next = new HashSet<T>(set, comparer);
        if (!next.Remove(value))
        {
            next.Add(value);
        }

        return next;
    }
}

/// <summary>Which chips the current library offers: only values that exist, so a library with no hacks shows no
/// hack chips. Ordered the way shelves are (system, generation) with regions alphabetical.</summary>
public sealed record LibraryFacets(
    IReadOnlyList<GameSystem> Systems,
    IReadOnlyList<int> Generations,
    IReadOnlyList<string> Regions,
    bool HasHacks,
    bool HasOfficial)
{
    public static LibraryFacets From(IEnumerable<LibraryEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        var all = entries.ToList();
        return new LibraryFacets(
            all.Select(e => e.System).Distinct().OrderBy(s => (int)s).ToList(),
            all.Select(e => e.Generation).Where(g => g > 0).Distinct().Order().ToList(),
            all.Select(e => e.Region).Where(r => r.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase)
                .Order(StringComparer.OrdinalIgnoreCase).ToList(),
            all.Any(e => e.IsHack),
            all.Any(e => !e.IsHack));
    }
}
