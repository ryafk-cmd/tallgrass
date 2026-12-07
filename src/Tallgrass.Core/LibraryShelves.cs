namespace Tallgrass.Core;

/// <summary>One shelf in the library window: every imported game for one system, sorted by title.</summary>
public sealed record LibraryShelf(GameSystem System, IReadOnlyList<LibraryEntry> Games);

/// <summary>Groups a library's games into shelves (brief: "shelves (by generation / system)"). UI-framework-
/// agnostic so it's testable without a window.</summary>
public static class LibraryShelves
{
    /// <summary>One shelf per system that has at least one game, in GameSystem declaration order (the
    /// generations' natural progression: GB, GBC, GBA, ...); each shelf's games sorted by title, then
    /// region (so regional variants of the same title sit together).</summary>
    public static IReadOnlyList<LibraryShelf> Group(IEnumerable<LibraryEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        return entries
            .GroupBy(e => e.System)
            .OrderBy(g => (int)g.Key)
            .Select(g => new LibraryShelf(
                g.Key,
                g.OrderBy(e => e.Title, StringComparer.OrdinalIgnoreCase)
                 .ThenBy(e => e.Region, StringComparer.OrdinalIgnoreCase)
                 .ToList()))
            .ToList();
    }
}
