namespace Tallgrass.Core;

/// <summary>
/// Task V131-2: how long a game may run before the Player suggests a break. Off until the player picks a length in the pause menu;
/// the row steps Off, 30, 45, 60, 90 minutes and back to Off.
/// </summary>
public sealed class BreakReminderSetting(int minutes = 0)
{
    public static readonly IReadOnlyList<int> Choices = [0, 30, 45, 60, 90];

    /// <summary>Minutes of play before the reminder; 0 is off. A stored value that is not a choice counts as off.</summary>
    public int Minutes { get; private set; } = Snap(minutes);

    public bool On => Minutes > 0;

    public string Label => On ? Minutes + " min" : "Off";

    public static int Snap(int minutes) => Choices.Contains(minutes) ? minutes : 0;

    /// <summary>Steps to the next length; after the longest it goes back to Off.</summary>
    public void Step() => Minutes = Choices[(Choices.ToList().IndexOf(Minutes) + 1) % Choices.Count];

    /// <summary>Comfort players get the row; Classic players never do, unless a length is already set, so it can always be put back to Off.</summary>
    public static bool ShowRow(AppPrefs prefs, bool settingOn) => Extras.IsOn(prefs, "break-reminder") || settingOn; // V200-6: always on
}

/// <summary>
/// Task V131-2: counts play time (the caller passes the time of each frame step and whether the game was really running) and says when
/// the break reminder is due. After it shows, N snoozes it for <see cref="SnoozeMinutes"/>; ignoring it lets it expire and the next one
/// comes a full length later. Takes the elapsed time from its caller, so tests drive it with a fake clock.
/// </summary>
public sealed class BreakReminderTracker
{
    public const int SnoozeMinutes = 10;

    /// <summary>How long the reminder stays on the game picture.</summary>
    public static readonly TimeSpan ShowFor = TimeSpan.FromSeconds(20);

    private TimeSpan played;
    private TimeSpan dueAt = TimeSpan.Zero;
    private TimeSpan shownFor;
    private int lastMinutes;

    /// <summary>True while the reminder is on screen and N would snooze it.</summary>
    public bool Showing { get; private set; }

    /// <summary>Play time counted since the game started (or the last length change).</summary>
    public TimeSpan Played => played;

    /// <summary>
    /// Adds <paramref name="elapsed"/> when the game was running and returns true on the step the reminder becomes due.
    /// A different length starts the count over; a length of 0 (off) clears everything. <paramref name="playSpeedUp"/> (checks only) makes play
    /// time count that many times faster; the time the reminder stays up is always real time.
    /// </summary>
    public bool Update(int minutes, TimeSpan elapsed, bool running, double playSpeedUp = 1)
    {
        if (minutes != lastMinutes)
        {
            lastMinutes = minutes;
            played = TimeSpan.Zero;
            Showing = false;
            dueAt = TimeSpan.FromMinutes(minutes);
        }

        if (minutes <= 0)
        {
            return false;
        }

        if (!running)
        {
            return false;
        }

        played += elapsed * playSpeedUp;
        if (Showing)
        {
            shownFor += elapsed;
            if (shownFor >= ShowFor)
            {
                Showing = false;
                dueAt = played + TimeSpan.FromMinutes(minutes);
            }

            return false;
        }

        if (played < dueAt)
        {
            return false;
        }

        Showing = true;
        shownFor = TimeSpan.Zero;
        return true;
    }

    /// <summary>One tap: hide the reminder and ask again in <see cref="SnoozeMinutes"/>. Returns false when none was showing.</summary>
    public bool Snooze()
    {
        if (!Showing)
        {
            return false;
        }

        Showing = false;
        dueAt = played + TimeSpan.FromMinutes(SnoozeMinutes);
        return true;
    }

    /// <summary>The two lines drawn on the game picture; <paramref name="snoozeKey"/> is the player's snooze key (V200-23b).</summary>
    public string[] Lines(string snoozeKey = "N") =>
    [
        "Time for a break?",
        $"{(int)Math.Round(played.TotalMinutes)} min played. {snoozeKey}: snooze {SnoozeMinutes} min",
    ];
}
