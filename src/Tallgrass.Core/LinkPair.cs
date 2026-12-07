namespace Tallgrass.Core;

/// <summary>One side of a GBA link as <see cref="LinkPair"/> sees it (task V16-2): a core that offers libretro's netpacket
/// interface (gpSP). The Player wraps a LibretroCore in it; the tests use a fake.</summary>
public interface ILinkCore
{
    /// <summary>The core sends a packet: (flags, bytes, destination client id; 0xFFFF = everyone). Set by the pair.</summary>
    Action<int, byte[], ushort>? Send { get; set; }

    /// <summary>The core asks for waiting packets in the middle of a frame. Set by the pair.</summary>
    Action? Poll { get; set; }

    void StartSession(ushort clientId);

    /// <summary>Host only: a client joined; false if the core refuses it.</summary>
    bool ClientConnected(ushort clientId);

    void Deliver(byte[] data, ushort fromClient);

    void RunFrame();

    void StopSession();
}

/// <summary>What a link session carried, for the report and the timing tests.</summary>
public sealed record LinkStats(long Frames, long Packets, long Bytes, long PacketsFromHost, long PacketsFromGuest, int MaxLatencyFrames, long LastTrafficFrame);

/// <summary>A side of the link failed (its core threw); the session is over and neither side runs again.</summary>
public sealed class LinkSideFailedException(int side, Exception inner)
    : Exception($"link side {(side == 0 ? "A" : "B")} stopped: {inner.Message}", inner)
{
    public int Side { get; } = side;
}

/// <summary>Task V16-2: two netpacket cores joined by a cable inside one process, run in lockstep. Side 0 hosts (client id
/// 0), side 1 joins (client id 1). Each frame: side 0 gets every packet waiting for it, runs one frame, then side 1 does the
/// same, so a packet sent during frame n reaches the other side before its next frame (at most one frame late) and never
/// out of order (V16-1: gpSP's Pokemon protocol tolerates frame-scale delays). A mid-frame poll from a core delivers
/// immediately. Packets to a side that has stopped are dropped, never queued forever.</summary>
public sealed class LinkPair
{
    public const ushort HostId = 0;
    public const ushort GuestId = 1;
    public const ushort Broadcast = 0xFFFF;

    private readonly ILinkCore[] _sides;
    private readonly Queue<(byte[] Data, ushort From, long SentFrame)>[] _inbox = [new(), new()];
    private readonly long[] _sentBy = new long[2];
    private long _frames;
    private long _packets;
    private long _bytes;
    private int _maxLatency;
    private long _lastTraffic = -1;
    private bool _started;
    private bool _stopped;
    private int? _failedSide;

    public LinkPair(ILinkCore host, ILinkCore guest)
    {
        ArgumentNullException.ThrowIfNull(host);
        ArgumentNullException.ThrowIfNull(guest);
        _sides = [host, guest];
        for (var i = 0; i < 2; i++)
        {
            var side = i;
            _sides[i].Send = (_, data, to) => OnSend(side, data, to);
            _sides[i].Poll = () => DrainSafe(side);
        }
    }

    /// <summary>Frames run so far (one frame = both sides ran once).</summary>
    public long Frames => _frames;

    public int? FailedSide => _failedSide;

    public LinkStats Stats => new(_frames, _packets, _bytes, _sentBy[0], _sentBy[1], _maxLatency, _lastTraffic);

    /// <summary>Plugs the cable in: the host starts as client 0, accepts client 1, then the guest joins as client 1.</summary>
    public void Start()
    {
        if (_started)
        {
            return;
        }

        _sides[0].StartSession(HostId);
        if (!_sides[0].ClientConnected(GuestId))
        {
            throw new InvalidOperationException("the host game refused the second game on the link");
        }

        _sides[1].StartSession(GuestId);
        _started = true;
    }

    /// <summary>One lockstep frame for both sides. Throws <see cref="LinkSideFailedException"/> if a side's core throws;
    /// after that no side runs again.</summary>
    public void StepFrame()
    {
        if (_failedSide is { } failed)
        {
            throw new InvalidOperationException($"the link already stopped (side {failed} failed)");
        }

        if (!_started || _stopped)
        {
            throw new InvalidOperationException("the link is not running");
        }

        for (var side = 0; side < 2; side++)
        {
            try
            {
                Drain(side);
                _sides[side].RunFrame();
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                _failedSide = side;
                StopQuietly();
                throw new LinkSideFailedException(side, ex);
            }
        }

        _frames++;
    }

    /// <summary>Pulls the cable: both cores stop their sessions, queued packets are dropped. Safe to call twice.</summary>
    public void Stop()
    {
        if (_stopped)
        {
            return;
        }

        _stopped = true;
        _inbox[0].Clear();
        _inbox[1].Clear();
        if (_started)
        {
            for (var side = 0; side < 2; side++)
            {
                if (side != _failedSide)
                {
                    _sides[side].StopSession();
                }
            }
        }
    }

    private void StopQuietly()
    {
        try
        {
            Stop();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // The failed side's partner may throw too while stopping; the first failure is the one reported.
        }
    }

    private void OnSend(int side, byte[] data, ushort to)
    {
        if (_stopped)
        {
            return;
        }

        var peer = 1 - side;
        var peerId = peer == 0 ? HostId : GuestId;
        if (to != Broadcast && to != peerId)
        {
            return; // only two players on this cable
        }

        _packets++;
        _bytes += data.Length;
        _sentBy[side]++;
        _lastTraffic = _frames;
        _inbox[peer].Enqueue((data, side == 0 ? HostId : GuestId, _frames));
    }

    private void DrainSafe(int side)
    {
        if (!_stopped)
        {
            Drain(side);
        }
    }

    private void Drain(int side)
    {
        var inbox = _inbox[side];
        while (inbox.TryDequeue(out var p))
        {
            _maxLatency = Math.Max(_maxLatency, (int)(_frames - p.SentFrame));
            _sides[side].Deliver(p.Data, p.From);
        }
    }
}
