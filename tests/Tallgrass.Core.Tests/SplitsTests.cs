using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V110-3: the split lists, the run tracker, the time format, the store, the pause menu row, the saved setting and the catalogue entry.</summary>
public class SplitsTests : IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory("tallgrass-splits-").FullName;

    public void Dispose()
    {
        Directory.Delete(root, recursive: true);
        GC.SuppressFinalize(this);
    }

    private static SplitRunTracker RedTracker() => new(SpeedrunSplits.For("pokered")!);

    [Fact]
    public void EveryLiveGameHasASplitListAndOtherGamesNone()
    {
        foreach (var game in new[] { "pokered", "pokeyellow", "pokegold", "pokecrystal", "pokeruby", "pokeemerald", "pokefirered" })
        {
            var list = SpeedrunSplits.For(game)!;
            Assert.Equal("starter", list[0].Id);
            Assert.Equal(list.Count, list.Select(d => d.Id).Distinct().Count());
            Assert.Single(list, d => d.Final);
            Assert.Equal(8, list.Count(d => d.Id.StartsWith("badge", StringComparison.Ordinal)));
            Assert.NotNull(SpeedrunSplits.FinalOf(game)!.MapId);
        }

        Assert.Null(SpeedrunSplits.For("pokeplatinum"));
        Assert.Null(SpeedrunSplits.For(null));
    }

    [Fact]
    public void Gen2ListsTheKantoBadgesAfterTheHallOfFame()
    {
        var list = SpeedrunSplits.For("pokecrystal")!;
        Assert.Equal(18, list.Count);
        Assert.Equal("hall-of-fame", list[9].Id);
        Assert.Equal(8, list[10].BadgeBit);
        Assert.Equal("Boulder Badge", list[10].Title);
        Assert.Equal("Zephyr Badge", list[1].Title);
        Assert.Equal(10, SpeedrunSplits.For("pokered")!.Count);
    }

    [Fact]
    public void FirstReadStartsARunAndCarriesWhatIsAlreadyTrue()
    {
        var tracker = RedTracker();
        Assert.True(tracker.Observe(100, 2, 0b11, "0:12"));
        var run = tracker.Current!;
        Assert.All(run.Times, t => Assert.Null(t.Seconds));
        Assert.Equal(["starter", "badge1", "badge2"], run.Times.Select(t => t.Id));
        Assert.False(run.HasTimed);
    }

    [Fact]
    public void ASplitAfterTheLoadWindowIsTimedOnceFromTheRunStart()
    {
        var tracker = RedTracker();
        tracker.Observe(100, 1, 0, "0:12");
        Assert.False(tracker.Observe(160, 1, 0, "0:12"));
        Assert.True(tracker.Observe(400, 1, 0b100, "0:12"));
        Assert.Equal(300, tracker.Current!.Find("badge3")!.Seconds);
        Assert.False(tracker.Observe(500, 1, 0b100, "0:12"));
        Assert.Single(tracker.Current.Times, t => t.Id == "badge3");
        Assert.True(tracker.Current.HasTimed);
    }

    [Fact]
    public void ASplitInsideTheLoadWindowCountsAsCarried()
    {
        var tracker = RedTracker();
        tracker.Observe(0, 0, 0, "0:0");
        tracker.Observe(5, 1, 0b1, "0:38");
        Assert.All(tracker.Current!.Times, t => Assert.Null(t.Seconds));
    }

    [Fact]
    public void AContinueAfterAnEmptyBootReadIsCarriedNotTimed()
    {
        var tracker = RedTracker();
        tracker.Observe(0.2, 0, 0, "0:0");
        Assert.True(tracker.Observe(31, 3, 0b11, "0:0"));
        Assert.All(tracker.Current!.Times, t => Assert.Null(t.Seconds));
        Assert.Equal(3, tracker.Current.Times.Count);
        Assert.False(tracker.Current.HasTimed);
        Assert.Equal(60, tracker.ElapsedAt(91), 3);
        tracker.Observe(500, 3, 0b111, "0:0");
        Assert.Equal(469, tracker.Current.Find("badge3")!.Seconds!.Value, 3);
    }

    [Fact]
    public void ALoadThatFillsBadgesBeforeThePartyIsStillCarried()
    {
        var tracker = RedTracker();
        tracker.Observe(0.2, 0, 0, "0:0");
        tracker.Observe(31.1, 0, 0b1, "0:0");
        tracker.Observe(31.2, 1, 0b1, "0:0");
        Assert.Equal(2, tracker.Current!.Times.Count);
        Assert.False(tracker.Current.HasTimed);
        tracker.Observe(300, 1, 0b11, "0:0");
        Assert.Equal(268.8, tracker.Current.Find("badge2")!.Seconds!.Value, 3);
    }

    [Fact]
    public void ABigPartyStarterIsALoadNotAFire()
    {
        var tracker = RedTracker();
        tracker.Observe(0.2, 0, 0, "0:0");
        tracker.Observe(40, 3, 0, "0:0");
        Assert.Null(tracker.Current!.Find("starter")!.Seconds);
    }

    [Fact]
    public void NewGameStarterIsTimedAfterAnEmptyStart()
    {
        var tracker = RedTracker();
        tracker.Observe(0, 0, 0, "0:38");
        Assert.Empty(tracker.Current!.Times);
        tracker.Observe(200, 1, 0, "0:40");
        Assert.Equal(200, tracker.Current.Find("starter")!.Seconds);
    }

    [Fact]
    public void SplitsFireInAnyOrder()
    {
        var tracker = RedTracker();
        tracker.Observe(0, 1, 0, "0:12");
        tracker.Observe(100, 1, 0b1000, "0:12");
        tracker.Observe(200, 1, 0b1001, "0:12");
        Assert.Equal(["starter", "badge4", "badge1"], tracker.Current!.Times.Select(t => t.Id));
        Assert.Equal(100, tracker.Current.Find("badge4")!.Seconds);
        Assert.Equal(200, tracker.Current.Find("badge1")!.Seconds);
    }

    [Fact]
    public void TheHallOfFameMapCompletesTheRunAndFreezesTheClock()
    {
        var tracker = RedTracker();
        tracker.Observe(0, 1, 0xFF, "0:12");
        tracker.Observe(1000, 1, 0xFF, "0:118");
        var run = tracker.Current!;
        Assert.True(run.Complete);
        Assert.Equal(1000, run.TotalSeconds);
        Assert.Equal(1000, tracker.ElapsedAt(5000));
        Assert.False(tracker.Observe(1100, 1, 0xFF, "0:12"));
    }

    [Fact]
    public void TwoEmptyReadsAfterAPartyStartANewRun()
    {
        var tracker = RedTracker();
        tracker.Observe(0, 1, 0, "0:12");
        tracker.Observe(300, 1, 0b1, "0:12");
        var first = tracker.Current!;
        Assert.False(tracker.Observe(310, 0, 0, "0:0"));
        Assert.Same(first, tracker.Current);
        Assert.True(tracker.Observe(320, 0, 0, "0:0"));
        Assert.NotSame(first, tracker.Current);
        Assert.Empty(tracker.Current!.Times);
        Assert.Equal(10, tracker.ElapsedAt(330));
    }

    [Fact]
    public void OneGarbledEmptyReadDoesNotResetTheRun()
    {
        var tracker = RedTracker();
        tracker.Observe(0, 1, 0, "0:12");
        var run = tracker.Current!;
        tracker.Observe(10, 0, 0, "0:0");
        tracker.Observe(20, 1, 0, "0:12");
        tracker.Observe(30, 0, 0, "0:0");
        tracker.Observe(40, 1, 0, "0:12");
        Assert.Same(run, tracker.Current);
    }

    [Fact]
    public void OnlyARunWithATimedSplitIsSavedAndTheListIsTrimmed()
    {
        var tracker = RedTracker();
        var state = new SplitsGameState { GameId = "g" };
        tracker.Observe(0, 1, 0b1, "0:12");
        tracker.ApplyTo(state);
        Assert.Empty(state.Runs);
        tracker.Observe(300, 1, 0b11, "0:12");
        tracker.ApplyTo(state);
        tracker.ApplyTo(state);
        Assert.Single(state.Runs);

        for (var i = 0; i < 40; i++)
        {
            state.Runs.Add(new SplitRunRecord { TotalSeconds = i });
        }

        tracker.ApplyTo(state);
        Assert.Equal(SplitsGameState.MaxRuns, state.Runs.Count);
        Assert.Equal(39, state.Runs[^1].TotalSeconds);
    }

    [Fact]
    public void FormatShowsTenthsThenHours()
    {
        Assert.Equal("0:00.0", SplitsPanelModel.Format(0));
        Assert.Equal("12:34.5", SplitsPanelModel.Format(754.58));
        Assert.Equal("59:59.9", SplitsPanelModel.Format(3599.99));
        Assert.Equal("1:02:03", SplitsPanelModel.Format(3723.4));
        Assert.Equal("0:00.0", SplitsPanelModel.Format(-5));
        Assert.Equal("Splits 1:05.0", SplitsPanelModel.Header(65, false));
        Assert.Equal("Done 1:05.0", SplitsPanelModel.Header(65, true));
    }

    [Fact]
    public void LinesCentreOnTheNextSplitAndShowStates()
    {
        var defs = SpeedrunSplits.For("pokered")!;
        var tracker = RedTracker();
        tracker.Observe(0, 1, 0b1, "0:12");
        tracker.Observe(100, 1, 0b11, "0:12");
        var lines = SplitsPanelModel.Lines(defs, tracker.Current);
        Assert.Equal(SplitsPanelModel.Rows, lines.Count);
        Assert.Equal(new SplitLine("Boulder Badge had", SplitLineKind.Carried), lines[0]);
        Assert.Equal(new SplitLine("Cascade Badge 1:40.0", SplitLineKind.Done), lines[1]);
        Assert.Equal(new SplitLine("Thunder Badge", SplitLineKind.Next), lines[2]);
        Assert.Equal(SplitLineKind.Todo, lines[3].Kind);

        var fresh = SplitsPanelModel.Lines(defs, null);
        Assert.Equal(SplitLineKind.Next, fresh[0].Kind);
        Assert.Equal(SplitsPanelModel.Rows, fresh.Count);

        var done = new SplitRunRecord { Times = [.. defs.Select(d => new SplitTime { Id = d.Id, Seconds = 1 })] };
        var tail = SplitsPanelModel.Lines(defs, done);
        Assert.Equal("Hall of Fame 0:01.0", tail[^1].Text);
    }

    private static SplitRunRecord Run(bool complete, double? total, params (string Id, double? Seconds)[] times)
        => new() { Complete = complete, TotalSeconds = total, Times = [.. times.Select(t => new SplitTime { Id = t.Id, Seconds = t.Seconds })] };

    [Fact]
    public void GhostIsTheFastestCompleteRunElseTheNewestTimedRunAndNeverTheCurrentOne()
    {
        var slow = Run(true, 5000, ("starter", 60));
        var fast = Run(true, 4000, ("starter", 50));
        var partial = Run(false, null, ("starter", 40));
        var untimed = Run(false, null, ("starter", null));
        var current = Run(false, null, ("starter", 30));

        Assert.Null(SplitGhost.Pick(null, current));
        Assert.Null(SplitGhost.Pick(new SplitsGameState { Runs = [untimed, current] }, current));

        var best = SplitGhost.Pick(new SplitsGameState { Runs = [slow, fast, partial, current] }, current)!;
        Assert.Same(fast, best.Run);
        Assert.Equal("best", best.Label);

        var last = SplitGhost.Pick(new SplitsGameState { Runs = [partial, untimed, current] }, current)!;
        Assert.Same(partial, last.Run);
        Assert.Equal("last", last.Label);

        // A finished run that is itself the fastest is not raced against itself.
        var finished = Run(true, 3000, ("starter", 20));
        Assert.Same(fast, SplitGhost.Pick(new SplitsGameState { Runs = [slow, fast, finished] }, finished)!.Run);
    }

    [Fact]
    public void DeltaTextShowsAheadAndBehind()
    {
        Assert.Equal("+0:05.3", SplitsPanelModel.FormatDelta(5.34));
        Assert.Equal("-0:12.0", SplitsPanelModel.FormatDelta(-12));
        Assert.Equal("+0:00.0", SplitsPanelModel.FormatDelta(0));
        Assert.Equal("+1:05.0", SplitsPanelModel.FormatDelta(65));
        Assert.Equal("Splits 1:05.0 vs best", SplitsPanelModel.Header(65, false, new SplitGhost(new SplitRunRecord(), "best")));
        Assert.Equal("Splits 1:05.0", SplitsPanelModel.Header(65, false, null));
    }

    [Fact]
    public void LinesRaceTheGhostPerSplit()
    {
        var defs = SpeedrunSplits.For("pokered")!;
        var tracker = RedTracker();
        tracker.Observe(0, 1, 0b1, "0:12");
        tracker.Observe(100, 1, 0b11, "0:12");
        var ghost = new SplitGhost(Run(true, 9000, ("badge1", 90), ("badge2", 105), ("badge3", 300)), "best");

        var lines = SplitsPanelModel.Lines(defs, tracker.Current, ghost);
        Assert.Equal("Boulder Badge had", lines[0].Text);
        Assert.Equal("Cascade Badge 1:40.0 -0:05.0", lines[1].Text);
        Assert.Equal(new SplitLine("Thunder Badge (5:00.0)", SplitLineKind.Next), lines[2]);
        Assert.Equal("Rainbow Badge", lines[3].Text);

        // No ghost time for a split: plain text, as before.
        Assert.Equal("Thunder Badge", SplitsPanelModel.Lines(defs, tracker.Current, new SplitGhost(Run(true, 1, ("badge1", 1)), "last"))[2].Text);
        Assert.True(SplitsPanelModel.Lines(defs, tracker.Current).SequenceEqual(SplitsPanelModel.Lines(defs, tracker.Current, null)));
    }

    [Fact]
    public void StoreRoundTripsQuarantinesAndTrims()
    {
        var store = new SplitsStore(root);
        var key = store.KeyFor(Path.Combine(root, "gb", "Pokemon Red.gb"));
        Assert.Empty(store.Read(key).Runs);

        var state = new SplitsGameState { GameId = key };
        for (var i = 0; i < 35; i++)
        {
            state.Runs.Add(new SplitRunRecord { Complete = true, TotalSeconds = 100 + i, Times = [new SplitTime { Id = "badge1", Seconds = 5 }, new SplitTime { Id = "starter" }] });
        }

        store.Save(state);
        var back = store.Read(key);
        Assert.Equal(SplitsGameState.MaxRuns, back.Runs.Count);
        Assert.Equal(134, back.Runs[^1].TotalSeconds);
        Assert.Equal(5, back.Runs[0].Find("badge1")!.Seconds);
        Assert.Null(back.Runs[0].Find("starter")!.Seconds);

        File.WriteAllText(store.PathFor(key), "{ not json");
        string? quarantined = null;
        Assert.Empty(store.Read(key, m => quarantined = m).Runs);
        Assert.NotNull(quarantined);
    }

    [Fact]
    public void BackupListsTheSplitsFolder()
    {
        Assert.Contains(SplitsStore.FolderName, LibraryBackup.TallgrassDataFolders);
    }

    [Fact]
    public void PauseMenuHasASplitsRow()
    {
        var setting = new SplitsSetting();
        var menu = new PauseMenu(new PlaySpeed(), livePanel: new LivePanelSetting(), splits: setting);
        Assert.Contains("Splits: Off", menu.Labels());
        while (menu.Selected != MenuRow.Splits)
        {
            menu.Handle(MenuInput.Down);
        }

        Assert.Equal(MenuAction.SplitsChanged, menu.Handle(MenuInput.Accept));
        Assert.True(setting.On);
        Assert.Equal("Splits: On", menu.Labels()[menu.SelectedIndex]);
        Assert.Equal(MenuAction.SplitsChanged, menu.Handle(MenuInput.Left));
        Assert.False(setting.On);
        Assert.DoesNotContain(new PauseMenu(new PlaySpeed()).Labels(), l => l.StartsWith("Splits", StringComparison.Ordinal));
    }

    [Fact]
    public void SettingDefaultsToOffAndIsRemembered()
    {
        var store = new PlayerSettingsStore(root);
        Assert.False(store.ReadSplits());
        store.SaveSplits(true);
        Assert.True(new PlayerSettingsStore(root).ReadSplits());
        store.SaveSplits(false);
        Assert.False(store.ReadSplits());
    }

    [Fact]
    public void SplitsAreAHelperFeatureWithASettingsAddressAndKeepTheRowsVisible()
    {
        var feature = FeatureCatalogue.All.Single(f => f.Id == "splits");
        Assert.Equal(FeatureKind.Helper, feature.Kind);
        Assert.Equal(FeatureHome.PauseMenu, feature.Home);
        Assert.Contains(SettingsIndex.Search("speedrun"), s => s.Id == "splits");
        Assert.False(new SplitsSetting().On);

        var classic = new AppPrefs();
        Assert.False(HelperTools.ShowRows(classic with { HelperTools = false }, false, false, false));
        Assert.True(HelperTools.ShowRows(classic with { HelperTools = false }, false, false, false, splitsOn: true));
    }
}
