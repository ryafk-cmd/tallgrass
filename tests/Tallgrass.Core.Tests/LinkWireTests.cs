using System.Net;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V122-5: the home Wi-Fi link wire on two local sockets, one test per line of the threat model in
/// plans/V122-1.md (table in plans/V122-5.md). Loopback stands in for the home network through the test-only address
/// rule; nothing leaves this PC.</summary>
public class LinkWireTests
{
    private const string Game = "Pokemon Emerald";
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(10);
    private static readonly LinkWireOptions Loop = new() { AddressAllowed = IPAddress.IsLoopback };

    private sealed class FakeCore : ILinkCore
    {
        public Action<int, byte[], ushort>? Send { get; set; }

        public Action? Poll { get; set; }

        public ushort? ClientId { get; private set; }

        public bool Accepted { get; private set; }

        public bool Stopped { get; private set; }

        public byte? SendOnFirstFrame { get; init; }

        public ushort SendTo { get; init; } = LinkPair.Broadcast;

        public List<(byte[] Data, ushort From)> Received { get; } = [];

        public int ReceivedCount { get { lock (Received) return Received.Count; } }

        public IReadOnlyList<(byte[] Data, ushort From)> SnapshotReceived() { lock (Received) return [.. Received]; }

        private int _frame;

        public void StartSession(ushort clientId) => ClientId = clientId;

        public bool ClientConnected(ushort clientId) => Accepted = true;

        public void Deliver(byte[] data, ushort fromClient)
        {
            lock (Received)
            {
                Received.Add((data, fromClient));
            }
        }

        public void RunFrame()
        {
            if (_frame++ == 0 && SendOnFirstFrame is { } value)
            {
                Send!(3, [value, .. new byte[23]], SendTo);
            }
        }

        public void StopSession() => Stopped = true;
    }

    private static async Task<(LinkWireChannel Host, LinkWireChannel Join)> PairAsync(LinkWireOptions? host = null, LinkWireOptions? join = null)
    {
        var code = PairingCode.New();
        using var server = new LinkWireServer(IPAddress.Loopback, code, Game, host ?? Loop);
        var accept = server.AcceptAsync();
        var joined = await LinkWireClient.ConnectAsync(IPAddress.Loopback, server.EndPoint.Port, code, Game, join ?? Loop).WaitAsync(Limit);
        return (await accept.WaitAsync(Limit), joined);
    }

    private static string OtherCode(string code)
    {
        string other;
        do
        {
            other = PairingCode.New();
        }
        while (other == code);
        return other;
    }

    [Fact]
    public void PairingCodeIsEightOfThirtyTwoSymbols()
    {
        Assert.Equal(32, PairingCode.Alphabet.Distinct().Count());
        Assert.DoesNotContain(PairingCode.Alphabet, c => c is 'I' or 'O' or '0' or '1');
        var code = PairingCode.New();
        Assert.Equal(8, code.Length);
        Assert.All(code, c => Assert.Contains(c, PairingCode.Alphabet));
        Assert.NotEqual(code, PairingCode.New());
        Assert.Equal("ABCDEFGH", PairingCode.Normalize(" abcd-efgh "));
        Assert.Null(PairingCode.Normalize("ABCDEFG"));
        Assert.Null(PairingCode.Normalize("ABCDEFGO"));
        Assert.Null(PairingCode.Normalize(null));
    }

    [Theory]
    [InlineData("10.0.0.1", true)]
    [InlineData("172.16.0.1", true)]
    [InlineData("172.31.255.255", true)]
    [InlineData("172.32.0.1", false)]
    [InlineData("192.168.1.20", true)]
    [InlineData("192.169.0.1", false)]
    [InlineData("8.8.8.8", false)]
    [InlineData("127.0.0.1", false)]
    [InlineData("169.254.1.1", false)]
    [InlineData("0.0.0.0", false)]
    [InlineData("::1", false)]
    [InlineData("::ffff:192.168.1.2", true)]
    public void OnlyHomeNetworkAddressesArePrivate(string address, bool expected) =>
        Assert.Equal(expected, LanAddress.IsPrivate(IPAddress.Parse(address)));

    [Fact]
    public async Task NonPrivateAddressesAreRefused()
    {
        var code = PairingCode.New();
        var dialPublic = await Assert.ThrowsAsync<LinkWireException>(() => LinkWireClient.ConnectAsync(IPAddress.Parse("8.8.8.8"), 7000, code, Game));
        Assert.Equal(LinkWireProblem.NotHomeNetwork, dialPublic.Problem);
        var dialLoopback = await Assert.ThrowsAsync<LinkWireException>(() => LinkWireClient.ConnectAsync(IPAddress.Loopback, 7000, code, Game));
        Assert.Equal(LinkWireProblem.NotHomeNetwork, dialLoopback.Problem);
        var bindAll = Assert.Throws<LinkWireException>(() => new LinkWireServer(IPAddress.Any, code, Game));
        Assert.Equal(LinkWireProblem.NotHomeNetwork, bindAll.Problem);

        // A host that may bind loopback but treats every caller as off the home network drops them unread.
        var calls = 0;
        using var server = new LinkWireServer(IPAddress.Loopback, code, Game, Loop with { AddressAllowed = _ => calls++ == 0 });
        using var stop = new CancellationTokenSource();
        var accept = server.AcceptAsync(stop.Token);
        var dropped = await Assert.ThrowsAsync<LinkWireException>(() => LinkWireClient.ConnectAsync(IPAddress.Loopback, server.EndPoint.Port, code, Game, Loop).WaitAsync(Limit));
        Assert.Equal(LinkWireProblem.Closed, dropped.Problem);
        Assert.False(accept.IsCompleted);
        await stop.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => accept.WaitAsync(Limit));
    }

    [Fact]
    public async Task GoodCodeConnectsAndCarriesFramesBothWays()
    {
        var (host, join) = await PairAsync();
        using (host)
        using (join)
        {
            Assert.Equal(Game, host.PeerGame);
            Assert.Equal(Game, join.PeerGame);
            host.Post([1, 2, 3]);
            Assert.Equal(new byte[] { 1, 2, 3 }, await join.ReceiveAsync().WaitAsync(Limit));
            var big = Enumerable.Range(0, LinkWireOptions.MaxPayload).Select(i => (byte)i).ToArray();
            join.Post(big);
            join.Post([9]);
            Assert.Equal(big, await host.ReceiveAsync().WaitAsync(Limit));
            Assert.Equal(new byte[] { 9 }, await host.ReceiveAsync().WaitAsync(Limit));

            await join.CloseAsync();
            Assert.Null(await host.ReceiveAsync().WaitAsync(Limit));
        }
    }

    [Fact]
    public async Task ClosingBesideAStalledPeerWaitsOnlyTheGoodbyeWait()
    {
        // V124-1: the peer never reads, the socket buffers fill, the goodbye cannot leave; CloseAsync must give up after GoodbyeWait,
        // not hang. V200-7: the wait runs on a manual clock, so the test says when it ends instead of measuring real milliseconds.
        var clock = new ManualTimeProvider();
        var wait = TimeSpan.FromMilliseconds(300);
        var (host, join) = await PairAsync(Loop, Loop with { GoodbyeWait = wait, Clock = clock });
        using (host)
        using (join)
        {
            var block = new byte[LinkWireOptions.MaxPayload];
            for (var i = 0; i < 4000; i++)
            {
                join.Post(block); // 16 MB: far more than the loopback send and receive buffers hold
            }

            var closing = join.CloseAsync();
            await clock.WaitForTimerAsync(wait, Limit); // the goodbye wait is armed
            Assert.False(closing.IsCompleted); // the goodbye cannot leave, so only the wait can end it
            clock.Advance(wait);
            await closing.WaitAsync(Limit);
        }
    }

    [Fact]
    public async Task WrongCodeIsRefused()
    {
        var code = PairingCode.New();
        using var server = new LinkWireServer(IPAddress.Loopback, code, Game, Loop);
        var accept = server.AcceptAsync();
        var wrong = await Assert.ThrowsAsync<LinkWireException>(() => LinkWireClient.ConnectAsync(IPAddress.Loopback, server.EndPoint.Port, OtherCode(code), Game, Loop).WaitAsync(Limit));
        Assert.Equal(LinkWireProblem.WrongCode, wrong.Problem);
        Assert.Contains("2 tries left", wrong.Message, StringComparison.Ordinal);
        Assert.False(accept.IsCompleted);

        using var joined = await LinkWireClient.ConnectAsync(IPAddress.Loopback, server.EndPoint.Port, code.ToLowerInvariant(), Game, Loop).WaitAsync(Limit);
        using var hosted = await accept.WaitAsync(Limit);
        Assert.Equal(Game, hosted.PeerGame);
    }

    [Fact]
    public async Task ThreeWrongCodesCloseTheHost()
    {
        var code = PairingCode.New();
        using var server = new LinkWireServer(IPAddress.Loopback, code, Game, Loop);
        var accept = server.AcceptAsync();
        LinkWireException? last = null;
        for (var i = 0; i < 3; i++)
        {
            last = await Assert.ThrowsAsync<LinkWireException>(() => LinkWireClient.ConnectAsync(IPAddress.Loopback, server.EndPoint.Port, OtherCode(code), Game, Loop).WaitAsync(Limit));
            Assert.Equal(LinkWireProblem.WrongCode, last.Problem);
        }

        Assert.Contains("host stopped", last!.Message, StringComparison.Ordinal);
        var closed = await Assert.ThrowsAsync<LinkWireException>(() => accept.WaitAsync(Limit));
        Assert.Equal(LinkWireProblem.TooManyTries, closed.Problem);
        var late = await Assert.ThrowsAsync<LinkWireException>(() => LinkWireClient.ConnectAsync(IPAddress.Loopback, server.EndPoint.Port, code, Game, Loop).WaitAsync(Limit));
        Assert.Equal(LinkWireProblem.NoHost, late.Problem);
    }

    [Fact]
    public async Task SilenceDisconnects()
    {
        // V200-7: the host's silence timer runs on a manual clock; the test lets the quiet pass by advancing it.
        var clock = new ManualTimeProvider();
        var silence = TimeSpan.FromMilliseconds(300);
        var (host, join) = await PairAsync(Loop with { Silence = silence, Clock = clock }, Loop with { KeepAlive = TimeSpan.Zero });
        using (host)
        using (join)
        {
            var receive = host.ReceiveAsync();
            await clock.WaitForTimerAsync(silence, Limit); // the silence timer is armed
            clock.Advance(silence);
            var quiet = await Assert.ThrowsAsync<LinkWireException>(() => receive.WaitAsync(Limit));
            Assert.Equal(LinkWireProblem.Silence, quiet.Problem);
            Assert.Null(await host.ReceiveAsync()); // closed for good
        }
    }

    [Fact]
    public async Task KeepAliveHoldsAQuietLink()
    {
        // Both ends run on a manual clock (V123-T1), so a starved thread pool cannot make a real timer fire early or late (S474, S478).
        var clock = new ManualTimeProvider();
        var silence = TimeSpan.FromMilliseconds(1000);
        var keepAlive = TimeSpan.FromMilliseconds(100);
        var (host, join) = await PairAsync(Loop with { Silence = silence, KeepAlive = TimeSpan.Zero, Clock = clock }, Loop with { KeepAlive = keepAlive, Clock = clock });
        using (host)
        using (join)
        {
            var receive = host.ReceiveAsync();
            await clock.WaitForTimerAsync(silence, Limit); // host silence timer armed
            await clock.WaitForTimerAsync(keepAlive, Limit); // join keep-alive timer armed
            for (var i = 0; i < 25; i++)
            {
                // One keep-alive tick: the join sends a frame, the host re-arms its silence timer, the join re-arms its own.
                clock.Advance(keepAlive);
                await clock.WaitForTimerAsync(silence, Limit);
                await clock.WaitForTimerAsync(keepAlive, Limit);
            }

            Assert.True(clock.Elapsed > silence * 2); // 2.5 s of fake time with no data, still up
            Assert.False(receive.IsCompleted);
            join.Post([7]);
            Assert.Equal(new byte[] { 7 }, await receive.WaitAsync(Limit));
        }
    }

    /// <summary>A clock that moves only when the test says so; timers fire inside <see cref="Advance"/>.</summary>
    private sealed class ManualTimeProvider : TimeProvider
    {
        private readonly object _gate = new();
        private readonly List<ManualTimer> _timers = [];

        public TimeSpan Elapsed { get; private set; }

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            var timer = new ManualTimer(this, callback, state);
            timer.Change(dueTime, period);
            return timer;
        }

        public void Advance(TimeSpan by)
        {
            List<ManualTimer> due;
            lock (_gate)
            {
                Elapsed += by;
                due = _timers.Where(t => t.Due <= Elapsed).ToList();
                foreach (var timer in due)
                {
                    timer.Due = timer.Period > TimeSpan.Zero ? Elapsed + timer.Period : TimeSpan.MaxValue;
                }
            }

            foreach (var timer in due)
            {
                timer.Fire();
            }
        }

        /// <summary>Waits (real time, bounded by <paramref name="limit"/>, no timing assumption) until a timer is armed to fire
        /// exactly <paramref name="fromNow"/> after the current fake time.</summary>
        public async Task WaitForTimerAsync(TimeSpan fromNow, TimeSpan limit)
        {
            var end = DateTime.UtcNow + limit;
            while (true)
            {
                lock (_gate)
                {
                    if (_timers.Any(t => t.Due == Elapsed + fromNow))
                    {
                        return;
                    }
                }

                Assert.True(DateTime.UtcNow < end, $"No timer armed for +{fromNow.TotalMilliseconds} ms.");
                await Task.Delay(1);
            }
        }

        private sealed class ManualTimer(ManualTimeProvider owner, TimerCallback callback, object? state) : ITimer
        {
            public TimeSpan Due { get; set; } = TimeSpan.MaxValue;

            public TimeSpan Period { get; private set; }

            public bool Change(TimeSpan dueTime, TimeSpan period)
            {
                lock (owner._gate)
                {
                    owner._timers.Remove(this);
                    Period = period;
                    Due = dueTime == Timeout.InfiniteTimeSpan ? TimeSpan.MaxValue : owner.Elapsed + dueTime;
                    owner._timers.Add(this);
                }

                return true;
            }

            public void Fire() => callback(state);

            public void Dispose()
            {
                lock (owner._gate)
                {
                    owner._timers.Remove(this);
                }
            }

            public ValueTask DisposeAsync()
            {
                Dispose();
                return ValueTask.CompletedTask;
            }
        }
    }

    [Fact]
    public async Task OversizeFrameClosesTheStream()
    {
        var (host, join) = await PairAsync(join: Loop with { KeepAlive = TimeSpan.Zero });
        using (host)
        using (join)
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => join.Post(new byte[LinkWireOptions.MaxPayload + 1]));
            await join.WriteRawLengthAsync(60000);
            var tooBig = await Assert.ThrowsAsync<LinkWireException>(() => host.ReceiveAsync().WaitAsync(Limit));
            Assert.Equal(LinkWireProblem.TooBig, tooBig.Problem);
            var gone = await Assert.ThrowsAsync<LinkWireException>(() => join.ReceiveAsync().WaitAsync(Limit));
            Assert.Equal(LinkWireProblem.Closed, gone.Problem);
        }
    }

    [Fact]
    public async Task SecondPeerIsRefusedAfterTheFirstJoined()
    {
        var code = PairingCode.New();
        using var server = new LinkWireServer(IPAddress.Loopback, code, Game, Loop);
        var accept = server.AcceptAsync();
        using var first = await LinkWireClient.ConnectAsync(IPAddress.Loopback, server.EndPoint.Port, code, Game, Loop).WaitAsync(Limit);
        using var hosted = await accept.WaitAsync(Limit);
        var second = await Assert.ThrowsAsync<LinkWireException>(() => LinkWireClient.ConnectAsync(IPAddress.Loopback, server.EndPoint.Port, code, Game, Loop).WaitAsync(Limit));
        Assert.Equal(LinkWireProblem.NoHost, second.Problem);
    }

    [Fact]
    public async Task ListenWindowEnds()
    {
        var code = PairingCode.New();
        using var server = new LinkWireServer(IPAddress.Loopback, code, Game, Loop with { ListenWindow = TimeSpan.FromMilliseconds(200) });
        var port = server.EndPoint.Port;
        var timedOut = await Assert.ThrowsAsync<LinkWireException>(() => server.AcceptAsync().WaitAsync(Limit));
        Assert.Equal(LinkWireProblem.TimedOut, timedOut.Problem);
        var late = await Assert.ThrowsAsync<LinkWireException>(() => LinkWireClient.ConnectAsync(IPAddress.Loopback, port, code, Game, Loop).WaitAsync(Limit));
        Assert.Equal(LinkWireProblem.NoHost, late.Problem);
    }

    [Fact]
    public async Task DifferentGameIsRefused()
    {
        var code = PairingCode.New();
        using var server = new LinkWireServer(IPAddress.Loopback, code, Game, Loop);
        var accept = server.AcceptAsync();
        var joinSide = await Assert.ThrowsAsync<LinkWireException>(() => LinkWireClient.ConnectAsync(IPAddress.Loopback, server.EndPoint.Port, code, "Pokemon FireRed", Loop).WaitAsync(Limit));
        Assert.Equal(LinkWireProblem.DifferentGame, joinSide.Problem);
        Assert.Contains("Pokemon Emerald", joinSide.Message, StringComparison.Ordinal);
        var hostSide = await Assert.ThrowsAsync<LinkWireException>(() => accept.WaitAsync(Limit));
        Assert.Equal(LinkWireProblem.DifferentGame, hostSide.Problem);
    }

    [Fact]
    public async Task CableCarriesNetpacketsBetweenTwoCores()
    {
        // V178-RL: a starved parallel run let the joiner's 4 s GoodbyeWait expire and Dispose cut the goodbye off (lost=Closed, S1013 and S1020); a long wait costs nothing when the goodbye leaves at once.
        // V200-7: both ends run on a manual clock that never moves, so a starved machine can neither trip Silence nor cut the goodbye
        // off (the goodbye wait ends only when the goodbye has left); the loops below wait for the condition, not for a count of sleeps.
        var clock = new ManualTimeProvider();
        var (hostWire, joinWire) = await PairAsync(Loop with { Clock = clock }, Loop with { Clock = clock });
        var hostCore = new FakeCore { SendOnFirstFrame = 0xA1 };
        var joinCore = new FakeCore { SendOnFirstFrame = 0xB2, SendTo = LinkPair.HostId };
        using var hostCable = new LinkWireCable(hostCore, hostWire, isHost: true);
        using var joinCable = new LinkWireCable(joinCore, joinWire, isHost: false);
        hostCable.Start();
        joinCable.Start();
        Assert.Equal(LinkPair.HostId, hostCore.ClientId);
        Assert.Equal(LinkPair.GuestId, joinCore.ClientId);
        Assert.True(hostCore.Accepted);

        var deadline = DateTime.UtcNow + Limit * 3;
        while ((hostCore.ReceivedCount == 0 || joinCore.ReceivedCount == 0) && DateTime.UtcNow < deadline)
        {
            hostCable.StepFrame();
            joinCable.StepFrame();
            await Task.Delay(10);
        }

        var atHost = Assert.Single(hostCore.SnapshotReceived());
        Assert.Equal(0xB2, atHost.Data[0]);
        Assert.Equal(24, atHost.Data.Length);
        Assert.Equal(LinkPair.GuestId, atHost.From);
        var atJoin = Assert.Single(joinCore.SnapshotReceived());
        Assert.Equal(0xA1, atJoin.Data[0]);
        Assert.Equal(LinkPair.HostId, atJoin.From);

        joinCable.Stop();
        Assert.True(joinCore.Stopped);
        deadline = DateTime.UtcNow + Limit * 3;
        while (!hostCable.PeerLeft && DateTime.UtcNow < deadline)
        {
            await Task.Delay(10);
        }

        Assert.True(hostCable.PeerLeft, $"peer did not say goodbye; lost={hostCable.Lost?.Problem}");
        Assert.Null(hostCable.Lost);
    }

    [Fact]
    public void TimerCallbackAfterCtsDisposeDoesNotThrow()
    {
        var clock = new ManualTimeProvider();
        var cts = new CancellationTokenSource();
        var timer = clock.CreateTimer(LinkWireChannel.TryCancel, cts, TimeSpan.FromSeconds(1), Timeout.InfiniteTimeSpan);
        cts.Dispose();

        // Simulate a non-blocking ITimer.Dispose() race where the callback still fires after CTS disposal.
        var ex = Record.Exception(() => clock.Advance(TimeSpan.FromSeconds(2)));
        timer.Dispose();

        Assert.Null(ex);
    }

    [Fact]
    public async Task ListenWindowExpiringMidHandshakeReportsTimedOutNotTooManyTries()
    {
        var code = PairingCode.New();
        using var server = new LinkWireServer(IPAddress.Loopback, code, Game, Loop with
        {
            ListenWindow = TimeSpan.FromMilliseconds(200),
            HandshakeTimeout = TimeSpan.FromSeconds(5),
            MaxFailedHandshakes = 1,
        });
        var accept = server.AcceptAsync();

        // Connect and stall without sending the handshake hello until ListenWindow expires.
        using var stalled = new System.Net.Sockets.TcpClient();
        await stalled.ConnectAsync(IPAddress.Loopback, server.EndPoint.Port);

        var ex = await Assert.ThrowsAsync<LinkWireException>(() => accept.WaitAsync(Limit));
        Assert.Equal(LinkWireProblem.TimedOut, ex.Problem);
    }
}
