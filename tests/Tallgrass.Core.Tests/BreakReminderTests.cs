using Tallgrass.Core;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V131-2: the take-a-break reminder, driven by a fake clock (the tracker only sees the elapsed time its caller passes).</summary>
public sealed class BreakReminderTests
{
    private static readonly TimeSpan Second = TimeSpan.FromSeconds(1);

    /// <summary>Runs the tracker for whole seconds and returns the second (1-based) on which it became due, or 0.</summary>
    private static int RunFor(BreakReminderTracker t, int minutes, int seconds, bool running = true)
    {
        for (var i = 1; i <= seconds; i++)
        {
            if (t.Update(minutes, Second, running))
            {
                return i;
            }
        }

        return 0;
    }

    [Fact]
    public void NotDueBeforeTheLengthAndDueAtIt()
    {
        var t = new BreakReminderTracker();
        Assert.Equal(0, RunFor(t, 30, (30 * 60) - 1));
        Assert.False(t.Showing);
        Assert.True(t.Update(30, Second, true));
        Assert.True(t.Showing);
    }

    [Fact]
    public void OffNeverFires()
    {
        var t = new BreakReminderTracker();
        Assert.Equal(0, RunFor(t, 0, 10 * 3600));
        Assert.False(t.Showing);
    }

    [Fact]
    public void TimeNotRunningIsNotCounted()
    {
        var t = new BreakReminderTracker();
        Assert.Equal(0, RunFor(t, 30, 3 * 3600, running: false));
        Assert.Equal(TimeSpan.Zero, t.Played);
        Assert.Equal(0, RunFor(t, 30, (30 * 60) - 1));
        Assert.True(RunFor(t, 30, 2) > 0);
    }

    [Fact]
    public void SnoozeHidesItAndAsksAgainTenMinutesLater()
    {
        var t = new BreakReminderTracker();
        RunFor(t, 30, 30 * 60);
        Assert.True(t.Snooze());
        Assert.False(t.Showing);
        Assert.Equal(0, RunFor(t, 30, (BreakReminderTracker.SnoozeMinutes * 60) - 1));
        Assert.True(t.Update(30, Second, true));
    }

    [Fact]
    public void SnoozeWithNothingShowingDoesNothing()
    {
        var t = new BreakReminderTracker();
        Assert.False(t.Snooze());
        RunFor(t, 30, 100);
        Assert.False(t.Snooze());
    }

    [Fact]
    public void IgnoredReminderExpiresAndTheNextOneIsAFullLengthLater()
    {
        var t = new BreakReminderTracker();
        RunFor(t, 30, 30 * 60);
        Assert.True(t.Showing);
        RunFor(t, 30, (int)BreakReminderTracker.ShowFor.TotalSeconds);
        Assert.False(t.Showing);
        Assert.False(t.Snooze());
        Assert.Equal(0, RunFor(t, 30, (30 * 60) - 1));
        Assert.True(t.Update(30, Second, true));
    }

    [Fact]
    public void ACheckCanSpeedUpPlayTimeButNotTheTimeTheBannerStaysUp()
    {
        var t = new BreakReminderTracker();
        for (var i = 0; i < 6; i++)
        {
            Assert.False(t.Update(30, Second, true, 300));   // 6 s x 300 = 30 min needs 6 steps: due on the 6th
            if (i == 4)
            {
                break;
            }
        }

        Assert.True(t.Update(30, Second, true, 300));
        for (var i = 0; i < 19; i++)
        {
            t.Update(30, Second, true, 300);
        }

        Assert.True(t.Showing);   // 19 real seconds later it is still up
        t.Update(30, Second, true, 300);
        Assert.False(t.Showing);
    }

    [Fact]
    public void TheReminderOnlyFiresOnceWhileItShows()
    {
        var t = new BreakReminderTracker();
        Assert.True(RunFor(t, 30, 30 * 60) > 0);
        Assert.Equal(0, RunFor(t, 30, 10));
        Assert.True(t.Showing);
    }

    [Fact]
    public void ChangingTheLengthStartsTheCountOverAndOffClearsTheBanner()
    {
        var t = new BreakReminderTracker();
        RunFor(t, 30, 29 * 60);
        Assert.Equal(0, RunFor(t, 45, 44 * 60));
        Assert.True(RunFor(t, 45, 2 * 60) > 0);
        Assert.True(t.Showing);
        t.Update(0, Second, true);
        Assert.False(t.Showing);
    }

    [Fact]
    public void TheBannerNamesTheMinutesPlayedAndTheSnoozeKey()
    {
        var t = new BreakReminderTracker();
        RunFor(t, 45, 45 * 60);
        var lines = t.Lines();
        Assert.Equal("Time for a break?", lines[0]);
        Assert.Equal("45 min played. N: snooze 10 min", lines[1]);
    }

    /// <summary>V200-23b S3: a moved snooze key is the one the banner names.</summary>
    [Fact]
    public void BreakLineShowsRemappedKey()
    {
        var t = new BreakReminderTracker();
        RunFor(t, 45, 45 * 60);
        var map = new HotkeyMap();
        Assert.Equal(RemapOutcome.Done, map.Remap(HotkeyAction.Snooze, 28, HotkeyMap.GameKeys()).Outcome);
        Assert.Equal("45 min played. Y: snooze 10 min", t.Lines(map.KeyName(HotkeyAction.Snooze))[1]);
    }

    [Fact]
    public void TheSettingStepsThroughTheChoicesAndBackToOff()
    {
        var s = new BreakReminderSetting();
        Assert.False(s.On);
        Assert.Equal("Off", s.Label);
        var seen = new List<string>();
        for (var i = 0; i < BreakReminderSetting.Choices.Count; i++)
        {
            s.Step();
            seen.Add(s.Label);
        }

        Assert.Equal(["30 min", "45 min", "60 min", "90 min", "Off"], seen);
        Assert.Equal(0, BreakReminderSetting.Snap(37));
        Assert.Equal(60, new BreakReminderSetting(60).Minutes);
    }

    [Fact]
    public void TheRowIsForComfortPlayersOrWhileSet()
    {
        Assert.True(BreakReminderSetting.ShowRow(new AppPrefs(), false)); // V200-6: always on
        Assert.True(BreakReminderSetting.ShowRow(new AppPrefs(), true));
        Assert.True(BreakReminderSetting.ShowRow(new AppPrefs { ComfortFeatures = true }, false));
    }

    [Fact]
    public void ThePauseMenuRowStepsAndReportsTheChange()
    {
        var menu = new PauseMenu(new PlaySpeed());
        var setting = new BreakReminderSetting();
        menu.AddBreakReminder(setting);
        menu.AddBreakReminder(setting);
        Assert.Single(menu.Labels(), l => l.StartsWith("Break reminder", StringComparison.Ordinal));
        Assert.Contains("Break reminder: Off", menu.Labels());
        while (menu.Selected != MenuRow.BreakReminder)
        {
            menu.Handle(MenuInput.Down);
        }

        Assert.Equal(MenuAction.BreakReminderChanged, menu.Handle(MenuInput.Right));
        Assert.Equal(30, setting.Minutes);
        Assert.Contains("Break reminder: 30 min", menu.Labels());
    }

    [Fact]
    public void TheSettingRoundTripsAndResetToClassicClearsIt()
    {
        var root = Path.Combine(Path.GetTempPath(), "tg-break-" + Guid.NewGuid().ToString("N"));
        try
        {
            var store = new PlayerSettingsStore(root);
            Assert.Equal(0, store.ReadBreakReminderMinutes());
            store.SaveBreakReminderMinutes(45);
            Assert.Equal(45, new PlayerSettingsStore(root).ReadBreakReminderMinutes());
            store.SaveBreakReminderMinutes(37);
            Assert.Equal(0, store.ReadBreakReminderMinutes());
            store.SaveBreakReminderMinutes(90);
            store.ClearHelpers();
            Assert.Equal(0, store.ReadBreakReminderMinutes());
        }
        finally
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, true);
            }
        }
    }

    [Fact]
    public void TheFeatureIsAComfortPauseMenuEntryWithASettingsAddress()
    {
        var feature = FeatureCatalogue.All.Single(f => f.Id == "break-reminder");
        Assert.Equal(FeatureKind.Comfort, feature.Kind);
        Assert.Equal(FeatureHome.PauseMenu, feature.Home);
        Assert.Contains(SettingsIndex.Search("break rest"), s => s.Id == "break-reminder");
    }

    [Fact]
    public void NIsTheSnoozeKeyAndTheLegendListsItOnlyWhileOn()
    {
        Assert.True(PlayerShortcuts.IsSnoozeBreak(17));
        Assert.False(PlayerShortcuts.IsSnoozeBreak(18));
        Assert.DoesNotContain(ControlsLegend.For(GameSystem.GameBoyAdvance, false), l => l.Action.Contains("Snooze", StringComparison.Ordinal));
        Assert.Contains(ControlsLegend.For(GameSystem.GameBoyAdvance, false, breakOn: true), l => l.Action == "Snooze break reminder");
    }
}
