using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V15-3: the journey card's text model, file name and fixed layout (no pictures: the renderer is checked in App.Tests).</summary>
public class JourneyCardTests
{
    private static readonly TimeSpan Offset = TimeSpan.FromHours(10);
    private static readonly DateTimeOffset Now = new(2026, 10, 1, 9, 0, 0, Offset);

    private static JournalGameTotals Totals(bool hack = false, string? baseTitle = null) => new(
        "crystal", "Pokemon Crystal", "GameBoyColor", hack, baseTitle,
        Played: TimeSpan.FromHours(12.5), SessionTime: TimeSpan.FromHours(10), SavePlayTime: TimeSpan.FromHours(12.5),
        Sessions: 7, HasSessionHistory: true,
        FirstPlayed: new DateTimeOffset(2026, 9, 20, 20, 0, 0, Offset), LastPlayed: new DateTimeOffset(2026, 9, 30, 21, 0, 0, Offset),
        Badges: 5, HallOfFame: null);

    private static readonly JourneyCardMilestone[] Chips =
    [
        new("First badge - 22 Sep 2026", true), new("All 8 badges", false), new("Hall of Fame", false),
        new("First shiny", false), new("Full party - 25 Sep 2026", true), new("Nuzlocke survived", false),
    ];

    [Fact]
    public void CardSaysHoursSessionsBadgesDatesAndTheTrainer()
    {
        var card = JourneyCard.From("Pokemon Crystal", "Game Boy Color", Totals(), "RYAN", Chips,
            [new("Typhlosion", 42, false), new("Pidgeot", 38, true)], Now);

        Assert.Equal("Pokemon Crystal", card.Title);
        Assert.Equal("Game Boy Color · Trainer RYAN", card.Subtitle);
        Assert.Equal(
            [("Time played", "12.5 hours"), ("Sessions", "7"), ("Badges", "5"), ("First played", "20 Sep 2026"), ("Last played", "30 Sep 2026"), ("Hall of Fame", "not yet")],
            card.Stats);
        Assert.Equal(2, card.Party.Count);
        Assert.Equal(6, card.Milestones.Count);
        Assert.Equal("Made with Tallgrass · 1 Oct 2026", card.Footer);
        Assert.Equal("Journey - Pokemon Crystal - 2026-10-01.png", card.FileName);
    }

    [Fact]
    public void CardForAGameWithNoHistoryDoesNotInventNumbers()
    {
        var card = JourneyCard.From("Pokemon Red", "Game Boy", null, null, Chips, [], Now);

        Assert.Equal("Game Boy", card.Subtitle);
        Assert.Equal("Not played yet", card.Stats[0].Value);
        Assert.All(card.Stats.Skip(1).Take(4), s => Assert.Equal("-", s.Value));
        Assert.Empty(card.Party);
    }

    [Fact]
    public void AHackCardNamesItsBaseGameAndAPartyOfMoreThanSixIsCut()
    {
        var seven = Enumerable.Range(1, 7).Select(i => new JourneyCardMon("Mon" + i, i, false)).ToList();
        var card = JourneyCard.From("Pokémon Ambrosia", "Game Boy Color", Totals(hack: true, baseTitle: "Pokemon Crystal"), "A", Chips, seven, Now);

        Assert.Equal("Game Boy Color · ROM hack of Pokemon Crystal · Trainer A", card.Subtitle);
        Assert.Equal(6, card.Party.Count);
    }

    [Fact]
    public void FileNameDropsCharactersWindowsRefuses()
    {
        Assert.Equal("Journey - Pokemon Red Blue - 2026-10-01.png", JourneyCard.FileName("Pokemon: Red/Blue?", Now));
        Assert.Equal("Journey - game - 2026-10-01.png", JourneyCard.FileName("???", Now));
    }

    [Fact]
    public void MilestoneChipsFollowTheCatalogueWithDatesOnUnlockedOnes()
    {
        var state = new MilestoneState();
        state.Unlocked.Add(new MilestoneUnlock { Id = MilestoneIds.FirstBadge, UnlockedAt = new DateTimeOffset(2026, 9, 22, 12, 0, 0, Offset).ToString("o") });

        var chips = JourneyCard.MilestoneChips(state, Offset);

        Assert.Equal(MilestoneIds.All.Count, chips.Count);
        Assert.Equal("First badge - 22 Sep 2026", chips[0].Text);
        Assert.True(chips[0].Unlocked);
        Assert.Equal("All 8 badges", chips[1].Text);
        Assert.False(chips[1].Unlocked);
    }

    [Fact]
    public void DefaultFolderIsPicturesTallgrass()
    {
        var folder = JourneyCard.DefaultFolder();
        Assert.Equal("Tallgrass", Path.GetFileName(folder));
        Assert.Equal("Pictures", Path.GetFileName(Path.GetDirectoryName(folder)));
    }

    [Fact]
    public void LayoutHasSixPartyCellsAndSixChipsAndNothingOverlapsOrLeavesTheCanvas()
    {
        var boxes = JourneyCardLayout.All().ToList();
        Assert.Equal(2 + 1 + JourneyCardLayout.StatRows + 2 + (2 * JourneyCard.MaxParty) + 1, boxes.Count);
        var canvas = new CardRect(0, 0, JourneyCardLayout.Width, JourneyCardLayout.Height);
        foreach (var box in boxes)
        {
            Assert.True(box.X >= 0 && box.Y >= 0 && box.Right <= canvas.Right && box.Bottom <= canvas.Bottom, box.ToString());
        }

        for (var i = 0; i < boxes.Count; i++)
        {
            for (var j = i + 1; j < boxes.Count; j++)
            {
                Assert.False(boxes[i].Overlaps(boxes[j]), $"{boxes[i]} overlaps {boxes[j]}");
            }
        }
    }
}
