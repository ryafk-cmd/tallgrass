namespace Tallgrass.Core;

/// <summary>Task V131-1: pause the game while its window is behind another (alt-tab, or the screen lock, which takes the window's focus). Off until the player turns it on in the pause menu.</summary>
public sealed class FocusPauseSetting(bool on = false)
{
    public bool On { get; private set; } = on;

    public void Toggle() => On = !On;

    public string Label => On ? "On" : "Off";

    /// <summary>Comfort players get the row; Classic players never do, unless the switch is already on, so it can always be switched off.</summary>
    public static bool ShowRow(AppPrefs prefs, bool settingOn) => Extras.IsOn(prefs, "pause-in-background") || settingOn; // V200-6: always on
}

/// <summary>What the player does after <see cref="FocusPauseTracker.Update"/>.</summary>
public enum FocusPauseAction
{
    None,
    Pause,
    Resume,
}

/// <summary>
/// Task V131-1: decides when a lost window focus pauses the game and a regained one resumes it. It stays idle until the window has had
/// focus once (a game started behind another window does not begin paused), never touches a pause the player made in the menu, and
/// resumes only a pause it started itself. The player runs one game here; link sessions run in their own sessions and never ask.
/// </summary>
public sealed class FocusPauseTracker
{
    private bool armed;

    /// <summary>True while this tracker is the one holding the game paused.</summary>
    public bool Paused { get; private set; }

    public FocusPauseAction Update(bool settingOn, bool hasFocus, bool menuOpen)
    {
        if (hasFocus)
        {
            armed = true;
        }

        if (!settingOn || menuOpen)
        {
            return Release();
        }

        if (!hasFocus && armed && !Paused)
        {
            Paused = true;
            return FocusPauseAction.Pause;
        }

        return hasFocus ? Release() : FocusPauseAction.None;
    }

    private FocusPauseAction Release()
    {
        if (!Paused)
        {
            return FocusPauseAction.None;
        }

        Paused = false;
        return FocusPauseAction.Resume;
    }
}
