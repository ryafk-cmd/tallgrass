using System.Net;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V122-6: the status lines both processes share, which games may go over Wi-Fi, the LAN address pick, and
/// LinkWireSession's refusals, backup and state changes with a fake Player.</summary>
public class LinkWireSessionTests : IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory("tallgrass-wire-").FullName;

    public void Dispose()
    {
        Directory.Delete(root, recursive: true);
        GC.SuppressFinalize(this);
    }

    private sealed class FakeProcess : ILinkWireProcess
    {
        public event Action<string>? Line;

        public event Action? Exited;

        public bool HasExited { get; private set; }

        public int ExitCode { get; private set; }

        public List<string> Codes { get; } = [];

        public bool Killed { get; private set; }

        public bool Closed { get; private set; }

        public void SendCode(string code) => Codes.Add(code);

        public bool RequestClose()
        {
            Closed = true;
            Exit(0);
            return true;
        }

        public void Kill()
        {
            Killed = true;
            Exit(-1);
        }

        public void Print(string line) => Line?.Invoke(line);

        public void Exit(int code)
        {
            HasExited = true;
            ExitCode = code;
            Exited?.Invoke();
        }

        public void Dispose()
        {
        }
    }

    private LinkGame Game(GameSystem system = GameSystem.GameBoyAdvance, bool withSave = true)
    {
        var rom = Path.Combine(root, "Emerald.gba");
        File.WriteAllText(rom, "ROM");
        if (withSave)
        {
            File.WriteAllText(LibrarySavePaths.BatterySavePath(rom), "SAVE before");
        }

        return new LinkGame(rom, system, 3);
    }

    private static (LinkWireSession Session, FakeProcess Process, List<IReadOnlyList<string>> Starts) Session(LinkGame game, bool running = false)
    {
        var process = new FakeProcess();
        var starts = new List<IReadOnlyList<string>>();
        var session = new LinkWireSession(game, args =>
        {
            starts.Add(args);
            return process;
        }, _ => running);
        return (session, process, starts);
    }

    [Fact]
    public void StatusLinesRoundTrip()
    {
        var waiting = LinkWireLines.Parse(LinkWireLines.Waiting(new IPEndPoint(IPAddress.Parse("192.168.1.20"), 51234)));
        Assert.Equal(LinkWireState.Waiting, waiting!.State);
        Assert.Equal("192.168.1.20", waiting.Address);
        Assert.Equal(51234, waiting.Port);

        var connected = LinkWireLines.Parse(LinkWireLines.Connected("192.168.1.30"));
        Assert.Equal(LinkWireState.Connected, connected!.State);
        Assert.Contains("192.168.1.30", connected.Text, StringComparison.Ordinal);

        var lost = LinkWireLines.Parse(LinkWireLines.Lost("The other PC went away.\r\nSecond line"));
        Assert.Equal(LinkWireState.Lost, lost!.State);
        Assert.Equal("The other PC went away. Second line", lost.Text);

        var refused = LinkWireLines.Parse(LinkWireLines.Refused(LinkWireProblem.WrongCode, "The code did not match."));
        Assert.Equal(LinkWireState.Refused, refused!.State);
        Assert.Equal("The code did not match.", refused.Text);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("core loaded")]
    [InlineData("wire: waiting nowhere 12")]
    [InlineData("wire: waiting 192.168.1.2")]
    [InlineData("wire: dancing")]
    public void OtherOutputIsNotAStatus(string? line) => Assert.Null(LinkWireLines.Parse(line));

    [Theory]
    [InlineData(GameSystem.GameBoy)]
    [InlineData(GameSystem.GameBoyColor)]
    [InlineData(GameSystem.NintendoDS)]
    [InlineData(GameSystem.Nintendo3DS)]
    public void OnlyGameBoyAdvanceGoesOverWifi(GameSystem system)
    {
        Assert.Null(LinkWireGame.Refusal(GameSystem.GameBoyAdvance));
        Assert.Equal(LinkWireGame.NotYet, LinkWireGame.Refusal(system));
    }

    [Fact]
    public void SameSystemAndGenerationAreOneFamily()
    {
        Assert.Equal(LinkWireGame.Family(GameSystem.GameBoyAdvance, 3), LinkWireGame.Family(GameSystem.GameBoyAdvance, 3));
        Assert.NotEqual(LinkWireGame.Family(GameSystem.GameBoyAdvance, 3), LinkWireGame.Family(GameSystem.NintendoDS, 3));
        Assert.NotEqual(LinkWireGame.Family(GameSystem.GameBoyAdvance, 3), LinkWireGame.Family(GameSystem.GameBoyAdvance, 4));
    }

    [Fact]
    public void PickPrefersTheRouterAdapterAndSkipsPublicAndLoopback()
    {
        var picked = LanHost.Pick(
        [
            (IPAddress.Loopback, true),
            (IPAddress.Parse("8.8.8.8"), true),
            (IPAddress.Parse("172.20.0.5"), false),
            (IPAddress.Parse("192.168.1.20"), true),
            (IPAddress.IPv6Loopback, true),
        ]);
        Assert.Equal(IPAddress.Parse("192.168.1.20"), picked);

        Assert.Equal(IPAddress.Parse("172.20.0.5"), LanHost.Pick([(IPAddress.Parse("172.20.0.5"), false), (IPAddress.Parse("1.1.1.1"), true)]));
        Assert.Null(LanHost.Pick([(IPAddress.Loopback, true), (IPAddress.Parse("169.254.3.4"), false)]));
    }

    [Fact]
    public void JoinRefusesAPublicAddressOrABadCodeBeforeStarting()
    {
        var (session, _, starts) = Session(Game());

        Assert.Contains("home-network", session.Join(IPAddress.Parse("8.8.8.8"), 5000, "ABCDEFGH"), StringComparison.Ordinal);
        Assert.Contains("8 letters", session.Join(IPAddress.Parse("192.168.1.20"), 5000, "ABC"), StringComparison.Ordinal);
        Assert.Contains("8 letters", session.Join(IPAddress.Parse("192.168.1.20"), 5000, "ABCDEFGO"), StringComparison.Ordinal);
        Assert.Empty(starts);
        Assert.Null(session.Backup);
    }

    [Fact]
    public void JoinSendsTheCanonicalCodeOnStdinNotTheCommandLine()
    {
        var game = Game();
        var (session, process, starts) = Session(game);

        Assert.Null(session.Join(IPAddress.Parse("192.168.1.20"), 51234, "abcd-efgh"));

        Assert.Equal(["ABCDEFGH"], process.Codes);
        Assert.Equal(["--wire-join", game.RomPath, "--host", "192.168.1.20", "--port", "51234", "--gen", "3"], starts.Single());
        Assert.DoesNotContain(starts.Single(), a => a.Contains("ABCD", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void HostBacksUpTheSaveThenStartsThePlayer()
    {
        var game = Game();
        var (session, process, starts) = Session(game);

        Assert.Null(session.Host(IPAddress.Parse("192.168.1.20"), "ABCDEFGH"));

        Assert.NotNull(session.Backup);
        Assert.Single(new SaveHistory(LibrarySavePaths.HistoryFolder(game.RomPath)).ListVersions());
        Assert.Equal(["--wire-host", game.RomPath, "--bind", "192.168.1.20", "--gen", "3"], starts.Single());
        Assert.Equal(["ABCDEFGH"], process.Codes);
        Assert.Equal(LinkWireState.Starting, session.Status.State);
        Assert.True(session.Active);
        Assert.Throws<InvalidOperationException>(() => session.Host(IPAddress.Parse("192.168.1.20"), "ABCDEFGH"));
    }

    [Fact]
    public void AGameWithNoSaveYetStartsWithNoBackup()
    {
        var (session, process, _) = Session(Game(withSave: false));

        Assert.Null(session.Host(IPAddress.Parse("192.168.1.20"), "ABCDEFGH"));
        Assert.Null(session.Backup);
        Assert.Single(process.Codes);
    }

    [Theory]
    [InlineData(GameSystem.GameBoyColor)]
    [InlineData(GameSystem.NintendoDS)]
    public void NonGbaGamesAndOpenGamesAreRefusedWithoutABackup(GameSystem system)
    {
        var (session, _, starts) = Session(Game(system));
        Assert.Equal(LinkWireGame.NotYet, session.Host(IPAddress.Parse("192.168.1.20"), "ABCDEFGH"));

        var (open, _, openStarts) = Session(Game(), running: true);
        Assert.Contains("already open", open.Host(IPAddress.Parse("192.168.1.20"), "ABCDEFGH"), StringComparison.Ordinal);

        Assert.Empty(starts);
        Assert.Empty(openStarts);
        Assert.Empty(new SaveHistory(LibrarySavePaths.HistoryFolder(Game().RomPath)).ListVersions());
    }

    [Fact]
    public void PlayerLinesMoveTheStatusAndRaiseChanged()
    {
        var (session, process, _) = Session(Game());
        var seen = new List<LinkWireState>();
        session.Changed += s => seen.Add(s.State);
        session.Host(IPAddress.Parse("192.168.1.20"), "ABCDEFGH");

        process.Print("core loaded");
        process.Print(LinkWireLines.Waiting(new IPEndPoint(IPAddress.Parse("192.168.1.20"), 51234)));
        Assert.Equal("192.168.1.20", session.Status.Address);
        process.Print(LinkWireLines.Connected("192.168.1.30"));
        process.Print(LinkWireLines.Lost("The other PC went away."));
        Assert.True(session.Active);
        process.Exit(0);

        Assert.Equal([LinkWireState.Waiting, LinkWireState.Connected, LinkWireState.Lost, LinkWireState.Ended], seen);
        Assert.Contains("saved", session.Status.Text, StringComparison.Ordinal);
        Assert.False(session.Active);
    }

    [Fact]
    public void ARefusedLineSurvivesThePlayerExiting()
    {
        var (session, process, _) = Session(Game());
        session.Join(IPAddress.Parse("192.168.1.20"), 51234, "ABCDEFGH");

        process.Print(LinkWireLines.Refused(LinkWireProblem.WrongCode, "The code did not match."));
        process.Exit(2);

        Assert.Equal(LinkWireState.Refused, session.Status.State);
        Assert.Equal("The code did not match.", session.Status.Text);
    }

    [Fact]
    public void ACrashSaysWhereTheOldSaveIs()
    {
        var (session, process, _) = Session(Game());
        session.Host(IPAddress.Parse("192.168.1.20"), "ABCDEFGH");

        process.Print(LinkWireLines.Connected("192.168.1.30"));
        process.Exit(3);

        Assert.Equal(LinkWireState.Ended, session.Status.State);
        Assert.Contains("exit 3", session.Status.Text, StringComparison.Ordinal);
        Assert.Contains("save history", session.Status.Text, StringComparison.Ordinal);
    }

    [Fact]
    public void CancelKillsAWaitingHostAndEndAsksTheWindowToClose()
    {
        var (waiting, waitingProcess, _) = Session(Game());
        waiting.Host(IPAddress.Parse("192.168.1.20"), "ABCDEFGH");
        waiting.Cancel();
        Assert.True(waitingProcess.Killed);
        Assert.Equal("Stopped hosting.", waiting.Status.Text);

        var (linked, linkedProcess, _) = Session(Game());
        linked.Host(IPAddress.Parse("192.168.1.20"), "ABCDEFGH");
        linkedProcess.Print(LinkWireLines.Connected("192.168.1.30"));
        linked.End(TimeSpan.FromSeconds(1));
        Assert.True(linkedProcess.Closed);
        Assert.False(linkedProcess.Killed);
        Assert.Equal(LinkWireState.Ended, linked.Status.State);
    }
}
