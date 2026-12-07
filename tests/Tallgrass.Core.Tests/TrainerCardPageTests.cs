using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V111-3: the words of the Trainer card and Hall of Fame page. Pure text from records; no save is read.</summary>
public class TrainerCardPageTests
{
    private static LibraryEntry Entry(string title = "Pokemon Red") =>
        new(GameSystem.GameBoy, title, "DMG-APAE", "USA", 1, "red.gb", "00", DateTimeOffset.UnixEpoch, "red.gb");

    private static TrainerCard Card(
        int generation = 1, string name = "RED", int tid = 17088, int? sid = null, long money = 1234567,
        TimeSpan? play = null, int? badges = 3, int? max = 8, int caught = 12, int seen = 40, bool checksum = true,
        HallOfFameInfo? hof = null) =>
        new(generation, name, tid, sid, money, 0, play ?? new TimeSpan(12, 5, 0), badges, max, caught, seen, checksum, hof ?? HallOfFameInfo.Unknown);

    private static HallOfFameMon Mon(int species = 25, int level = 40, string nick = "PIKACHU", bool shiny = false) => new(species, level, nick, shiny);

    private static HallOfFameInfo Teams(params HallOfFameTeam[] teams) => new(true, true, teams);

    [Fact]
    public void CardLinesShowNameIdsMoneyPlayTimeBadgesAndDex()
    {
        var lines = TrainerCardPage.CardLines(Card(generation: 3, sid: 4242));

        Assert.Equal("Trainer: RED", lines[0]);
        Assert.Equal("Trainer ID: 17088   Secret ID: 4242", lines[1]);
        Assert.Equal("Money: 1,234,567", lines[2]);
        Assert.Equal("Play time: 12 h 05 min", lines[3]);
        Assert.Equal("Badges: 3 of 8", lines[4]);
        Assert.Equal("Pokédex: 12 caught, 40 seen", lines[5]);
        Assert.Equal(6, lines.Count);
    }

    [Fact]
    public void CardLinesOmitSecretIdBeforeGen3AndBadgesWhenTheGenerationHasNone()
    {
        var lines = TrainerCardPage.CardLines(Card(generation: 7, sid: null, badges: null, max: null));

        Assert.Equal("Trainer ID: 17088", lines[1]);
        Assert.DoesNotContain(lines, l => l.StartsWith("Badges", StringComparison.Ordinal));
        Assert.DoesNotContain(lines, l => l.Contains("Secret"));
    }

    [Fact]
    public void CardLinesCountPlayTimeInTotalHoursAndWarnOnBadChecksum()
    {
        var lines = TrainerCardPage.CardLines(Card(play: new TimeSpan(100, 30, 0), checksum: false, name: " "));

        Assert.Equal("Trainer: (no name yet)", lines[0]);
        Assert.Contains("Play time: 100 h 30 min", lines);
        Assert.StartsWith("Warning: this save's checksum", lines[^1], StringComparison.Ordinal);
    }

    [Fact]
    public void WallSaysNoReaderWhenTheGameCannotTell()
    {
        var lines = TrainerCardPage.WallLines(HallOfFameInfo.Unknown, null);

        Assert.Equal(["Hall of Fame: no Hall of Fame reader for this game yet"], lines);
    }

    [Fact]
    public void WallSaysNotEnteredWhenTheGameIsNotCleared()
    {
        Assert.Equal(["Hall of Fame: not entered yet"], TrainerCardPage.WallLines(new HallOfFameInfo(false, true, []), null));
    }

    [Fact]
    public void WallSaysClearedTeamNotStoredWhenTheTeamIsNotReadableOrEmpty()
    {
        Assert.Equal(["Hall of Fame: cleared, team not stored"], TrainerCardPage.WallLines(new HallOfFameInfo(true, false, []), null));
        Assert.Equal(["Hall of Fame: cleared, team not stored"], TrainerCardPage.WallLines(new HallOfFameInfo(true, true, []), null));
    }

    [Fact]
    public void WallListsTeamsNewestFirstWithSpeciesNamesLevelsAndNicknames()
    {
        var hof = Teams(
            new HallOfFameTeam(1, [Mon(25, 40, "PIKACHU")], null),
            new HallOfFameTeam(2, [Mon(25, 55, "SPARKY"), Mon(6, 60, "CHARIZARD")], null));

        var lines = TrainerCardPage.WallLines(hof, null);

        Assert.Equal("Hall of Fame: 2 entries, newest first", lines[0]);
        Assert.Equal("Entry 2: SPARKY (Pikachu) Lv55, Charizard Lv60", lines[2]);
        Assert.Equal("Entry 1: Pikachu Lv40", lines[3]);
    }

    [Fact]
    public void WallMarksShinyAndUsesSingularForOneEntry()
    {
        var lines = TrainerCardPage.WallLines(Teams(new HallOfFameTeam(1, [Mon(133, 70, "EEVEE", shiny: true)], null)), null);

        Assert.Equal("Hall of Fame: 1 entry, newest first", lines[0]);
        Assert.Contains("Eevee Lv70 (shiny)", lines[^1]);
    }

    [Fact]
    public void WallShowsTheDateTallgrassFirstSawWhenTheSaveHoldsNone()
    {
        var seen = new DateTimeOffset(2026, 10, 4, 12, 0, 0, TimeSpan.Zero);
        var lines = TrainerCardPage.WallLines(Teams(new HallOfFameTeam(1, [Mon()], null)), seen);

        Assert.StartsWith("Date: first seen by Tallgrass on ", lines[1], StringComparison.Ordinal);
        Assert.EndsWith(" 2026 (the save stores no date)", lines[1], StringComparison.Ordinal);
    }

    [Fact]
    public void WallSaysTheDateIsUnknownWhenTheSaveHoldsNoneAndTallgrassNeverSawIt()
    {
        var lines = TrainerCardPage.WallLines(Teams(new HallOfFameTeam(1, [Mon()], null)), null);

        Assert.Equal("Date: not stored in this save, and Tallgrass has not seen it yet", lines[1]);
    }

    [Fact]
    public void WallUsesTheSavesOwnDateAndSkipsTheFirstSeenLine()
    {
        var lines = TrainerCardPage.WallLines(Teams(new HallOfFameTeam(1, [Mon(25, 50, "PIKACHU")], new DateOnly(2014, 11, 21))), DateTimeOffset.UtcNow);

        Assert.Equal(2, lines.Count);
        Assert.Equal("Entry 1 - 21 Nov 2014: Pikachu Lv50", lines[1]);
    }

    [Fact]
    public void BuildGivesTheEmptyTextWhenThereIsNoCard()
    {
        var game = new GameTrainerCard(Entry(), null);

        var model = TrainerCardPage.Build(game, null);

        Assert.NotNull(model.Empty);
        Assert.Empty(model.CardLines);
        Assert.Empty(model.WallLines);
        Assert.Equal("Pokemon Red (no save yet)", TrainerCardPage.GameLabel(game));
    }

    [Fact]
    public void BuildGivesCardAndWallWhenThereIsACard()
    {
        var game = new GameTrainerCard(Entry(), Card(hof: new HallOfFameInfo(false, true, [])));

        var model = TrainerCardPage.Build(game, null);

        Assert.Null(model.Empty);
        Assert.Equal("Pokemon Red", model.GameTitle);
        Assert.Equal("Pokemon Red", TrainerCardPage.GameLabel(game));
        Assert.Equal("Trainer: RED", model.CardLines[0]);
        Assert.Equal(["Hall of Fame: not entered yet"], model.WallLines);
    }
}
