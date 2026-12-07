using PKHeX.Core;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V142-4: the Home Today card joins the shipped readers and shows nothing when nothing is due (plans/V142-4.md).</summary>
public class TodayCardTests
{
    // Tuesday 13 Oct 2026, 23:30 on the PC (Crystal's Tuesday has the Bug-Catching Contest).
    private static readonly DateTime TuesdayLate = new(2026, 10, 13, 23, 30, 0, DateTimeKind.Local);

    private static LibraryEntry Entry(GameSystem system, string title, string code, int generation, string file, bool hack = false) =>
        new(system, title, code, "USA", generation, file, "00", DateTimeOffset.UtcNow, file, IsHack: hack);

    private static string NewLibrary()
    {
        var dir = Path.Combine(Path.GetTempPath(), "tg-today-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        return dir;
    }

    [Fact]
    public void AnEmptyLibraryAndALibraryWithNothingDueGiveNoLines()
    {
        var root = NewLibrary();
        try
        {
            Assert.Empty(TodayCard.For(root, [], null, TuesdayLate, _ => 0));

            // Red has no events, eggs or berries; Emerald with no save has nothing to read; a Crystal hack is never guessed at.
            var games = new[]
            {
                Entry(GameSystem.GameBoy, "Pokemon Red Version", "", 1, "red.gb"),
                Entry(GameSystem.GameBoyAdvance, "Pokemon Emerald Version", "BPEE", 3, "emerald.gba"),
                Entry(GameSystem.GameBoyColor, "Pokemon Crystal Version", "", 2, "hack.gbc", hack: true),
            };
            Assert.Empty(TodayCard.For(root, games, games[0], TuesdayLate, _ => 0));
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    [Fact]
    public void ALibraryGameWithAnEventTodayGetsAWeekdayLine()
    {
        var root = NewLibrary();
        try
        {
            var crystal = Entry(GameSystem.GameBoyColor, "Pokemon Crystal Version", "", 2, "crystal.gbc");
            var item = Assert.Single(TodayCard.For(root, [crystal], null, TuesdayLate, _ => 0));
            Assert.Equal(TodayKind.Weekday, item.Kind);
            Assert.Equal("Pokemon Crystal Version", item.Game);
            Assert.StartsWith("Tuesday: ", item.Text, StringComparison.Ordinal);
            Assert.Contains("Bug-Catching Contest · National Park", item.Text, StringComparison.Ordinal);
            Assert.DoesNotContain("))", item.Text, StringComparison.Ordinal);

            // The Game clock offset moves Crystal's day (60 min past 23:30 is Wednesday).
            Assert.StartsWith("Wednesday: ", TodayCard.For(root, [crystal], null, TuesdayLate, _ => 60)[0].Text, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    [Fact]
    public void EggsAndBerriesAreReadFromTheSaveBesideTheGame()
    {
        var root = NewLibrary();
        try
        {
            var emerald = Entry(GameSystem.GameBoyAdvance, "Pokemon Emerald Version", "BPEE", 3, "emerald.gba");
            File.WriteAllBytes(Path.Combine(root, "emerald.sav"), [0]);
            File.SetLastWriteTimeUtc(Path.Combine(root, "emerald.sav"), TuesdayLate.ToUniversalTime().AddHours(-1));

            var sav = new SAV3E();
            sav.Small[0xA0] = 5;                                     // the berry clock stamp: day 5, 12:00
            sav.Small[0xA2] = 12;
            PlantOran(sav.Large);
            var egg = new PK3 { Species = (ushort)Species.Torchic, IsEgg = true, OriginalTrainerFriendship = 4 };
            sav.SetPartySlotAtIndex(egg, 0);

            var items = TodayCard.For(root, [emerald], null, TuesdayLate, _ => 0, loadSave: _ => sav);
            Assert.Equal([TodayKind.Eggs, TodayKind.Berries], items.Select(i => i.Kind));
            Assert.Equal("1 egg in the party; it hatches in 1,025 to 1,280 steps.", items[0].Text);
            Assert.Equal("Next berry ripe in 5 h 40 min.", items[1].Text); // 400 min from the save, 60 already passed
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    // Emerald tree 3: Oran (3 h a stage), Sprouted, 40 min left in the stage = 400 min to ripe (BerryTimersTests).
    private static void PlantOran(Span<byte> large)
    {
        var tree = large.Slice(0x169C + (3 * 6), 6);
        tree[0] = 7;
        tree[1] = 2;
        tree[2] = 40;
    }

    [Fact]
    public void BerryLineSaysRipeNowSoonOrNothing()
    {
        var ripe = new PlantedBerry(1, "Oran", BerryStage.Berries, 0, 600);
        var soon = new PlantedBerry(2, "Pecha", BerryStage.Flowering, 120, 0);
        var later = new PlantedBerry(3, "Sitrus", BerryStage.Planted, 3000, 0);

        Assert.Null(TodayCard.BerryLine([], TimeSpan.Zero));
        Assert.Null(TodayCard.BerryLine([later], TimeSpan.Zero));
        Assert.Equal("1 berry ripe now.", TodayCard.BerryLine([ripe], TimeSpan.FromMinutes(30)));
        Assert.Equal("Next berry ripe in 2 h.", TodayCard.BerryLine([soon, later], TimeSpan.Zero));
        Assert.Equal("2 berries ripe now.", TodayCard.BerryLine([ripe, soon], TimeSpan.FromMinutes(200)));
        Assert.Equal("1 berry ripe now; next in 1 h 30 min.", TodayCard.BerryLine([ripe, soon], TimeSpan.FromMinutes(30)));

        // A ripe tree left past its reset time may have dropped back: it is no longer due.
        Assert.Null(TodayCard.BerryLine([ripe], TimeSpan.FromMinutes(601)));
    }

    [Fact]
    public void EggLineNamesTheNearestHatchOrNothing()
    {
        Assert.Null(TodayCard.EggLine(3, []));
        Assert.Null(TodayCard.EggLine(5, [new EggStatus(1, 3)]));
        Assert.Equal("2 eggs in the party; the nearest hatches in 256 to 510 steps.", TodayCard.EggLine(4, [new EggStatus(1, 9), new EggStatus(4, 1)]));
    }

    [Fact]
    public void WelcomeLineNeedsARecap()
    {
        Assert.Null(TodayCard.WelcomeLine(null));
        var recap = new WelcomeBackRecap(TimeSpan.FromDays(5.5), "Goldenrod City", [], null, null);
        Assert.Equal("Last played 5 days ago; you last saved in Goldenrod City.", TodayCard.WelcomeLine(recap));
        Assert.Equal("Last played 1 day ago.", TodayCard.WelcomeLine(recap with { Away = TimeSpan.FromDays(1), Place = null }));
    }

    [Fact]
    public void TheTodayCardSwitchIsOffByDefaultAndNeverOnForClassic()
    {
        Assert.False(new AppPrefs().TodayCard);
        Assert.True(new AppPrefs { TodayCard = true, Style = PlayStyle.Classic }.TodayCardOn); // V200-6: always on
        Assert.True(new AppPrefs { TodayCard = true, Style = PlayStyle.Comfortable }.TodayCardOn);
        Assert.False(AppPrefs.For(PlayStyle.Comfortable, "1.7.0").TodayCard);
    }
}
