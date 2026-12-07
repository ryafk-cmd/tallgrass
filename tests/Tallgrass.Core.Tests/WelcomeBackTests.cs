using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V138-3: the welcome-back recap for a game not opened for a few days.</summary>
public class WelcomeBackTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 12, 9, 0, 0, TimeSpan.FromHours(10));

    private static BattleRecapEntry Battle(DateTimeOffset at, string text) => new() { At = at.ToString("o"), Text = text, Outcome = "Won" };

    private static MilestoneUnlock Unlock(DateTimeOffset at, string id) => new() { Id = id, UnlockedAt = at.ToString("o"), Source = "live" };

    private static WelcomeBackRecap? Build(
        DateTimeOffset? last,
        int days = 3,
        string? place = null,
        BattleRecapEntry[]? battles = null,
        MilestoneUnlock[]? milestones = null,
        NextGoalFacts? goal = null,
        ChallengeState? challenge = null,
        NuzlockeState? nuzlocke = null) =>
        WelcomeBack.Build(Now, last, days, place, battles ?? [], milestones ?? [], goal, challenge, nuzlocke);

    // A hack entry, so no save is read for the place and no gym list is guessed.
    private static LibraryEntry RedEntry() =>
        new(GameSystem.GameBoy, "Pokemon Red", "POKEMON RED", "USA", 1, Path.Combine("GB", "Red.gb"), "00", Now, "Red.gb", IsHack: true);

    private static NextGoalFacts Goal(int owned, NextGoalBadge? next, bool detailed = true) =>
        new("Pokemon Red", owned, 8, detailed, [], next, []);

    [Fact]
    public void PlayedRecentlyOrNeverGivesNothing()
    {
        Assert.Null(Build(Now.AddDays(-2).AddHours(-23), place: "Pewter City"));
        Assert.Null(Build(null, place: "Pewter City"));
    }

    [Fact]
    public void ExactlyTheDaysAwayCounts()
    {
        var recap = Build(Now.AddDays(-3), place: "Pewter City");

        Assert.NotNull(recap);
        Assert.Equal(3, recap.AwayDays);
        Assert.Equal(["Last played 3 days ago.", "You last saved in Pewter City."], recap.Lines().ToArray());
    }

    [Fact]
    public void TheDaysSettingIsHonouredAndKeptInRange()
    {
        Assert.Null(Build(Now.AddDays(-5), days: 7, place: "Pewter City"));
        Assert.NotNull(Build(Now.AddDays(-7), days: 7, place: "Pewter City"));
        Assert.Equal(1, WelcomeBack.NormaliseDays(0));
        Assert.Equal(30, WelcomeBack.NormaliseDays(400));
        Assert.Equal(3, new AppPrefs().WelcomeBackDays);
        Assert.NotNull(Build(Now.AddDays(-1), days: -5, place: "Pewter City")); // below the range counts as one day
    }

    [Fact]
    public void NothingToShowBeyondTheTimeGivesNoRecap()
    {
        Assert.Null(Build(Now.AddDays(-10)));
        Assert.Null(Build(Now.AddDays(-10), place: "  "));
    }

    [Fact]
    public void FewerThanThreeLinesShowsWhatThereIs()
    {
        var recap = Build(Now.AddDays(-4), battles: [Battle(Now.AddDays(-4), "Beat a trainer · 3 of 3 standing")])!;

        Assert.Single(recap.Recent);
        Assert.Equal("Beat a trainer · 3 of 3 standing", recap.Lines().Last());
    }

    [Fact]
    public void ShowsTheNewestThreeLinesOfBattlesAndMilestonesNewestFirst()
    {
        var recap = Build(
            Now.AddDays(-4),
            battles:
            [
                Battle(Now.AddDays(-9), "oldest"),
                Battle(Now.AddDays(-6), "second"),
                Battle(Now.AddDays(-5), "fourth newest"),
            ],
            milestones: [Unlock(Now.AddDays(-4).AddHours(-1), MilestoneIds.FirstBadge)])!;

        Assert.Equal(["Unlocked: " + MilestoneIds.TitleOf(MilestoneIds.FirstBadge), "fourth newest", "second"], recap.Recent.Select(l => l.Text).ToArray());
    }

    [Fact]
    public void LinesWithABadTimestampOrNoTextAreSkipped()
    {
        var recap = Build(
            Now.AddDays(-4),
            battles:
            [
                new BattleRecapEntry { At = "nope", Text = "bad time" },
                new BattleRecapEntry { At = Now.AddDays(-5).ToString("o"), Text = "" },
                Battle(Now.AddDays(-5), "good"),
            ])!;

        Assert.Equal(["good"], recap.Recent.Select(l => l.Text).ToArray());
    }

    [Fact]
    public void TheGoalLineNamesTheNextGymOrSaysAllBadgesOrCountsForGamesWithoutAList()
    {
        var gym = new NextGoalBadge("Boulder Badge", "Pewter City", false);

        Assert.Equal("Next gym: Pewter City (Boulder Badge).", WelcomeBack.GoalLine(Goal(0, gym)));
        Assert.Equal("All 8 badges earned.", WelcomeBack.GoalLine(Goal(8, null)));
        Assert.Equal("3 of 8 badges so far.", WelcomeBack.GoalLine(Goal(3, null, detailed: false)));
        Assert.Null(WelcomeBack.GoalLine(null));
        Assert.Equal("Next gym: Pewter City (Boulder Badge).", Build(Now.AddDays(-4), goal: Goal(0, gym))!.Goal);
    }

    [Fact]
    public void TheRunLineShowsAnActiveChallengeAndNuzlockeAndNothingWhenOffOrAbsent()
    {
        var mono = new ChallengeState { Mode = ChallengeSetting.Monotype, TypeName = "Fire" };
        var small = new ChallengeState { Mode = ChallengeSetting.SmallTeam, TeamLimit = 4 };
        var noEvo = new ChallengeState { Mode = ChallengeSetting.NoEvolutions };
        var run = new NuzlockeState { Mons = [new NuzlockeMon { Alive = true }, new NuzlockeMon { Alive = true }, new NuzlockeMon { Alive = false }] };

        Assert.Equal("Challenge: Monotype (Fire).", WelcomeBack.RunLine(mono, null));
        Assert.Equal("Challenge: Small team (up to 4).", WelcomeBack.RunLine(small, null));
        Assert.Equal("Challenge: No evolutions.", WelcomeBack.RunLine(noEvo, null));
        Assert.Equal("Nuzlocke: 2 alive, 1 fallen.", WelcomeBack.RunLine(null, run));
        Assert.Equal("Challenge: Monotype (Fire) · Nuzlocke: 2 alive, 1 fallen.", WelcomeBack.RunLine(mono, run));
        Assert.Equal("Nuzlocke: run ended.", WelcomeBack.RunLine(null, new NuzlockeState { Failed = true }));
        Assert.Null(WelcomeBack.RunLine(new ChallengeState { Mode = ChallengeSetting.Monotype, Active = false }, new NuzlockeState { Active = false }));
        Assert.Null(WelcomeBack.RunLine(null, null));
    }

    [Fact]
    public void ForReadsTheStoresOfARealLibraryGame()
    {
        var library = Directory.CreateTempSubdirectory("tallgrass-welcome-").FullName;
        var rom = Path.Combine(library, "GB", "Red.gb");
        var entry = RedEntry();
        var journal = new JournalStore(library);
        journal.Save(new JournalGameState
        {
            GameId = journal.KeyFor(rom),
            Sessions = [new JournalSession { Start = JournalSession.Format(Now.AddDays(-5)), End = JournalSession.Format(Now.AddDays(-5).AddHours(1)) }],
        });
        new BattleRecapStore(library).Add(rom, "Pokemon Red", new BattleRecap(BattleKind.Trainer, null, BattleOutcome.Won, 3, 3, []), Now.AddDays(-5));
        var challenges = new ChallengeStore(library);
        challenges.Save(new ChallengeState { GameId = "gb-red-Red", Mode = ChallengeSetting.SmallTeam, TeamLimit = 3 });

        var recap = WelcomeBack.For(library, entry, Now)!;

        Assert.Equal(4, recap.AwayDays); // five days ago minus the one hour the session ran
        Assert.Equal(["Beat a trainer · 3 of 3 standing"], recap.Recent.Select(l => l.Text).ToArray());
        Assert.Equal("Challenge: Small team (up to 3).", recap.Run);
        Assert.Null(recap.Place); // a hack names no place
        Assert.Null(WelcomeBack.For(library, entry, Now.AddDays(-4)));
    }

    [Fact]
    public void ForWithADamagedJournalGivesNothingInsteadOfThrowing()
    {
        var library = Directory.CreateTempSubdirectory("tallgrass-welcome-").FullName;
        var rom = Path.Combine(library, "GB", "Red.gb");
        var entry = RedEntry();
        var journal = new JournalStore(library);
        Directory.CreateDirectory(journal.FolderPath);
        File.WriteAllText(journal.PathFor(journal.KeyFor(rom)), "{ not json");

        Assert.Null(WelcomeBack.For(library, entry, Now));
    }
}
