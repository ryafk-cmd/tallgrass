using Tallgrass.Core;

namespace Tallgrass.App;

/// <summary>Task V135-4: Settings > Play, the play-time limit. Two lists: how long (Off to 3 hours) and whether it counts each play session
/// or the whole day. The Player reads both at game start and does the warning and the close (<see cref="PlayTimeLimitTracker"/>).</summary>
public partial class MainWindow
{
    internal void InitPlayLimit()
    {
        PlayLimitCombo.ItemsSource = PlayTimeLimit.MinuteChoices.Select(PlayTimeLimit.Label).ToList();
        PlayLimitModeCombo.ItemsSource = new[] { PlayTimeLimit.ModeLabel(false), PlayTimeLimit.ModeLabel(true) };
        PlayLimitCombo.SelectionChanged += (_, _) =>
        {
            if (!_settingsLoading && PlayLimitCombo.SelectedIndex >= 0)
            {
                var minutes = PlayTimeLimit.MinuteChoices[PlayLimitCombo.SelectedIndex];
                SaveSetting(() => Prefs.Apply(s => s.SetPlayLimitMinutes(minutes)));
                PlayLimitModeCombo.IsEnabled = minutes > 0;
            }
        };
        PlayLimitModeCombo.SelectionChanged += (_, _) =>
        {
            if (!_settingsLoading && PlayLimitModeCombo.SelectedIndex >= 0)
            {
                var daily = PlayLimitModeCombo.SelectedIndex == 1;
                SaveSetting(() => Prefs.Update(p => p with { PlayLimitDaily = daily }));
            }
        };
    }

    internal void LoadPlayLimitSetting(AppPrefs prefs)
    {
        var minutes = PlayTimeLimit.Normalise(prefs.PlayLimitMinutes);
        PlayLimitCombo.SelectedIndex = Math.Max(0, PlayTimeLimit.MinuteChoices.ToList().IndexOf(minutes));
        PlayLimitModeCombo.SelectedIndex = prefs.PlayLimitDaily ? 1 : 0;
        PlayLimitModeCombo.IsEnabled = minutes > 0;
    }
}
