using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V119-8: the Year in review numbers. Built from sessions and milestone dates only.</summary>
public class YearInReviewTests
{
    private static readonly TimeSpan Offset = TimeSpan.FromHours(10);
    private static readonly DateTimeOffset Now = new(2026, 10, 9, 12, 0, 0, Offset);

    private static JournalGameInput Game(string id, MilestoneState? milestones = null, params (DateTimeOffset Start, TimeSpan Length)[] sessions) =>
        new(id, id, "GameBoy", false, null,
            new JournalGameState
            {
                GameId = id,
                Title = id,
                Sessions = [.. sessions.Select(s => new JournalSession { Start = JournalSession.Format(s.Start), End = JournalSession.Format(s.Start + s.Length) })],
            },
            milestones, null);

    private static MilestoneState Unlocks(params (string Id, DateTimeOffset At)[] rows) => new()
    {
        Unlocked = [.. rows.Select(r => new MilestoneUnlock { Id = r.Id, UnlockedAt = JournalSession.Format(r.At), Source = "test" })],
    };

    private static DateTimeOffset At(int month, int day, int hour = 9) => new(2026, month, day, hour, 0, 0, Offset);

    [Fact]
    public void PeriodsAreTheCalendarYearToDateAndThirtyDaysIncludingToday()
    {
        Assert.Equal((new DateOnly(2026, 1, 1), new DateOnly(2026, 10, 9)), YearInReview.Period(YearPeriodKind.Year, Now));
        Assert.Equal((new DateOnly(2026, 9, 10), new DateOnly(2026, 10, 9)), YearInReview.Period(YearPeriodKind.Last30Days, Now));
    }

    [Fact]
    public void HoursSessionsPlayDaysAndTheBusiestDayCountOnlyThePeriod()
    {
        var inputs = new[]
        {
            Game("red", null, (At(3, 2), TimeSpan.FromHours(2)), (At(3, 3), TimeSpan.FromHours(1)), (new DateTimeOffset(2025, 12, 30, 9, 0, 0, Offset), TimeSpan.FromHours(5))),
            Game("gold", null, (At(3, 2, 14), TimeSpan.FromHours(1.5)), (At(10, 8), TimeSpan.FromMinutes(30))),
        };
        var model = YearInReview.Build(inputs, YearPeriodKind.Year, Now);
        Assert.Equal(TimeSpan.FromHours(5), model.TotalPlayed);
        Assert.Equal(4, model.Sessions);
        Assert.Equal(3, model.PlayDays);
        Assert.Equal(new DateOnly(2026, 3, 2), model.BusiestDay);
        Assert.Equal(TimeSpan.FromHours(3.5), model.BusiestPlayed);
        Assert.Equal(["red", "gold"], model.Games.Select(g => g.Title));
        Assert.Equal(TimeSpan.FromHours(3), model.Games[0].Played);
        Assert.Equal("Your 2026 in Tallgrass", model.Title);
        Assert.Equal("1 Jan - 9 Oct 2026", model.Range);

        var recent = YearInReview.Build(inputs, YearPeriodKind.Last30Days, Now);
        Assert.Equal(TimeSpan.FromMinutes(30), recent.TotalPlayed);
        Assert.Equal(1, recent.Sessions);
        Assert.Equal(new DateOnly(2026, 10, 8), recent.BusiestDay);
        Assert.Equal("Your last 30 days in Tallgrass", recent.Title);
    }

    [Fact]
    public void ASessionAcrossTheStartOfThePeriodCountsOnlyItsDaysInside()
    {
        var late = new DateTimeOffset(2025, 12, 31, 22, 0, 0, Offset);
        var model = YearInReview.Build([Game("red", null, (late, TimeSpan.FromHours(4)))], YearPeriodKind.Year, Now);
        Assert.Equal(TimeSpan.FromHours(2), model.TotalPlayed);
        Assert.Equal(0, model.Sessions); // it started last year
        Assert.Equal(new DateOnly(2026, 1, 1), model.BusiestDay);
    }

    [Fact]
    public void OnlyTheTopFiveGamesAreListedAndTheRestAreCounted()
    {
        var inputs = Enumerable.Range(1, 7).Select(i => Game("g" + i, null, (At(4, i), TimeSpan.FromHours(i)))).ToArray();
        var model = YearInReview.Build(inputs, YearPeriodKind.Year, Now);
        Assert.Equal(5, model.Games.Count);
        Assert.Equal("g7", model.Games[0].Title);
        Assert.Equal(2, model.OtherGames);
        Assert.Equal(TimeSpan.FromHours(28), model.TotalPlayed);
    }

    [Fact]
    public void MilestonesCountByKindAndOnlyInsideThePeriod()
    {
        var milestones = Unlocks(
            (MilestoneIds.FirstBadge, At(2, 1)), (MilestoneIds.AllBadges, At(6, 1)), (MilestoneIds.FirstShiny, At(7, 1)),
            (MilestoneIds.NuzlockeSurvived, At(8, 1)), (MilestoneIds.EliteFour, At(8, 1)),
            (MilestoneIds.FullParty, At(8, 2)));
        var old = Unlocks((MilestoneIds.FirstShiny, new DateTimeOffset(2025, 5, 1, 9, 0, 0, Offset)), (MilestoneIds.EliteFour, new DateTimeOffset(2025, 5, 1, 9, 0, 0, Offset)));
        var model = YearInReview.Build([Game("a", milestones), Game("b", old)], YearPeriodKind.Year, Now);
        Assert.Equal(2, model.BadgeMilestones);
        Assert.Equal(1, model.Shinies);
        Assert.Equal(1, model.NuzlockesFinished);
        Assert.Equal(1, model.HallOfFame);
        Assert.True(model.HasMilestones);
        Assert.False(model.IsEmpty); // no hours, but milestones

        var recent = YearInReview.Build([Game("a", milestones)], YearPeriodKind.Last30Days, Now);
        Assert.Equal(0, recent.BadgeMilestones + recent.Shinies + recent.NuzlockesFinished + recent.HallOfFame);
        Assert.True(recent.IsEmpty);
    }

    [Fact]
    public void NothingRecordedIsEmptyWithNoBusiestDay()
    {
        var model = YearInReview.Build([], YearPeriodKind.Year, Now);
        Assert.True(model.IsEmpty);
        Assert.Null(model.BusiestDay);
        Assert.Empty(model.Games);
        Assert.Equal(0, model.PlayDays);
    }

    [Fact]
    public void FileNameNamesThePeriodAndTheDay()
    {
        Assert.Equal("Tallgrass year 2026-10-09.png", YearInReview.FileName(YearPeriodKind.Year, Now));
        Assert.Equal("Tallgrass last 30 days 2026-10-09.png", YearInReview.FileName(YearPeriodKind.Last30Days, Now));
    }

    [Fact]
    public void LoadReadsTheLibraryJournalOnce()
    {
        var root = Directory.CreateTempSubdirectory("tallgrass-year-").FullName;
        try
        {
            var store = new JournalStore(root);
            store.Save(Game("orphan", null, (At(5, 5), TimeSpan.FromHours(2))).Journal!);
            var model = YearInReview.Load(root, YearPeriodKind.Year, Now);
            Assert.Equal(TimeSpan.FromHours(2), model.TotalPlayed);
            Assert.Equal("orphan", Assert.Single(model.Games).Title);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }
}
