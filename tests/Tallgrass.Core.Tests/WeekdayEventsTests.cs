using PKHeX.Core;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V139-1: the weekday events table for Gold, Silver, Crystal, HeartGold and SoulSilver (plans/V139-1.md names the pret
/// scripts each row comes from), and the games and days that must return nothing.</summary>
public class WeekdayEventsTests
{
    private static string[] Titles(GameVersion v, DayOfWeek d) => WeekdayEvents.For(v, d).Select(e => e.Title).ToArray();

    [Theory]
    [InlineData(GameVersion.GD)]
    [InlineData(GameVersion.SI)]
    [InlineData(GameVersion.GS)]
    [InlineData(GameVersion.C)]
    [InlineData(GameVersion.HG)]
    [InlineData(GameVersion.SS)]
    [InlineData(GameVersion.HGSS)]
    public void BugContestIsTuesdayThursdaySaturday(GameVersion v)
    {
        foreach (var day in new[] { DayOfWeek.Tuesday, DayOfWeek.Thursday, DayOfWeek.Saturday })
        {
            Assert.Contains("Bug-Catching Contest", Titles(v, day));
        }

        foreach (var day in new[] { DayOfWeek.Sunday, DayOfWeek.Monday, DayOfWeek.Wednesday, DayOfWeek.Friday })
        {
            Assert.DoesNotContain("Bug-Catching Contest", Titles(v, day));
        }
    }

    [Fact]
    public void GoldAndSilverMondayHasMonicaMountMoonAndBargainShop()
    {
        var titles = Titles(GameVersion.GD, DayOfWeek.Monday);
        Assert.Contains(titles, t => t.StartsWith("Monica", StringComparison.Ordinal));
        Assert.Contains("Clefairy dance at night", titles);
        Assert.Contains("Bargain shop open in the morning", titles);
        Assert.DoesNotContain(titles, t => t.StartsWith("Tuscany", StringComparison.Ordinal));
    }

    [Fact]
    public void OnlyCrystalHasTheGoldenrodMoveTutorOnWednesdayAndSaturday()
    {
        Assert.Contains(Titles(GameVersion.C, DayOfWeek.Wednesday), t => t.StartsWith("Move tutor", StringComparison.Ordinal));
        Assert.Contains(Titles(GameVersion.C, DayOfWeek.Saturday), t => t.StartsWith("Move tutor", StringComparison.Ordinal));
        Assert.DoesNotContain(Titles(GameVersion.C, DayOfWeek.Thursday), t => t.StartsWith("Move tutor", StringComparison.Ordinal));
        Assert.DoesNotContain(Titles(GameVersion.GD, DayOfWeek.Wednesday), t => t.StartsWith("Move tutor", StringComparison.Ordinal));
        Assert.DoesNotContain(Titles(GameVersion.HG, DayOfWeek.Wednesday), t => t.StartsWith("Move tutor", StringComparison.Ordinal));
    }

    [Fact]
    public void HeartGoldTuscanyGivesATwistedSpoonWhereCrystalGivesAPinkBow()
    {
        Assert.Contains("Tuscany gives a TwistedSpoon the first time", Titles(GameVersion.HG, DayOfWeek.Tuesday));
        Assert.Contains("Tuscany gives a Pink Bow the first time", Titles(GameVersion.C, DayOfWeek.Tuesday));
    }

    [Fact]
    public void EveryDayOfTheWeekHasAnEventInEveryCoveredGame()
    {
        foreach (var v in new[] { GameVersion.GD, GameVersion.C, GameVersion.HG })
        {
            foreach (var day in Enum.GetValues<DayOfWeek>())
            {
                Assert.NotEmpty(WeekdayEvents.For(v, day));
            }
        }
    }

    [Fact]
    public void HeartGoldDoesNotListGoldSilverOnlyRows()
    {
        // Mt. Moon, the Underground and the ships were checked in pokegold/pokecrystal only.
        var all = Enum.GetValues<DayOfWeek>().SelectMany(d => Titles(GameVersion.HG, d)).ToList();
        Assert.DoesNotContain(all, t => t.Contains("Clefairy", StringComparison.Ordinal) || t.Contains("haircut", StringComparison.Ordinal)
            || t.Contains("S.S. Aqua", StringComparison.Ordinal));
    }

    [Fact]
    public void WhereNamesATownOrRouteOnly()
    {
        foreach (var v in new[] { GameVersion.GD, GameVersion.C, GameVersion.HG })
        {
            foreach (var e in Enum.GetValues<DayOfWeek>().SelectMany(d => WeekdayEvents.For(v, d)))
            {
                Assert.False(string.IsNullOrWhiteSpace(e.Where));
                Assert.DoesNotContain("turn", e.Where, StringComparison.OrdinalIgnoreCase);
            }
        }
    }

    [Theory]
    [InlineData(GameVersion.RD)]
    [InlineData(GameVersion.YW)]
    [InlineData(GameVersion.R)]
    [InlineData(GameVersion.E)]
    [InlineData(GameVersion.D)]
    [InlineData(GameVersion.Pt)]
    [InlineData(GameVersion.B2)]
    [InlineData(GameVersion.X)]
    [InlineData(GameVersion.Invalid)]
    public void AGameWithNoTableReturnsNothing(GameVersion v)
    {
        Assert.False(WeekdayEvents.Covers(v));
        foreach (var day in Enum.GetValues<DayOfWeek>())
        {
            Assert.Empty(WeekdayEvents.For(v, day));
        }
    }

    [Fact]
    public void AnUnknownWeekdayValueReturnsNothing()
    {
        Assert.Empty(WeekdayEvents.For(GameVersion.C, (DayOfWeek)9));
        Assert.Empty(WeekdayEvents.For(GameVersion.C, (DayOfWeek)(-1)));
    }

    [Fact]
    public void TheTableCoversThreeGameGroups()
    {
        Assert.Equal(["gold-silver", "crystal", "heartgold-soulsilver"], WeekdayEvents.GameIds);
        Assert.True(WeekdayEvents.Covers(GameVersion.GS));
        Assert.True(WeekdayEvents.Covers(GameVersion.HGSS));
    }

    private static LibraryEntry Entry(GameSystem system, string title, string code, int generation, bool hack = false) =>
        new(system, title, code, "USA", generation, "game.rom", "00", DateTimeOffset.UtcNow, "game.rom", IsHack: hack);

    // Tuesday 13 Oct 2026, 23:30 on the PC.
    private static readonly DateTime TuesdayLate = new(2026, 10, 13, 23, 30, 0, DateTimeKind.Local);

    [Fact]
    public void TheCardForCrystalFollowsThePcDayPlusTheGameClockOffset()
    {
        var crystal = Entry(GameSystem.GameBoyColor, "Pokemon Crystal Version", "", 2);
        var today = WeekdayEvents.ForGame(crystal, TuesdayLate, 0)!;
        Assert.Equal(DayOfWeek.Tuesday, today.Day);
        Assert.Contains(today.Events, e => e.Title == "Bug-Catching Contest");

        var shifted = WeekdayEvents.ForGame(crystal, TuesdayLate, 60)!;
        Assert.Equal(DayOfWeek.Wednesday, shifted.Day);
        Assert.Contains(shifted.Events, e => e.Title.StartsWith("Move tutor", StringComparison.Ordinal));
    }

    [Fact]
    public void TheCardForHeartGoldIgnoresTheOffsetBecauseTheCoreReadsThePcClock()
    {
        var hg = Entry(GameSystem.NintendoDS, "Pokemon HeartGold Version", "IPKE", 4);
        Assert.Equal(DayOfWeek.Tuesday, WeekdayEvents.ForGame(hg, TuesdayLate, 600)!.Day);
    }

    [Fact]
    public void NoCardForAHackAnUncoveredGameOrASystemWithoutAClock()
    {
        Assert.Null(WeekdayEvents.ForGame(Entry(GameSystem.GameBoyColor, "Pokemon Crystal Version", "", 2, hack: true), TuesdayLate, 0));
        Assert.Null(WeekdayEvents.ForGame(Entry(GameSystem.NintendoDS, "Pokemon Platinum Version", "CPUE", 4), TuesdayLate, 0));
        Assert.Null(WeekdayEvents.ForGame(Entry(GameSystem.GameBoy, "Pokemon Red Version", "", 1), TuesdayLate, 0));
        Assert.Null(WeekdayEvents.ForGame(Entry(GameSystem.GameBoyAdvance, "Pokemon Emerald Version", "BPEE", 3), TuesdayLate, 0));
        Assert.Null(WeekdayEvents.ForGame(Entry(GameSystem.Nintendo3DS, "Pokemon Sun", "", 7), TuesdayLate, 0));
    }

    [Fact]
    public void TheWeekdayEventsSwitchIsOffByDefaultAndNeverOnForClassic()
    {
        Assert.False(new AppPrefs().WeekdayEvents);
        Assert.True((new AppPrefs { WeekdayEvents = true, Style = PlayStyle.Classic }).WeekdayEventsOn); // V200-6: always on, whatever the style
        Assert.True((new AppPrefs { WeekdayEvents = true, Style = PlayStyle.Comfortable }).WeekdayEventsOn);
        Assert.False(AppPrefs.For(PlayStyle.Comfortable, "1.7.0").WeekdayEvents);
    }

    [Theory]
    [InlineData(0L, 0, DayOfWeek.Thursday)]            // 1 Jan 1970
    [InlineData(86399L, 0, DayOfWeek.Thursday)]
    [InlineData(86400L, 0, DayOfWeek.Friday)]
    [InlineData(86399L, 1, DayOfWeek.Friday)]          // +1 minute rolls over midnight
    [InlineData(0L, -1, DayOfWeek.Wednesday)]
    public void DayOfFollowsTheClockOffset(long unix, int offsetMinutes, DayOfWeek expected) =>
        Assert.Equal(expected, WeekdayEvents.DayOf(unix, offsetMinutes));
}
