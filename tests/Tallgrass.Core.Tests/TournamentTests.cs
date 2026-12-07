using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V127-2: the couch tournament bracket, wins table, byes, tie rules and saved state (pure logic).</summary>
public sealed class TournamentTests
{
    private static string[] Names(int n) => [.. Enumerable.Range(1, n).Select(i => "P" + i)];

    private static Tournament Make(int n)
    {
        var result = Tournament.TryCreate(Names(n), out var t);
        Assert.True(result.Ok, result.Message);
        return t!;
    }

    /// <summary>Plays every ready match with the better seed winning; returns how many battles were played.</summary>
    private static int PlayOut(Tournament t)
    {
        var played = 0;
        while (t.NextMatch is { } m)
        {
            var winner = t.Players.First(p => p == m.A || p == m.B);
            Assert.True(t.RecordWin(m.Id, winner).Ok);
            played++;
        }

        return played;
    }

    [Theory]
    [InlineData(3, 2)]
    [InlineData(4, 3)]
    [InlineData(5, 4)]
    [InlineData(6, 5)]
    [InlineData(7, 6)]
    [InlineData(8, 7)]
    public void EveryPlayerCountPlaysOneBattleLessThanThePlayers(int players, int battles)
    {
        var t = Make(players);

        Assert.Equal(battles, PlayOut(t));
        Assert.True(t.IsComplete);
        Assert.Equal("P1", t.Champion);
        Assert.Null(t.NextMatch);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(9)]
    public void OutOfRangeCountsAreRefusedWithAPlainReason(int players)
    {
        var result = Tournament.TryCreate(Names(players), out var t);

        Assert.False(result.Ok);
        Assert.Null(t);
        Assert.Contains("3 to 8", result.Message);
    }

    [Fact]
    public void BlankDuplicateAndTooLongNamesAreRefused()
    {
        Assert.False(Tournament.TryCreate(["A", "B", " "], out _).Ok);
        Assert.Contains("different", Tournament.TryCreate(["A", "B", "a"], out _).Message);
        Assert.False(Tournament.TryCreate(["A", "B", new string('x', 25)], out _).Ok);
    }

    [Fact]
    public void EightPlayersAreSeededSoTheTopSeedsMeetLate()
    {
        var t = Make(8);

        var r1 = t.Rounds[0].Select(m => (m.A, m.B)).ToArray();
        Assert.Equal([("P1", "P8"), ("P4", "P5"), ("P2", "P7"), ("P3", "P6")], r1);
        Assert.Equal(3, t.Rounds.Count);
        Assert.All(t.Rounds[0], m => Assert.Equal(MatchStatus.Ready, m.Status));
        Assert.All(t.Rounds[1], m => Assert.Equal(MatchStatus.Waiting, m.Status));
    }

    [Fact]
    public void ThreePlayersGiveTheTopSeedABye()
    {
        var t = Make(3);

        var first = t.Rounds[0][0];
        Assert.Equal(MatchStatus.Walkover, first.Status);
        Assert.Equal("P1", first.Winner);
        Assert.Equal("R1M2", t.NextMatch!.Id);
        Assert.Equal(("P2", "P3"), (t.NextMatch.A, t.NextMatch.B));
        Assert.Equal("P1", t.Rounds[1][0].A);
    }

    [Fact]
    public void FivePlayersGiveThreeByesAndSkipAHalfBracketRound()
    {
        var t = Make(5);

        Assert.Equal(3, t.Matches.Count(m => m.Status == MatchStatus.Walkover));
        Assert.Equal("R1M2", t.NextMatch!.Id);
        Assert.Equal(MatchStatus.Ready, t.Rounds[1][1].Status);
        Assert.Equal(("P2", "P3"), (t.Rounds[1][1].A, t.Rounds[1][1].B));
    }

    [Fact]
    public void AMatchThatIsNotReadyOrNotYoursIsRefused()
    {
        var t = Make(4);

        Assert.False(t.RecordWin("R2M1", "P1").Ok);
        Assert.False(t.RecordWin("R1M1", "P2").Ok);
        Assert.False(t.RecordWin("R9M9", "P1").Ok);
        Assert.False(t.RecordWin("R1M1", "Nobody").Ok);
        Assert.Equal(0, t.Matches.Count(m => m.Status == MatchStatus.Played));
    }

    [Fact]
    public void WinnerNamesMatchWithoutCaringAboutCase()
    {
        var t = Make(4);

        Assert.True(t.RecordWin("r1m1", "p4").Ok);
        Assert.Equal("P4", t.Rounds[0][0].Winner);
    }

    [Fact]
    public void ADrawKeepsTheMatchReadyAndCountsTheReplay()
    {
        var t = Make(4);

        Assert.True(t.RecordDraw("R1M1").Ok);
        Assert.True(t.RecordDraw("R1M1").Ok);

        Assert.Equal(MatchStatus.Ready, t.Rounds[0][0].Status);
        Assert.Equal(2, t.Rounds[0][0].Draws);
        Assert.Equal("R1M1", t.NextMatch!.Id);
        Assert.False(t.RecordDraw("R2M1").Ok);
    }

    [Fact]
    public void ReplayingTheSameResultChangesNothing()
    {
        var t = Make(4);
        t.RecordWin("R1M1", "P1");
        var before = t.ToState().Events.Count;

        var again = t.RecordWin("R1M1", "P1");

        Assert.True(again.Ok);
        Assert.Contains("nothing changed", again.Message);
        Assert.Equal(before, t.ToState().Events.Count);
    }

    [Fact]
    public void ACorrectionBeforeTheNextRoundIsPlayedMovesTheWinnerOn()
    {
        var t = Make(4);
        t.RecordWin("R1M1", "P1");

        var fix = t.RecordWin("R1M1", "P4");

        Assert.True(fix.Ok, fix.Message);
        Assert.Equal("P4", t.Rounds[1][0].A);
        Assert.Equal(1, t.Standings().First(s => s.Player == "P4").Wins);
        Assert.Equal(0, t.Standings().First(s => s.Player == "P1").Wins);
    }

    [Fact]
    public void ACorrectionThatContradictsALaterResultIsRefusedAndNothingChanges()
    {
        var t = Make(4);
        t.RecordWin("R1M1", "P1");
        t.RecordWin("R1M2", "P2");
        t.RecordWin("R2M1", "P1");

        var fix = t.RecordWin("R1M1", "P4");

        Assert.False(fix.Ok);
        Assert.Equal("P1", t.Champion);
        Assert.Equal("P1", t.Rounds[0][0].Winner);
        Assert.Equal(3, t.ToState().Events.Count);
    }

    [Fact]
    public void AWithdrawnPlayersReadyMatchGoesToTheOpponentAsAWalkover()
    {
        var t = Make(4);

        var result = t.Withdraw("P4");

        Assert.True(result.Ok);
        Assert.Equal(MatchStatus.Walkover, t.Rounds[0][0].Status);
        Assert.Equal("P1", t.Rounds[0][0].Winner);
        Assert.True(t.IsWithdrawn("P4"));
        Assert.Equal(0, t.Standings().First(s => s.Player == "P1").Wins);
        Assert.Equal(1, t.Standings().First(s => s.Player == "P1").Walkovers);
    }

    [Fact]
    public void AWithdrawnPlayerLosesLaterMatchesTheMomentTheyAreSetUp()
    {
        var t = Make(4);
        t.RecordWin("R1M1", "P1");
        t.Withdraw("P2");

        Assert.Equal("P3", t.Rounds[0][1].Winner);
        Assert.Equal(MatchStatus.Ready, t.Rounds[1][0].Status);
        t.Withdraw("P3");

        Assert.True(t.IsComplete);
        Assert.Equal("P1", t.Champion);
    }

    [Fact]
    public void TwoWithdrawalsInTheSameHalfStillLeaveSomeoneToPlayTheFinal()
    {
        var t = Make(4);
        t.Withdraw("P2");

        Assert.Equal("P3", t.Rounds[0][1].Winner);
        Assert.Equal(MatchStatus.Walkover, t.Rounds[0][1].Status);

        t.Withdraw("P3");
        t.RecordWin("R1M1", "P4");

        Assert.Equal("P4", t.Champion);
        Assert.True(t.IsComplete);
    }

    [Fact]
    public void WithdrawingTwiceOrAfterTheEndChangesNothing()
    {
        var t = Make(3);
        Assert.True(t.Withdraw("P3").Ok);
        Assert.Contains("already left", t.Withdraw("P3").Message);
        Assert.False(t.Withdraw("Ghost").Ok);
        Assert.False(t.IsComplete);
        Assert.True(t.Withdraw("P2").Ok);
        Assert.True(t.IsComplete);
        Assert.False(t.Withdraw("P1").Ok);
    }

    [Fact]
    public void TheWinsTableOrdersByRoundReachedThenWinsThenLossesThenSeed()
    {
        var t = Make(8);
        // Upsets: seed 8 and 5 and 7 and 6 win round 1; P8 then beats P5 and loses the final to P7.
        t.RecordWin("R1M1", "P8");
        t.RecordWin("R1M2", "P5");
        t.RecordWin("R1M3", "P7");
        t.RecordWin("R1M4", "P6");
        t.RecordWin("R2M1", "P8");
        t.RecordWin("R2M2", "P7");
        t.RecordWin("R3M1", "P7");

        var table = t.Standings();

        Assert.Equal(["P7", "P8"], table.Take(2).Select(s => s.Player));
        Assert.Equal(3, table[0].Wins);
        Assert.Equal(1, table[1].Place - table[0].Place);
        // Both semi-final losers reached round 2 with 1 win and 1 loss: the better seed (P5) sits above P6.
        Assert.Equal(["P5", "P6"], table.Skip(2).Take(2).Select(s => s.Player));
        // Round-1 losers (0 wins, 1 loss) follow in seed order.
        Assert.Equal(["P1", "P2", "P3", "P4"], table.Skip(4).Select(s => s.Player));
        Assert.Equal(Enumerable.Range(1, 8), table.Select(s => s.Place));
    }

    [Fact]
    public void ByesAndWalkoversAreNeitherWinsNorLosses()
    {
        var t = Make(3);
        PlayOut(t);

        var p1 = t.Standings().First(s => s.Player == "P1");

        Assert.Equal(1, p1.Wins);
        Assert.Equal(1, p1.Walkovers);
        Assert.Equal(0, p1.Losses);
        Assert.Equal(1, p1.Place);
    }

    [Fact]
    public void SavedStateReplaysToTheSameTournament()
    {
        var t = Make(6);
        t.RecordWin("R1M2", "P5");
        t.RecordDraw("R2M1");
        t.Withdraw("P3");

        var back = Tournament.FromState(t.ToState())!;

        Assert.Equal(t.Matches, back.Matches);
        Assert.Equal(t.Standings(), back.Standings());
        Assert.Equal(t.NextMatch, back.NextMatch);
        Assert.True(back.IsWithdrawn("P3"));
    }

    [Fact]
    public void AStateThatDoesNotMakeSenseLoadsAsNothing()
    {
        var bad = Make(4).ToState();
        bad.Events.Add(new TournamentEvent { Kind = TournamentEvent.Win, Match = "R2M1", Player = "P1" });
        var tooFew = new TournamentState { Players = ["A", "B"] };
        var unknown = Make(4).ToState();
        unknown.Events.Add(new TournamentEvent { Kind = "zap" });

        Assert.Null(Tournament.FromState(bad));
        Assert.Null(Tournament.FromState(tooFew));
        Assert.Null(Tournament.FromState(unknown));
        Assert.Null(Tournament.FromState(null));
    }

    [Fact]
    public void AStateWithNullPartsLoadsAsNothingAndDoesNotThrow()
    {
        var nullEvents = new TournamentState { Players = ["A", "B", "C"], Events = null! };
        var nullPlayers = new TournamentState { Players = null!, Events = [] };
        var nullEvent = new TournamentState { Players = ["A", "B", "C"], Events = [null!] };
        var nullFields = new TournamentState
        {
            Players = ["A", "B", "C"],
            Events = [new TournamentEvent { Kind = TournamentEvent.Win, Match = null!, Player = null! }],
        };
        var nullName = new TournamentState { Players = ["A", null!, "C"], Events = [] };

        Assert.Null(Tournament.FromState(nullEvents));
        Assert.Null(Tournament.FromState(nullPlayers));
        Assert.Null(Tournament.FromState(nullEvent));
        Assert.Null(Tournament.FromState(nullFields));
        Assert.Null(Tournament.FromState(nullName));
    }

    [Fact]
    public void AFileWithNullsInsideReadsAsNone()
    {
        var root = Path.Combine(Path.GetTempPath(), "tg-tour-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(root);
            var store = new TournamentStore(root);
            File.WriteAllText(store.FilePath, "{\"Players\":[\"A\",\"B\",\"C\"],\"Events\":null}");

            Assert.Null(store.Read());
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    [Fact]
    public void AWinOnAWalkoverSaysItWasAWalkoverNotThatItCannotBePlayedYet()
    {
        var t = Make(3);

        var result = t.RecordWin("R1M1", "P1");

        Assert.False(result.Ok);
        Assert.Contains("walkover", result.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("cannot be played yet", result.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("R+1M1")]
    [InlineData("R 1M1")]
    [InlineData("R1M+1")]
    [InlineData("R123")]
    [InlineData("RM12")]
    [InlineData("R1M")]
    [InlineData("rrrr")]
    public void AMatchIdWithASignOrSpaceInASavedFileIsNotTakenForAnotherMatch(string id)
    {
        var state = new TournamentState
        {
            Players = ["A", "B", "C", "D"],
            Events = [new TournamentEvent { Kind = TournamentEvent.Win, Match = id, Player = "A" }],
        };

        Assert.Null(Tournament.FromState(state));
    }

    [Fact]
    public void AStateThatIsValidJsonButFailsReplayTellsThePlayer()
    {
        var root = Path.Combine(Path.GetTempPath(), "tg-tour-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(root);
            var store = new TournamentStore(root);
            File.WriteAllText(store.FilePath, "{\"Players\":[\"A\",\"B\",\"C\",\"D\"],\"Events\":[{\"Kind\":\"win\",\"Match\":\"R2M1\",\"Player\":\"A\"}]}");
            var told = new List<string>();

            Assert.Null(store.Read(told.Add));

            Assert.Single(told);
            Assert.Contains("could not be restored", told[0], StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    [Fact]
    public void TheStoreSavesResumesAndEnds()
    {
        var root = Path.Combine(Path.GetTempPath(), "tg-tour-" + Guid.NewGuid().ToString("N"));
        try
        {
            var store = new TournamentStore(root);
            Assert.Null(store.Read());

            var t = Make(5);
            t.RecordWin("R1M2", "P4");
            store.Save(t);
            var resumed = store.Read()!;

            Assert.Equal(t.Matches, resumed.Matches);
            Assert.Equal("P4", resumed.Rounds[0][1].Winner);

            store.End();
            Assert.Null(store.Read());
        }
        finally
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, true);
            }
        }
    }

    [Fact]
    public void ADamagedFileIsMovedAsideAndReadsAsNone()
    {
        var root = Path.Combine(Path.GetTempPath(), "tg-tour-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(root);
            var store = new TournamentStore(root);
            File.WriteAllText(store.FilePath, "{ not json");
            var moved = "";

            Assert.Null(store.Read(p => moved = p));

            Assert.NotEqual("", moved);
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }
}
