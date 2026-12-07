using System.Text;
using PKHeX.Core;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V16-2: LinkSession's refusals, backups and crash handling, with a fake link player. Libraries are built
/// through LibraryImporter's real layout (VaultTests.Import); a "readable" save here is one that starts with "SAVE".</summary>
public class LinkSessionTests : IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory("tallgrass-link-").FullName;

    public void Dispose()
    {
        Directory.Delete(root, recursive: true);
        GC.SuppressFinalize(this);
    }

    private static bool Readable(string path) => File.Exists(path) && File.ReadAllText(path).StartsWith("SAVE", StringComparison.Ordinal);

    /// <summary>A fake player: runs until closed or killed; "while running" it may write to the saves.</summary>
    private sealed class FakeProcess : ILinkProcess
    {
        public bool HasExited { get; private set; }

        public int ExitCode { get; private set; }

        public bool IgnoreClose { get; init; }

        public Action? OnClose { get; init; }

        public bool Killed { get; private set; }

        public void Exit(int code)
        {
            HasExited = true;
            ExitCode = code;
        }

        public bool WaitForExit(TimeSpan timeout) => HasExited;

        public bool NoWindow { get; init; }

        public bool RequestClose()
        {
            if (NoWindow)
            {
                return false;
            }

            if (!IgnoreClose)
            {
                OnClose?.Invoke();
                Exit(0);
            }

            return true;
        }

        public void Kill()
        {
            Killed = true;
            Exit(-1);
        }

        public void Dispose()
        {
        }
    }

    private (LinkGame A, LinkGame B) TwoGames()
    {
        var a = new LinkGame(VaultTests.Import(root, "LINK RED"), GameSystem.GameBoy);
        var b = new LinkGame(VaultTests.Import(root, "LINK YELLOW"), GameSystem.GameBoyColor);
        File.WriteAllText(a.SavePath, "SAVE red before");
        File.WriteAllText(b.SavePath, "SAVE yellow before");
        return (a, b);
    }

    [Fact]
    public void StartBacksUpBothSavesBeforeThePlayerStarts()
    {
        var (a, b) = TwoGames();
        var startedWith = new List<string>();
        var session = new LinkSession(a, b, (x, y, plan) =>
        {
            // By the time the player starts, both saves are already in their save history.
            foreach (var g in new[] { x, y })
            {
                Assert.Single(new SaveHistory(LibrarySavePaths.HistoryFolder(g.RomPath)).ListVersions());
            }

            startedWith.Add(plan.CoreFileName!);
            return new FakeProcess();
        }, isRunning: _ => false, saveReadable: Readable);

        Assert.Null(session.Start());
        Assert.Equal([LinkRoute.SameBoyFileName], startedWith);
        Assert.True(session.IsRunning);
    }

    [Fact]
    public void StopClosesNormallyReportsFinishedWithBackups()
    {
        var (a, b) = TwoGames();
        var process = new FakeProcess { OnClose = () => File.WriteAllText(a.SavePath, "SAVE red after a trade") };
        var session = new LinkSession(a, b, (_, _, _) => process, _ => false, Readable);
        session.Start();
        var result = session.Stop(TimeSpan.FromSeconds(1));
        Assert.Equal(LinkOutcome.Finished, result.Outcome);
        Assert.Equal(2, result.Saves.Count);
        Assert.All(result.Saves, s => Assert.NotNull(s.BackupFileName));
        Assert.Equal("SAVE red after a trade", File.ReadAllText(a.SavePath)); // a normal end keeps the new save
        Assert.False(process.Killed);
    }

    [Fact]
    public void CrashWithReadableSavesLeavesThemAlone()
    {
        var (a, b) = TwoGames();
        var process = new FakeProcess();
        var session = new LinkSession(a, b, (_, _, _) => process, _ => false, Readable);
        session.Start();
        File.WriteAllText(b.SavePath, "SAVE yellow saved in game during the link");
        process.Exit(unchecked((int)0xC0000005)); // access violation in a core
        var result = session.WaitForEnd(TimeSpan.Zero)!;
        Assert.Equal(LinkOutcome.Crashed, result.Outcome);
        Assert.All(result.Saves, s => Assert.False(s.Restored));
        Assert.Equal("SAVE yellow saved in game during the link", File.ReadAllText(b.SavePath));
        Assert.Contains("valid checksums", result.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void CrashWithAnUnreadableSavePutsTheBackupBackAndKeepsTheBadFileInHistory()
    {
        var (a, b) = TwoGames();
        var process = new FakeProcess();
        var session = new LinkSession(a, b, (_, _, _) => process, _ => false, Readable);
        session.Start();
        File.WriteAllBytes(a.SavePath, Encoding.ASCII.GetBytes("\0\0garbage"));
        process.Exit(3);
        var result = session.WaitForEnd(TimeSpan.Zero)!;
        Assert.Equal(LinkOutcome.Crashed, result.Outcome);
        Assert.True(result.Saves.Single(s => s.RomPath == a.RomPath).Restored);
        Assert.False(result.Saves.Single(s => s.RomPath == b.RomPath).Restored);
        Assert.Equal("SAVE red before", File.ReadAllText(a.SavePath));
        Assert.Equal(2, new SaveHistory(LibrarySavePaths.HistoryFolder(a.RomPath)).ListVersions().Count);
    }

    [Fact]
    public void TwoEntriesThatShareOneSaveFileAreRefusedAndNothingIsWritten()
    {
        // Red.gb and Red.zip in one system folder both map to Red.sav (V16-6 M1).
        var folder = Path.Combine(root, "library", "GB");
        Directory.CreateDirectory(folder);
        var gb = Path.Combine(folder, "Red.gb");
        var zip = Path.Combine(folder, "Red.zip");
        File.WriteAllText(gb, "rom");
        File.WriteAllText(zip, "rom");
        File.WriteAllText(Path.Combine(folder, "Red.sav"), "SAVE shared");
        var started = false;
        var session = new LinkSession(new LinkGame(gb, GameSystem.GameBoy), new LinkGame(zip, GameSystem.GameBoy), (_, _, _) => { started = true; return new FakeProcess(); }, _ => false, Readable);

        var result = session.Start();

        Assert.NotNull(result);
        Assert.Equal(LinkOutcome.Refused, result.Outcome);
        Assert.Contains("share one save file", result.Message, StringComparison.Ordinal);
        Assert.False(started);
        Assert.False(Directory.Exists(Path.Combine(folder, "Red.history")));
    }

    [Fact]
    public void ASaveThatFailsItsChecksumAfterANormalEndIsPutBack()
    {
        var (a, b) = TwoGames();
        var process = new FakeProcess { OnClose = () => File.WriteAllBytes(a.SavePath, Encoding.ASCII.GetBytes("\0\0half a save")) };
        var session = new LinkSession(a, b, (_, _, _) => process, _ => false, Readable);
        session.Start();

        var result = session.Stop(TimeSpan.FromSeconds(1));

        Assert.Equal(LinkOutcome.Finished, result.Outcome);
        Assert.True(result.Saves.Single(s => s.RomPath == a.RomPath).Restored);
        Assert.Equal("SAVE red before", File.ReadAllText(a.SavePath));
        Assert.Contains("did not pass its checksum", result.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void StopPlayerIgnoringCloseIsKilledAndSavesChecked()
    {
        var (a, b) = TwoGames();
        var process = new FakeProcess { IgnoreClose = true };
        var session = new LinkSession(a, b, (_, _, _) => process, _ => false, Readable);
        session.Start();
        var result = session.Stop(TimeSpan.FromMilliseconds(10));
        Assert.True(process.Killed);
        Assert.Equal(LinkOutcome.Crashed, result.Outcome);
        Assert.Equal("SAVE red before", File.ReadAllText(a.SavePath));
        Assert.Same(result, session.Stop(TimeSpan.Zero)); // ending twice gives the same result
    }

    [Fact]
    public void AbortKillsWithoutAskingAndChecksSaves()
    {
        var (a, b) = TwoGames();
        var asked = false;
        var process = new FakeProcess { OnClose = () => asked = true };
        var session = new LinkSession(a, b, (_, _, _) => process, _ => false, Readable);
        session.Start();
        var result = session.Abort();
        Assert.True(process.Killed);
        Assert.False(asked);
        Assert.Equal(LinkOutcome.Crashed, result.Outcome);
        Assert.All(result.Saves, s => Assert.Equal("intact", s.Note));
    }

    [Fact]
    public void RefusesWhenAGameIsOpenAndWritesNothing()
    {
        var (a, b) = TwoGames();
        var started = false;
        var session = new LinkSession(a, b, (_, _, _) => { started = true; return new FakeProcess(); }, isRunning: p => p == b.RomPath, saveReadable: Readable);
        var result = session.Start();
        Assert.Equal(LinkOutcome.Refused, result!.Outcome);
        Assert.Contains("open in a game window", result.Message, StringComparison.Ordinal);
        Assert.False(started);
        Assert.Empty(new SaveHistory(LibrarySavePaths.HistoryFolder(a.RomPath)).ListVersions());
    }

    [Fact]
    public void RefusesTheSameGameTwiceAndPairsThatCannotLink()
    {
        var (a, _) = TwoGames();
        var same = new LinkSession(a, a with { }, (_, _, _) => new FakeProcess(), _ => false, Readable);
        Assert.Contains("two different games", same.Start()!.Message, StringComparison.Ordinal);

        var gba = new LinkGame(a.RomPath, GameSystem.GameBoyAdvance);
        var mixed = new LinkSession(a, gba with { RomPath = VaultTests.Import(root, "LINK OTHER") }, (_, _, _) => new FakeProcess(), _ => false, Readable);
        var result = mixed.Start()!;
        Assert.Equal(LinkOutcome.Refused, result.Outcome);
        Assert.Contains("different link cables", result.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void StopBeforeThePlayerHasAWindowKillsItAtOnceInsteadOfWaitingOutTheGrace()
    {
        var (a, b) = TwoGames();
        var process = new FakeProcess { NoWindow = true };
        var session = new LinkSession(a, b, (_, _, _) => process, _ => false, Readable);
        session.Start();

        var result = session.Stop(TimeSpan.FromMinutes(5)); // a real wait here would hang the test

        Assert.True(process.Killed);
        Assert.Equal(LinkOutcome.Crashed, result.Outcome);
        Assert.Contains("stopped before it could close", result.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ASaveThatDoesNotReadIsRefusedBeforeAnythingIsBackedUpOrStarted()
    {
        var (a, b) = TwoGames();
        File.WriteAllBytes(b.SavePath, Encoding.ASCII.GetBytes("\0\0garbage"));
        var started = false;
        var session = new LinkSession(a, b, (_, _, _) => { started = true; return new FakeProcess(); }, _ => false, Readable);

        var result = session.Start();

        Assert.NotNull(result);
        Assert.Equal(LinkOutcome.Refused, result.Outcome);
        Assert.Contains("LINK_YELLOW", result.Message.Replace(' ', '_'), StringComparison.OrdinalIgnoreCase);
        Assert.Contains("does not read as a valid save", result.Message, StringComparison.Ordinal);
        Assert.False(started);
        Assert.Empty(new SaveHistory(LibrarySavePaths.HistoryFolder(a.RomPath)).ListVersions());
        Assert.Equal("\0\0garbage", File.ReadAllText(b.SavePath));
    }

    [Fact]
    public void NoSaveYetStartsWithoutABackup()
    {
        var (a, b) = TwoGames();
        File.Delete(b.SavePath);
        var process = new FakeProcess();
        var session = new LinkSession(a, b, (_, _, _) => process, _ => false, Readable);
        Assert.Null(session.Start());
        process.Exit(0);
        var result = session.WaitForEnd(TimeSpan.Zero)!;
        Assert.Equal(LinkOutcome.Finished, result.Outcome);
        Assert.Null(result.Saves.Single(s => s.RomPath == b.RomPath).BackupFileName);
    }

    [Fact]
    public void PlayerArgumentsNameBothGames()
    {
        var (a, b) = TwoGames();
        Assert.Equal(["--link-play", a.RomPath, b.RomPath], LinkSession.PlayerArguments(a, b));
    }
}
