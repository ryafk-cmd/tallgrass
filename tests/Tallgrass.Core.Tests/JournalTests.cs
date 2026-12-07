using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V15-1: the journal's session recorder, its store and read model (totals, per-day hours, streaks, timeline), and the
/// library-side load through LibraryImporter's real layout.</summary>
public class JournalTests : IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory("tallgrass-journal-").FullName;

    public void Dispose()
    {
        Directory.Delete(root, recursive: true);
        GC.SuppressFinalize(this);
    }

    private static readonly TimeSpan Offset = TimeSpan.FromHours(10);
    private static readonly DateTimeOffset T0 = new(2026, 10, 1, 9, 0, 0, Offset);

    private static JournalGameState Game(string id, params (DateTimeOffset Start, TimeSpan Length)[] sessions) => new()
    {
        GameId = id,
        Title = id,
        System = "GameBoy",
        Sessions = [.. sessions.Select(s => new JournalSession { Start = JournalSession.Format(s.Start), End = JournalSession.Format(s.Start + s.Length) })],
    };

    private static JournalGameInput Input(JournalGameState? journal, MilestoneState? milestones = null, SaveSummary? save = null, string id = "red") =>
        new(id, id, "GameBoy", false, null, journal, milestones, save);

    private (string RomPath, LibraryEntry Entry) LibraryWithRed()
    {
        var rom = Path.Combine(root, "src", "red.gb");
        Directory.CreateDirectory(Path.GetDirectoryName(rom)!);
        var header = new byte[0x8000];
        System.Text.Encoding.ASCII.GetBytes("POKEMON RED").CopyTo(header, 0x134);
        header[0x104] = 0xCE; header[0x105] = 0xED; header[0x106] = 0x66; header[0x107] = 0x66;
        File.WriteAllBytes(rom, header);
        var library = Path.Combine(root, "library");
        var importer = new LibraryImporter(library);
        importer.Import(rom, _ => false);
        var entry = importer.ReadManifest().Single();
        return (Path.Combine(library, entry.LibraryFileName), entry);
    }

    [Fact]
    public void RecorderWritesAtStartMovesTheEndOnTicksAndClosesAtQuit()
    {
        var (romPath, _) = LibraryWithRed();
        var library = Path.Combine(root, "library");
        var recorder = JournalRecorder.Begin(library, romPath, "Pokemon Red", GameSystem.GameBoy, T0);
        var store = new JournalStore(library);
        var key = store.KeyFor(romPath);

        var onDisk = store.Read(key);
        Assert.Equal("Pokemon Red", onDisk.Title);
        Assert.Single(onDisk.Sessions);
        Assert.Equal(TimeSpan.Zero, onDisk.Sessions[0].Length);

        recorder.Tick(T0.AddSeconds(10));   // inside the tick gap: nothing written
        Assert.Equal(TimeSpan.Zero, store.Read(key).Sessions[0].Length);
        recorder.Tick(T0.AddSeconds(31));
        Assert.Equal(TimeSpan.FromSeconds(31), store.Read(key).Sessions[0].Length);
        recorder.End(T0.AddMinutes(5));
        Assert.Equal(TimeSpan.FromMinutes(5), store.Read(key).Sessions[0].Length);

        // A second session appends; the first is untouched.
        var second = JournalRecorder.Begin(library, romPath, "Pokemon Red", GameSystem.GameBoy, T0.AddHours(2));
        second.End(T0.AddHours(2).AddMinutes(10));
        var both = store.Read(key).Sessions;
        Assert.Equal([TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(10)], both.Select(s => s.Length));
    }

    [Fact]
    public void ASessionCutOffByACrashIsClosedAtItsLastTick()
    {
        var (romPath, _) = LibraryWithRed();
        var library = Path.Combine(root, "library");
        var recorder = JournalRecorder.Begin(library, romPath, "Pokemon Red", GameSystem.GameBoy, T0);
        recorder.Tick(T0.AddSeconds(35));
        recorder.Tick(T0.AddSeconds(70));
        // The process dies here: no End. The file still holds the last tick, and the read model counts it.
        var store = new JournalStore(library);
        var state = store.Read(store.KeyFor(romPath));
        Assert.Equal(TimeSpan.FromSeconds(70), state.Sessions.Single().Length);
        var model = JournalView.Build([Input(state, id: "red")], T0.AddDays(1));
        Assert.Equal(TimeSpan.FromSeconds(70), model.Games.Single().SessionTime);
        Assert.Equal(1, model.TotalSessions);
    }

    [Fact]
    public void ALockedJournalFileMeansNoJournalThisSessionNotAFailedLaunch()
    {
        var (romPath, _) = LibraryWithRed();
        var library = Path.Combine(root, "library");
        JournalRecorder.Begin(library, romPath, "Pokemon Red", GameSystem.GameBoy, T0).End(T0.AddMinutes(5));
        var store = new JournalStore(library);
        var path = store.PathFor(store.KeyFor(romPath));
        var messages = new List<string>();
        using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            Assert.Null(JournalRecorder.TryBegin(library, romPath, "Pokemon Red", GameSystem.GameBoy, T0.AddHours(1), messages.Add));
        }

        Assert.Contains(messages, m => m.Contains("not recording", StringComparison.Ordinal));
        Assert.Single(store.Read(store.KeyFor(romPath)).Sessions);
        Assert.NotNull(JournalRecorder.TryBegin(library, romPath, "Pokemon Red", GameSystem.GameBoy, T0.AddHours(2)));
    }

    [Fact]
    public void ARecorderThatCannotWriteReportsAndKeepsGoing()
    {
        var (romPath, _) = LibraryWithRed();
        var library = Path.Combine(root, "library");
        var messages = new List<string>();
        var recorder = JournalRecorder.Begin(library, romPath, "Pokemon Red", GameSystem.GameBoy, T0, messages.Add);
        var path = new JournalStore(library).PathFor(new JournalStore(library).KeyFor(romPath));
        using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            recorder.Tick(T0.AddMinutes(1));   // locked: reported, no exception
        }

        Assert.Contains(messages, m => m.StartsWith("journal: could not save", StringComparison.Ordinal));
        recorder.End(T0.AddMinutes(2));        // unlocked again: the next write lands
        Assert.Equal(TimeSpan.FromMinutes(2), new JournalStore(library).Read(new JournalStore(library).KeyFor(romPath)).Sessions.Single().Length);
    }

    [Fact]
    public void TotalsPerGameAndPerDayAddUpAndASessionAcrossMidnightSplits()
    {
        var late = new DateTimeOffset(2026, 9, 30, 23, 30, 0, Offset);   // 30 min on the 30th, 60 min on 1 Oct
        var journal = Game("red", (late, TimeSpan.FromMinutes(90)), (T0, TimeSpan.FromHours(2)));
        var model = JournalView.Build([Input(journal)], T0.AddHours(5));

        var game = model.Games.Single();
        Assert.Equal(TimeSpan.FromMinutes(210), game.SessionTime);
        Assert.Equal(TimeSpan.FromMinutes(210), game.Played);
        Assert.Equal(2, game.Sessions);
        Assert.Equal(late, game.FirstPlayed);
        Assert.Equal(T0.AddHours(2), game.LastPlayed);
        Assert.Equal(TimeSpan.FromMinutes(30), model.PerDay[new DateOnly(2026, 9, 30)]);
        Assert.Equal(TimeSpan.FromMinutes(180), model.PerDay[new DateOnly(2026, 10, 1)]);
        Assert.Equal(TimeSpan.FromMinutes(210), model.TotalPlayed);
    }

    [Fact]
    public void AGamePlayedBeforeTheJournalShowsTheSavesOwnHoursWithNoSessionHistory()
    {
        var save = new SaveSummary("RED", 3, 20, 30, TimeSpan.FromHours(12.5), true);
        var model = JournalView.Build([Input(null, save: save)], T0);
        var game = model.Games.Single();
        Assert.Equal(TimeSpan.FromHours(12.5), game.Played);
        Assert.False(game.HasSessionHistory);
        Assert.Equal(0, game.Sessions);
        Assert.Null(game.FirstPlayed);
        Assert.Equal(3, game.Badges);
        Assert.Empty(model.PerDay);
        Assert.Equal(0, model.CurrentStreak);

        // Sessions recorded after the journal began add to nothing already counted: the larger figure wins.
        var withSessions = Input(Game("red", (T0, TimeSpan.FromHours(1))), save: save);
        var both = JournalView.Build([withSessions], T0.AddHours(3)).Games.Single();
        Assert.Equal(TimeSpan.FromHours(12.5), both.Played);
        Assert.Equal(TimeSpan.FromHours(1), both.SessionTime);
        Assert.True(both.HasSessionHistory);
    }

    [Fact]
    public void StreaksCountConsecutivePlayDaysAndKeepTodayOpen()
    {
        DateOnly D(int day) => new(2026, 10, day);
        // Days 1-3, a gap, days 6-7.
        Assert.Equal((2, 3), JournalView.Streaks([D(1), D(2), D(3), D(6), D(7)], D(7)));
        Assert.Equal((2, 3), JournalView.Streaks([D(1), D(2), D(3), D(6), D(7)], D(8)));    // today not played yet: still alive
        Assert.Equal((0, 3), JournalView.Streaks([D(1), D(2), D(3), D(6), D(7)], D(9)));    // a whole day missed
        Assert.Equal((0, 0), JournalView.Streaks([], D(1)));
        Assert.Equal((1, 1), JournalView.Streaks([D(5), D(5)], D(5)));
    }

    [Fact]
    public void StreaksCrossMidnightFromSessionsInLocalTime()
    {
        // 30 Sep 23:50 to 1 Oct 00:20 touches two days by itself; a 2 Oct session extends the run to three.
        var journal = Game("red",
            (new DateTimeOffset(2026, 9, 30, 23, 50, 0, Offset), TimeSpan.FromMinutes(30)),
            (new DateTimeOffset(2026, 10, 2, 12, 0, 0, Offset), TimeSpan.FromMinutes(5)));
        var model = JournalView.Build([Input(journal)], new DateTimeOffset(2026, 10, 2, 20, 0, 0, Offset));
        Assert.Equal(3, model.CurrentStreak);
        Assert.Equal(3, model.LongestStreak);
        Assert.Equal(3, model.PerDay.Count);
    }

    [Fact]
    public void TimelineMergesFirstPlayedMilestonesAndHallOfFameAcrossGamesInDateOrder()
    {
        var milestones = new MilestoneState { GameId = "red" };
        MilestoneStore.Apply(milestones, [MilestoneIds.FirstBadge], T0.AddDays(1), "live");
        MilestoneStore.Apply(milestones, [MilestoneIds.EliteFour], T0.AddDays(5), "save");
        var model = JournalView.Build(
        [
            Input(Game("red", (T0, TimeSpan.FromHours(1))), milestones, id: "red"),
            Input(Game("crystal", (T0.AddHours(-30), TimeSpan.FromHours(1))), null, id: "crystal"),
        ], T0.AddDays(10));

        Assert.Equal(
            [("crystal", JournalEventKind.FirstPlayed), ("red", JournalEventKind.FirstPlayed), ("red", JournalEventKind.Milestone), ("red", JournalEventKind.HallOfFame)],
            model.Timeline.Select(e => (e.GameId, e.Kind)));
        Assert.Equal(T0.AddDays(5), model.Games.Single(g => g.GameId == "red").HallOfFame);
        Assert.Null(model.Games.Single(g => g.GameId == "crystal").HallOfFame);
    }

    [Fact]
    public void LoadReadsTheLibraryThroughTheImportersLayoutAndKeepsAnOrphanedJournal()
    {
        var (romPath, entry) = LibraryWithRed();
        var library = Path.Combine(root, "library");
        Assert.Contains(Path.DirectorySeparatorChar, entry.LibraryFileName);
        JournalRecorder.Begin(library, romPath, entry.Title, entry.System, T0).End(T0.AddMinutes(30));
        var milestones = new MilestoneStore(library);
        var state = new MilestoneState { GameId = milestones.KeyFor(romPath) };
        MilestoneStore.Apply(state, [MilestoneIds.FirstBadge], T0.AddMinutes(10), "live");
        milestones.Save(state);
        // A game whose ROM left the library still has its journal.
        new JournalStore(library).Save(Game("GameBoy_gone", (T0, TimeSpan.FromMinutes(7))));

        var model = JournalService.Load(library, T0.AddDays(1), readSave: (_, _) => new SaveSummary("RED", 1, 5, 9, TimeSpan.FromMinutes(20), true));
        var red = model.Games.Single(g => g.GameId == new JournalStore(library).KeyFor(romPath));
        Assert.Equal(TimeSpan.FromMinutes(30), red.Played);
        Assert.Equal(1, red.Badges);
        Assert.Contains(model.Timeline, e => e.Kind == JournalEventKind.Milestone && e.GameId == red.GameId);
        Assert.Contains(model.Games, g => g.GameId == "GameBoy_gone" && g.SessionTime == TimeSpan.FromMinutes(7));
        Assert.Equal(2, model.Games.Count);
    }

    [Fact]
    public void LoadOnAnEmptyLibraryIsEmptyNotAnError()
    {
        var model = JournalService.Load(Path.Combine(root, "nothing-here"), T0);
        Assert.Empty(model.Games);
        Assert.Empty(model.Timeline);
        Assert.Equal(TimeSpan.Zero, model.TotalPlayed);
        Assert.Null(model.LastPlayed);
    }

    [Fact]
    public void ACorruptJournalFileIsQuarantinedAndTheGameStartsAFreshOne()
    {
        var (romPath, _) = LibraryWithRed();
        var library = Path.Combine(root, "library");
        var store = new JournalStore(library);
        var key = store.KeyFor(romPath);
        Directory.CreateDirectory(store.FolderPath);
        File.WriteAllText(store.PathFor(key), "{ not json");
        var messages = new List<string>();
        var recorder = JournalRecorder.Begin(library, romPath, "Pokemon Red", GameSystem.GameBoy, T0, messages.Add);
        recorder.End(T0.AddMinutes(1));
        Assert.Single(store.Read(key).Sessions);
        Assert.NotEmpty(messages);
        Assert.NotEmpty(Directory.GetFiles(store.FolderPath, "*.corrupt*"));
    }
}

/// <summary>Task V15-2: the Journal page's text model.</summary>
public class JournalPageTests
{
    private static readonly TimeSpan Offset = TimeSpan.FromHours(10);
    private static readonly DateTimeOffset Now = new(2026, 10, 3, 20, 0, 0, Offset);

    private static JournalGameInput Input(string id, string title, bool hack = false, string? baseTitle = null, JournalGameState? journal = null, MilestoneState? milestones = null, SaveSummary? save = null) =>
        new(id, title, "GameBoy", hack, baseTitle, journal, milestones, save);

    private static JournalGameState Sessions(string id, params (DateTimeOffset Start, TimeSpan Length)[] sessions) => new()
    {
        GameId = id,
        Sessions = [.. sessions.Select(s => new JournalSession { Start = JournalSession.Format(s.Start), End = JournalSession.Format(s.Start + s.Length) })],
    };

    [Fact]
    public void AnEmptyJournalIsOnePlainSentence()
    {
        var page = JournalPage.From(JournalView.Build([], Now), Now);
        Assert.True(page.Empty);
        Assert.Equal(JournalPageModel.EmptyText, page.Headline);
        Assert.Equal([JournalPageModel.EmptyText], page.Lines());

        // A library of games that were never played is just as empty.
        var unplayed = JournalPage.From(JournalView.Build([Input("red", "Pokemon Red")], Now), Now);
        Assert.True(unplayed.Empty);
    }

    [Fact]
    public void HacksGroupUnderTheirBaseGameWithTheirOwnTitle()
    {
        var day1 = new DateTimeOffset(2026, 10, 1, 9, 0, 0, Offset);
        var milestones = new MilestoneState { GameId = "crystal" };
        MilestoneStore.Apply(milestones, [MilestoneIds.EliteFour], day1.AddDays(1), "save");
        var model = JournalView.Build(
        [
            Input("gb/crystal", "Pokemon Crystal Version", journal: Sessions("gb/crystal", (day1, TimeSpan.FromHours(2))), milestones: milestones, save: new SaveSummary("GOLD", 8, 100, 120, TimeSpan.FromHours(30), true)),
            Input("gb/ambrosia", "Pokémon Ambrosia", hack: true, baseTitle: "Pokemon Crystal Version", journal: Sessions("gb/ambrosia", (day1.AddDays(2), TimeSpan.FromMinutes(90)))),
            Input("gb/red", "Pokemon Red Version", journal: Sessions("gb/red", (day1, TimeSpan.FromMinutes(30)))),
            Input("gb/orphan", "Pokemon Orphan Hack", hack: true, baseTitle: null),
        ], Now);
        var page = JournalPage.From(model, Now);

        Assert.False(page.Empty);
        Assert.Equal("32 hours across 3 games", page.Headline);   // 30 h of save time + 1.5 h hack + 0.5 h Red; the unplayed hack is not counted
        Assert.Equal(["Pokemon Crystal Version", "Pokemon Orphan Hack", "Pokemon Red Version"], page.Groups.Select(g => g.Heading));
        var crystal = page.Groups[0].Games;
        Assert.Equal(["Pokemon Crystal Version", "Pokémon Ambrosia (hack)"], crystal.Select(g => g.Label));
        Assert.Equal("30 hours · 1 session · 8 badges · Hall of Fame 2 Oct 2026 · last played 1 Oct 2026", crystal[0].Detail);
        Assert.Equal("1.5 hours · 1 session · last played 3 Oct 2026", crystal[1].Detail);
        Assert.Equal("not played yet · no sessions yet", page.Groups[1].Games[0].Detail);
    }

    [Fact]
    public void ASingleGameNamesItselfOnceAndPlayTimeWithoutSessionsSaysSoPlainly()
    {
        var model = JournalView.Build([Input("red", "Pokemon Red", save: new SaveSummary("RED", 2, 10, 20, TimeSpan.FromMinutes(4), true))], Now);
        var page = JournalPage.From(model, Now);
        Assert.False(page.Groups.Single().ShowHeading);
        Assert.Single(page.Lines(), l => l.Contains("Pokemon Red", StringComparison.Ordinal));
        Assert.Equal("Sessions: not recorded", page.Stats[0]);   // never "0 sessions recorded" beside minutes played

        var withHack = JournalView.Build(
        [
            Input("red", "Pokemon Red", journal: Sessions("red", (new DateTimeOffset(2026, 10, 3, 10, 0, 0, Offset), TimeSpan.FromHours(1)))),
            Input("hack", "Pokemon Red Plus", hack: true, baseTitle: "Pokemon Red"),
        ], Now);
        Assert.True(JournalPage.From(withHack, Now).Groups.Single().ShowHeading);
    }

    [Fact]
    public void AGamePlayedBeforeTheJournalSaysWhereItsHoursCameFrom()
    {
        var model = JournalView.Build([Input("red", "Pokemon Red", save: new SaveSummary("RED", 2, 10, 20, TimeSpan.FromMinutes(95), true))], Now);
        var detail = JournalPage.From(model, Now).Groups.Single().Games.Single().Detail;
        Assert.Equal("1.6 hours · no session history (hours from the save) · 2 badges", detail);
    }

    [Fact]
    public void LastSevenDaysCountsTodayAndSixDaysBackOnly()
    {
        var model = JournalView.Build(
        [
            Input("red", "Pokemon Red", journal: Sessions("red",
                (new DateTimeOffset(2026, 9, 26, 10, 0, 0, Offset), TimeSpan.FromHours(5)),   // 7 days back: outside
                (new DateTimeOffset(2026, 9, 27, 10, 0, 0, Offset), TimeSpan.FromMinutes(90)),   // 6 days back: inside
                (new DateTimeOffset(2026, 10, 3, 10, 0, 0, Offset), TimeSpan.FromMinutes(30)))),
        ], Now);
        Assert.Equal("Last 7 days: 2 hours", JournalPage.From(model, Now).Stats[1]);

        var quiet = JournalView.Build([Input("red", "Pokemon Red", journal: Sessions("red", (new DateTimeOffset(2026, 9, 1, 10, 0, 0, Offset), TimeSpan.FromHours(1))))], Now);
        Assert.Equal("Last 7 days: no play", JournalPage.From(quiet, Now).Stats[1]);
    }

    [Fact]
    public void StatsRecentDaysAndTimelineReadInOrder()
    {
        var model = JournalView.Build(
        [
            Input("red", "Pokemon Red", journal: Sessions("red",
                (new DateTimeOffset(2026, 10, 2, 10, 0, 0, Offset), TimeSpan.FromHours(1)),
                (new DateTimeOffset(2026, 10, 3, 10, 0, 0, Offset), TimeSpan.FromHours(2)))),
        ], Now);
        var page = JournalPage.From(model, Now);

        Assert.Equal("3 hours across 1 game", page.Headline);
        Assert.Equal(["Sessions: 2", "Last 7 days: 3 hours", "Current streak: 2 days", "Longest streak: 2 days", "Last played: 3 Oct 2026"], page.Stats);
        Assert.Equal(JournalPage.RecentDays, page.Days.Count);
        Assert.Equal("Sat 3 Oct", page.Days[^1].Label);
        Assert.Equal("2 hours", page.Days[^1].Hours);
        Assert.Equal(1.0, page.Days[^1].Fraction);
        Assert.Equal(0.5, page.Days[^2].Fraction);
        Assert.Equal("-", page.Days[0].Hours);
        Assert.Equal(["2 Oct 2026 - Pokemon Red: First played"], page.Timeline);
        Assert.Contains("Timeline", page.Lines());
    }

    [Theory]
    [InlineData(0, "0 minutes")]
    [InlineData(20, "under a minute")]
    [InlineData(60, "1 minute")]
    [InlineData(2040, "34 minutes")]
    [InlineData(3600, "1 hour")]
    [InlineData(45000, "12.5 hours")]
    public void DurationsReadAsPlainWords(int seconds, string expected) =>
        Assert.Equal(expected, JournalPage.Duration(TimeSpan.FromSeconds(seconds)));
}
