using System.Text.Json.Serialization;

namespace Tallgrass.Core;

/// <summary>Task V119-3: how a shelf gets its games.</summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ShelfKind
{
    /// <summary>Games added by hand (the card's right-click menu).</summary>
    Manual,

    /// <summary>Games that match a saved filter, worked out each time Home is drawn.</summary>
    Filter,
}

/// <summary>The saved filter of a filter shelf: every part that is set must match (systems are OR among themselves).</summary>
public sealed class ShelfFilter
{
    public List<GameSystem> Systems { get; set; } = [];

    [JsonConverter(typeof(JsonStringEnumConverter))]
    public HackFacet Hack { get; set; } = HackFacet.Any;

    /// <summary>Only games with a Nuzlocke run saved.</summary>
    public bool HasNuzlockeRun { get; set; }

    public bool IsEmpty => Systems.Count == 0 && Hack == HackFacet.Any && !HasNuzlockeRun;

    public bool Matches(LibraryEntry entry, Func<LibraryEntry, bool> hasNuzlockeRun) =>
        (Systems.Count == 0 || Systems.Contains(entry.System))
        && (Hack == HackFacet.Any || (Hack == HackFacet.HacksOnly) == entry.IsHack)
        && (!HasNuzlockeRun || hasNuzlockeRun(entry));
}

/// <summary>One named shelf on Home. Games are kept by id (never copied), so a game removed from the library just stops showing.</summary>
public sealed class OwnShelf
{
    public string Id { get; set; } = "";

    public string Name { get; set; } = "";

    public ShelfKind Kind { get; set; }

    public List<string> Games { get; set; } = [];

    public ShelfFilter Filter { get; set; } = new();
}

/// <summary>A shelf with the games it shows right now.</summary>
public sealed record ResolvedShelf(OwnShelf Shelf, IReadOnlyList<LibraryEntry> Games);

/// <summary>Task V119-3: Ryan's own shelves (manual and saved-filter) in Shelves.json, beside the pins (<see cref="PinStore"/> keeps the
/// pinned list in the same file and never drops the shelves). Names are 1-40 characters and unique ignoring case.</summary>
public sealed class ShelfStore(string libraryRoot)
{
    public const int MaxNameLength = 40;

    private readonly PinStore file = new(libraryRoot);

    public IReadOnlyList<OwnShelf> Read(Action<string>? onQuarantined = null) => file.ReadState(onQuarantined).Shelves;

    /// <summary>Why <paramref name="name"/> cannot be a shelf name (the one plain line the dialog shows), or null when it is fine.
    /// <paramref name="exceptId"/> is the shelf being renamed, which may keep its own name.</summary>
    public string? NameProblem(string? name, string? exceptId = null) => Problem(Read(), name, exceptId);

    private static string? Problem(IEnumerable<OwnShelf> shelves, string? name, string? exceptId)
    {
        var trimmed = (name ?? "").Trim();
        if (trimmed.Length == 0)
        {
            return "Give the shelf a name.";
        }

        if (trimmed.Length > MaxNameLength)
        {
            return $"Use {MaxNameLength} characters or fewer.";
        }

        return shelves.Any(s => s.Id != exceptId && string.Equals(s.Name, trimmed, StringComparison.OrdinalIgnoreCase))
            ? "A shelf with that name already exists."
            : null;
    }

    /// <summary>Makes a shelf and returns it; throws <see cref="ArgumentException"/> with <see cref="NameProblem"/>'s line for a bad name.</summary>
    public OwnShelf Create(string name, ShelfKind kind, ShelfFilter? filter = null)
    {
        Change(state =>
        {
            RequireName(state, name, null);
            state.Shelves.Add(new OwnShelf { Id = Guid.NewGuid().ToString("N"), Name = name.Trim(), Kind = kind, Filter = kind == ShelfKind.Filter ? filter ?? new ShelfFilter() : new ShelfFilter() });
        });
        return Read()[^1];
    }

    public void Rename(string shelfId, string name) => Change(state =>
    {
        RequireName(state, name, shelfId);
        Find(state, shelfId).Name = name.Trim();
    });

    public void SetFilter(string shelfId, ShelfFilter filter) => Change(state => Find(state, shelfId).Filter = filter);

    /// <summary>Deletes the shelf only; no game, save or pin is touched.</summary>
    public void Delete(string shelfId) => Change(state => state.Shelves.RemoveAll(s => s.Id == shelfId));

    /// <summary>Adds the game to a manual shelf (once); false if it was already there.</summary>
    public bool Add(string shelfId, LibraryEntry entry)
    {
        var added = false;
        Change(state =>
        {
            var shelf = Find(state, shelfId);
            var id = file.GameIdOf(entry);
            if (shelf.Kind == ShelfKind.Manual && !shelf.Games.Contains(id, StringComparer.OrdinalIgnoreCase))
            {
                shelf.Games.Add(id);
                added = true;
            }
        });
        return added;
    }

    public void Remove(string shelfId, LibraryEntry entry) => Change(state =>
    {
        var id = file.GameIdOf(entry);
        Find(state, shelfId).Games.RemoveAll(g => string.Equals(g, id, StringComparison.OrdinalIgnoreCase));
    });

    public bool Contains(OwnShelf shelf, LibraryEntry entry) =>
        shelf.Games.Contains(file.GameIdOf(entry), StringComparer.OrdinalIgnoreCase);

    /// <summary>The games of one shelf among <paramref name="entries"/>: a manual shelf in the order they were added (games no longer in
    /// the library are skipped), a filter shelf in library order.</summary>
    public IReadOnlyList<LibraryEntry> GamesOf(OwnShelf shelf, IReadOnlyList<LibraryEntry> entries, Func<LibraryEntry, bool>? hasNuzlockeRun = null)
    {
        if (shelf.Kind == ShelfKind.Filter)
        {
            var run = hasNuzlockeRun ?? (_ => false);
            return [.. entries.Where(e => shelf.Filter.Matches(e, run))];
        }

        var byId = entries.GroupBy(file.GameIdOf, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
        return [.. shelf.Games.Where(byId.ContainsKey).Select(id => byId[id])];
    }

    /// <summary>Every shelf with its games, in shelf order; an empty shelf is kept so it can still be edited.</summary>
    public IReadOnlyList<ResolvedShelf> Resolve(IReadOnlyList<LibraryEntry> entries, Func<LibraryEntry, bool>? hasNuzlockeRun = null) =>
        [.. Read().Select(s => new ResolvedShelf(s, GamesOf(s, entries, hasNuzlockeRun)))];

    /// <summary>True when a Nuzlocke run file exists for the game (found by ROM name, as <see cref="MilestoneStore"/> does).</summary>
    public bool HasNuzlockeRun(LibraryEntry entry)
    {
        var folder = new NuzlockeStore(libraryRoot).FolderPath;
        if (!Directory.Exists(folder))
        {
            return false;
        }

        var name = Path.GetFileNameWithoutExtension(entry.LibraryFileName);
        var suffix = "-" + new string([.. name.Select(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' ? c : '_')]) + ".json";
        return Directory.EnumerateFiles(folder, "*" + suffix).Any();
    }

    private static void RequireName(PinState state, string name, string? exceptId)
    {
        if (Problem(state.Shelves, name, exceptId) is { } problem)
        {
            throw new ArgumentException(problem, nameof(name));
        }
    }

    private static OwnShelf Find(PinState state, string shelfId) =>
        state.Shelves.FirstOrDefault(s => s.Id == shelfId) ?? throw new ArgumentException("That shelf no longer exists.", nameof(shelfId));

    private void Change(Action<PinState> edit)
    {
        var state = file.ReadState();
        edit(state);
        file.WriteState(state);
    }
}
