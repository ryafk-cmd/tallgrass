using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V138-1: the session summary built from the Journal window, Battle recap lines and milestone unlocks.</summary>
public class SessionSummaryTests
{
    private static readonly DateTimeOffset Start = new(2026, 10, 12, 9, 0, 0, TimeSpan.FromHours(10));
    private static readonly DateTimeOffset End = Start.AddMinutes(80);

    private static BattleRecapEntry Battle(DateTimeOffset at, string outcome) =>
        new() { At = at.ToString("o"), Text = "x", Outcome = outcome };

    private static MilestoneUnlock Unlock(DateTimeOffset at, string id) =>
        new() { Id = id, UnlockedAt = at.ToString("o"), Source = "live" };

    [Fact]
    public void NoLiveReaderGivesTimeOnly()
    {
        var s = SessionSummary.Build(Start, End, null, null);

        Assert.True(s.TimeOnly);
        Assert.Null(s.Battles);
        Assert.Equal(["You played 1 h 20 min."], s.Lines().ToArray());
    }

    [Fact]
    public void CountsBattlesAndCatchesInsideTheWindowOnly()
    {
        var battles = new[]
        {
            Battle(Start.AddMinutes(-5), "Won"),
            Battle(Start.AddMinutes(10), "Won"),
            Battle(Start.AddMinutes(20), "Lost"),
            Battle(Start.AddMinutes(30), "Caught"),
            Battle(Start.AddMinutes(40), "Fled"),
            Battle(End.AddMinutes(1), "Won"),
        };

        var s = SessionSummary.Build(Start, End, battles, []);

        Assert.Equal(4, s.Battles);
        Assert.Equal(1, s.BattlesWon);
        Assert.Equal(1, s.BattlesLost);
        Assert.Equal(1, s.Caught);
        Assert.False(s.TimeOnly);
        Assert.Equal(
            ["You played 1 h 20 min.", "4 battles (1 won, 1 lost).", "1 Pokémon caught."],
            s.Lines().ToArray());
    }

    [Fact]
    public void AReaderThatSawNothingSaysNothingAboutBattles()
    {
        var s = SessionSummary.Build(Start, End, [], []);

        Assert.Equal(0, s.Battles);
        Assert.Single(s.Lines());
    }

    [Fact]
    public void WindowEdgesCountAndBadTimestampsAreSkipped()
    {
        var battles = new[]
        {
            Battle(Start, "Won"),
            Battle(End, "Won"),
            new BattleRecapEntry { At = "not a date", Outcome = "Won" },
            new BattleRecapEntry { At = "", Outcome = "Won" },
        };

        var s = SessionSummary.Build(Start, End, battles, null);

        Assert.Equal(2, s.Battles);
        Assert.Equal(["You played 1 h 20 min.", "2 battles (2 won)."], s.Lines().ToArray());
    }

    [Fact]
    public void MilestonesUnlockedInTheSessionAreListedByTitle()
    {
        var unlocks = new[]
        {
            Unlock(Start.AddDays(-3), MilestoneIds.FirstBadge),
            Unlock(Start.AddMinutes(50), MilestoneIds.FirstShiny),
        };

        var s = SessionSummary.Build(Start, End, null, unlocks);

        Assert.False(s.TimeOnly);
        Assert.Equal([MilestoneIds.TitleOf(MilestoneIds.FirstShiny)], s.Milestones);
        Assert.Equal("Unlocked: " + MilestoneIds.TitleOf(MilestoneIds.FirstShiny) + ".", s.Lines().Last());
    }

    [Fact]
    public void AnEndBeforeTheStartGivesZeroTime()
    {
        var s = SessionSummary.Build(End, Start, null, null);

        Assert.Equal(TimeSpan.Zero, s.Length);
        Assert.Equal(["You played 0 min."], s.Lines().ToArray());
    }

    [Theory]
    [InlineData(0, "0 min")]
    [InlineData(20, "under a minute")]
    [InlineData(60, "1 min")]
    [InlineData(35 * 60, "35 min")]
    [InlineData(60 * 60, "1 h")]
    [InlineData(80 * 60, "1 h 20 min")]
    public void PlayedReadsInWholeMinutes(int seconds, string expected) =>
        Assert.Equal(expected, SessionSummary.Played(TimeSpan.FromSeconds(seconds)));

    [Fact]
    public void OneBattleIsSingular()
    {
        var s = SessionSummary.Build(Start, End, [Battle(Start.AddMinutes(1), "Fled")], null);

        Assert.Equal("1 battle.", s.Lines().Last());
    }

    [Fact]
    public void LoadReadsTheStoresForOneSession()
    {
        var library = Directory.CreateTempSubdirectory("tallgrass-summary-").FullName;
        var rom = Path.Combine(library, "GBA", "Emerald.gba");
        var recaps = new BattleRecapStore(library);
        recaps.Add(rom, "Pokemon Emerald", new BattleRecap(BattleKind.Trainer, null, BattleOutcome.Won, 3, 3, []), Start.AddMinutes(5));
        recaps.Add(rom, "Pokemon Emerald", new BattleRecap(BattleKind.Trainer, null, BattleOutcome.Won, 3, 3, []), End.AddHours(2));
        var miles = new MilestoneStore(library);
        var state = miles.Read(miles.KeyFor(rom));
        MilestoneStore.Apply(state, [MilestoneIds.FirstBadge], Start.AddMinutes(30), "live");
        miles.Save(state);
        var session = new JournalSession { Start = JournalSession.Format(Start), End = JournalSession.Format(End) };

        var withReader = SessionSummary.Load(library, rom, session, true);
        var noReader = SessionSummary.Load(library, rom, session, false);

        Assert.Equal(1, withReader.Battles);
        Assert.Equal([MilestoneIds.TitleOf(MilestoneIds.FirstBadge)], withReader.Milestones);
        Assert.Null(noReader.Battles);
        Assert.Equal(TimeSpan.FromMinutes(80), noReader.Length);
    }

    [Fact]
    public void LoadWithADamagedMilestoneFileStillGivesTheTime()
    {
        var library = Directory.CreateTempSubdirectory("tallgrass-summary-").FullName;
        var rom = Path.Combine(library, "GB", "Red.gb");
        var miles = new MilestoneStore(library);
        Directory.CreateDirectory(miles.FolderPath);
        File.WriteAllText(miles.PathFor(miles.KeyFor(rom)), "{ not json");
        var session = new JournalSession { Start = JournalSession.Format(Start), End = JournalSession.Format(End) };

        var s = SessionSummary.Load(library, rom, session, false);

        Assert.Equal(TimeSpan.FromMinutes(80), s.Length);
        Assert.NotEmpty(s.Lines());
    }
}
