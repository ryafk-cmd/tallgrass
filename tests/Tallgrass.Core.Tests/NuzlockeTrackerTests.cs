using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V14-3a: the Nuzlocke rules engine on synthetic snapshot sequences, and its saved state.</summary>
public class NuzlockeTrackerTests : IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory("tallgrass-nuzlocke-").FullName;

    public void Dispose()
    {
        Directory.Delete(root, recursive: true);
        GC.SuppressFinalize(this);
    }

    private static LivePartyMon Mon(int species, int level = 10, int hp = 20, string? name = null) =>
        new(species, name ?? $"MON{species}", level, hp, 30, [33], ["Tackle"]);

    private static LiveSnapshot Snap(int map, params LivePartyMon[] party) =>
        new("test", party, 0, 0, 100, 0, map);

    private static NuzlockeTracker Tracker(NuzlockeRules? rules = null, int confirm = 1, NuzlockeState? state = null) =>
        new(state ?? new NuzlockeState { GameId = "test", Rules = rules ?? NuzlockeRules.Classic }, generation: 3, confirmReads: confirm);

    private static NuzlockeEventKind[] Kinds(IReadOnlyList<NuzlockeEvent> events) => [.. events.Select(e => e.Kind)];

    [Fact]
    public void TheStarterIsTheFirstRouteCatch()
    {
        var t = Tracker();
        var events = t.Update(Snap(5, Mon(252)));
        Assert.Equal([NuzlockeEventKind.FirstEncounter], Kinds(events));
        Assert.Equal("0:5", events[0].MapKey);
        Assert.Single(t.State.Routes);
        Assert.Equal(252, t.State.Routes[0].Species);
        Assert.True(t.Dirty);
    }

    [Fact]
    public void AnEmptyPartyOrNullReadMakesNoEvent()
    {
        var t = Tracker();
        Assert.Empty(t.Update(null));
        Assert.Empty(t.Update(Snap(5)));
        Assert.Empty(t.State.Mons);
        Assert.False(t.Dirty);
    }

    [Fact]
    public void ABiggerFirstPartyIsAdoptedWithoutUsingTheRoute()
    {
        var t = Tracker();
        var events = t.Update(Snap(5, Mon(252), Mon(10)));
        Assert.Equal([NuzlockeEventKind.Adopted, NuzlockeEventKind.Adopted], Kinds(events));
        Assert.Empty(t.State.Routes);
        Assert.All(t.State.Mons, m => Assert.Equal("start", m.Route));
    }

    [Fact]
    public void ANewMonOnANewRouteIsThatRoutesEncounter()
    {
        var t = Tracker();
        t.Update(Snap(5, Mon(252)));
        Assert.Empty(t.Update(Snap(5, Mon(252))));
        var events = t.Update(Snap(6, Mon(252), Mon(263)));
        Assert.Equal([NuzlockeEventKind.FirstEncounter], Kinds(events));
        Assert.Equal(2, t.State.Routes.Count);
        Assert.Equal("0:6", t.State.Routes[1].MapKey);
    }

    [Fact]
    public void ASecondNewMonOnAUsedRouteIsFlaggedExtra()
    {
        var t = Tracker();
        t.Update(Snap(5, Mon(252)));
        t.Update(Snap(6, Mon(252), Mon(263)));
        var events = t.Update(Snap(6, Mon(252), Mon(263), Mon(265)));
        Assert.Equal([NuzlockeEventKind.ExtraEncounter], Kinds(events));
        Assert.Single(t.State.Routes, r => r.MapKey == "0:6");
        Assert.True(t.State.Mons.Single(m => m.Species == 265).Extra);
    }

    [Fact]
    public void TheDupesClauseLetsAnOwnedSpeciesPassWithoutUsingTheRoute()
    {
        var t = Tracker();
        t.Update(Snap(5, Mon(252)));
        var dupe = t.Update(Snap(6, Mon(252), Mon(252, 3)));
        Assert.Equal([NuzlockeEventKind.DuplicateSkipped], Kinds(dupe));
        Assert.DoesNotContain(t.State.Routes, r => r.MapKey == "0:6");

        var real = t.Update(Snap(6, Mon(252), Mon(252, 3), Mon(263, 4)));
        Assert.Equal([NuzlockeEventKind.FirstEncounter], Kinds(real));
    }

    [Fact]
    public void WithoutTheDupesClauseAnOwnedSpeciesUsesTheRoute()
    {
        var t = Tracker(NuzlockeRules.Custom(dupesClause: false, firstEncounterOnly: true, levelCaps: false, noBattleItems: false));
        t.Update(Snap(5, Mon(252)));
        var events = t.Update(Snap(6, Mon(252), Mon(252, 3)));
        Assert.Equal([NuzlockeEventKind.FirstEncounter], Kinds(events));
        Assert.Contains(t.State.Routes, r => r.MapKey == "0:6");
    }

    [Fact]
    public void WithoutFirstEncounterOnlyASecondMonOnARouteIsQuietlyAccepted()
    {
        var t = Tracker(NuzlockeRules.Custom(dupesClause: true, firstEncounterOnly: false, levelCaps: false, noBattleItems: false));
        t.Update(Snap(5, Mon(252)));
        t.Update(Snap(6, Mon(252), Mon(263)));
        var events = t.Update(Snap(6, Mon(252), Mon(263), Mon(265)));
        Assert.Equal([NuzlockeEventKind.FirstEncounter], Kinds(events));
        Assert.Single(t.State.Routes, r => r.MapKey == "0:6");
    }

    [Fact]
    public void ABoxedDeadMonIsNotRematchedByANewCatchOfItsSpecies()
    {
        var t = Tracker();
        t.Update(Snap(1, Mon(252), Mon(16)));                      // starter + Pidgey adopted
        t.Update(Snap(2, Mon(252), Mon(16, hp: 0)));               // Pidgey faints: graveyard
        Assert.Single(t.Graveyard);
        t.Update(Snap(2, Mon(252)));                               // the dead Pidgey is boxed
        var events = t.Update(Snap(3, Mon(252), Mon(16)));         // a new Pidgey on route 3
        Assert.Equal([NuzlockeEventKind.DuplicateSkipped], Kinds(events));   // the dupes clause decides (before the fix: no event at all)
        Assert.DoesNotContain(t.State.Routes, r => r.MapKey == "0:3");     // the route stays open
        Assert.Equal(2, t.State.Mons.Count(m => m.Species == 16));         // and the new Pidgey is tracked from now on
        Assert.Single(t.Graveyard);
    }

    [Fact]
    public void AFaintMovesTheMonToTheGraveyardOnce()
    {
        var t = Tracker();
        t.Update(Snap(5, Mon(252), Mon(10)));
        var events = t.Update(Snap(7, Mon(252), Mon(10, 12, 0)));
        Assert.Equal([NuzlockeEventKind.Faint], Kinds(events));
        Assert.Equal("0:7", events[0].MapKey);
        Assert.Equal(12, events[0].Level);
        Assert.Equal([10], t.Graveyard.Select(m => m.Species));
        Assert.Empty(t.Update(Snap(7, Mon(252), Mon(10, 12, 0))));
    }

    [Fact]
    public void ARevivedDeadMonStaysDeadAndIsNotANewEncounter()
    {
        var t = Tracker();
        t.Update(Snap(5, Mon(252), Mon(10)));
        t.Update(Snap(7, Mon(252), Mon(10, 12, 0)));
        Assert.Empty(t.Update(Snap(8, Mon(252), Mon(10, 12, 25))));
        Assert.Single(t.Graveyard);
        Assert.Equal(2, t.State.Mons.Count);
    }

    [Fact]
    public void AMonPutInTheBoxAndTakenOutAgainIsNotNew()
    {
        var t = Tracker();
        t.Update(Snap(5, Mon(252), Mon(10)));
        Assert.Empty(t.Update(Snap(5, Mon(252))));
        Assert.Empty(t.Update(Snap(5, Mon(252), Mon(10))));
        Assert.Equal(2, t.State.Mons.Count);
        Assert.Empty(t.Graveyard);
    }

    [Fact]
    public void AnEvolutionInTheSameSlotIsTheSameMon()
    {
        var t = Tracker();
        t.Update(Snap(5, Mon(252), Mon(10)));
        var events = t.Update(Snap(5, Mon(252), Mon(11, 16)));
        Assert.Empty(events);
        Assert.Equal(2, t.State.Mons.Count);
        Assert.Equal(11, t.State.Mons[1].Species);
    }

    [Fact]
    public void TheLevelCapFlagsEachNewHighLevelOnceWhenTheRuleIsOn()
    {
        var t = Tracker(NuzlockeRules.Hardcore);
        t.SetLevelCap(15);
        t.Update(Snap(5, Mon(252, 14)));
        var breach = t.Update(Snap(5, Mon(252, 16)));
        Assert.Equal([NuzlockeEventKind.LevelCapBreach], Kinds(breach));
        Assert.Equal(15, breach[0].Cap);
        Assert.Empty(t.Update(Snap(5, Mon(252, 16))));
        Assert.Equal([NuzlockeEventKind.LevelCapBreach], Kinds(t.Update(Snap(5, Mon(252, 17)))));
    }

    [Fact]
    public void NoCapEventWhenTheRuleIsOffOrTheCapIsUnknown()
    {
        var classic = Tracker();
        classic.SetLevelCap(10);
        classic.Update(Snap(5, Mon(252, 10)));
        Assert.Empty(classic.Update(Snap(5, Mon(252, 50))));

        var hardcore = Tracker(NuzlockeRules.Hardcore);
        hardcore.Update(Snap(5, Mon(252, 10)));
        Assert.Empty(hardcore.Update(Snap(5, Mon(252, 50))));
    }

    [Fact]
    public void ADeadMonAboveTheCapIsNotFlagged()
    {
        var t = Tracker(NuzlockeRules.Hardcore);
        t.SetLevelCap(15);
        t.Update(Snap(5, Mon(252, 10), Mon(10, 10)));
        var events = t.Update(Snap(5, Mon(252, 10), Mon(10, 20, 0)));
        Assert.Equal([NuzlockeEventKind.Faint], Kinds(events));
    }

    [Fact]
    public void AWhiteoutIsAFaintForEveryoneThenOneWhiteoutAndTheRunFails()
    {
        var t = Tracker();
        t.Update(Snap(5, Mon(252), Mon(10)));
        var events = t.Update(Snap(7, Mon(252, 10, 0), Mon(10, 10, 0)));
        Assert.Equal([NuzlockeEventKind.Faint, NuzlockeEventKind.Faint, NuzlockeEventKind.Whiteout], Kinds(events));
        Assert.True(t.State.Failed);
        Assert.Equal(1, t.State.Whiteouts);
        Assert.Empty(t.Update(Snap(7, Mon(252, 10, 0), Mon(10, 10, 0))));
        Assert.Equal(2, t.Graveyard.Count());
    }

    [Fact]
    public void ASecondWipeAfterRecoveryCountsAgain()
    {
        var t = Tracker();
        t.Update(Snap(5, Mon(252)));
        t.Update(Snap(5, Mon(252, 10, 0)));
        t.Update(Snap(5, Mon(252, 10, 20)));
        Assert.False(t.State.InWhiteout);
        t.Update(Snap(6, Mon(252, 10, 20), Mon(263)));
        var events = t.Update(Snap(6, Mon(252, 10, 0), Mon(263, 10, 0)));
        Assert.Equal([NuzlockeEventKind.Faint, NuzlockeEventKind.Whiteout], Kinds(events));
        Assert.Equal(2, t.State.Whiteouts);
    }

    [Fact]
    public void AnInsaneReadProducesNoEvent()
    {
        var t = Tracker();
        t.Update(Snap(5, Mon(252), Mon(10)));
        Assert.Empty(t.Update(Snap(9, Mon(252, 0, 0), Mon(999, 200, 0))));
        Assert.Empty(t.Update(Snap(9, Mon(252, 10, 99))));
        Assert.Equal(2, t.State.Mons.Count);
        Assert.Empty(t.Graveyard);
    }

    [Fact]
    public void AChangeNeedsToBeSeenInConsecutiveReadsWhenConfirming()
    {
        var t = Tracker(confirm: 2);
        Assert.Empty(t.Update(Snap(5, Mon(252))));
        Assert.Equal([NuzlockeEventKind.FirstEncounter], Kinds(t.Update(Snap(5, Mon(252)))));

        // One garbled read of a fainted mon, then normal again: no death.
        Assert.Empty(t.Update(Snap(5, Mon(252, 10, 0))));
        Assert.Empty(t.Update(Snap(5, Mon(252, 10, 20))));
        Assert.Empty(t.Graveyard);

        // Two reads in a row: dead.
        Assert.Empty(t.Update(Snap(5, Mon(252, 10, 0))));
        // (a one-mon party at 0 HP is also a whiteout)
        Assert.Equal([NuzlockeEventKind.Faint, NuzlockeEventKind.Whiteout], Kinds(t.Update(Snap(5, Mon(252, 10, 0)))));
    }

    [Fact]
    public void AFailedRouteIsRecordedAndACatchThereIsThenExtra()
    {
        var t = Tracker();
        t.Update(Snap(5, Mon(252)));
        t.MarkRouteFailed("0:6");
        t.MarkRouteFailed("0:6");
        Assert.Single(t.State.Routes, r => r.MapKey == "0:6" && r.Failed);
        Assert.Equal([NuzlockeEventKind.ExtraEncounter], Kinds(t.Update(Snap(6, Mon(252), Mon(263)))));
    }

    [Fact]
    public void Gen1MapsKeyOnTheMapNumberAlone()
    {
        Assert.Equal("0:12", NuzlockeTracker.MapKey(Snap(12, Mon(25))));
        Assert.Equal("3:7", NuzlockeTracker.MapKey(new("g", [], 0, 0, 0, 3, 7)));
    }

    [Fact]
    public void ThePresetsSetTheirRules()
    {
        Assert.True(NuzlockeRules.Classic.DupesClause);
        Assert.False(NuzlockeRules.Classic.LevelCaps);
        Assert.True(NuzlockeRules.Hardcore.LevelCaps);
        Assert.True(NuzlockeRules.Hardcore.NoBattleItems);
        Assert.Equal("Hardcore", NuzlockeRules.FromPreset("Hardcore").Preset);
        Assert.Equal("Classic", NuzlockeRules.FromPreset("junk").Preset);
        var custom = NuzlockeRules.Custom(false, false, true, false);
        Assert.Equal("Custom", custom.Preset);
        Assert.False(custom.DupesClause);
        Assert.True(custom.LevelCaps);
    }

    [Fact]
    public void ARunSurvivesSaveAndReload()
    {
        var store = new NuzlockeStore(root);
        var t = Tracker(NuzlockeRules.Hardcore);
        t.SetLevelCap(20);
        t.Update(Snap(5, Mon(252)));
        t.Update(Snap(6, Mon(252), Mon(263)));
        t.Update(Snap(6, Mon(252), Mon(263, 12, 0)));
        store.Save(t.State);
        t.MarkSaved();
        Assert.False(t.Dirty);

        var loaded = store.Read("test");
        Assert.NotNull(loaded);
        Assert.Equal("Hardcore", loaded.Rules.Preset);
        Assert.True(loaded.Rules.NoBattleItems);
        Assert.Equal(20, loaded.LevelCap);
        Assert.Equal(2, loaded.Routes.Count);
        Assert.Equal(2, loaded.Mons.Count);
        Assert.Equal([263], loaded.Mons.Where(m => !m.Alive).Select(m => m.Species));

        // The reloaded run carries on: the known mons are not new, and the dead one stays dead.
        var again = new NuzlockeTracker(loaded, 3, 1);
        Assert.Empty(again.Update(Snap(6, Mon(252), Mon(263, 12, 30))));
        Assert.Equal(2, loaded.Mons.Count);
        Assert.Equal([NuzlockeEventKind.FirstEncounter], Kinds(again.Update(Snap(7, Mon(252), Mon(263, 12, 30), Mon(300)))));
    }

    [Fact]
    public void TheStoreKeepsOneFileOfGamesApartAndEndRemovesIt()
    {
        var store = new NuzlockeStore(root);
        Assert.Null(store.Read("red"));
        store.Save(new NuzlockeState { GameId = "red" });
        store.Save(new NuzlockeState { GameId = "emerald" });
        Assert.NotNull(store.Read("red"));
        Assert.Equal("emerald", store.Read("emerald")!.GameId);
        Assert.StartsWith(root, store.PathFor("red"));
        store.End("red");
        Assert.Null(store.Read("red"));
        Assert.NotNull(store.Read("emerald"));
        store.End("red");
    }

    [Fact]
    public void ADamagedStateFileReadsAsNoRunAndIsMovedAside()
    {
        var store = new NuzlockeStore(root);
        Directory.CreateDirectory(store.FolderPath);
        File.WriteAllText(store.PathFor("red"), "{ not json");
        Assert.Null(store.Read("red"));
        Assert.True(File.Exists(store.PathFor("red") + ".corrupt"));
    }

    [Fact]
    public void GameIdsCannotEscapeTheFolder()
    {
        var store = new NuzlockeStore(root);
        var path = store.PathFor("../../evil name");
        Assert.Equal(store.FolderPath, Path.GetDirectoryName(path));
    }

    [Fact]
    public void AnInsaneReadBreaksTheRunOfConfirmations()
    {
        var t = Tracker(confirm: 2);
        Assert.Empty(t.Update(Snap(5, Mon(252))));
        Assert.Empty(t.Update(null));
        Assert.Empty(t.Update(Snap(5, Mon(252))));
        Assert.Equal([NuzlockeEventKind.FirstEncounter], Kinds(t.Update(Snap(5, Mon(252)))));
    }

    private static PauseMenu NuzlockeMenu(NuzlockeSetting setting) =>
        new(new PlaySpeed(), livePanel: new LivePanelSetting(), nuzlocke: setting);

    [Fact]
    public void PauseMenuHasNuzlockeAndEndRunRowsBeforeBackToLibrary()
    {
        var setting = new NuzlockeSetting();
        var labels = NuzlockeMenu(setting).Labels();
        Assert.Equal(["Party panel: Off", "Nuzlocke: Off", "End run", "Back to library"], labels.Skip(labels.Count - 4));
        Assert.DoesNotContain(new PauseMenu(new PlaySpeed(), livePanel: new LivePanelSetting()).Labels(), l => l.StartsWith("Nuzlocke", StringComparison.Ordinal));
    }

    [Fact]
    public void TheNuzlockeRowCyclesOffClassicHardcoreCustomBothWays()
    {
        var setting = new NuzlockeSetting();
        var menu = NuzlockeMenu(setting);
        while (menu.Selected != MenuRow.Nuzlocke)
        {
            menu.Handle(MenuInput.Down);
        }

        Assert.Equal(MenuAction.NuzlockeChanged, menu.Handle(MenuInput.Accept));
        Assert.Equal("Classic", setting.Mode);
        Assert.Equal(MenuAction.NuzlockeChanged, menu.Handle(MenuInput.Right));
        Assert.Equal("Hardcore", setting.Mode);
        menu.Handle(MenuInput.Right);
        Assert.Equal("Custom", setting.Mode);
        menu.Handle(MenuInput.Right);
        Assert.False(setting.Active);
        menu.Handle(MenuInput.Left);
        Assert.Equal("Custom", setting.Mode);
        Assert.Equal("Nuzlocke: Custom", menu.Labels()[menu.SelectedIndex]);
        Assert.Equal("Off", new NuzlockeSetting("junk").Mode);
    }

    [Fact]
    public void EndRunAsksTwiceAndMovingAwayCancelsIt()
    {
        var setting = new NuzlockeSetting("Classic");
        var menu = NuzlockeMenu(setting);
        while (menu.Selected != MenuRow.EndRun)
        {
            menu.Handle(MenuInput.Down);
        }

        Assert.Equal(MenuAction.None, menu.Handle(MenuInput.Accept));
        Assert.Equal("End run: press again to erase", menu.Labels()[menu.SelectedIndex]);
        menu.Handle(MenuInput.Up);
        menu.Handle(MenuInput.Down);
        Assert.Equal("End run", menu.Labels()[menu.SelectedIndex]);
        Assert.Equal(MenuAction.None, menu.Handle(MenuInput.Accept));
        Assert.Equal(MenuAction.NuzlockeEnded, menu.Handle(MenuInput.Accept));
        Assert.Equal("End run", menu.Labels()[menu.SelectedIndex]);

        menu.Handle(MenuInput.Accept);
        menu.Reset();
        Assert.False(setting.ConfirmingEnd);
        Assert.Equal(MenuAction.None, menu.Handle(MenuInput.Left)); // Resume row: nothing
    }

    [Fact]
    public void ThePanelColumnListsTitleCapGraveyardAndRoutes()
    {
        var t = Tracker(NuzlockeRules.Hardcore);
        t.SetLevelCap(15);
        t.Update(Snap(5, Mon(252, 10, 20, "TREECKO")));
        t.Update(Snap(6, Mon(252, 10, 20, "TREECKO"), Mon(263, 12, 20, "ZIGZAGOON")));
        t.Update(Snap(6, Mon(252, 10, 20, "TREECKO"), Mon(263, 12, 0, "ZIGZAGOON")));
        t.MarkRouteFailed("3:9");
        var lines = NuzlockePanelModel.Lines(t.State, 30).Select(l => l.Text).ToList();
        Assert.Equal("NUZLOCKE HARDCORE", lines[0]);
        Assert.Contains("Level cap: 15", lines);
        Assert.Contains("No items in battle (honour)", lines);
        Assert.Contains("Graveyard: 1", lines);
        Assert.Contains(" Lv12 ZIGZAGOON", lines);
        Assert.Contains(" Map 5: TREECKO", lines);
        Assert.Contains(" Map 6: ZIGZAGOON", lines);
        Assert.Contains(" Map 3.9: failed", lines);
        Assert.All(lines, l => Assert.InRange(l.Length, 1, NuzlockePanelModel.Width));
    }

    [Fact]
    public void ThePanelColumnKeepsTheNewestRoutesWhenShortOfRoom()
    {
        var state = new NuzlockeState { GameId = "x" };
        for (var i = 1; i <= 30; i++)
        {
            state.Routes.Add(new NuzlockeRoute { MapKey = $"0:{i}", Species = i, SpeciesName = $"S{i}" });
        }

        var lines = NuzlockePanelModel.Lines(state, 12);
        Assert.Equal(12, lines.Count);
        Assert.Equal(" Map 30: S30", lines[^1].Text);
        Assert.DoesNotContain(lines, l => l.Text == " Map 1: S1");
        Assert.Equal(" none yet", NuzlockePanelModel.Lines(new NuzlockeState(), 30)[^1].Text);
        Assert.Contains(NuzlockePanelModel.Lines(new NuzlockeState { Failed = true }, 30), l => l.Text.StartsWith("RUN FAILED", StringComparison.Ordinal));
    }

    [Fact]
    public void ThePausedFlagAndRulesSurviveReload()
    {
        var store = new NuzlockeStore(root);
        store.Save(new NuzlockeState { GameId = "g", Active = false, Rules = NuzlockeRules.Custom(false, true, true, false) });
        var loaded = store.Read("g")!;
        Assert.False(loaded.Active);
        Assert.Equal("Custom", loaded.Rules.Preset);
        Assert.False(loaded.Rules.DupesClause);
        Assert.True(loaded.Rules.LevelCaps);
        Assert.Equal("0:5", NuzlockePanelModel.RouteName("0:5").Replace("Map ", "0:"));
        Assert.Equal("start", NuzlockePanelModel.RouteName("start"));
    }

    [Fact]
    public void EggsAreIgnoredForRoutesFaintsAndWhiteouts()
    {
        var t = Tracker();
        var starter = Mon(252, 10, 20, "Treecko");
        var egg = new LivePartyMon(360, "Wynaut", 1, 0, 20, [150], ["Splash"], Egg: true);

        Assert.Equal([NuzlockeEventKind.FirstEncounter], Kinds(t.Update(Snap(5, starter))));
        // Receiving an egg with 0 HP on an unused route must not burn the route, add a mon, faint, or whiteout.
        Assert.Empty(t.Update(Snap(6, starter, egg)));
        Assert.Single(t.State.Mons);
        Assert.Single(t.State.Routes);
        Assert.Empty(t.Graveyard);
        Assert.False(t.State.Failed);
    }

    [Fact]
    public void ManualBoxedCatchIsNotAbsorbedByNewPartyCatchOfSameSpecies()
    {
        var t = Tracker();
        Assert.Equal([NuzlockeEventKind.FirstEncounter], Kinds(t.Update(Snap(5, Mon(252, 10, 20, "Treecko")))));

        // Player manually records a Zigzagoon that went straight to a box on map 0:6.
        NuzlockeFixes.AddCatch(t.State, "0:6", 263, "Zigzagoon", 4);
        Assert.Equal(2, t.State.Mons.Count);

        // Later, a new Zigzagoon enters the party on map 0:7: must not be absorbed into the boxed manual entry,
        // and under DupesClause must be flagged as DuplicateSkipped.
        var events = t.Update(Snap(7, Mon(252, 10, 20, "Treecko"), Mon(263, 5, 18, "Zigzagoon")));
        Assert.Equal([NuzlockeEventKind.DuplicateSkipped], Kinds(events));
        Assert.Equal(3, t.State.Mons.Count);
        Assert.Single(t.State.Mons, m => m.Species == 263 && m.Manual && !m.InParty);
        Assert.Single(t.State.Mons, m => m.Species == 263 && !m.Manual && m.InParty && m.Free);
    }
}