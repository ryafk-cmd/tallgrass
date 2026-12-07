namespace Tallgrass.Core;

/// <summary>
/// Task V130-4: the sound controls of the pause menu. A volume for all games, an optional volume for this game alone (null =
/// same as all games) and "mute while the window is in the background". Percent steps of 10; the gain follows a square curve
/// so each step sounds about as big as the last, and it never goes above 1 (the sound is only ever made quieter, so it cannot clip).
/// </summary>
public sealed class SoundSetting(int masterPercent = SoundSetting.DefaultPercent, int? gamePercent = null, bool muteInBackground = false)
{
    public const int DefaultPercent = 100;

    public const int Step = 10;

    public int MasterPercent { get; private set; } = Snap(masterPercent);

    public int? GamePercent { get; private set; } = gamePercent is { } g ? Snap(g) : null;

    public bool MuteInBackground { get; private set; } = muteInBackground;

    /// <summary>The volume in force: this game's own, else the all-games one.</summary>
    public int EffectivePercent => GamePercent ?? MasterPercent;

    /// <summary>The multiplier to give the audio stream while the window is in front.</summary>
    public float Gain => GainFor(EffectivePercent);

    /// <summary>The multiplier for the current window state: silent while in the background with the mute on.</summary>
    public float GainWhen(bool windowActive) => MuteInBackground && !windowActive ? 0f : Gain;

    /// <summary>True when every value is the default, so a Classic player never needs the rows.</summary>
    public bool IsDefault => MasterPercent == DefaultPercent && GamePercent is null && !MuteInBackground;

    public static float GainFor(int percent)
    {
        var p = Math.Clamp(percent, 0, 100) / 100f;
        return p * p;
    }

    /// <summary>Rounds to the nearest step and keeps it in 0..100 (a hand-edited file cannot give a stray value).</summary>
    public static int Snap(int percent) => Math.Clamp((int)Math.Round(percent / (double)Step) * Step, 0, 100);

    public void CycleMaster(int direction) => MasterPercent = Math.Clamp(MasterPercent + (direction < 0 ? -Step : Step), 0, 100);

    /// <summary>From "same as all games" right lands on the all-games level (so the first step is never silence) and left on 100;
    /// then steps of 10, and going past 0 or 100 returns to "same".</summary>
    public void CycleGame(int direction)
    {
        if (GamePercent is not { } g)
        {
            GamePercent = direction < 0 ? 100 : MasterPercent;
            return;
        }

        var next = g + (direction < 0 ? -Step : Step);
        GamePercent = next is < 0 or > 100 ? null : next;
    }

    public void ToggleBackground() => MuteInBackground = !MuteInBackground;

    public string MasterLabel => $"{MasterPercent}%";

    public string GameLabel => GamePercent is { } g ? $"{g}%" : "Same as all games";

    public string BackgroundLabel => MuteInBackground ? "On" : "Off";
}

/// <summary>Task V130-4: when the pause menu offers the sound rows. Comfort players get them; Classic players only while a value is not the default, so it can always be put back.</summary>
public static class SoundSupport
{
    public static bool ShowRows(AppPrefs prefs, SoundSetting setting) => Extras.IsOn(prefs, "sound-controls") || !setting.IsDefault; // V200-6: always on
}
