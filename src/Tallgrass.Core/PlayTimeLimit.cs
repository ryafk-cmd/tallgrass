namespace Tallgrass.Core;

/// <summary>What <see cref="PlayTimeLimitTracker.Update"/> asks the Player to do on this step.</summary>
public enum PlayLimitEvent
{
    None,

    /// <summary>Five minutes (or less, when the limit is nearly used up at start) are left: show the warning once.</summary>
    Warn,

    /// <summary>The limit is used up: save and close through the normal quit path.</summary>
    Close,
}

/// <summary>
/// Task V135-4: the play-time limit ("bedtime"). A self-set limit in Settings > Play: minutes for one play session or for the whole day, off
/// by default and off after Reset to classic. The Player warns five minutes before the end, then closes the game through its normal quit
/// path (battery save flushed, auto-state written, history snapshot taken), so no progress is lost. No PIN: the person sets and clears it.
/// </summary>
public static class PlayTimeLimit
{
    /// <summary>Lengths Settings offers, in minutes; 0 is Off.</summary>
    public static readonly IReadOnlyList<int> MinuteChoices = [0, 30, 45, 60, 90, 120, 180];

    /// <summary>Minutes of notice before the game closes.</summary>
    public const int WarnMinutes = 5;

    /// <summary>When a daily limit is already used up as the game starts, the game still runs this long so the person can save and leave.</summary>
    public static readonly TimeSpan Grace = TimeSpan.FromMinutes(1);

    /// <summary>How long the warning stays on the game picture (the last <see cref="FinalCountdown"/> always shows).</summary>
    public static readonly TimeSpan ShowFor = TimeSpan.FromSeconds(20);

    /// <summary>The last seconds before the close, always shown with a countdown.</summary>
    public static readonly TimeSpan FinalCountdown = TimeSpan.FromSeconds(15);

    /// <summary>The nearest offered length for any stored value (a hand-edited prefs file cannot make a 1-minute limit).</summary>
    public static int Normalise(int minutes) => MinuteChoices.Contains(minutes) ? minutes : 0;

    public static string Label(int minutes) => Normalise(minutes) switch
    {
        0 => "Off",
        60 => "1 hour",
        90 => "1 hour 30 min",
        120 => "2 hours",
        180 => "3 hours",
        var m => m + " min",
    };

    public static string ModeLabel(bool daily) => daily ? "Each day" : "Each time I play";
}

/// <summary>
/// Task V135-4: counts play time against the limit. The caller passes the time of each frame step, whether the game was really running
/// (not paused, not in the menu, window in front) and today's date. In per-session mode the count starts at zero; in daily mode it starts
/// from what <see cref="PlayTimeToday"/> stored for today, and a new date starts it over (midnight rollover). Takes its time from the caller,
/// so tests drive it with a fake clock.
/// </summary>
public sealed class PlayTimeLimitTracker
{
    private readonly bool daily;
    private TimeSpan limit;
    private TimeSpan before;
    private TimeSpan session;
    private DateOnly day;
    private bool warned;
    private TimeSpan warnShown;
    private bool closed;

    public PlayTimeLimitTracker(int limitMinutes, bool daily, TimeSpan usedToday, DateOnly today)
    {
        this.daily = daily;
        day = today;
        limit = TimeSpan.FromMinutes(PlayTimeLimit.Normalise(limitMinutes));
        before = daily ? usedToday : TimeSpan.Zero;
        StartLimit();
    }

    /// <summary>True when a limit is set.</summary>
    public bool On => limit > TimeSpan.Zero;

    /// <summary>Play time counted today in daily mode (earlier sessions plus this one), or in this session otherwise; this is what gets stored.</summary>
    public TimeSpan Counted => before + session;

    /// <summary>True in daily mode; only then is play time stored (a per-session count must not land in the daily file).</summary>
    public bool Daily => daily;

    /// <summary>This session's own play time.</summary>
    public TimeSpan Session => session;

    /// <summary>Play time left before the close (zero once it is used up).</summary>
    public TimeSpan Remaining => On ? Max(TimeSpan.Zero, End - Counted) : TimeSpan.Zero;

    /// <summary>True while the warning is on the game picture: the first <see cref="PlayTimeLimit.ShowFor"/> after it fires, and the final countdown.</summary>
    public bool Showing => On && warned && !closed && (warnShown < PlayTimeLimit.ShowFor || Remaining <= PlayTimeLimit.FinalCountdown);

    private TimeSpan End => daily && before >= limit ? before + PlayTimeLimit.Grace : limit;

    private static TimeSpan Max(TimeSpan a, TimeSpan b) => a > b ? a : b;

    private void StartLimit()
    {
        warned = false;
        warnShown = TimeSpan.Zero;
        closed = false;
    }

    /// <summary>
    /// Adds <paramref name="elapsed"/> when the game was running and returns what the Player should do. A new <paramref name="today"/> starts the
    /// day over in daily mode; per-session mode ignores the date. Close is returned once.
    /// </summary>
    public PlayLimitEvent Update(TimeSpan elapsed, bool running, DateOnly today)
    {
        if (!On || closed)
        {
            return PlayLimitEvent.None;
        }

        if (daily && today != day)
        {
            day = today;
            before = TimeSpan.Zero;
            session = TimeSpan.Zero;
            StartLimit();
        }

        if (!running)
        {
            return PlayLimitEvent.None;
        }

        session += elapsed;
        if (warned)
        {
            warnShown += elapsed;
        }

        if (Remaining <= TimeSpan.Zero)
        {
            closed = true;
            return PlayLimitEvent.Close;
        }

        if (!warned && Remaining <= TimeSpan.FromMinutes(PlayTimeLimit.WarnMinutes))
        {
            warned = true;
            warnShown = TimeSpan.Zero;
            return PlayLimitEvent.Warn;
        }

        return PlayLimitEvent.None;
    }

    /// <summary>The two lines drawn on the game picture.</summary>
    public string[] Lines()
    {
        var left = Remaining;
        if (left <= PlayTimeLimit.FinalCountdown + TimeSpan.FromSeconds(45))
        {
            return ["Time is almost up", $"Saving and closing in {(int)Math.Ceiling(left.TotalSeconds)} s"];
        }

        return ["Play time limit", $"{(int)Math.Ceiling(left.TotalMinutes)} min left. Save now if you like"];
    }
}

/// <summary>
/// Task V135-4: the play time already counted today, kept in <c>play-time-today.json</c> in the library root so a daily limit survives closing
/// and reopening a game. A stored date that is not today reads as zero. A file that cannot be read counts as zero (the limit then starts over,
/// never blocks play).
/// </summary>
public sealed class PlayTimeToday(string libraryRoot)
{
    public const string FileName = "play-time-today.json";

    private string Path => System.IO.Path.Combine(libraryRoot, FileName);

    private static string Key(DateOnly day) => day.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary><c>Seconds</c> is today's total. <c>Sessions</c> (V136-1) holds each Player's own time, so two Players at once add up instead of
    /// overwriting each other; null in a file an earlier version wrote.</summary>
    public sealed record Stored(string Date = "", double Seconds = 0, Dictionary<string, double>? Sessions = null);

    public TimeSpan Read(DateOnly today)
    {
        try
        {
            var stored = VersionedJson.Read(Path, new Stored());
            return stored.Date == Key(today) && stored.Seconds > 0 ? TimeSpan.FromSeconds(stored.Seconds) : TimeSpan.Zero;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NewerSchemaException or CorruptManifestException or System.Text.Json.JsonException)
        {
            return TimeSpan.Zero;
        }
    }

    /// <summary>Stores today's total. Returns false when the file could not be written (the caller notes it; play goes on).</summary>
    public bool Write(DateOnly today, TimeSpan total)
    {
        try
        {
            Directory.CreateDirectory(libraryRoot);
            VersionedJson.Write(Path, new Stored(Key(today),Math.Round(total.TotalSeconds, 1)));
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>Task V136-1: stores this Player's own time for today under <paramref name="sessionId"/> and keeps the total as the sum of every
    /// Player's entry, so a second Player running at the same time (or a Player that closed earlier today) is never overwritten. A total an
    /// earlier version wrote counts as one earlier entry. Returns false when the file could not be written.</summary>
    public bool WriteSession(DateOnly today, string sessionId, TimeSpan own)
    {
        try
        {
            Directory.CreateDirectory(libraryRoot);
            Stored stored;
            try
            {
                stored = VersionedJson.Read(Path, new Stored());
            }
            catch (Exception ex) when (ex is NewerSchemaException or CorruptManifestException or System.Text.Json.JsonException)
            {
                stored = new Stored();
            }

            var sessions = stored.Date == Key(today) ? new Dictionary<string, double>(stored.Sessions ?? []) : [];
            if (stored.Date == Key(today) && stored.Sessions is null && stored.Seconds > 0)
            {
                sessions["earlier"] = stored.Seconds;
            }

            sessions[sessionId] = Math.Round(own.TotalSeconds, 1);
            VersionedJson.Write(Path, new Stored(Key(today), Math.Round(sessions.Values.Sum(), 1), sessions));
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
