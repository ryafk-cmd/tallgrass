namespace Tallgrass.Core;

/// <summary>Task V161-2: one remembered finder search as stored in a game's settings. Kind and Sort are enum names (not numbers), so a
/// reordered enum never changes what an old file means; SecondType is a type id, 0 for none (only a Type search has one).
/// Pinned (task V162-2) is false in a file written before pins existed; it is not part of what makes two searches the same
/// (<see cref="RecentFinderSearches.Same"/>).</summary>
public sealed record RecentFinderSearch(string Kind, int Value, int SecondType, string Sort, bool Pinned = false);

/// <summary>A remembered search read back against this game: what to put in the boxes, and the chip text.</summary>
public sealed record ResolvedFinderSearch(FinderKind Kind, int Value, int SecondType, FinderSort Sort, string Label);

/// <summary>Task V161-2 (plans/V161-2.md): the last five finder searches, newest first, so the finder can offer them again as chips.
/// Task V162-2: a search can be pinned (at most <see cref="MaxPins"/>); pinned searches come first, stay where they are when searched again,
/// and are not counted in the five, so a sixth search never drops one. Pure list logic; the window stores the list through <see cref="GameSettingsStore.SaveFinderRecent"/>.</summary>
public static class RecentFinderSearches
{
    public const int Max = 5;

    /// <summary>Task V162-2: how many searches can be pinned at once.</summary>
    public const int MaxPins = 3;

    /// <summary>The same search, whether pinned or not.</summary>
    public static bool Same(RecentFinderSearch? a, RecentFinderSearch? b) => a is not null && b is not null && a with { Pinned = false } == b with { Pinned = false };

    public static RecentFinderSearch Make(FinderKind kind, int value, int secondType, FinderSort sort) =>
        new(kind.ToString(), value, kind == FinderKind.Type && secondType > 0 ? secondType : 0, sort.ToString());

    /// <summary>The list the way it is kept: no empty entries or repeats, at most <see cref="MaxPins"/> pinned searches first (a further pin
    /// reads as a plain recent one), then at most <see cref="Max"/> others, newest first.</summary>
    public static IReadOnlyList<RecentFinderSearch> Tidy(IReadOnlyList<RecentFinderSearch?>? list)
    {
        List<RecentFinderSearch> distinct = [];
        foreach (var s in list ?? [])
        {
            if (s is not null && !distinct.Any(d => Same(d, s)))
            {
                distinct.Add(s);
            }
        }

        var pins = distinct.Where(s => s.Pinned).Take(MaxPins).ToList();
        var rest = distinct.Where(s => !pins.Contains(s)).Select(s => s with { Pinned = false }).Take(Max);
        return [.. pins, .. rest];
    }

    /// <summary>The list with the search first among the unpinned; an equal search already in it moves up instead of repeating (a pinned
    /// one stays where it is); at most <see cref="Max"/> unpinned are kept.</summary>
    public static IReadOnlyList<RecentFinderSearch> Add(IReadOnlyList<RecentFinderSearch>? list, RecentFinderSearch search)
    {
        var kept = Tidy(list);
        if (kept.Any(s => s.Pinned && Same(s, search)))
        {
            return kept;
        }

        var pins = kept.Where(s => s.Pinned);
        var rest = kept.Where(s => !s.Pinned && !Same(s, search));
        return Tidy([.. pins, search with { Pinned = false }, .. rest]);
    }

    /// <summary>True when the search is pinned or another pin is free.</summary>
    public static bool CanPin(IReadOnlyList<RecentFinderSearch>? list, RecentFinderSearch search)
    {
        var kept = Tidy(list);
        return kept.Any(s => s.Pinned && Same(s, search)) || kept.Count(s => s.Pinned) < MaxPins;
    }

    /// <summary>Pins the search (last among the pins), or unpins it (first among the others). Unchanged when the search is not in the list
    /// or all <see cref="MaxPins"/> pins are used.</summary>
    public static IReadOnlyList<RecentFinderSearch> TogglePin(IReadOnlyList<RecentFinderSearch>? list, RecentFinderSearch search)
    {
        var kept = Tidy(list);
        var found = kept.FirstOrDefault(s => Same(s, search));
        if (found is null || !found.Pinned && !CanPin(kept, search))
        {
            return kept;
        }

        var others = kept.Where(s => s != found).ToList();
        var pins = others.Where(s => s.Pinned);
        var rest = others.Where(s => !s.Pinned);
        return found.Pinned
            ? Tidy([.. pins, found with { Pinned = false }, .. rest])
            : Tidy([.. pins, found with { Pinned = true }, .. rest]);
    }

    /// <summary>The stored search as this game can run it, or null when it cannot (an unknown name, a choice this game lacks, Move or Evolution
    /// while Spoilers are hidden). The label is "Type: Fire + Grass · Speed"; no sort part for Number order.</summary>
    public static ResolvedFinderSearch? Resolve(int generation, bool spoilers, RecentFinderSearch? search)
    {
        // Names only: Enum.TryParse would also take "7" as a kind.
        if (search is null || !Enum.GetNames<FinderKind>().Contains(search.Kind) || !Enum.GetNames<FinderSort>().Contains(search.Sort))
        {
            return null;
        }

        var kind = Enum.Parse<FinderKind>(search.Kind);
        var sort = Enum.Parse<FinderSort>(search.Sort);

        if (!ReferenceFinder.Kinds(generation, spoilers).Contains(kind))
        {
            return null;
        }

        var options = ReferenceFinder.Options(generation, kind);
        var value = options.FirstOrDefault(o => o.Id == search.Value);
        if (value.Name is null)
        {
            return null;
        }

        var label = $"{ReferenceFinder.KindLabel(kind)}: {value.Name}";
        var second = 0;
        if (search.SecondType > 0)
        {
            var secondOption = kind == FinderKind.Type && search.SecondType != search.Value
                ? ReferenceFinder.Options(generation, FinderKind.Type).FirstOrDefault(o => o.Id == search.SecondType)
                : default;
            if (secondOption.Name is null)
            {
                return null;
            }

            second = secondOption.Id;
            label += " + " + secondOption.Name;
        }

        var sortOption = ReferenceFinder.SortOptions(generation).FirstOrDefault(o => o.Sort == sort);
        if (sortOption.Label is null)
        {
            return null;
        }

        if (sort != FinderSort.Number)
        {
            label += " · " + sortOption.Label;
        }

        return new ResolvedFinderSearch(kind, value.Id, second, sort, label);
    }
}
