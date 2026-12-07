namespace Tallgrass.Core;

/// <summary>Task V17-1b: the home screen's Continue card: the game played most recently. <see cref="Detail"/> is a short plain line
/// ("Played 2 hours ago").</summary>
public sealed record ContinueCard(LibraryEntry Entry, DateTimeOffset LastPlayed, string Detail, bool CanResume = false)
{
    /// <summary>Task V19-1: the extra line when the game closed with a resume state, so the card is honest about what the button does.</summary>
    public const string ResumeLine = "Picks up exactly where you stopped.";

    /// <summary>The library game with the newest journal session, or null when no library game has one (nothing played yet, or only games
    /// that have left the library). A game that is open right now counts through its running session, which the recorder keeps moving.</summary>
    public static ContinueCard? Pick(string libraryRoot, IReadOnlyList<LibraryEntry> entries, DateTimeOffset now, Action<string>? log = null)
    {
        var journal = new JournalStore(libraryRoot);
        var printerOn = PrinterOn(libraryRoot, log);
        var all = journal.ReadAll(m => log?.Invoke($"journal: {m}"));
        ContinueCard? best = null;
        foreach (var entry in entries)
        {
            var id = journal.KeyFor(Path.Combine(libraryRoot, entry.LibraryFileName));
            var state = all.FirstOrDefault(j => string.Equals(j.GameId, id, StringComparison.OrdinalIgnoreCase));
            var last = state?.Sessions.Select(s => s.EndTime ?? s.StartTime).Where(t => t is not null).Max();
            if (last is { } t && (best is null || t > best.LastPlayed))
            {
                best = new ContinueCard(entry, t, Describe(now - t), ResumeCurrent(libraryRoot, entry, printerOn));
            }
        }

        return best;
    }

    /// <summary>V200-13: the game the Home hero leads with, the one "Recently played" puts first: the newest of its last session and its
    /// save file (a game played before Tallgrass counts by its save, as the hero's own line does), else the first title when nothing
    /// has been played. Before, a library with saves but no session led with the first title, "Not played yet".</summary>
    public static LibraryEntry? Lead(IReadOnlyList<LibraryEntry> entries, Func<LibraryEntry, DateTimeOffset?> lastPlayed, Func<LibraryEntry, DateTimeOffset?> savedAt)
    {
        ArgumentNullException.ThrowIfNull(entries);
        ArgumentNullException.ThrowIfNull(lastPlayed);
        ArgumentNullException.ThrowIfNull(savedAt);
        LibraryEntry? best = null;
        DateTimeOffset bestAt = default;
        foreach (var entry in entries)
        {
            var (played, saved) = (lastPlayed(entry), savedAt(entry));
            var at = played is null ? saved : saved is null ? played : played > saved ? played : saved;
            if (at is { } t && (best is null || t > bestAt))
            {
                (best, bestAt) = (entry, t);
            }
        }

        return best ?? entries.OrderBy(e => e.Title, StringComparer.OrdinalIgnoreCase).FirstOrDefault();
    }

    /// <summary>Task V19-6 (L2): with the Game Boy Printer on, GB/GBC games play on gambatte and keep their states in a folder of their own.</summary>
    public static bool PrinterOn(string libraryRoot, Action<string>? log = null)
    {
        try
        {
            return new PlayerSettingsStore(libraryRoot).ReadGameBoyPrinter();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException or NewerSchemaException)
        {
            log?.Invoke($"player settings: {ex.Message}");
            return false;
        }
    }

    /// <summary>True when the game closed with a resume state that still matches its save.</summary>
    public static bool ResumeCurrent(string libraryRoot, LibraryEntry entry, bool printerOn)
    {
        var romPath = Path.Combine(libraryRoot, entry.LibraryFileName);
        return SaveStateManager.IsResumeCurrent(
            LibrarySavePaths.StatesFolderFor(romPath, entry.System, printerOn),
            LibrarySavePaths.ResumeSavePath(romPath, entry.System));
    }

    public static string Describe(TimeSpan ago)
    {
        if (ago < TimeSpan.FromMinutes(2))
        {
            return "Played just now";
        }

        if (ago < TimeSpan.FromHours(1))
        {
            return $"Played {(int)ago.TotalMinutes} minutes ago";
        }

        if (ago < TimeSpan.FromHours(24))
        {
            var h = (int)ago.TotalHours;
            return $"Played {h} hour{(h == 1 ? "" : "s")} ago";
        }

        var d = (int)ago.TotalDays;
        return $"Played {d} day{(d == 1 ? "" : "s")} ago";
    }
}

/// <summary>Task V17-1b: the one-time "New in this update" card on the home screen (never a pop-up, never during play).</summary>
public sealed record WhatsNewCard(string Version, IReadOnlyList<string> Lines)
{
    /// <summary>The card for <paramref name="version"/>, or null: the person has not answered the first-run question yet (that card comes
    /// first and records the version), the version was already shown, or there are no notes for it.</summary>
    public static WhatsNewCard? For(AppPrefs prefs, string version, IReadOnlyDictionary<string, string[]> notes) =>
        prefs.Style is not null && prefs.IntroCards && prefs.LastSeenVersion != version && notes.TryGetValue(version, out var lines) && lines.Length > 0
            ? new WhatsNewCard(version, lines)
            : null;

    /// <summary>The card whatever the person has seen or switched off: the About page's "Show what's new" button. Null = no notes for the version.</summary>
    public static WhatsNewCard? Reopen(string version, IReadOnlyDictionary<string, string[]> notes) =>
        notes.TryGetValue(version, out var lines) && lines.Length > 0 ? new WhatsNewCard(version, lines) : null;
}

/// <summary>Task V125-5: the 3-step first-run tour card on Home (never a pop-up, never during play).</summary>
public static class FirstRunTour
{
    public static readonly IReadOnlyList<(string Title, string Text)> Steps =
    [
        ("Add your games", "Press Add games and pick your own game files. Tallgrass keeps a copy in your library folder and never needs the internet."),
        ("Play your way", "Extras such as the party panel start off. Turn on the ones you want in Settings, Play style, Extras, and off again any time."),
        ("Press Play", "Pick a cover to open the game's page, then press Play. Continue on Home takes you back to the game you played last."),
    ];

    /// <summary>The tour shows by itself once the first-run question is answered, until it is finished or skipped, unless intro cards are off.</summary>
    public static bool Due(AppPrefs prefs) => prefs.Style is not null && prefs.IntroCards && prefs.TourPending;
}

/// <summary>Task V125-5: turns CHANGELOG.md into the short plain lines of the "New in this update" card. Each release heading
/// (<c>## 1.25.0 (unreleased)</c>) is a version; each top-level bullet becomes one line: markdown marks removed, cut at the first sentence
/// and at <see cref="MaxLine"/> characters, at most <see cref="MaxLines"/> lines.</summary>
public static class ChangelogNotes
{
    public const int MaxLines = 4;
    public const int MaxLine = 160;

    public static Dictionary<string, string[]> Parse(string changelog)
    {
        var result = new Dictionary<string, string[]>(StringComparer.Ordinal);
        string? version = null;
        var lines = new List<string>();
        void Flush()
        {
            if (version is not null && lines.Count > 0)
            {
                result[version] = lines.ToArray();
            }
        }

        foreach (var raw in changelog.Split('\n'))
        {
            var line = raw.TrimEnd('\r');
            if (line.StartsWith("## ", StringComparison.Ordinal))
            {
                Flush();
                lines = new List<string>();
                var head = line[3..].Trim();
                var space = head.IndexOf(' ');
                version = space < 0 ? head : head[..space];
            }
            else if (version is not null && line.StartsWith("- ", StringComparison.Ordinal) && lines.Count < MaxLines)
            {
                var plain = Plain(line[2..]);
                if (plain.Length > 0)
                {
                    lines.Add(plain);
                }
            }
        }

        Flush();
        return result;
    }

    /// <summary>One bullet as plain text: no backticks or bold marks, first sentence only. A long one loses its "(...)" asides, then ends
    /// at its last clause (", " or "; ") with a full stop (V145-6: "...caught in, Poke..." read as cut off on Home); only a sentence
    /// with no clause to end at is cut at a word with an ellipsis.</summary>
    public static string Plain(string bullet)
    {
        var text = bullet.Replace("`", "").Replace("**", "").Replace("__", "").Trim();
        var stop = text.IndexOf(". ", StringComparison.Ordinal);
        if (stop > 0)
        {
            text = text[..(stop + 1)];
        }

        if (text.Length <= MaxLine)
        {
            return text;
        }

        text = System.Text.RegularExpressions.Regex.Replace(text, @" \([^()]*\)", "");
        if (text.Length <= MaxLine)
        {
            return text;
        }

        var clause = Math.Max(text.LastIndexOf(", ", MaxLine - 2, StringComparison.Ordinal), text.LastIndexOf("; ", MaxLine - 2, StringComparison.Ordinal));
        if (clause > 40)
        {
            return text[..clause].TrimEnd(',', ';', ':', ' ', '.') + ".";
        }

        var cut = text.LastIndexOf(' ', MaxLine - 1);
        return text[..(cut > 40 ? cut : MaxLine - 1)].TrimEnd(',', ';', ':', ' ', '.') + "…";
    }

    /// <summary>The notes shipped inside the app (CHANGELOG.md is an embedded resource); empty if the resource is missing.</summary>
    public static Dictionary<string, string[]> Embedded()
    {
        using var stream = typeof(ChangelogNotes).Assembly.GetManifestResourceStream("CHANGELOG.md");
        if (stream is null)
        {
            return new Dictionary<string, string[]>();
        }

        using var reader = new StreamReader(stream);
        return Parse(reader.ReadToEnd());
    }
}
