using Avalonia.Controls;
using Avalonia.LogicalTree;
using Tallgrass.Core;
using Xunit;
using static Tallgrass.App.Tests.MainWindowSupport;
using static Tallgrass.App.Tests.VaultViewSupport;
using static Tallgrass.App.Tests.MainWindowQaPicturesSupport;

namespace Tallgrass.App.Tests;

/// <summary>Task V127-3: the Couch tournament page (inside the Link Room since V200-14 step 2.6) and its Link Room button. Runs on the shared headless session.</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed partial class MainWindowTournamentTests : HeadlessTestBase
{
    /// <summary>V127-4: the last round is "Final" (it read "Semifinals" before), and the bracket draws one elbow per later-round match.</summary>
    [Theory]
    [InlineData(3, "Semifinals,Final")]
    [InlineData(4, "Semifinals,Final")]
    [InlineData(5, "Quarterfinals,Semifinals,Final")]
    [InlineData(8, "Quarterfinals,Semifinals,Final")]
    public void BracketRoundsAreNamedFromTheFinalBackwards(int players, string expected)
    {
        Assert.True(Tournament.TryCreate(Enumerable.Range(1, players).Select(n => "P" + n), out var cup).Ok);
        var names = string.Join(',', Enumerable.Range(0, cup!.Rounds.Count).Select(r => TournamentView.RoundName(cup, r)));
        Assert.Equal(expected, names);
    }

    [Fact]
    public async Task TheCouchTournamentPageWalksAFourPlayerBracketAndResumesAfterTheWindowCloses()
    {
        await Session.Dispatch(() =>
        {
            var library = NewLibraryWithOneRedGame();
            new AppPrefsStore(library).Choose(PlayStyle.Comfortable, "");
            var window = new MainWindow(library, _ => { });
            window.Show();
            window.GoTo(AppPage.LinkRoom); // V200-14 step 2.6: the tournament lives inside the Link Room
            var setUp = window.GetLogicalDescendants().OfType<Button>().Single(b => b.Name == "LinkRoomTournamentButton");
            Assert.True(setUp.IsEffectivelyVisible);
            setUp.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            Assert.Equal(AppPage.Tournament, window.CurrentPage);
            var page = window.TournamentPage!;
            Assert.Null(page.Current);

            page.SetNames("Ann", "Ben");
            page.Start(); // two players: refused in one plain line, nothing saved
            Assert.True(page.StatusIsProblem);
            Assert.Null(page.Current);
            Assert.False(File.Exists(new TournamentStore(library).FilePath));

            page.SetNames("Ann", "Ben", "Cy", "Di");
            page.Start();
            Assert.False(page.StatusIsProblem);
            var cup = page.Current!;
            Assert.Equal(4, cup.Players.Count);
            Assert.True(File.Exists(new TournamentStore(library).FilePath));
            Assert.NotNull(page.Find("TournamentWinA"));

            var first = cup.NextMatch!;
            page.Win(sideA: true);
            Assert.Equal(first.A, cup.Matches.First(m => m.Id == first.Id).Winner);
            var second = cup.NextMatch!;
            Assert.NotEqual(first.Id, second.Id);
            page.Draw(); // a level battle decides nothing; the match comes back with one draw
            Assert.Equal(second.Id, cup.NextMatch!.Id);
            Assert.Equal(1, cup.NextMatch!.Draws);
            Assert.Contains(page.Texts, t => t.Contains("level", StringComparison.OrdinalIgnoreCase));
            page.Win(sideA: false);
            Assert.Equal(second.B, cup.Matches.First(m => m.Id == second.Id).Winner);

            // Close the window mid-tournament: a new page reads tournament.json and offers the final.
            window.Close();
            var again = new MainWindow(library, _ => { });
            again.Show();
            again.GoTo(AppPage.Tournament);
            var resumed = again.TournamentPage!.Current!;
            Assert.NotNull(resumed);
            var final = resumed.NextMatch!;
            Assert.Equal(2, new[] { final.A, final.B }.Count(n => n == first.A || n == second.B));
            again.TournamentPage.Win(sideA: true);
            Assert.True(resumed.IsComplete);
            Assert.Equal(final.A, resumed.Champion);
            Assert.Contains("CHAMPION", again.TournamentPage.Texts);
            Assert.Equal(1, resumed.Standings()[0].Place);

            again.TournamentPage.End(); // first press only arms
            Assert.NotNull(again.TournamentPage.Current);
            again.TournamentPage.End();
            Assert.Null(again.TournamentPage.Current);
            Assert.False(File.Exists(new TournamentStore(library).FilePath));
            again.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    /// <summary>V128-1: a player who already lost a match is out; the wins table offers Withdraw only to players still in.</summary>
    [Fact]
    public async Task WithdrawIsNotOfferedToAPlayerWhoHasAlreadyLost()
    {
        await Session.Dispatch(() =>
        {
            var library = NewLibraryWithOneRedGame();
            new AppPrefsStore(library).Choose(PlayStyle.Comfortable, "");
            var window = new MainWindow(library, _ => { });
            window.Show();
            window.GoTo(AppPage.Tournament);
            var page = window.TournamentPage!;
            page.SetNames("Ann", "Ben", "Cy", "Di");
            page.Start();
            var match = page.Current!.NextMatch!;
            var loser = match.B!;
            page.Win(sideA: true);

            var seed = page.Current.Players.ToList().IndexOf(loser) + 1;
            Assert.Null(page.Find("TournamentWithdraw" + seed));
            var winner = page.Current.Players.ToList().IndexOf(match.A!) + 1;
            Assert.NotNull(page.Find("TournamentWithdraw" + winner));
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task ALostPlayerWithdrawsInTwoStepsAndClassicPlayersSeeNoTournamentPage()
    {
        await Session.Dispatch(() =>
        {
            var library = NewLibraryWithOneRedGame();
            new AppPrefsStore(library).Choose(PlayStyle.Comfortable, "");
            var window = new MainWindow(library, _ => { });
            window.Show();
            window.GoTo(AppPage.Tournament);
            var page = window.TournamentPage!;
            page.SetNames("Ann", "Ben", "Cy", "Di", "Ed");
            page.Start();
            Assert.Equal(5, page.Current!.Players.Count);
            page.Withdraw("Ed"); // first press only arms
            Assert.False(page.Current!.IsWithdrawn("Ed"));
            page.Withdraw("Ed");
            Assert.True(page.Current!.IsWithdrawn("Ed"));
            Assert.Contains(page.Texts, t => t.Contains("(withdrew)", StringComparison.Ordinal));
            window.Close();

            var classicLibrary = NewLibraryWithOneRedGame();
            new AppPrefsStore(classicLibrary).Choose(PlayStyle.Classic, "");
            var classic = new MainWindow(classicLibrary, _ => { });
            classic.Show();
            classic.GoTo(AppPage.LinkRoom);
            Assert.DoesNotContain(classic.GetLogicalDescendants().OfType<Button>(), b => b.Name == "LinkRoomTournamentButton");
            classic.GoTo(AppPage.Tournament); // a stale link or quick jump lands on Home
            Assert.Equal(AppPage.Home, classic.CurrentPage);
            classic.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task TheLinkRoomOffersTheTournamentPageOnlyWhenTheCallerAllowsIt()
    {
        await Session.Dispatch(() =>
        {
            var (library, _, _) = Scratch();
            var opened = 0;
            var entries = new LibraryImporter(library).ReadManifest().Select(e => e with { Generation = 1 }).ToList();
            Func<LinkGame, LinkGame, LinkPlan, ILinkProcess> none = (_, _, _) => throw new InvalidOperationException();
            var without = new LinkRoomView(library, entries, none);
            Assert.DoesNotContain(without.GetLogicalDescendants().OfType<Button>(), b => b.Name == "LinkRoomTournamentButton");
            var with = new LinkRoomView(library, entries, none, openTournament: () => opened++);
            var button = with.GetLogicalDescendants().OfType<Button>().Single(b => b.Name == "LinkRoomTournamentButton");
            button.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            Assert.Equal(1, opened);
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    /// <summary>V127-5 (review item 3): pictures of the Tools hub with the Couch tournament card and of the Link Room with its tournament button; runs only when TALLGRASS_V127_5_PICS names the output folder.</summary>
    [Fact]
    public async Task ToolsHubAndLinkRoomPicturesForTheDesignCheck()
    {
        var outDir = Environment.GetEnvironmentVariable("TALLGRASS_V127_5_PICS");
        if (string.IsNullOrEmpty(outDir))
        {
            return;
        }

        Directory.CreateDirectory(outDir);
        await Session.Dispatch(() =>
        {
            foreach (var theme in new[] { ThemeChoice.Dark, ThemeChoice.Light })
            {
                foreach (var (width, height) in new[] { (1500, 1000), (1100, 900) })
                {
                    var tag = $"{width}-{theme.ToString().ToLowerInvariant()}";
                    foreach (var (page, name) in new[] { (AppPage.LinkRoom, "linkroom") })
                    {
                        var library = QaSampleLibrary(theme);
                        new AppPrefsStore(library).Save(AppPrefs.For(PlayStyle.Comfortable, "1.7.0") with { Theme = theme });
                        var window = new MainWindow(library, _ => { }) { Width = width, Height = height };
                        window.FreezeClockForTest("9:41 AM");
                        window.Show();
                        window.GoTo(page);
                        SaveQaFrame(window, Path.Combine(outDir, $"{name}-{tag}.png"));
                        window.Close();
                    }
                }
            }

            Ui.ApplyTheme(Avalonia.Application.Current!, ThemeChoice.Dark);
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    /// <summary>Pictures of the page (set up, mid-bracket, finished) in both themes at both widths; they go to artifacts/V127-5/after-tournament (V127-4 bracket pictures are in artifacts/V127-4/after, V127-3's first set is in artifacts/V127-3/after).</summary>
    [Fact]
    [Trait("Suite", "QaVisual")]
    public async Task TheCouchTournamentPageIsDrawnInBothThemesAtBothWidths()
    {
        var outDir = Directory.CreateDirectory(Path.Combine(QaOutDir(), "..", "..", "artifacts", "V127-5", "after-tournament")).FullName;
        string[] states = ["setup", "bracket", "done"];
        await Session.Dispatch(() =>
        {
            foreach (var theme in new[] { ThemeChoice.Dark, ThemeChoice.Light })
            {
                foreach (var (width, height) in new[] { (1500, 1000), (1100, 900) })
                {
                    var tag = $"{width}-{theme.ToString().ToLowerInvariant()}";
                    foreach (var state in states)
                    {
                        var library = QaSampleLibrary(theme);
                        new AppPrefsStore(library).Save(AppPrefs.For(PlayStyle.Comfortable, "1.7.0") with { Theme = theme });
                        var window = new MainWindow(library, _ => { }) { Width = width, Height = height };
                        window.FreezeClockForTest("9:41 AM");
                        window.Show();
                        window.GoTo(AppPage.Tournament);
                        var page = window.TournamentPage!;
                        if (state != "setup")
                        {
                            page.SetNames("Ann", "Benedict", "Cy", "Dionysius-Alexander", "Ed", "Fran", "Gus");
                            page.Start();
                            page.Win(sideA: true);
                            page.Win(sideA: false);
                            page.Draw();
                        }

                        if (state == "done")
                        {
                            while (!page.Current!.IsComplete)
                            {
                                page.Win(sideA: true);
                            }
                        }

                        SaveQaFrame(window, Path.Combine(outDir, $"tournament-{state}-{tag}.png"));
                        window.Close();
                    }
                }
            }

            Ui.ApplyTheme(Avalonia.Application.Current!, ThemeChoice.Dark);
            return Task.CompletedTask;
        }, CancellationToken.None);
    }
}
