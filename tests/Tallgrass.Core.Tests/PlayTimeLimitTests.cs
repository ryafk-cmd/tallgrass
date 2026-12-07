using Tallgrass.Core;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V135-4: the play-time limit tracker, the stored daily total and the prefs, driven by a fake clock and fake dates.</summary>
public sealed class PlayTimeLimitTests
{
    private static readonly TimeSpan Second = TimeSpan.FromSeconds(1);
    private static readonly DateOnly Monday = new(2026, 10, 12);

    /// <summary>Runs whole seconds and returns the events in order, each as "second:event" (second is 1-based), e.g. "1500:Warn 1800:Close".</summary>
    private static string RunFor(PlayTimeLimitTracker t, int seconds, bool running = true, DateOnly? day = null)
    {
        var events = new List<string>();
        for (var i = 1; i <= seconds; i++)
        {
            var e = t.Update(Second, running, day ?? Monday);
            if (e != PlayLimitEvent.None)
            {
                events.Add($"{i}:{e}");
            }
        }

        return string.Join(' ', events);
    }

    [Fact]
    public void OffNeverWarnsOrCloses()
    {
        var t = new PlayTimeLimitTracker(0, false, TimeSpan.Zero, Monday);
        Assert.False(t.On);
        Assert.Empty(RunFor(t, 6 * 3600));
        Assert.False(t.Showing);
    }

    [Fact]
    public void WarnsFiveMinutesBeforeThenClosesOnce()
    {
        var t = new PlayTimeLimitTracker(30, false, TimeSpan.Zero, Monday);
        Assert.Equal("1500:Warn 1800:Close", RunFor(t, (30 * 60) + 600));
        Assert.Equal(TimeSpan.Zero, t.Remaining);
    }

    [Fact]
    public void TimeWhileNotRunningDoesNotCount()
    {
        var t = new PlayTimeLimitTracker(30, false, TimeSpan.Zero, Monday);
        Assert.Empty(RunFor(t, 3600, running: false));
        Assert.Equal(TimeSpan.Zero, t.Session);
        Assert.Equal(TimeSpan.FromMinutes(30), t.Remaining);
        Assert.Equal("1500:Warn 1800:Close", RunFor(t, 31 * 60));
    }

    [Fact]
    public void WarningShowsForTwentySecondsThenOnlyTheFinalCountdown()
    {
        var t = new PlayTimeLimitTracker(30, false, TimeSpan.Zero, Monday);
        RunFor(t, 25 * 60);
        Assert.True(t.Showing);
        Assert.StartsWith("Play time limit", t.Lines()[0], StringComparison.Ordinal);
        Assert.Contains("5 min left", t.Lines()[1], StringComparison.Ordinal);
        RunFor(t, 19);
        Assert.True(t.Showing);
        RunFor(t, 2);
        Assert.False(t.Showing);
        RunFor(t, (5 * 60) - 21 - 16);
        Assert.False(t.Showing);
        RunFor(t, 1);
        Assert.True(t.Showing);
        Assert.Equal("Time is almost up", t.Lines()[0]);
        Assert.Contains("closing in 15 s", t.Lines()[1], StringComparison.Ordinal);
    }

    [Fact]
    public void ADailyLimitCountsEarlierSessionsToday()
    {
        // 20 minutes already played today under a 30 minute daily limit: warn at once (10 min left is still more than 5, so after 5 more minutes).
        var t = new PlayTimeLimitTracker(30, true, TimeSpan.FromMinutes(20), Monday);
        Assert.Equal("300:Warn 600:Close", RunFor(t, 15 * 60));
        Assert.Equal(TimeSpan.FromMinutes(30), t.Counted);
    }

    [Fact]
    public void APerSessionLimitIgnoresTimeAlreadyPlayedToday()
    {
        var t = new PlayTimeLimitTracker(30, false, TimeSpan.FromMinutes(200), Monday);
        Assert.Equal(TimeSpan.FromMinutes(30), t.Remaining);
        Assert.Equal("1500:Warn 1800:Close", RunFor(t, 31 * 60));
    }

    [Fact]
    public void ADailyLimitAlreadyUsedUpGivesOneMinuteToSaveAndLeave()
    {
        var t = new PlayTimeLimitTracker(30, true, TimeSpan.FromMinutes(45), Monday);
        Assert.Equal(PlayTimeLimit.Grace, t.Remaining);
        Assert.Equal("1:Warn 60:Close", RunFor(t, 120));
    }

    [Fact]
    public void MidnightStartsTheDayOverInDailyMode()
    {
        var t = new PlayTimeLimitTracker(30, true, TimeSpan.FromMinutes(28), Monday);
        Assert.Equal(PlayLimitEvent.Warn, t.Update(Second, true, Monday));
        var tuesday = Monday.AddDays(1);
        Assert.Equal(PlayLimitEvent.None, t.Update(Second, true, tuesday));
        Assert.Equal(Second, t.Counted);
        Assert.Equal(TimeSpan.FromMinutes(30) - Second, t.Remaining);
        Assert.False(t.Showing);
        // The new day warns and closes at their own times again.
        // One second of Tuesday is already counted, so the warning and the close each come a second sooner.
        Assert.Equal("1499:Warn 1799:Close", RunFor(t, 31 * 60, day: tuesday));
    }

    [Fact]
    public void MidnightDoesNotResetAPerSessionLimit()
    {
        var t = new PlayTimeLimitTracker(30, false, TimeSpan.Zero, Monday);
        RunFor(t, 20 * 60);
        t.Update(Second, true, Monday.AddDays(1));
        Assert.Equal(TimeSpan.FromMinutes(20) + Second, t.Session);
    }

    [Fact]
    public void AfterTheCloseNothingMoreHappens()
    {
        var t = new PlayTimeLimitTracker(30, false, TimeSpan.Zero, Monday);
        RunFor(t, 30 * 60);
        Assert.Empty(RunFor(t, 600));
    }

    [Fact]
    public void StoredLengthsSnapToTheChoicesAndLabelsReadAsWords()
    {
        Assert.Equal(0, PlayTimeLimit.Normalise(7));
        Assert.Equal(90, PlayTimeLimit.Normalise(90));
        Assert.Equal("Off", PlayTimeLimit.Label(0));
        Assert.Equal("1 hour", PlayTimeLimit.Label(60));
        Assert.Equal("45 min", PlayTimeLimit.Label(45));
        Assert.Equal("Each day", PlayTimeLimit.ModeLabel(true));
    }

    [Fact]
    public void TodaysTotalIsStoredPerDayAndAnotherDayReadsAsZero()
    {
        var root = Path.Combine(Path.GetTempPath(), "tg-playlimit-" + Guid.NewGuid().ToString("N"));
        try
        {
            var store = new PlayTimeToday(root);
            Assert.Equal(TimeSpan.Zero, store.Read(Monday));
            Assert.True(store.Write(Monday, TimeSpan.FromMinutes(12.5)));
            Assert.Equal(TimeSpan.FromMinutes(12.5), store.Read(Monday));
            Assert.Equal(TimeSpan.Zero, store.Read(Monday.AddDays(1)));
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
    public void TwoPlayersAtOnceAddUpAndALaterReaderSeesTheSum()
    {
        var root = Path.Combine(Path.GetTempPath(), "tg-playlimit-" + Guid.NewGuid().ToString("N"));
        try
        {
            var store = new PlayTimeToday(root);
            Assert.True(store.Write(Monday, TimeSpan.FromMinutes(10))); // an earlier version's total counts as one earlier entry
            Assert.True(store.WriteSession(Monday, "a", TimeSpan.FromMinutes(5)));
            Assert.True(store.WriteSession(Monday, "b", TimeSpan.FromMinutes(3)));
            Assert.True(store.WriteSession(Monday, "a", TimeSpan.FromMinutes(7))); // a's later write replaces only a's own entry
            Assert.Equal(TimeSpan.FromMinutes(20), store.Read(Monday));

            Assert.True(store.WriteSession(Monday.AddDays(1), "a", TimeSpan.FromMinutes(1))); // a new day starts over
            Assert.Equal(TimeSpan.FromMinutes(1), store.Read(Monday.AddDays(1)));
            Assert.Equal(TimeSpan.Zero, store.Read(Monday));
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
    public void OnlyDailyModeStoresTime()
    {
        var daily = new PlayTimeLimitTracker(60, true, TimeSpan.Zero, Monday);
        var perSession = new PlayTimeLimitTracker(60, false, TimeSpan.Zero, Monday);
        Assert.True(daily.Daily);
        Assert.False(perSession.Daily);
    }

    [Fact]
    public void AnUnreadableTotalCountsAsZeroSoPlayIsNeverBlocked()
    {
        var root = Path.Combine(Path.GetTempPath(), "tg-playlimit-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(root);
            File.WriteAllText(Path.Combine(root, PlayTimeToday.FileName), "{ not json");
            Assert.Equal(TimeSpan.Zero, new PlayTimeToday(root).Read(Monday));
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    [Fact]
    public void PrefsKeepTheLimitWhenAStyleIsChosenAndClearItOnResetToClassic()
    {
        var root = Path.Combine(Path.GetTempPath(), "tg-playlimit-" + Guid.NewGuid().ToString("N"));
        try
        {
            var store = new AppPrefsStore(root);
            Assert.Equal(0, store.Read().PlayLimitMinutes);
            Assert.False(store.Read().PlayLimitDaily);
            store.SetPlayLimitMinutes(7);
            Assert.Equal(0, store.Read().PlayLimitMinutes);
            store.SetPlayLimitMinutes(60);
            store.Update(p => p with { PlayLimitDaily = true });
            store.Choose(PlayStyle.Comfortable, "1.0.0");
            Assert.Equal(60, store.Read().PlayLimitMinutes);
            Assert.True(store.Read().PlayLimitDaily);
            store.ResetToClassic();
            Assert.Equal(0, store.Read().PlayLimitMinutes);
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
    public void TheFeatureIsAComfortSettingsEntryFoundBySearch()
    {
        var feature = FeatureCatalogue.All.Single(f => f.Id == "play-limit");
        Assert.Equal(FeatureKind.Comfort, feature.Kind);
        Assert.Equal(FeatureHome.Settings, feature.Home);
        Assert.Contains(SettingsIndex.Search("bedtime"), s => s.Id == "play-limit");
    }
}
