using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V113-6: Soul Link pairing of two Nuzlocke runs, and its saved file.</summary>
public class SoulLinkTests : IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory("tallgrass-soullink-").FullName;

    public void Dispose()
    {
        Directory.Delete(root, recursive: true);
        GC.SuppressFinalize(this);
    }

    private static NuzlockeMon M(int id, string route, string name = "MON", bool alive = true, bool free = false, bool extra = false) =>
        new() { Id = id, Species = id, SpeciesName = name, Level = 10, Route = route, Alive = alive, Free = free, Extra = extra };

    private static NuzlockeState Run(string gameId, params NuzlockeMon[] mons) =>
        new() { GameId = gameId, Mons = [.. mons] };

    [Fact]
    public void CreateSortsTheIds()
    {
        var s = SoulLink.Create("zeta", "alpha");
        Assert.Equal("alpha", s.RunA);
        Assert.Equal("zeta", s.RunB);
        Assert.Equal("alpha", SoulLink.Create("alpha", "zeta").RunA);
        Assert.Empty(s.Pairs);
    }

    [Fact]
    public void RefusalCoversMissingSameAndInactiveRuns()
    {
        var a = Run("a");
        var b = Run("b");
        Assert.Null(SoulLink.Refusal(a, b));
        Assert.NotNull(SoulLink.Refusal(null, b));
        Assert.NotNull(SoulLink.Refusal(a, null));
        Assert.Contains("different", SoulLink.Refusal(a, Run("a"))!);
        b.Active = false;
        Assert.Contains("active", SoulLink.Refusal(a, b)!);
    }

    [Fact]
    public void SuggestFindsAOneToOneRouteMatch()
    {
        var a = Run("1-a", M(1, "0:5", "RATTATA"), M(2, "0:6", "PIDGEY"));
        var b = Run("1-b", M(7, "0:5", "ZIGZAGOON"), M(8, "0:9", "SENTRET"));
        var found = SoulLink.Suggest(SoulLink.Create("1-a", "1-b"), a, b);
        var s = Assert.Single(found);
        Assert.Equal(1, s.MonA.Id);
        Assert.Equal(7, s.MonB.Id);
        Assert.Equal(NuzlockePanelModel.RouteName("0:5"), s.RouteLabel);
    }

    [Fact]
    public void SuggestSkipsStartFreeExtraAmbiguousAndAlreadyPaired()
    {
        var a = Run("1-a",
            M(1, "start"), M(2, "0:5", free: true), M(3, "0:6", extra: true),
            M(4, "0:7"), M(5, "0:7"), M(6, "0:8"), M(10, "0:9"));
        var b = Run("1-b",
            M(1, "start"), M(2, "0:5"), M(3, "0:6"),
            M(4, "0:7"), M(6, "0:8"), M(10, "0:9"));
        var state = SoulLink.Create("1-a", "1-b");
        state.Pairs.Add(new SoulLinkPair { RouteLabel = "x", MonIdA = 10, MonIdB = 10 });
        // "0:5" free on A, "0:6" extra on A, "0:7" two on A (ambiguous), "0:9" already paired: only "0:8" is left.
        var s = Assert.Single(SoulLink.Suggest(state, a, b));
        Assert.Equal(6, s.MonA.Id);
        Assert.Equal(6, s.MonB.Id);
    }

    [Fact]
    public void ConfirmRecordsAPairAndRefusesBadOnes()
    {
        var a = Run("a", M(1, "start"), M(2, "0:5"), M(3, "0:6", free: true), M(4, "0:7"));
        var b = Run("b", M(1, "start"), M(2, "0:5"), M(3, "0:6"), M(4, "0:8", extra: true));
        var state = SoulLink.Create("a", "b");

        Assert.Null(SoulLink.Confirm(state, a, b, 2, 2, "  Route 5  "));
        var pair = Assert.Single(state.Pairs);
        Assert.Equal("Route 5", pair.RouteLabel);

        Assert.Contains("already", SoulLink.Confirm(state, a, b, 2, 3, "")!);
        Assert.Contains("already", SoulLink.Confirm(state, a, b, 4, 2, "")!);
        Assert.Contains("not in its run", SoulLink.Confirm(state, a, b, 99, 3, "")!);
        Assert.Contains("route catch", SoulLink.Confirm(state, a, b, 1, 1, "")!);
        Assert.Contains("route catch", SoulLink.Confirm(state, a, b, 3, 3, "")!);
        Assert.Contains("route catch", SoulLink.Confirm(state, a, b, 4, 4, "")!);
        Assert.Single(state.Pairs);

        Assert.Null(SoulLink.Confirm(state, a, b, 4, 3, ""));
        Assert.Equal(NuzlockePanelModel.RouteName("0:7"), state.Pairs[1].RouteLabel);
    }

    [Fact]
    public void UnlinkRemovesOnlyTheNamedPair()
    {
        var state = SoulLink.Create("a", "b");
        state.Pairs.Add(new SoulLinkPair { RouteLabel = "r", MonIdA = 1, MonIdB = 2 });
        state.Pairs.Add(new SoulLinkPair { RouteLabel = "s", MonIdA = 3, MonIdB = 4 });
        Assert.False(SoulLink.Unlink(state, 1, 4));
        Assert.True(SoulLink.Unlink(state, 1, 2));
        Assert.Equal(3, Assert.Single(state.Pairs).MonIdA);
    }

    [Fact]
    public void NoticesTellTheSurvivingPartnerToBeBoxed()
    {
        var a = Run("a", M(1, "0:5", "RATTATA", alive: false), M(2, "0:6", "PIDGEY"));
        var b = Run("b", M(7, "0:5", "ZIGZAGOON"), M(8, "0:6", "SENTRET"));
        var state = SoulLink.Create("a", "b");
        state.Pairs.Add(new SoulLinkPair { RouteLabel = "Route 5", MonIdA = 1, MonIdB = 7 });
        state.Pairs.Add(new SoulLinkPair { RouteLabel = "Route 6", MonIdA = 2, MonIdB = 8 });

        var n = Assert.Single(SoulLink.Notices(state, a, b));
        Assert.True(n.FallenIsA);
        Assert.True(n.PartnerStillAlive);
        Assert.Equal("RATTATA fainted: box ZIGZAGOON for good (linked on Route 5)", n.Text);
    }

    [Fact]
    public void NoticesHandleTheFallenSideBothGoneAndAVanishedMon()
    {
        var a = Run("a", M(1, "0:5", "RATTATA"), M(2, "0:6", "PIDGEY", alive: false));
        var b = Run("b", M(7, "0:5", "ZIGZAGOON", alive: false), M(8, "0:6", "SENTRET", alive: false));
        var state = SoulLink.Create("a", "b");
        state.Pairs.Add(new SoulLinkPair { RouteLabel = "Route 5", MonIdA = 1, MonIdB = 7 });
        state.Pairs.Add(new SoulLinkPair { RouteLabel = "Route 6", MonIdA = 2, MonIdB = 8 });
        state.Pairs.Add(new SoulLinkPair { RouteLabel = "Gone", MonIdA = 50, MonIdB = 8 });

        var notices = SoulLink.Notices(state, a, b);
        Assert.Equal(2, notices.Count);
        Assert.False(notices[0].FallenIsA);
        Assert.Equal("ZIGZAGOON fainted: box RATTATA for good (linked on Route 5)", notices[0].Text);
        Assert.False(notices[1].PartnerStillAlive);
        Assert.Equal("PIDGEY and SENTRET both gone (linked on Route 6)", notices[1].Text);
    }

    [Fact]
    public void PanelLinesOnlyShowForTheSideWhosePartnerFell()
    {
        var a = Run("a", M(1, "0:5", "RATTATA", alive: false));
        var b = Run("b", M(7, "0:5", "ZIGZAGOON"));
        var state = SoulLink.Create("a", "b");
        state.Pairs.Add(new SoulLinkPair { RouteLabel = "Route 5", MonIdA = 1, MonIdB = 7 });

        Assert.Equal(["Linked death: box ZIGZAGOON for good"], SoulLink.PanelLines(state, a, b, forSideA: false));
        Assert.Empty(SoulLink.PanelLines(state, a, b, forSideA: true));
    }

    [Fact]
    public void StoreRoundTripsWithASortedFileName()
    {
        var store = new SoulLinkStore(root);
        Assert.Empty(store.Read("zeta", "alpha").Pairs);

        var state = SoulLink.Create("zeta", "alpha");
        state.Pairs.Add(new SoulLinkPair { RouteLabel = "Route 5", MonIdA = 1, MonIdB = 7 });
        store.Save(state);

        Assert.Equal(store.PathFor("alpha", "zeta"), store.PathFor("zeta", "alpha"));
        Assert.StartsWith("alpha+zeta", Path.GetFileName(store.PathFor("zeta", "alpha")));
        Assert.True(File.Exists(store.PathFor("alpha", "zeta")));

        var back = store.Read("zeta", "alpha");
        Assert.Equal("alpha", back.RunA);
        var p = Assert.Single(back.Pairs);
        Assert.Equal("Route 5", p.RouteLabel);
        Assert.Equal(7, p.MonIdB);
    }

    [Fact]
    public void ADamagedFileReadsAsEmptyAndIsMovedAside()
    {
        var store = new SoulLinkStore(root);
        Directory.CreateDirectory(store.FolderPath);
        File.WriteAllText(store.PathFor("a", "b"), "{ not json");
        string? note = null;
        var state = store.Read("a", "b", s => note = s);
        Assert.Empty(state.Pairs);
        Assert.Equal("a", state.RunA);
        Assert.NotNull(note);
        Assert.True(File.Exists(store.PathFor("a", "b") + ".corrupt"));
    }

    [Fact]
    public void EndDeletesThePairingButNotTwiceAndLeavesOthers()
    {
        var store = new SoulLinkStore(root);
        store.Save(SoulLink.Create("a", "b"));
        store.Save(SoulLink.Create("a", "c"));
        store.End("b", "a");
        Assert.False(File.Exists(store.PathFor("a", "b")));
        Assert.True(File.Exists(store.PathFor("a", "c")));
        store.End("a", "b");
    }

    [Fact]
    public void StoreFolderIsCarriedByBackupAndSync()
    {
        Assert.Contains(SoulLinkStore.FolderName, LibraryBackup.TallgrassDataFolders);
        Assert.Contains(SoulLinkStore.FolderName, SaveSync.DataFolders);
    }

    [Fact]
    public void SuggestsNothingAcrossDifferentGames()
    {
        var a = Run("1-red", M(1, "0:12"));
        var b = Run("2-emerald", M(1, "0:12"));
        Assert.Empty(SoulLink.Suggest(SoulLink.Create("1-red", "2-emerald"), a, b));
        Assert.Empty(SoulLink.Suggest(SoulLink.Create("x", "y"), Run("x", M(1, "0:12")), Run("y", M(1, "0:12"))));
    }

    [Fact]
    public void APairStopsMatchingWhenARunIsRestartedAndTheIdIsReused()
    {
        var a = Run("1-a", M(3, "0:5", "RATTATA"));
        var b = Run("1-b", M(2, "0:5", "ZIGZAGOON"));
        var state = SoulLink.Create("1-a", "1-b");
        Assert.Null(SoulLink.Confirm(state, a, b, 3, 2, ""));
        Assert.Equal("0:5", state.Pairs[0].RouteA);

        // run A is ended and restarted: id 3 is now a different catch on another route, and it faints
        var restarted = Run("1-a", M(3, "0:9", "PIDGEY", alive: false));
        Assert.Empty(SoulLink.Notices(state, restarted, b));
        Assert.Contains("no longer in its run", Assert.Single(SoulLink.PairLines(state, restarted, b)));
        var sameRunFainted = Run("1-a", M(3, "0:5", "RATTATA", alive: false));
        sameRunFainted.RunGuid = a.RunGuid;
        Assert.Single(SoulLink.Notices(state, sameRunFainted, b));
    }

    [Theory]
    [InlineData("12-Pokemon_Red", "Pokemon Red")]
    [InlineData("Pokemon_Red", "Pokemon Red")]
    [InlineData("12-", "12-")]
    [InlineData("", "")]
    public void RunLabelDropsTheMapPrefixAndShowsSpaces(string id, string label) =>
        Assert.Equal(label, SoulLink.RunLabel(id));

    [Fact]
    public void RunsListsSavedRunsInNameOrderAndSkipsADamagedFile()
    {
        Assert.Empty(SoulLink.Runs(root));

        var store = new NuzlockeStore(root);
        store.Save(Run("2-Zed_Game", M(1, "0:5")));
        store.Save(Run("1-Alpha_Game", M(1, "0:5")));
        File.WriteAllText(store.PathFor("3-Broken"), "{ not json");

        var runs = SoulLink.Runs(root);
        Assert.Equal(["Alpha Game", "Zed Game"], runs.Select(r => r.Label));
        Assert.Equal("1-Alpha_Game", runs[0].GameId);
        Assert.Single(runs[0].State.Mons);
    }

    [Fact]
    public void PairLinesSayWhoLivesAndWhoToBox()
    {
        var a = Run("a", M(1, "0:5", "RATTATA"), M(2, "0:6", "PIDGEY", alive: false), M(3, "0:7", "ODDISH", alive: false));
        var b = Run("b", M(1, "0:5", "ZIGZAGOON"), M(2, "0:6", "SENTRET"), M(3, "0:7", "POOCHYENA", alive: false));
        var state = SoulLink.Create("a", "b");
        state.Pairs.Add(new SoulLinkPair { RouteLabel = "r5", MonIdA = 1, MonIdB = 1 });
        state.Pairs.Add(new SoulLinkPair { RouteLabel = "r6", MonIdA = 2, MonIdB = 2 });
        state.Pairs.Add(new SoulLinkPair { RouteLabel = "r7", MonIdA = 3, MonIdB = 3 });
        state.Pairs.Add(new SoulLinkPair { RouteLabel = "r8", MonIdA = 9, MonIdB = 9 });

        var lines = SoulLink.PairLines(state, a, b);

        Assert.Equal(
        [
            "r5: RATTATA + ZIGZAGOON (both alive)",
            "r6: PIDGEY + SENTRET (box SENTRET for good)",
            "r7: ODDISH + POOCHYENA (both gone)",
            "r8: one of the two is no longer in its run",
        ], lines);
    }

    [Fact]
    public void CandidatesLeaveOutPairedStartFreeAndExtraCatches()
    {
        var a = Run("a", M(1, "start"), M(2, "0:5"), M(3, "0:6", free: true), M(4, "0:7", extra: true), M(5, "0:8"));
        var state = SoulLink.Create("a", "b");
        state.Pairs.Add(new SoulLinkPair { RouteLabel = "r5", MonIdA = 2, MonIdB = 20 });

        Assert.Equal([5], SoulLink.Candidates(state, a, sideA: true).Select(m => m.Id));
        // the same ids on side B are not paired there
        Assert.Equal([2, 5], SoulLink.Candidates(state, a, sideA: false).Select(m => m.Id));
        Assert.Contains("fainted", SoulLink.MonLabel(M(1, "0:5", alive: false)));
    }

    [Fact]
    public void RoutesAreNamedByTheRunsGameAndShownAsIdsOnAHackOrAnUnknownGame()
    {
        var red = Run("pokered-Red", M(2, "0:12", "RATTATA"));
        var hack = Run("pokered-Red hack", M(2, "0:12", "RATTATA"));
        hack.Hack = true;
        var other = Run("1-a", M(2, "0:12", "RATTATA"));

        Assert.Contains("(Route 1)", SoulLink.MonLabel(red.Mons[0], red));
        Assert.Contains("(Map 12)", SoulLink.MonLabel(hack.Mons[0], hack));
        Assert.Contains("(Map 12)", SoulLink.MonLabel(other.Mons[0], other));
        Assert.Contains("(Map 12)", SoulLink.MonLabel(red.Mons[0])); // no run given: the old id text

        var yellow = Run("pokered-Blue", M(5, "0:12", "PIDGEY"));
        var suggestion = Assert.Single(SoulLink.Suggest(SoulLink.Create("pokered-Blue", "pokered-Red"), red, yellow));
        Assert.Equal("Route 1", suggestion.RouteLabel);

        var state = SoulLink.Create("pokered-Blue", "pokered-Red");
        Assert.Null(SoulLink.Confirm(state, red, yellow, 2, 5, ""));
        Assert.Equal("Route 1", state.Pairs[0].RouteLabel);
    }

    // ---- Task V116-2: the Player's Soul Link panel ----

    private static SoulLinkView Linked(NuzlockeState mine, NuzlockeState other, params (int mineId, int otherId, string label)[] pairs)
    {
        var link = SoulLink.Create(mine.GameId, other.GameId);
        var thisIsA = link.RunA == mine.GameId;
        foreach (var (mineId, otherId, label) in pairs)
        {
            var (idA, idB) = thisIsA ? (mineId, otherId) : (otherId, mineId);
            link.Pairs.Add(new SoulLinkPair
            {
                RouteLabel = label,
                MonIdA = idA,
                MonIdB = idB,
                RouteA = (thisIsA ? mine : other).Mons.First(m => m.Id == idA).Route,
                RouteB = (thisIsA ? other : mine).Mons.First(m => m.Id == idB).Route,
            });
        }

        return new SoulLinkView(link, other, thisIsA);
    }

    [Fact]
    public void PanelWithNoLinkSaysHowToPair()
    {
        var lines = SoulLinkPanelModel.Lines(null, Run("1-a"), "0:5", 10);
        Assert.Equal(SoulLinkPanelModel.Title, lines[0].Text);
        Assert.Equal(NuzlockeLineKind.Header, lines[0].Kind);
        Assert.Contains(lines, l => l.Text == "Not linked yet");
        Assert.All(lines, l => Assert.True(l.Text.Length <= NuzlockePanelModel.Width));
    }

    [Fact]
    public void PanelShowsThisRoutesPairAndThePartnersState()
    {
        var mine = Run("1-a", M(1, "0:5", "RATTATA"));
        var partner = Run("1-b", M(7, "0:5", "ZIGZAGOON"));
        var view = Linked(mine, partner, (1, 7, "Route 1"));

        var here = SoulLinkPanelModel.Lines(view, mine, "0:5", 10).First(l => l.Text.StartsWith("Here", StringComparison.Ordinal));
        Assert.Equal("Here: RATTATA + ZIGZAGOON", here.Text);
        Assert.Equal(NuzlockeLineKind.Normal, here.Kind);

        partner.Mons[0].Alive = false;
        var faintedLines = SoulLinkPanelModel.Lines(view, mine, "0:5", 10).ToList();
        var fainted = faintedLines.First(l => l.Text.StartsWith("Here", StringComparison.Ordinal));
        Assert.Equal("Here: RATTATA + ZIGZAGOON", fainted.Text);
        Assert.Equal(NuzlockeLineKind.Dead, fainted.Kind);
        Assert.Contains(faintedLines, l => l.Text == "Partner FAINTED" && l.Kind == NuzlockeLineKind.Dead);
        Assert.All(SoulLinkPanelModel.Lines(view, mine, "0:5", 10), l => Assert.True(l.Text.Length <= NuzlockePanelModel.Width));
    }

    [Fact]
    public void PanelRouteLineCoversAnUnpairedCatchAnEmptyRouteAndNoGameData()
    {
        var mine = Run("1-a", M(1, "0:5", "RATTATA"));
        var view = Linked(mine, Run("1-b", M(7, "0:6", "ZIGZAGOON")));
        Assert.Contains(SoulLinkPanelModel.Lines(view, mine, "0:5", 10), l => l.Text == "Catch here: not linked yet" && l.Kind == NuzlockeLineKind.Warn);
        Assert.Contains(SoulLinkPanelModel.Lines(view, mine, "0:9", 10), l => l.Text == "No link on this route");
        Assert.Contains(SoulLinkPanelModel.Lines(view, mine, null, 10), l => l.Text == "Waiting for the game");
    }

    [Fact]
    public void PanelShowsALinkedDeathNoticeAndTheBrokenPairCount()
    {
        var mine = Run("1-a", M(1, "0:5", "RATTATA"), M(2, "0:6", "PIDGEY"));
        var partner = Run("1-b", M(7, "0:5", "ZIGZAGOON", alive: false), M(8, "0:6", "WURMPLE"));
        var view = Linked(mine, partner, (1, 7, "Route 1"), (2, 8, "Route 2"));
        var lines = SoulLinkPanelModel.Lines(view, mine, "0:6", 10);
        var warn = lines.Where(l => l.Kind == NuzlockeLineKind.Warn).Select(l => l.Text).ToList();
        Assert.StartsWith("Linked death: box RATTATA", warn[0], StringComparison.Ordinal);
        Assert.Equal("Linked death: box RATTATA for good", string.Join(' ', warn));
        Assert.All(lines, l => Assert.True(l.Text.Length <= NuzlockePanelModel.Width));
        Assert.Contains(lines, l => l.Text == "Pairs: 2");

        // the partner's run was restarted: id 8 now sits on another route, so that pair no longer resolves
        partner.Mons[1].Route = "0:9";
        Assert.Contains(SoulLinkPanelModel.Lines(view, mine, "0:6", 10), l => l.Text == "Pairs: 2 (1 broken)");
    }

    [Fact]
    public void PanelRespectsTheLineLimit()
    {
        var mine = Run("1-a", M(1, "0:5", "RATTATA"));
        var view = Linked(mine, Run("1-b", M(7, "0:5", "ZIGZAGOON", alive: false)), (1, 7, "Route 1"));
        Assert.Single(SoulLinkPanelModel.Lines(view, mine, "0:5", 1));
        Assert.Equal(3, SoulLinkPanelModel.Lines(view, mine, "0:5", 3).Count);
    }

    [Fact]
    public void FindReadsThePairingFromTheStoreAndSkipsAMissingPartner()
    {
        var mine = Run("1-a", M(1, "0:5", "RATTATA"));
        var partner = Run("1-b", M(7, "0:5", "ZIGZAGOON"));
        Assert.Null(SoulLinkPanelModel.Find(root, "1-a"));

        var nuzlockes = new NuzlockeStore(root);
        var links = new SoulLinkStore(root);
        var state = SoulLink.Create("1-a", "1-b");
        SoulLink.Confirm(state, mine, partner, 1, 7, "");
        links.Save(state);

        // the partner run is not saved yet
        Assert.Null(SoulLinkPanelModel.Find(root, "1-a"));

        nuzlockes.Save(partner);
        nuzlockes.Save(mine);
        var fromA = SoulLinkPanelModel.Find(root, "1-a");
        Assert.NotNull(fromA);
        Assert.True(fromA.ThisIsA);
        Assert.Equal("1-b", fromA.Other.GameId);
        var fromB = SoulLinkPanelModel.Find(root, "1-b");
        Assert.Equal("1-a", fromB is null ? null : fromB.Link.RunA);
        Assert.Null(SoulLinkPanelModel.Find(root, "9-other"));
    }

    [Fact]
    public void FindSkipsAPairingFileFromANewerTallgrass()
    {
        var folder = new SoulLinkStore(root).FolderPath;
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "1-a+1-b.json"), "{\"schemaVersion\": 99, \"data\": {}}");
        Assert.Null(SoulLinkPanelModel.Find(root, "1-a"));
    }

    [Fact]
    public void FindLeavesADamagedFileWhereItIsAndReadsAsNone()
    {
        var folder = new SoulLinkStore(root).FolderPath;
        Directory.CreateDirectory(folder);
        var pairing = Path.Combine(folder, "1-a+1-b.json");
        File.WriteAllText(pairing, "{ not json");
        Assert.Null(SoulLinkPanelModel.Find(root, "1-a"));
        Assert.True(File.Exists(pairing));
        Assert.Empty(Directory.GetFiles(folder, "*.corrupt*"));
    }

    [Fact]
    public void SettingRoundTripsAndStaysOffByDefault()
    {
        var setting = new SoulLinkPanelSetting();
        Assert.False(setting.On);
        Assert.Equal("Off", setting.Label);
        setting.Toggle();
        Assert.Equal("On", setting.Label);

        var store = new PlayerSettingsStore(root);
        Assert.False(store.ReadSoulLinkPanel());
        store.SaveSoulLinkPanel(true);
        Assert.True(store.ReadSoulLinkPanel());
        store.ClearHelpers();
        Assert.False(store.ReadSoulLinkPanel());
    }

    [Fact]
    public void PauseMenuHasASoulLinkPanelRowAfterEndRun()
    {
        var setting = new SoulLinkPanelSetting();
        var menu = new PauseMenu(new PlaySpeed(), livePanel: new LivePanelSetting(), nuzlocke: new NuzlockeSetting());
        Assert.DoesNotContain(menu.Labels(), l => l.StartsWith("Soul Link", StringComparison.Ordinal));
        menu.AddSoulLinkPanel(setting);
        menu.AddSoulLinkPanel(setting);
        Assert.Single(menu.Labels(), l => l.StartsWith("Soul Link", StringComparison.Ordinal));
        var labels = menu.Labels().ToList();
        Assert.Equal(labels.FindIndex(l => l.StartsWith("End run", StringComparison.Ordinal)) + 1, labels.FindIndex(l => l == "Soul Link panel: Off"));
        while (menu.Selected != MenuRow.SoulLinkPanel)
        {
            menu.Handle(MenuInput.Down);
        }

        Assert.Equal(MenuAction.SoulLinkPanelChanged, menu.Handle(MenuInput.Accept));
        Assert.True(setting.On);
        Assert.Equal("Soul Link panel: On", menu.Labels()[menu.SelectedIndex]);
    }

    [Fact]
    public void EndingAndRestartingARunClearsAndUnmatchesOldSoulLinkPairs()
    {
        var nuzlockeStore = new NuzlockeStore(root);
        var soulStore = new SoulLinkStore(root);

        var runA = Run("pokered-Red", M(1, "0:12", "RATTATA"));
        var runB = Run("pokered-Blue", M(1, "0:12", "PIDGEY"));
        nuzlockeStore.Save(runA);
        nuzlockeStore.Save(runB);
        Assert.NotEmpty(runA.RunGuid);
        Assert.NotEmpty(runB.RunGuid);

        var link = SoulLink.Create(runA.GameId, runB.GameId);
        Assert.Null(SoulLink.Confirm(link, runA, runB, 1, 1, "Route 1"));
        soulStore.Save(link);
        Assert.True(File.Exists(soulStore.PathFor(runA.GameId, runB.GameId)));

        // Ending run A removes its Soul Link pairing file on disk.
        nuzlockeStore.End(runA.GameId);
        Assert.False(File.Exists(soulStore.PathFor(runA.GameId, runB.GameId)));
        Assert.Empty(soulStore.Read(runA.GameId, runB.GameId).Pairs);

        // Even if the old in-memory SoulLinkState is checked against a restarted run A (same NextId=1, same route 0:12),
        // the new RunGuid prevents false rematching.
        var restartedA = Run("pokered-Red", M(1, "0:12", "CATERPIE", alive: false));
        nuzlockeStore.Save(restartedA);
        Assert.NotEqual(runA.RunGuid, restartedA.RunGuid);
        Assert.Empty(SoulLink.Notices(link, restartedA, runB));
        Assert.Contains("no longer in its run", Assert.Single(SoulLink.PairLines(link, restartedA, runB)));
    }
}
