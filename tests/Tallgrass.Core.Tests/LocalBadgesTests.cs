using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V132-2: each local-badge rule, the empty state, the dates and the Journal page text.</summary>
public class LocalBadgesTests
{
    private static readonly TimeSpan Offset = TimeSpan.FromHours(10);
    private static readonly DateTimeOffset Now = new(2026, 10, 11, 9, 0, 0, Offset);

    private static MilestoneState Unlocks(string game, params (string Id, DateTimeOffset At)[] ids) => new()
    {
        GameId = game,
        Unlocked = [.. ids.Select(i => new MilestoneUnlock { Id = i.Id, UnlockedAt = JournalSession.Format(i.At), Source = "save" })],
    };

    private static JournalGameInput Input(string title, MilestoneState? milestones = null, int dex = 0, TimeSpan? played = null) =>
        new(title, title, "GameBoy", false, null,
            played is { } p ? new JournalGameState { GameId = title, Title = title, System = "GameBoy", Sessions = [new JournalSession { Start = JournalSession.Format(Now - p), End = JournalSession.Format(Now) }] } : null,
            milestones, dex == 0 ? null : new SaveSummary("RED", 0, dex, dex, TimeSpan.Zero, true));

    private static IReadOnlyList<LocalBadge> Badges(params JournalGameInput[] inputs) =>
        LocalBadges.Evaluate(inputs, JournalView.Build(inputs, Now), Offset);

    private static LocalBadge Get(IReadOnlyList<LocalBadge> all, string id) => all.Single(b => b.Id == id);

    [Fact]
    public void NothingPlayedEarnsNothingAndEveryBadgeIsListedOnce()
    {
        var all = Badges();
        Assert.All(all, b => Assert.False(b.Earned));
        Assert.Equal(all.Count, all.Select(b => b.Id).Distinct().Count());
        Assert.Equal("0 of 13 earned", LocalBadges.Summary(all));
        Assert.Equal("No Pokédex read from a save yet", Get(all, "dex-50").Detail);
    }

    [Theory]
    [InlineData(MilestoneIds.FirstBadge, "first-badge")]
    [InlineData(MilestoneIds.AllBadges, "all-badges")]
    [InlineData(MilestoneIds.EliteFour, "elite-four")]
    [InlineData(MilestoneIds.FirstShiny, "first-shiny")]
    [InlineData(MilestoneIds.FullParty, "full-party")]
    [InlineData(MilestoneIds.NuzlockeSurvived, "nuzlocke-survived")]
    public void AStoredMilestoneEarnsItsBadgeWithDateAndGame(string milestone, string badge)
    {
        var at = new DateTimeOffset(2026, 10, 4, 23, 30, 0, TimeSpan.Zero);   // 5 Oct in the +10 offset
        var all = Badges(Input("Crystal", Unlocks("Crystal", (milestone, at))));
        var b = Get(all, badge);
        Assert.True(b.Earned);
        Assert.Equal("5 Oct 2026 · Crystal", b.Detail);
        Assert.Equal(1, b.Fraction);
        Assert.Single(all, x => x.Earned && x.Id != "champions");
    }

    [Fact]
    public void TheOldestUnlockAcrossGamesNamesTheBadge()
    {
        var later = new DateTimeOffset(2026, 10, 9, 12, 0, 0, Offset);
        var earlier = new DateTimeOffset(2026, 10, 2, 12, 0, 0, Offset);
        var all = Badges(
            Input("Red", Unlocks("Red", (MilestoneIds.FirstBadge, later))),
            Input("Gold", Unlocks("Gold", (MilestoneIds.FirstBadge, earlier))));
        Assert.Equal("2 Oct 2026 · Gold", Get(all, "first-badge").Detail);
    }

    [Fact]
    public void AMilestoneWithAnUnreadableDateStillEarnsTheBadge()
    {
        var state = new MilestoneState { GameId = "Red", Unlocked = [new MilestoneUnlock { Id = MilestoneIds.FirstShiny, UnlockedAt = "garbage" }] };
        var b = Get(Badges(Input("Red", state)), "first-shiny");
        Assert.True(b.Earned);
        Assert.Equal("Red", b.Detail);
    }

    [Fact]
    public void ThreeChampionsNeedsThreeDifferentGamesInTheHallOfFame()
    {
        MilestoneState Hall(string g) => Unlocks(g, (MilestoneIds.EliteFour, Now));
        var two = Get(Badges(Input("A", Hall("A")), Input("B", Hall("B")), Input("C")), "champions");
        Assert.False(two.Earned);
        Assert.Equal("2 of 3 games", two.Detail);
        Assert.Equal(2 / 3.0, two.Fraction, 3);
        var three = Get(Badges(Input("A", Hall("A")), Input("B", Hall("B")), Input("C", Hall("C"))), "champions");
        Assert.True(three.Earned);
        Assert.Equal("3 games", three.Detail);
    }

    [Theory]
    [InlineData(49, false, false, false)]
    [InlineData(50, true, false, false)]
    [InlineData(100, true, true, false)]
    [InlineData(151, true, true, true)]
    public void PokedexBadgesUseTheBestGamesCaughtCount(int caught, bool d50, bool d100, bool d150)
    {
        var all = Badges(Input("Red", dex: caught), Input("Blue", dex: 10));
        Assert.Equal(d50, Get(all, "dex-50").Earned);
        Assert.Equal(d100, Get(all, "dex-100").Earned);
        Assert.Equal(d150, Get(all, "dex-150").Earned);
    }

    [Fact]
    public void ALockedPokedexBadgeSaysHowCloseTheBestGameIs()
    {
        var b = Get(Badges(Input("Red", dex: 62)), "dex-100");
        Assert.False(b.Earned);
        Assert.Equal("Best game: 62 of 100", b.Detail);
        Assert.Equal(0.62, b.Fraction, 3);
    }

    [Fact]
    public void HourBadgesAddUpEveryGame()
    {
        var all = Badges(Input("Red", played: TimeSpan.FromHours(6)), Input("Blue", played: TimeSpan.FromHours(5)));
        Assert.True(Get(all, "hours-10").Earned);
        Assert.Equal("11 hours so far", Get(all, "hours-10").Detail);
        var fifty = Get(all, "hours-50");
        Assert.False(fifty.Earned);
        Assert.Equal("11 hours of 50", fifty.Detail);
        Assert.Equal(0.22, fifty.Fraction, 2);
    }

    [Fact]
    public void ThePageListsTheBadgesAfterTheFiguresAndOmitsThemWhenNoneAreGiven()
    {
        var inputs = new[] { Input("Red", Unlocks("Red", (MilestoneIds.FirstBadge, Now)), dex: 20, played: TimeSpan.FromHours(2)) };
        var model = JournalView.Build(inputs, Now);
        var withBadges = JournalPage.From(model, Now, LocalBadges.Evaluate(inputs, model, Offset)).Lines().ToList();
        Assert.Contains("Badges: 1 of 13 earned", withBadges);
        Assert.Contains("  [x] First badge - 11 Oct 2026 · Red", withBadges);
        Assert.Contains("  [ ] Pokédex 50 - Best game: 20 of 50", withBadges);
        Assert.True(withBadges.IndexOf("Badges: 1 of 13 earned") < withBadges.IndexOf("Timeline"));
        Assert.DoesNotContain(JournalPage.From(model, Now).Lines(), l => l.StartsWith("Badges", StringComparison.Ordinal));
    }

    [Fact]
    public void AnEmptyJournalShowsNoBadgeSection()
    {
        var model = JournalView.Build([], Now);
        var page = JournalPage.From(model, Now, LocalBadges.Evaluate([], model, Offset));
        Assert.True(page.Empty);
        Assert.Null(page.Badges);
    }

    [Fact]
    public void TheCatalogueHomesTheBadgesOnTheJournalsPage()
    {
        var feature = Assert.Single(FeatureCatalogue.All, f => f.Id == "local-badges");
        Assert.Equal(FeatureHome.Pokemon, feature.Home);
        Assert.Equal(FeatureKind.Core, feature.Kind);
    }
}
