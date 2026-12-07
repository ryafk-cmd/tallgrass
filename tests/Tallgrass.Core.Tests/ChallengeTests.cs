using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V110-5: the challenge rules engine (Monotype, Small team, No evolutions) on synthetic snapshots, and its store.</summary>
public class ChallengeTests : IDisposable
{
    private const int Charmander = 4, Charmeleon = 5, Squirtle = 7, Pidgey = 16, Vulpix = 37;

    private readonly string root = Directory.CreateTempSubdirectory("tallgrass-challenge-").FullName;

    public void Dispose()
    {
        Directory.Delete(root, recursive: true);
        GC.SuppressFinalize(this);
    }

    private static LivePartyMon Mon(int species, int level = 10) =>
        new(species, $"MON{species}", level, 20, 30, [33], ["Tackle"]);

    private static LiveSnapshot Snap(params LivePartyMon[] party) => new("test", party, 0, 0, 100, 0, 5);

    private static ChallengeTracker Tracker(string mode, int limit = 3, int confirm = 1) =>
        new(new ChallengeState { GameId = "test", Mode = mode, TeamLimit = limit }, generation: 3, confirmReads: confirm);

    [Fact]
    public void SettingCyclesThroughTheFourModes()
    {
        var s = new ChallengeSetting();
        Assert.False(s.Active);
        s.Cycle(1);
        Assert.Equal("Monotype", s.Label);
        s.Cycle(1);
        s.Cycle(1);
        Assert.Equal("No evolutions", s.Mode);
        s.Cycle(1);
        Assert.Equal("Off", s.Mode);
        s.Cycle(-1);
        Assert.Equal("No evolutions", s.Mode);
        Assert.Equal("Off", new ChallengeSetting("junk").Mode);
    }

    [Fact]
    public void MonotypeLocksTheTypeOfTheFirstMonAndFlagsAnOutsider()
    {
        var t = Tracker(ChallengeSetting.Monotype);
        var first = t.Update(Snap(Mon(Charmander)));
        Assert.Equal([ChallengeEventKind.TypeChosen], first.Select(e => e.Kind));
        Assert.Equal("Fire", t.State.TypeName);
        Assert.Equal("Monotype Fire OK", t.Banner);
        Assert.True(t.Dirty);

        Assert.Empty(t.Update(Snap(Mon(Charmander), Mon(Vulpix))));
        var breach = t.Update(Snap(Mon(Charmander), Mon(Vulpix), Mon(Pidgey)));
        Assert.Equal([ChallengeEventKind.TypeBreach], breach.Select(e => e.Kind));
        Assert.Equal(["MON16"], t.Offenders);
        Assert.Equal("BREAK: MON16", t.Banner);

        // the same breach is not reported again, and clears when the mon leaves
        Assert.Empty(t.Update(Snap(Mon(Charmander), Mon(Vulpix), Mon(Pidgey, 11))));
        Assert.Empty(t.Update(Snap(Mon(Charmander), Mon(Vulpix))));
        Assert.Empty(t.Offenders);
        Assert.Equal("Monotype Fire OK", t.Banner);
    }

    [Fact]
    public void AnEggIsNotATeamMemberForAnyChallenge()
    {
        var egg = Mon(Pidgey) with { Egg = true };
        var small = Tracker(ChallengeSetting.SmallTeam, limit: 1);
        Assert.Empty(small.Update(Snap(Mon(Charmander), egg)));
        Assert.Equal("Small team 1/1 OK", small.Banner);

        var mono = Tracker(ChallengeSetting.Monotype);
        mono.Update(Snap(Mon(Charmander)));
        Assert.Empty(mono.Update(Snap(Mon(Charmander), egg)));
        Assert.Empty(mono.Offenders);
        Assert.Empty(Tracker(ChallengeSetting.Monotype).Update(Snap(egg)));
    }

    [Fact]
    public void SmallTeamFlagsAPartyOverTheLimitOnce()
    {
        var t = Tracker(ChallengeSetting.SmallTeam, limit: 1);
        Assert.Empty(t.Update(Snap(Mon(Charmander))));
        Assert.Equal("Small team 1/1 OK", t.Banner);
        var events = t.Update(Snap(Mon(Charmander), Mon(Squirtle)));
        Assert.Equal([ChallengeEventKind.TeamTooBig], events.Select(e => e.Kind));
        Assert.Equal("BREAK: party 2/1", t.Banner);
        Assert.Empty(t.Update(Snap(Mon(Charmander), Mon(Squirtle, 11))));
        Assert.Empty(t.Update(Snap(Mon(Charmander))));
        Assert.Equal("Small team 1/1 OK", t.Banner);
    }

    [Fact]
    public void NoEvolutionsFlagsASlotThatChangedSpecies()
    {
        var t = Tracker(ChallengeSetting.NoEvolutions);
        Assert.Empty(t.Update(Snap(Mon(Charmander), Mon(Squirtle))));
        var events = t.Update(Snap(Mon(Charmeleon), Mon(Squirtle)));
        Assert.Equal([ChallengeEventKind.Evolved], events.Select(e => e.Kind));
        Assert.Equal([Charmeleon], t.State.Evolved);
        Assert.Equal("BREAK: MON5", t.Banner);
        Assert.True(t.Dirty);
    }

    [Fact]
    public void RebaseMakesTheNextPartyABaselineSoARewindIsNotAnEvolution()
    {
        var t = Tracker(ChallengeSetting.NoEvolutions);
        t.Update(Snap(Mon(Charmeleon), Mon(Squirtle)));

        // a rewind brings Charmander back in the same slot: without a rebase that would count as an evolution
        t.Rebase();
        Assert.Empty(t.Update(Snap(Mon(Charmander), Mon(Squirtle))));
        Assert.Empty(t.State.Evolved);
        Assert.False(t.Dirty);

        // after the rebase a real evolution is still caught
        Assert.Single(t.Update(Snap(Mon(Charmeleon), Mon(Squirtle))));
        Assert.Equal([Charmeleon], t.State.Evolved);
    }

    [Fact]
    public void RebaseKeepsTheLockedTypeAndMidConfirmationReadsStartOver()
    {
        var t = Tracker(ChallengeSetting.Monotype, confirm: 2);
        t.Update(Snap(Mon(Charmander)));
        t.Update(Snap(Mon(Charmander)));
        Assert.Equal("Fire", t.State.TypeName);

        t.Rebase();
        Assert.Empty(t.Update(Snap(Mon(Charmander), Mon(Pidgey))));   // first read after a rebase is only pending
        Assert.Equal("Fire", t.State.TypeName);
        Assert.Single(t.Update(Snap(Mon(Charmander), Mon(Pidgey))));  // confirmed: the breach is reported again
    }

    [Fact]
    public void ABannerWithManyOffendersSaysHowManyInsteadOfListingNames()
    {
        var t = Tracker(ChallengeSetting.Monotype);
        t.Update(Snap(Mon(Charmander)));
        t.Update(Snap(Mon(Charmander), Mon(Squirtle), Mon(Pidgey), Mon(Charmeleon + 100), Mon(Charmeleon + 101)));
        Assert.Equal("BREAK: 4 Pokémon", t.Banner);
    }

    [Fact]
    public void NoEvolutionsIgnoresANewCatchOrTwoChangesAtOnce()
    {
        var t = Tracker(ChallengeSetting.NoEvolutions);
        t.Update(Snap(Mon(Charmander), Mon(Squirtle)));
        Assert.Empty(t.Update(Snap(Mon(Charmander), Mon(Squirtle), Mon(Pidgey))));
        Assert.Empty(t.Update(Snap(Mon(Squirtle), Mon(Pidgey), Mon(Charmander))));
        Assert.Empty(t.State.Evolved);
        Assert.Equal("No evolutions OK", t.Banner);
    }

    [Fact]
    public void AChangeNeedsConfirmReadsInARowAndBadReadsBreakTheRun()
    {
        var t = Tracker(ChallengeSetting.SmallTeam, limit: 1, confirm: 2);
        Assert.Empty(t.Update(Snap(Mon(Charmander), Mon(Squirtle))));
        Assert.Empty(t.Update(null));
        Assert.Empty(t.Update(Snap(Mon(Charmander), Mon(Squirtle))));
        Assert.Single(t.Update(Snap(Mon(Charmander), Mon(Squirtle))));
    }

    [Fact]
    public void AnEmptyPartyChangesNothing()
    {
        var t = Tracker(ChallengeSetting.Monotype);
        Assert.Empty(t.Update(Snap()));
        Assert.Equal("", t.State.TypeName);
        Assert.False(t.Dirty);
    }

    [Fact]
    public void StoreRoundTripsAndQuarantinesNothingForAMissingFile()
    {
        var store = new ChallengeStore(root);
        Assert.Null(store.Read("game 1"));
        store.Save(new ChallengeState { GameId = "game 1", Mode = ChallengeSetting.NoEvolutions, Evolved = [5], TeamLimit = 2 });
        var back = store.Read("game 1");
        Assert.NotNull(back);
        Assert.Equal("No evolutions", back.Mode);
        Assert.Equal([5], back.Evolved);
        Assert.Equal(2, back.TeamLimit);
        store.End("game 1");
        Assert.Null(store.Read("game 1"));
    }

    [Fact]
    public void PauseMenuHasAChallengeRowThatCyclesBothWays()
    {
        var setting = new ChallengeSetting();
        var menu = new PauseMenu(new PlaySpeed(), livePanel: new LivePanelSetting(), nuzlocke: new NuzlockeSetting());
        Assert.DoesNotContain(menu.Labels(), l => l.StartsWith("Challenge", StringComparison.Ordinal));
        menu.AddChallenge(setting);
        menu.AddChallenge(setting);
        Assert.Single(menu.Labels(), l => l.StartsWith("Challenge", StringComparison.Ordinal));
        var labels = menu.Labels().ToList();
        Assert.Equal(labels.FindIndex(l => l.StartsWith("End run", StringComparison.Ordinal)) + 1, labels.FindIndex(l => l == "Challenge: Off"));
        while (menu.Selected != MenuRow.Challenge)
        {
            menu.Handle(MenuInput.Down);
        }

        Assert.Equal(MenuAction.ChallengeChanged, menu.Handle(MenuInput.Accept));
        Assert.Equal("Monotype", setting.Mode);
        Assert.Equal("Challenge: Monotype", menu.Labels()[menu.SelectedIndex]);
        Assert.Equal(MenuAction.ChallengeChanged, menu.Handle(MenuInput.Left));
        Assert.Equal(MenuAction.ChallengeChanged, menu.Handle(MenuInput.Left));
        Assert.Equal("No evolutions", setting.Mode);
    }

    [Fact]
    public void ChallengesAreAHelperFeatureWithASettingsAddressAndKeepTheRowsVisible()
    {
        var feature = FeatureCatalogue.All.Single(f => f.Id == "challenges");
        Assert.Equal(FeatureKind.Helper, feature.Kind);
        Assert.Equal(FeatureHome.PauseMenu, feature.Home);
        Assert.Contains(SettingsIndex.Search("monotype"), s => s.Id == "challenges");
        var classic = new AppPrefs();
        Assert.False(HelperTools.ShowRows(classic with { HelperTools = false }, false, false, false));
        Assert.True(HelperTools.ShowRows(classic with { HelperTools = false }, false, false, false, challengeOn: true));
        Assert.Contains(ChallengeStore.FolderName, LibraryBackup.TallgrassDataFolders);
    }
}
