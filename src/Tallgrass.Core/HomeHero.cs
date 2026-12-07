namespace Tallgrass.Core;

/// <summary>Task V17-4b: what the Hub home screen's hero shows for one library game: only facts the app really has. The board's
/// next-goal line is a known gap and is left out, not faked; the place of the last save is known for Gen 1-3 (LF2-5, <see cref="SavePlace"/>).</summary>
public sealed record HomeHero(
    LibraryEntry Entry,
    string Accent,
    string Detail,
    bool CanResume,
    string? Trainer,
    int? Badges,
    int? DexCaught,
    IReadOnlyList<JourneyCardMon> Party,
    int BadgeBits = 0,
    bool Started = true,
    TimeSpan Played = default,
    int Sessions = 0,
    int? DexSeen = null,
    TimeSpan? SavePlayTime = null,
    DateTimeOffset? LastSaved = null,
    string? Place = null)
{
    /// <summary>LF2-5: the game page's "Last save" fact: how long ago the save file was written ("2 h ago"), null with no save. Where the
    /// player saved is <see cref="Place"/>: null for a hack (its maps may differ from the base game's names) or a save no table names.</summary>
    public string? LastSavedLine(DateTimeOffset now) => LastSaved is { } t ? Ago(now - t) : null;

    private static string Ago(TimeSpan ago) => ago switch
    {
        _ when ago < TimeSpan.FromMinutes(2) => "just now",
        _ when ago < TimeSpan.FromHours(1) => $"{(int)ago.TotalMinutes} min ago",
        _ when ago < TimeSpan.FromHours(24) => $"{(int)ago.TotalHours} h ago",
        _ when ago < TimeSpan.FromDays(2) => "yesterday",
        _ => $"{(int)ago.TotalDays} days ago",
    };

    /// <summary>V17-8b N3: the main button reads Resume with a quick save, Continue once the game has a save or a session, and Play for a game never started.</summary>
    public string PlayLabel => CanResume ? "Resume" : Started ? "Continue" : "Play";

    /// <summary>Every main-series gym game has eight badges to earn (Gen 7 has trials, so its save reports none and the row is left out).</summary>
    public const int BadgeSlots = 8;

    // HeartGold/SoulSilver hold sixteen badges (Johto, then Kanto); the row shows the region the timeline shows, so it never says 8 of 8
    // while the timeline has moved on to Kanto. Every other game: the save's count, kept within the eight slots.
    internal static int BadgesShown(string title, SaveSummary summary) =>
        GameAccent.FamilyKey(title) is "heartgold" or "soulsilver"
            ? JourneyTimeline.For(title, summary.BadgeBits).Count(b => b.Earned)
            : Math.Clamp(summary.BadgeCount, 0, BadgeSlots);

    public static HomeHero For(string libraryRoot, LibraryEntry entry, DateTimeOffset now, Action<string>? log = null)
    {
        var romPath = Path.Combine(libraryRoot, entry.LibraryFileName);
        var journal = new JournalStore(libraryRoot);
        var id = journal.KeyFor(romPath);
        var state = journal.ReadAll(m => log?.Invoke($"journal: {m}"))
            .FirstOrDefault(j => string.Equals(j.GameId, id, StringComparison.OrdinalIgnoreCase));
        var last = state?.Sessions.Select(s => s.EndTime ?? s.StartTime).Where(t => t is not null).Max();

        SaveSummary? summary = null;
        try
        {
            summary = SaveSummaryReader.ReadLibrarySave(entry.System, romPath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException)
        {
            log?.Invoke($"home hero save: {ex.Message}");
        }

        // LF2-5 d1: a game played before Tallgrass (a save file, no session) says when the file was written, never "Not played yet",
        // even when no reader can summarise the save; the "Last save" fact still needs a readable save.
        var written = SaveWriteTime(entry.System, romPath);
        var saved = summary is null ? null : written;
        var detail = (last ?? written) is { } t ? ContinueCard.Describe(now - t) : "Not played yet";

        return new HomeHero(
            entry,
            GameAccent.For(entry.Title),
            detail,
            ContinueCard.ResumeCurrent(libraryRoot, entry, ContinueCard.PrinterOn(libraryRoot, log)),
            string.IsNullOrWhiteSpace(summary?.TrainerName) ? null : summary.TrainerName,
            summary is null ? null : BadgesShown(entry.Title, summary),
            summary is { DexCaught: > 0 } ? summary.DexCaught : null,
            JourneyCard.PartyFromGame(entry.System, romPath),
            summary?.BadgeBits ?? 0,
            last is not null || summary is not null,
            state?.Sessions.Aggregate(TimeSpan.Zero, (sum, s) => sum + s.Length) ?? TimeSpan.Zero,
            state?.Sessions.Count ?? 0,
            summary is { DexSeen: > 0 } ? summary.DexSeen : null,
            summary is { PlayTime.Ticks: > 0 } ? summary.PlayTime : null,
            saved,
            entry.IsHack ? null : summary?.Place);
    }

    private static DateTimeOffset? SaveWriteTime(GameSystem system, string romPath)
    {
        var path = system == GameSystem.Nintendo3DS ? ThreeDsSaveSync.PackPath(romPath) : LibrarySavePaths.BatterySavePath(romPath);
        return File.Exists(path) ? new DateTimeOffset(File.GetLastWriteTime(path)) : null;
    }
}
