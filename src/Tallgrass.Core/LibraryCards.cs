namespace Tallgrass.Core;

/// <summary>Task V17-6a: how the library's cover grid is ordered.</summary>
public enum LibrarySort
{
    RecentlyPlayed,
    Title,
    Console,
}

/// <summary>One cover card of the library grid (boards Main and HubGame): the game, its console label, accent, short name and the
/// "saved 2 h ago" line. <see cref="SavedAt"/> is null for a game with no save yet. <see cref="Versions"/> (V182-2) holds every dump of
/// a grouped tile in library order, <see cref="Entry"/> among them; null when the tile is one file.</summary>
public sealed record LibraryCard(LibraryEntry Entry, string ConsoleLabel, string Accent, string ShortName, DateTimeOffset? SavedAt, string SavedLine,
    string VariantLabel = "", IReadOnlyList<LibraryEntry>? Versions = null);

/// <summary>Task V17-6a: what the library grid shows, with no UI in it so a test drives it. Uses the TV screen's console pills
/// (All, GB, GBC, GBA, DS, 3DS, Hacks), so the two screens agree. Nothing calls this until V17-6c draws the grid.</summary>
public static class LibraryCards
{
    /// <summary>The pills to draw: All always, then each console (and Hacks) that has a game in <paramref name="library"/>.</summary>
    public static IReadOnlyList<TvConsole> Pills(IReadOnlyList<LibraryEntry> library)
    {
        ArgumentNullException.ThrowIfNull(library);
        return Enum.GetValues<TvConsole>().Where(p => p == TvConsole.All || TvShelf.Matching(library, p).Count > 0).ToList();
    }

    /// <summary>The cards for one pill in the chosen order. <paramref name="savedAt"/> says when a game was last saved (null = never);
    /// <see cref="SavedAtOf"/> reads the real save file. With <paramref name="groupRevisions"/> (V182-2, the comfort switch) a game and
    /// its <see cref="TwinsOf"/> dumps make one card labelled "<n> versions", showing the one played last (<see cref="FaceOf"/>).</summary>
    public static IReadOnlyList<LibraryCard> Build(IReadOnlyList<LibraryEntry> library, TvConsole pill, LibrarySort sort,
        DateTimeOffset now, Func<LibraryEntry, DateTimeOffset?> savedAt, Func<LibraryEntry, DateTimeOffset?>? lastPlayed = null,
        Func<LibraryEntry, string?>? sampledAccent = null, bool groupRevisions = false)
    {
        ArgumentNullException.ThrowIfNull(library);
        ArgumentNullException.ThrowIfNull(savedAt);
        // V17-8b L6: "Recently played" orders by the journal's last session when there is one (a game played but not saved
        // still counts); the "saved ..." line keeps saying when the save was written.
        var matching = TvShelf.Matching(library, pill);
        var at = new Dictionary<LibraryEntry, (DateTimeOffset? Saved, DateTimeOffset? Played)>(ReferenceEqualityComparer.Instance);
        foreach (var e in matching)
        {
            if (!at.ContainsKey(e))
            {
                var saved = savedAt(e);
                at[e] = (saved, Newest(lastPlayed?.Invoke(e), saved));
            }
        }

        var cards = Groups(matching, groupRevisions)
            .Select(g => (Group: g, Face: FaceOf(g, e => at[e].Played)))
            .Select(x => (Card: new LibraryCard(x.Face, ConsoleLabel(x.Face.System), AccentOf(x.Face, sampledAccent),
                TvShelf.ShortName(x.Face.Title), at[x.Face].Saved, SavedLine(at[x.Face].Saved, now),
                x.Group.Count > 1 ? x.Group.Count + " versions" : VariantLabel(x.Face, library), x.Group.Count > 1 ? x.Group : null),
                at[x.Face].Played))
            .ToList();
        var byTitle = StringComparer.OrdinalIgnoreCase;
        return sort switch
        {
            LibrarySort.RecentlyPlayed => cards.OrderBy(c => c.Played is null).ThenByDescending(c => c.Played)
                .ThenBy(c => c.Card.Entry.Title, byTitle).Select(c => c.Card).ToList(),
            LibrarySort.Console => cards.Select(c => c.Card).OrderBy(c => (int)c.Entry.System).ThenBy(c => c.Entry.Title, byTitle)
                .ThenBy(c => c.Entry.Region, byTitle).ToList(),
            _ => cards.Select(c => c.Card).OrderBy(c => c.Entry.Title, byTitle).ThenBy(c => c.Entry.Region, byTitle).ToList(),
        };
    }

    /// <summary>V115-8: the table accent for a game the table knows; a hack or unknown title takes the accent sampled from its cover
    /// picture (<see cref="CoverAccent"/>) when there is one, else <see cref="GameAccent.Default"/>.</summary>
    private static string AccentOf(LibraryEntry entry, Func<LibraryEntry, string?>? sampled)
    {
        if (GameAccent.Known(entry.Title))
        {
            return GameAccent.For(entry.Title);
        }

        return sampled?.Invoke(entry) is { Length: > 0 } hex ? hex : GameAccent.Default;
    }

    /// <summary>V115-8 (b, c): the small label that tells look-alike tiles apart. A hack says "Hack"; a game of which the library holds
    /// another dump (the same short name on the same console, e.g. Crystal and Crystal Rev 1) says its revision ("Rev 1"), else its
    /// region, else "Original" (the dump with no revision next to a revised one) or "Copy n". Empty for a game that has no twin.</summary>
    public static string VariantLabel(LibraryEntry entry, IReadOnlyList<LibraryEntry> library)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(library);
        if (entry.IsHack)
        {
            return "Hack";
        }

        var name = TvShelf.ShortName(entry.Title);
        var twins = TwinsOf(entry, library);
        if (twins.Count == 0)
        {
            return "";
        }

        if (RevisionOf(entry) is { } rev)
        {
            return "Rev " + rev;
        }

        if (twins.Any(o => !string.Equals(o.Region, entry.Region, StringComparison.OrdinalIgnoreCase)))
        {
            return entry.Region;
        }

        if (twins.Any(o => RevisionOf(o) is not null))
        {
            return "Original";
        }

        var same = library.Where(o => !o.IsHack && o.System == entry.System && string.Equals(TvShelf.ShortName(o.Title), name, StringComparison.OrdinalIgnoreCase))
            .OrderBy(o => o.Sha256, StringComparer.OrdinalIgnoreCase).ToList();
        return "Copy " + (same.FindIndex(o => string.Equals(o.Sha256, entry.Sha256, StringComparison.OrdinalIgnoreCase)) + 1);
    }

    /// <summary>V182-2: the other dumps of the same game in <paramref name="library"/>: not hacks, the same console, the same short name
    /// (e.g. Crystal and Crystal Rev 1, a Japanese and a USA Red, two copies of Pearl), another hash. Empty for a hack.</summary>
    public static IReadOnlyList<LibraryEntry> TwinsOf(LibraryEntry entry, IReadOnlyList<LibraryEntry> library)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(library);
        if (entry.IsHack)
        {
            return [];
        }

        var name = TvShelf.ShortName(entry.Title);
        return library.Where(o => !o.IsHack && o.System == entry.System && !string.Equals(o.Sha256, entry.Sha256, StringComparison.OrdinalIgnoreCase)
            && string.Equals(TvShelf.ShortName(o.Title), name, StringComparison.OrdinalIgnoreCase)).ToList();
    }

    /// <summary>V182-2: <paramref name="entry"/> and its <see cref="TwinsOf"/> dumps in library order: what the Game page's version
    /// picker lists. Just the entry when it has no twin.</summary>
    public static IReadOnlyList<LibraryEntry> VersionsOf(LibraryEntry entry, IReadOnlyList<LibraryEntry> library)
    {
        var twins = TwinsOf(entry, library);
        return twins.Count == 0 ? [entry] : library.Where(o => o == entry || twins.Contains(o)).ToList();
    }

    /// <summary>V182-2: the Game page picker's name for each of <paramref name="versions"/> (from <see cref="VersionsOf"/>): its
    /// <see cref="VariantLabel"/>, with ", copy n" added where two share one label (two dumps of the same revision).</summary>
    public static IReadOnlyList<string> VersionLabels(IReadOnlyList<LibraryEntry> versions, IReadOnlyList<LibraryEntry> library)
    {
        ArgumentNullException.ThrowIfNull(versions);
        var labels = versions.Select(v => VariantLabel(v, library)).ToList();
        return labels.Select((label, i) => labels.Count(l => l == label) < 2 ? label
            : label + ", copy " + (labels.Take(i).Count(l => l == label) + 1).ToString(System.Globalization.CultureInfo.InvariantCulture)).ToList();
    }

    /// <summary>V182-2: the dump a grouped tile shows and opens: the one played last (<paramref name="played"/>, null = never), else the
    /// highest "(Rev N)" (none counts as 0), else the first in the list.</summary>
    public static LibraryEntry FaceOf(IReadOnlyList<LibraryEntry> versions, Func<LibraryEntry, DateTimeOffset?> played)
    {
        ArgumentNullException.ThrowIfNull(versions);
        ArgumentNullException.ThrowIfNull(played);
        // MaxBy over a reference type gives null for an empty list (over a tuple it throws), so nothing played falls through.
        if (versions.Where(e => played(e) is not null).MaxBy(played) is { } last)
        {
            return last;
        }

        return versions.MaxBy(e => RevisionOf(e) ?? 0) ?? throw new ArgumentException("No versions.", nameof(versions));
    }

    /// <summary>The N of "(Rev N)" in the title or the dump's file name; null when it names no revision.</summary>
    private static int? RevisionOf(LibraryEntry entry)
    {
        var rev = System.Text.RegularExpressions.Regex.Match(entry.Title + " " + entry.SourceFileName, @"\(Rev (\d+)\)");
        return rev.Success && int.TryParse(rev.Groups[1].ValueSpan, System.Globalization.CultureInfo.InvariantCulture, out var n) ? n : null;
    }

    /// <summary>One group per tile, in library order: each game with its twins when <paramref name="group"/> is on, else one per entry.</summary>
    private static List<IReadOnlyList<LibraryEntry>> Groups(IReadOnlyList<LibraryEntry> games, bool group)
    {
        if (!group)
        {
            return games.Select(g => (IReadOnlyList<LibraryEntry>)[g]).ToList();
        }

        var groups = new List<IReadOnlyList<LibraryEntry>>();
        var placed = new HashSet<LibraryEntry>(ReferenceEqualityComparer.Instance);
        foreach (var game in games)
        {
            if (placed.Add(game))
            {
                groups.Add(VersionsOf(game, games).Where(e => ReferenceEquals(e, game) || placed.Add(e)).ToList());
            }
        }

        return groups;
    }

    private static DateTimeOffset? Newest(DateTimeOffset? a, DateTimeOffset? b) => a is null ? b : b is null ? a : a > b ? a : b;

    /// <summary>When each game's newest journal session ended (or started); the lookup reads the journals once, not per card.
    /// A game with no session, or an unreadable journal, answers null.</summary>
    public static Func<LibraryEntry, DateTimeOffset?> LastPlayedLookup(string libraryRoot, Action<string>? log = null)
    {
        var journal = new JournalStore(libraryRoot);
        var byGame = new Dictionary<string, DateTimeOffset>(StringComparer.OrdinalIgnoreCase);
        try
        {
            foreach (var state in journal.ReadAll(m => log?.Invoke($"journal: {m}")))
            {
                var times = state.Sessions.Select(s => s.EndTime ?? s.StartTime).Where(t => t is not null).Select(t => t!.Value).ToList();
                if (times.Count > 0)
                {
                    byGame[state.GameId] = times.Max();
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            log?.Invoke($"library last played: {ex.Message}");
        }

        return entry => byGame.TryGetValue(journal.KeyFor(Path.Combine(libraryRoot, entry.LibraryFileName)), out var at) ? at : null;
    }

    /// <summary>The short console name on a card: "GB", "GBC", "GBA", "DS" or "3DS".</summary>
    public static string ConsoleLabel(GameSystem system) => system switch
    {
        GameSystem.GameBoy => "GB",
        GameSystem.GameBoyColor => "GBC",
        GameSystem.GameBoyAdvance => "GBA",
        GameSystem.NintendoDS => "DS",
        GameSystem.Nintendo3DS => "3DS",
        _ => "",
    };

    /// <summary>"saved 2 h ago" (the board's wording); a game with no save says "not played yet".</summary>
    public static string SavedLine(DateTimeOffset? savedAt, DateTimeOffset now)
    {
        if (savedAt is not { } at)
        {
            return "not played yet";
        }

        var ago = now - at;
        if (ago < TimeSpan.FromMinutes(2))
        {
            return "saved just now";
        }

        if (ago < TimeSpan.FromHours(1))
        {
            return $"saved {(int)ago.TotalMinutes} min ago";
        }

        if (ago < TimeSpan.FromHours(24))
        {
            return $"saved {(int)ago.TotalHours} h ago";
        }

        var days = (int)ago.TotalDays;
        return days == 1 ? "saved yesterday" : days < 60 ? $"saved {days} days ago" : $"saved {days / 30} months ago";
    }

    /// <summary>When the game's save file (or a 3DS game's save pack) was last written; null when it has none or cannot be read.</summary>
    public static DateTimeOffset? SavedAtOf(string libraryRoot, LibraryEntry entry)
    {
        try
        {
            var romPath = Path.Combine(libraryRoot, entry.LibraryFileName);
            var path = LibrarySavePaths.ResumeSavePath(romPath, entry.System);
            // a blank (never-written) save file is not "saved": the old tile showed no CONTINUE for it either
            return File.Exists(path) && SaveFileState.HasProgress(entry.System, romPath)
                ? new DateTimeOffset(File.GetLastWriteTimeUtc(path), TimeSpan.Zero)
                : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
