using Tallgrass.Core;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V17-4c2: the game page's journey timeline names each region's eight badges and lights the ones the save has.</summary>
public sealed class JourneyTimelineTests
{
    [Theory]
    [InlineData("Pokemon Red Version", "Boulder", "Earth")]
    [InlineData("POKEMON RED", "Boulder", "Earth")]
    [InlineData("Pokémon Red Version", "Boulder", "Earth")]
    [InlineData("Pokémon Crystal Version (Rev 1)", "Zephyr", "Rising")]
    [InlineData("Pokemon FireRed Version", "Boulder", "Earth")]
    [InlineData("Pokemon Emerald Version", "Stone", "Rain")]
    [InlineData("Pokemon Platinum Version", "Coal", "Beacon")]
    [InlineData("Pokemon Black Version", "Trio", "Legend")]
    [InlineData("Pokemon White Version 2", "Basic", "Wave")]
    public void EachMainSeriesGameGetsItsRegionsEightBadgesInOrder(string title, string first, string last)
    {
        var names = JourneyTimeline.NamesFor(title);
        Assert.NotNull(names);
        Assert.Equal(8, names.Count);
        Assert.Equal(first, names[0]);
        Assert.Equal(last, names[7]);
    }

    [Fact]
    public void AnUnknownHackGetsNumberedBadges()
    {
        Assert.Null(JourneyTimeline.NamesFor("Some Hack"));
        var slots = JourneyTimeline.For("Some Hack", 0b11);
        Assert.Equal("Badge 1", slots[0].Name);
        Assert.Equal("Badge 8", slots[7].Name);
        Assert.Equal(2, slots.Count(s => s.Earned));
    }

    [Fact]
    public void EarnedBadgesComeFromTheBitsAndTheFirstUnearnedOneIsNext()
    {
        var slots = JourneyTimeline.For("Pokemon Red Version", 0b0000_0101); // Boulder and Thunder, played out of order
        Assert.Equal(["Boulder", "Thunder"], slots.Where(s => s.Earned).Select(s => s.Name));
        var next = Assert.Single(slots, s => s.IsNext);
        Assert.Equal("Cascade", next.Name);
        Assert.Equal(8, slots.Count);
    }

    [Fact]
    public void NoBadgesMarksTheFirstAsNextAndAllBadgesMarksNone()
    {
        Assert.Equal("Boulder", Assert.Single(JourneyTimeline.For("Pokemon Red Version", 0), s => s.IsNext).Name);
        Assert.DoesNotContain(JourneyTimeline.For("Pokemon Red Version", 0xFF), s => s.IsNext);
    }

    [Fact]
    public void HeartGoldShowsKantoOnceAllOfJohtoIsWon()
    {
        var johto = JourneyTimeline.For("Pokemon HeartGold Version", 0x00FF & 0b111);
        Assert.Equal("Zephyr", johto[0].Name);
        var kanto = JourneyTimeline.For("Pokemon HeartGold Version", 0xFF | (0b11 << 8));
        Assert.Equal("Boulder", kanto[0].Name);
        Assert.Equal(2, kanto.Count(s => s.Earned));
        Assert.Equal("Thunder", Assert.Single(kanto, s => s.IsNext).Name);
    }

    [Fact]
    public void TheHeroBadgeRowFollowsTheTimelineForHeartGoldAndTheSaveCountElsewhere()
    {
        const string hg = "Pokemon HeartGold Version";
        Assert.Equal(3, HomeHero.BadgesShown(hg, new SaveSummary("A", 3, 0, 0, TimeSpan.Zero, true, 0b111)));
        Assert.Equal(3, HomeHero.BadgesShown(hg, new SaveSummary("A", 11, 0, 0, TimeSpan.Zero, true, 0xFF | (0b111 << 8))));   // Johto done: the row shows Kanto
        Assert.Equal(8, HomeHero.BadgesShown("Pokemon Red Version", new SaveSummary("A", 8, 0, 0, TimeSpan.Zero, true, 0xFF)));
        Assert.Equal(8, HomeHero.BadgesShown("Pokemon Red Version", new SaveSummary("A", 11, 0, 0, TimeSpan.Zero, true)));   // never past the eight slots
    }
}
