using Tallgrass.Core;
using Xunit;
using static Tallgrass.App.Tests.SoulLinkViewSupport;

namespace Tallgrass.App.Tests;

/// <summary>Task V113-7: the Soul Link page on two Nuzlocke run files in a scratch library. Runs on the shared headless session.</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed partial class SoulLinkViewTests : HeadlessTestBase
{
    [Fact]
    public async Task TheSoulLinkPageIsOffUntilSwitchedOnAndReportsTheToggle()
    {
        await Session.Dispatch(() =>
        {
            var library = SoulLibrary();
            var changes = new List<bool>();
            var view = new SoulLinkView(library, () => false, changes.Add);

            Assert.False(view.IsOn);
            Assert.False(view.BodyVisible);

            view.SetOn(true);
            Assert.True(view.BodyVisible);
            Assert.Equal(2, view.RunLabels.Count);
            view.SetOn(false);
            Assert.False(view.BodyVisible);
            Assert.Equal([true, false], changes);

            Assert.True(new SoulLinkView(library, () => true, null).BodyVisible);
        }, CancellationToken.None);
    }

    [Fact]
    public async Task WithNoRunsTheSoulLinkPageSaysHowToStart()
    {
        await Session.Dispatch(() =>
        {
            var view = new SoulLinkView(SoulLibrary(twoRuns: false), () => true, null);

            Assert.Empty(view.RunLabels);
            Assert.Contains("No Nuzlocke run is saved yet", view.NoteText);
            Assert.False(view.PairingVisible);
        }, CancellationToken.None);
    }

    [Fact]
    public async Task ThePageRefusesTheSameRunTwiceAndOffersPairingForTwoRuns()
    {
        await Session.Dispatch(() =>
        {
            var view = new SoulLinkView(SoulLibrary(), () => true, null);

            Assert.Equal(["Alpha Game", "Beta Game"], view.RunLabels);
            Assert.Contains("Pick the two runs", view.NoteText);
            view.SelectRuns(0, 0);
            Assert.Contains("different", view.NoteText);
            Assert.False(view.PairingVisible);
            view.SelectRuns(0, 1);
            Assert.True(view.PairingVisible);
            Assert.Contains("0 linked", view.NoteText);
        }, CancellationToken.None);
    }

    [Fact]
    public async Task ASuggestedLinkIsWrittenAndShownAndCanBeUnlinked()
    {
        await Session.Dispatch(() =>
        {
            var library = SoulLibrary();
            var view = new SoulLinkView(library, () => true, null);
            view.SelectRuns(0, 1);

            var line = Assert.Single(view.SuggestionLines);
            Assert.Contains("RATTATA", line);
            Assert.Contains("ZIGZAGOON", line);
            Assert.False(view.CanLinkSuggestion);
            view.SelectSuggestion(0);
            Assert.True(view.CanLinkSuggestion);
            view.LinkSuggestion();

            Assert.Equal("Linked.", view.StatusText);
            Assert.True(File.Exists(new SoulLinkStore(library).PathFor("7-Alpha_Game", "7-Beta_Game")));
            Assert.Contains("(both alive)", Assert.Single(view.PairLines));
            Assert.Empty(view.SuggestionLines);
            Assert.Contains("1 linked", view.NoteText);

            Assert.False(view.CanUnlink);
            view.SelectPair(0);
            Assert.True(view.CanUnlink);
            view.UnlinkSelected();
            Assert.Equal("Unlinked.", view.StatusText);
            Assert.Empty(view.PairLines);
            Assert.Empty(new SoulLinkStore(library).Read("7-Alpha_Game", "7-Beta_Game").Pairs);
        }, CancellationToken.None);
    }

    [Fact]
    public async Task LinkingByHandPairsTwoCatchesTheListCouldNotMatch()
    {
        await Session.Dispatch(() =>
        {
            var library = SoulLibrary();
            var view = new SoulLinkView(library, () => true, null);
            view.SelectRuns(0, 1);

            Assert.Equal(2, view.FirstCatches.Count);
            Assert.Equal(2, view.SecondCatches.Count);
            Assert.False(view.CanLinkByHand);
            view.SelectCatches(1, 1); // PIDGEY with SENTRET
            Assert.True(view.CanLinkByHand);
            view.LinkByHand();

            Assert.Equal("Linked.", view.StatusText);
            var pair = Assert.Single(new SoulLinkStore(library).Read("7-Alpha_Game", "7-Beta_Game").Pairs);
            Assert.Equal((2, 2), (pair.MonIdA, pair.MonIdB));
            Assert.Single(view.FirstCatches); // the paired catch leaves both pickers
            Assert.Single(view.SecondCatches);
        }, CancellationToken.None);
    }

    [Fact]
    public async Task AFaintInOneRunTellsYouToBoxThePartner()
    {
        await Session.Dispatch(() =>
        {
            var library = SoulLibrary();
            var store = new SoulLinkStore(library);
            var state = SoulLink.Create("7-Alpha_Game", "7-Beta_Game");
            state.Pairs.Add(new SoulLinkPair { RouteLabel = "Route 5", MonIdA = 1, MonIdB = 1 });
            store.Save(state);
            var alpha = new NuzlockeStore(library).Read("7-Alpha_Game")!;
            alpha.Mons[0].Alive = false;
            new NuzlockeStore(library).Save(alpha);

            var view = new SoulLinkView(library, () => true, null);
            view.SelectRuns(1, 0); // the order of the pickers does not matter

            Assert.Contains("ZIGZAGOON", view.NoticeText);
            Assert.Contains("box ZIGZAGOON for good", Assert.Single(view.PairLines));
        }, CancellationToken.None);
    }

    [Fact]
    public async Task StopLinkingAsksFirstAndOnlyThenDeletesThePairing()
    {
        await Session.Dispatch(() =>
        {
            var library = SoulLibrary();
            var store = new SoulLinkStore(library);
            var state = SoulLink.Create("7-Alpha_Game", "7-Beta_Game");
            state.Pairs.Add(new SoulLinkPair { RouteLabel = "Route 5", MonIdA = 1, MonIdB = 1 });
            store.Save(state);
            var view = new SoulLinkView(library, () => true, null);
            view.SelectRuns(0, 1);

            view.ConfirmEnd(); // no ask yet: nothing happens
            Assert.True(File.Exists(store.PathFor("7-Alpha_Game", "7-Beta_Game")));

            view.AskEnd();
            Assert.True(view.Confirming);
            Assert.Contains("1 linked pairs are forgotten", view.ConfirmText);
            view.CancelEndAsk();
            Assert.False(view.Confirming);
            Assert.True(File.Exists(store.PathFor("7-Alpha_Game", "7-Beta_Game")));

            view.AskEnd();
            view.ConfirmEnd();
            Assert.False(File.Exists(store.PathFor("7-Alpha_Game", "7-Beta_Game")));
            Assert.Equal("No longer linked.", view.StatusText);
            Assert.False(view.Confirming);
            Assert.Empty(view.PairLines);
            // both Nuzlocke runs are untouched
            Assert.Equal(2, new NuzlockeStore(library).Read("7-Alpha_Game")!.Mons.Count);
        }, CancellationToken.None);
    }

    [Fact]
    public async Task TheToolsHubOpensTheSoulLinkPage()
    {
        await Session.Dispatch(() =>
        {
            var window = new MainWindow(SoulLibrary(), _ => { });
            try
            {
                window.GoTo(AppPage.SoulLink);

                Assert.Equal(AppPage.SoulLink, window.CurrentPage);
                Assert.NotNull(window.SoulLinkPage);
            }
            finally
            {
                window.Close();
            }
        }, CancellationToken.None);
    }

    [Fact]
    public async Task TheSoulLinkPageReopensOnTheLastRunsAndRemembersANewPair()
    {
        await Session.Dispatch(() =>
        {
            var library = SoulLibrary();
            var saved = new List<(string A, string B)>();
            var recalled = new SoulLinkView(library, () => true, null, () => new SoulLinkRunsMemory("7-Beta_Game", "7-Alpha_Game"), (a, b) => saved.Add((a, b)));
            Assert.True(recalled.PairingVisible);
            Assert.Empty(saved); // the same pair is not written again

            var missing = new SoulLinkView(library, () => true, null, () => new SoulLinkRunsMemory("7-Gone", "7-Alpha_Game"), null);
            Assert.False(missing.PairingVisible);
            Assert.Contains("Pick the two runs", missing.NoteText);

            var fresh = new SoulLinkView(library, () => true, null, () => null, (a, b) => saved.Add((a, b)));
            saved.Clear();
            fresh.SelectRuns(0, 1);
            Assert.NotEmpty(saved);
            Assert.All(saved, p => Assert.Equal(("7-Alpha_Game", "7-Beta_Game"), p));
        }, CancellationToken.None);
    }
}

/// <summary>Helpers of SoulLinkViewTests that other test classes also use (imported with using static).</summary>
internal static class SoulLinkViewSupport
{
    internal static NuzlockeMon SoulMon(int id, string route, string name, bool alive = true) =>
        new() { Id = id, Species = id, SpeciesName = name, Level = 10, Route = route, Alive = alive };

    internal static string SoulLibrary(bool twoRuns = true)
    {
        var library = Directory.CreateTempSubdirectory("tallgrass-soullinkview-").FullName;
        if (twoRuns)
        {
            var store = new NuzlockeStore(library);
            store.Save(new NuzlockeState { GameId = "7-Alpha_Game", Mons = [SoulMon(1, "0:5", "RATTATA"), SoulMon(2, "0:6", "PIDGEY")] });
            store.Save(new NuzlockeState { GameId = "7-Beta_Game", Mons = [SoulMon(1, "0:5", "ZIGZAGOON"), SoulMon(2, "0:9", "SENTRET")] });
        }

        return library;
    }
}
