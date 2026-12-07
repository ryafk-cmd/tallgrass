using System.Text.Json;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>V200-32: fixing a Nuzlocke run by hand (add a catch, mark a death, mark a route used or failed, undo the last change).
/// Each fix is one journal entry that undo reverses exactly; fixes survive a restart and the next live read never undoes them.</summary>
public sealed class NuzlockeFixesTests : IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory("tallgrass-nuzlocke-fix-").FullName;

    public void Dispose()
    {
        Directory.Delete(root, recursive: true);
        GC.SuppressFinalize(this);
    }

    private static LivePartyMon Mon(int species, int level = 10, int hp = 20) =>
        new(species, $"MON{species}", level, hp, 30, [33], ["Tackle"]);

    private static LiveSnapshot Snap(int map, params LivePartyMon[] party) => new("test", party, 0, 0, 100, 0, map);

    /// <summary>A run with a starter (route 0:5) and a second catch (0:6), read live.</summary>
    private static (NuzlockeTracker Tracker, NuzlockeState State) Run(NuzlockeRules? rules = null)
    {
        var state = new NuzlockeState { GameId = "test", Rules = rules ?? NuzlockeRules.Classic };
        var t = new NuzlockeTracker(state, generation: 3, confirmReads: 1);
        t.Update(Snap(5, Mon(252)));
        t.Update(Snap(6, Mon(252), Mon(263)));
        return (t, state);
    }

    private static string Json(NuzlockeState state) => JsonSerializer.Serialize(state);

    [Fact]
    public void AddCatchAddsTheMonAndClaimsTheRouteAndUndoPutsTheRunBackExactly()
    {
        var (_, state) = Run();
        var before = Json(state);

        var fix = NuzlockeFixes.AddCatch(state, "0:7", 280, "Ralts", 7);

        Assert.Equal(NuzlockeFixKind.AddCatch, fix.Kind);
        var mon = Assert.Single(state.Mons, m => m.Species == 280);
        Assert.True(mon.Alive);
        Assert.Equal("0:7", mon.Route);
        Assert.Equal(7, mon.Level);
        Assert.Contains(state.Routes, r => r.MapKey == "0:7" && r.Species == 280 && !r.Failed);
        Assert.Single(state.Fixes);

        Assert.Same(fix, NuzlockeFixes.Undo(state));
        Assert.Equal(before, Json(state));
    }

    [Fact]
    public void AddCatchFollowsTheRunsRules()
    {
        var (_, state) = Run();
        NuzlockeFixes.AddCatch(state, "0:9", 263, "Zigzagoon", 5); // already owned: the dupes clause keeps the route open
        Assert.True(state.Mons[^1].Free);
        Assert.DoesNotContain(state.Routes, r => r.MapKey == "0:9");

        NuzlockeFixes.AddCatch(state, "0:6", 280, "Ralts", 5); // 0:6 already has its catch: an extra
        Assert.True(state.Mons[^1].Extra);
        Assert.Equal(2, state.Routes.Count);
    }

    [Fact]
    public void MarkDeadBuriesALivingMonAndUndoBringsItBackExactly()
    {
        var (_, state) = Run();
        var before = Json(state);
        var mon = state.Mons.Single(m => m.Species == 263);

        var fix = NuzlockeFixes.MarkDead(state, mon.Id, "0:6");

        Assert.NotNull(fix);
        Assert.False(mon.Alive);
        Assert.Equal("0:6", mon.DiedOn);
        Assert.Equal(mon.Level, mon.DiedAtLevel);
        Assert.Null(NuzlockeFixes.MarkDead(state, mon.Id, "0:6")); // already dead: nothing to do, no journal entry
        Assert.Single(state.Fixes);

        NuzlockeFixes.Undo(state);
        Assert.Equal(before, Json(state));
    }

    [Fact]
    public void MarkRouteUsedOrFailedAndUndoPutsItBackExactly()
    {
        var (_, state) = Run();
        var before = Json(state);

        var used = NuzlockeFixes.MarkRoute(state, "0:8", failed: false);
        Assert.Equal(NuzlockeFixKind.MarkRouteUsed, used!.Kind);
        Assert.Contains(state.Routes, r => r.MapKey == "0:8" && !r.Failed && r.Species == 0);
        var afterUsed = Json(state);

        var failed = NuzlockeFixes.MarkRoute(state, "0:8", failed: true); // the same route, now failed
        Assert.Equal(NuzlockeFixKind.MarkRouteFailed, failed!.Kind);
        Assert.Single(state.Routes, r => r.MapKey == "0:8" && r.Failed);

        Assert.Null(NuzlockeFixes.MarkRoute(state, "0:8", failed: true)); // no change, no entry
        Assert.Null(NuzlockeFixes.MarkRoute(state, "0:6", failed: true)); // a route with a catch is left alone
        Assert.Equal(2, state.Fixes.Count);

        NuzlockeFixes.Undo(state);
        Assert.Equal(afterUsed, Json(state));
        NuzlockeFixes.Undo(state);
        Assert.Equal(before, Json(state));
    }

    [Fact]
    public void UndoTakesBackOnlyTheLastFixAndNothingWhenThereIsNone()
    {
        var (_, state) = Run();
        Assert.Null(NuzlockeFixes.Undo(state));
        NuzlockeFixes.AddCatch(state, "0:7", 280, "Ralts", 7);
        var afterCatch = Json(state);
        NuzlockeFixes.MarkDead(state, state.Mons[^1].Id, null);

        var undone = NuzlockeFixes.Undo(state);

        Assert.Equal(NuzlockeFixKind.MarkDead, undone!.Kind);
        Assert.Equal(afterCatch, Json(state)); // the catch is still there
        Assert.Equal("Added Ralts on Map 7", NuzlockeFixes.Describe(state.Fixes[^1]));
    }

    [Fact]
    public void FixesAndTheirUndoSurviveARestart()
    {
        var store = new NuzlockeStore(root);
        var (_, state) = Run();
        var before = Json(state);
        NuzlockeFixes.MarkRoute(state, "0:8", failed: true);
        var mon = state.Mons.Single(m => m.Species == 263);
        NuzlockeFixes.MarkDead(state, mon.Id, "0:6");
        store.Save(state);

        var loaded = store.Read("test")!;
        Assert.Equal(2, loaded.Fixes.Count);
        Assert.False(loaded.Mons.Single(m => m.Species == 263).Alive);
        Assert.Contains(loaded.Routes, r => r.MapKey == "0:8" && r.Failed);

        NuzlockeFixes.Undo(loaded);
        NuzlockeFixes.Undo(loaded);
        Assert.Equal(before, Json(loaded));
    }

    [Fact]
    public void TheNextLiveReadKeepsAHandMarkedDeathDead()
    {
        var (t, state) = Run();
        var mon = state.Mons.Single(m => m.Species == 263);
        NuzlockeFixes.MarkDead(state, mon.Id, "0:6");

        // Memory still shows it in the party with HP (the faint was missed, or the player says it counts).
        for (var i = 0; i < 3; i++)
        {
            Assert.Empty(t.Update(Snap(6, Mon(252), Mon(263, 11, 30))));
        }

        Assert.False(mon.Alive);
        Assert.Equal(2, state.Mons.Count); // not read back as a new catch either
        Assert.Single(t.Graveyard);
    }

    [Fact]
    public void TheNextLiveReadKeepsAHandAddedCatchMemoryDoesNotShow()
    {
        var (t, state) = Run();
        NuzlockeFixes.AddCatch(state, "0:7", 280, "Ralts", 7); // sent to a box: never in the party

        for (var i = 0; i < 3; i++)
        {
            t.Update(Snap(7, Mon(252), Mon(263)));
        }

        var mon = Assert.Single(state.Mons, m => m.Species == 280);
        Assert.True(mon.Alive);
        Assert.False(mon.InParty);
        Assert.Contains(state.Routes, r => r.MapKey == "0:7" && r.Species == 280);
        Assert.Equal([NuzlockeEventKind.ExtraEncounter], t.Update(Snap(7, Mon(252), Mon(263), Mon(300))).Select(e => e.Kind)); // 0:7 is used
    }

    [Fact]
    public void ARunFileFromAnOlderBuildStillLoadsWithNoFixes()
    {
        // The shape every build before V200-32 wrote: no "Fixes" list.
        var store = new NuzlockeStore(root);
        Directory.CreateDirectory(store.FolderPath);
        File.WriteAllText(store.PathFor("old"), """
            {"schemaVersion":4,"data":{"GameId":"old","Hack":false,"Rules":{"Preset":"Classic","DupesClause":true,"FirstEncounterOnly":true,"LevelCaps":false,"NoBattleItems":false,"RecipeName":null},
            "Mons":[{"Id":1,"Species":252,"SpeciesName":"Treecko","Level":9,"Alive":true,"InParty":true,"Slot":0,"Route":"0:5","Free":false,"Extra":false,"DiedOn":null,"DiedAtLevel":0,"BreachedLevel":0}],
            "Routes":[{"MapKey":"0:5","Species":252,"SpeciesName":"Treecko","Failed":false}],"NextId":2,"Whiteouts":0,"Failed":false,"InWhiteout":false,"LevelCap":null,"Active":true}}
            """);

        var loaded = store.Read("old");

        Assert.NotNull(loaded);
        Assert.Empty(loaded.Fixes);
        Assert.Null(NuzlockeFixes.Undo(loaded));
        Assert.NotNull(NuzlockeFixes.MarkDead(loaded, 1, "0:5"));
        store.Save(loaded);
        Assert.Single(store.Read("old")!.Fixes);
    }

    [Fact]
    public void TheGraveyardLineLeavesOutAnUnknownLevel()
    {
        var (_, state) = Run();
        NuzlockeFixes.AddCatch(state, "0:7", 280, "Ralts", 0);
        NuzlockeFixes.MarkDead(state, state.Mons[^1].Id, null);
        var lines = NuzlockePanelModel.Lines(state, 30).Select(l => l.Text).ToList();
        Assert.Contains(" Ralts", lines);
        Assert.Contains(" Map 8: used", NuzlockePanelModel.Lines(WithUsedRoute(state), 30).Select(l => l.Text));
    }

    private static NuzlockeState WithUsedRoute(NuzlockeState state)
    {
        NuzlockeFixes.MarkRoute(state, "0:8", failed: false);
        return state;
    }

    // The pause menu rows (drawn in the SDL player): every fix is reachable with the controller's D-pad and A only.

    private static PauseMenu Menu(NuzlockeSetting setting, NuzlockeFixSetting fixes)
    {
        var menu = new PauseMenu(new PlaySpeed(), livePanel: new LivePanelSetting(), nuzlocke: setting);
        menu.AddNuzlockeFixes(fixes);
        return menu;
    }

    /// <summary>Presses a controller button the way the player does: SDL button to MenuInput.</summary>
    private static MenuAction Pad(PauseMenu menu, int sdlButton) => menu.Handle(PlayerShortcuts.MenuInputForPadButton(sdlButton)!.Value);

    private static void PadTo(PauseMenu menu, MenuRow row)
    {
        for (var i = 0; i < 40 && menu.Selected != row; i++)
        {
            Pad(menu, PlayerShortcuts.ButtonDpadDown);
        }

        Assert.Equal(row, menu.Selected);
    }

    [Fact]
    public void TheFixRowsShowOnlyWhileARunIsOnAndSitBeforeEndRun()
    {
        var setting = new NuzlockeSetting("Off");
        var menu = Menu(setting, new NuzlockeFixSetting(3));
        Assert.DoesNotContain(menu.Labels(), l => l.StartsWith("Undo:", StringComparison.Ordinal));

        PadTo(menu, MenuRow.Nuzlocke);
        Pad(menu, PlayerShortcuts.ButtonDpadRight); // Classic
        var labels = menu.Labels().ToList();
        var at = labels.IndexOf("Nuzlocke: Classic");
        Assert.Equal(["Add catch: no map read yet", "Mark fainted: none alive", "Mark route: no map read yet", "Undo: nothing to undo", "End run"], labels.Skip(at + 1).Take(5));

        // Without the fix setting (older callers), the menu is as before.
        Assert.DoesNotContain(new PauseMenu(new PlaySpeed(), livePanel: new LivePanelSetting(), nuzlocke: new NuzlockeSetting("Classic")).Labels(), l => l.StartsWith("Undo:", StringComparison.Ordinal));
    }

    [Fact]
    public void EachFixWorksFromThePauseMenuWithTheControllerOnly()
    {
        var (_, state) = Run();
        var fixes = new NuzlockeFixSetting(3);
        fixes.Refresh(state, "0:7", liveMapId: null, foeSpecies: 280, foeLevel: 6);
        var menu = Menu(new NuzlockeSetting("Classic"), fixes);

        // Add a catch: the wild foe is the first choice; Right steps to the next species, Left back.
        PadTo(menu, MenuRow.NuzlockeAddCatch);
        Assert.Equal("Add catch: Ralts", menu.Labels()[menu.SelectedIndex]);
        Pad(menu, PlayerShortcuts.ButtonDpadRight);
        Assert.Equal("Add catch: Kirlia", menu.Labels()[menu.SelectedIndex]);
        Pad(menu, PlayerShortcuts.ButtonDpadLeft);
        Assert.Equal(MenuAction.NuzlockeFix, Pad(menu, PlayerShortcuts.ButtonSouth));
        Assert.Equal("Added Ralts on Map 7", fixes.ApplyPending());
        Assert.Contains(state.Mons, m => m.Species == 280 && m.Level == 6 && m.Route == "0:7");

        // Mark a death: Right picks the next living mon.
        PadTo(menu, MenuRow.NuzlockeMarkDead);
        Assert.Equal("Mark fainted: MON252", menu.Labels()[menu.SelectedIndex]);
        Pad(menu, PlayerShortcuts.ButtonDpadRight);
        Assert.Equal("Mark fainted: MON263", menu.Labels()[menu.SelectedIndex]);
        Assert.Equal(MenuAction.NuzlockeFix, Pad(menu, PlayerShortcuts.ButtonSouth));
        Assert.Equal("Marked MON263 fainted", fixes.ApplyPending());
        Assert.False(state.Mons.Single(m => m.Species == 263).Alive);

        // Mark the route: Right switches used and failed. 0:7 has the hand-added catch, so use another map.
        fixes.Refresh(state, "0:8", liveMapId: null, foeSpecies: null, foeLevel: null);
        PadTo(menu, MenuRow.NuzlockeMarkRoute);
        Assert.Equal("Mark Map 8: used", menu.Labels()[menu.SelectedIndex]);
        Pad(menu, PlayerShortcuts.ButtonDpadRight);
        Assert.Equal("Mark Map 8: failed", menu.Labels()[menu.SelectedIndex]);
        Assert.Equal(MenuAction.NuzlockeFix, Pad(menu, PlayerShortcuts.ButtonSouth));
        Assert.Equal("Marked Map 8 failed", fixes.ApplyPending());
        Assert.Contains(state.Routes, r => r.MapKey == "0:8" && r.Failed);

        // Undo the last change.
        PadTo(menu, MenuRow.NuzlockeUndo);
        Assert.Equal("Undo: Map 8 failed", menu.Labels()[menu.SelectedIndex]);
        Assert.Equal(MenuAction.NuzlockeFix, Pad(menu, PlayerShortcuts.ButtonSouth));
        Assert.Equal("Undone: Marked Map 8 failed", fixes.ApplyPending());
        Assert.DoesNotContain(state.Routes, r => r.MapKey == "0:8");
        Assert.Equal("Undo: MON263 fainted", menu.Labels()[menu.SelectedIndex]);
        Assert.Equal(2, state.Fixes.Count);
    }

    [Fact]
    public void AFixRowWithNothingToActOnDoesNothing()
    {
        var fixes = new NuzlockeFixSetting(3);
        fixes.Refresh(new NuzlockeState { GameId = "test" }, null, null, null, null);
        var menu = Menu(new NuzlockeSetting("Classic"), fixes);
        foreach (var row in new[] { MenuRow.NuzlockeAddCatch, MenuRow.NuzlockeMarkDead, MenuRow.NuzlockeMarkRoute, MenuRow.NuzlockeUndo })
        {
            PadTo(menu, row);
            Assert.Equal(MenuAction.None, Pad(menu, PlayerShortcuts.ButtonSouth));
        }

        Assert.Null(fixes.ApplyPending());
    }

    [Fact]
    public void TheCatchChoiceWrapsWithinTheGamesGeneration()
    {
        var fixes = new NuzlockeFixSetting(1);
        fixes.Refresh(new NuzlockeState { GameId = "test" }, "0:1", null, null, null);
        Assert.Equal("Add catch: Bulbasaur", fixes.CatchLabel);
        fixes.StepCatch(-1);
        Assert.Equal("Add catch: Mew", fixes.CatchLabel);
        fixes.StepCatch(1);
        Assert.Equal(1, fixes.CatchSpecies);
        Assert.Equal(386, NuzlockeFixes.SpeciesCount(3));
    }
}
