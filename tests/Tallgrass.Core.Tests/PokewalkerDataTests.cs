using Tallgrass.Core;
using Xunit;

namespace Tallgrass.Core.Tests;

public sealed class PokewalkerDataTests
{
    [Fact]
    public void EmbeddedFileHolds27CoursesInOrder()
    {
        var courses = PokewalkerData.Courses;
        Assert.Equal(27, courses.Count);
        for (var i = 0; i < courses.Count; i++)
        {
            Assert.Equal(i, courses[i].Id);
            Assert.Equal(3, courses[i].Groups.Count);
            Assert.All(courses[i].Groups, g => Assert.Equal(2, g.Count));
            Assert.Equal(10, courses[i].ItemTierSteps.Count);
            Assert.All(courses[i].Items, it => Assert.Equal(10, it.Pct.Count));
        }

        Assert.Equal("Refreshing Field", courses[0].Name);
    }

    [Fact]
    public void ChanceUsesHighestTierReached()
    {
        var field = PokewalkerData.Courses[0];
        var doduo = field.Groups[0][0];
        Assert.Equal(0, PokewalkerData.ChanceAt(doduo.Chances, 1999));
        Assert.Equal(70, PokewalkerData.ChanceAt(doduo.Chances, 2000));
        Assert.Equal(70, PokewalkerData.ChanceAt(doduo.Chances, 9000));
    }

    [Fact]
    public void RollEncounterSplitsAThenBThenC()
    {
        var field = PokewalkerData.Courses[0];
        int[] picked = [0, 0, 0]; // Doduo, Nidoran, Pidgey
        Assert.Equal(2, PokewalkerData.RollEncounter(field, picked, 100, 0.0));   // under 500 steps only C
        Assert.Equal(0, PokewalkerData.RollEncounter(field, picked, 2000, 69.9)); // A 70%
        Assert.Equal(1, PokewalkerData.RollEncounter(field, picked, 2000, 80.0)); // B 22.5% after A's 70
        Assert.Equal(2, PokewalkerData.RollEncounter(field, picked, 2000, 99.9)); // the rest
        Assert.Equal(1, PokewalkerData.RollEncounter(field, picked, 600, 50.0));  // A not yet reachable, B 75%
    }

    [Fact]
    public void RollItemFollowsTierColumn()
    {
        var field = PokewalkerData.Courses[0];
        Assert.True(PokewalkerData.RollItem(field, 0, 0.0) >= 0);
        Assert.Equal(-1, PokewalkerData.RollItem(field, 0, 100.5));
        var last = field.Items.Select((it, i) => (it, i)).First(x => x.it.Name == "Revive").i;
        Assert.Equal(last, PokewalkerData.RollItem(field, 2500, 0.0));
        Assert.All(Enumerable.Range(0, 100), r => Assert.True(PokewalkerData.RollItem(field, 2500, r + 0.5) >= -1));
    }
}
