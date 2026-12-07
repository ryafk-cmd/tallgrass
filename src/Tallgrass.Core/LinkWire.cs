using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Channels;

namespace Tallgrass.Core;

/// <summary>Why a home Wi-Fi link stopped or never started (task V122-5). The message on the exception is one plain line
/// for the Link Room page.</summary>
public enum LinkWireProblem
{
    NotHomeNetwork,
    NoHost,
    WrongCode,
    TooManyTries,
    TimedOut,
    DifferentGame,
    Silence,
    TooBig,
    Tampered,
    Closed,
}

public sealed class LinkWireException(LinkWireProblem problem, string message) : Exception(message)
{
    public LinkWireProblem Problem { get; } = problem;
}

/// <summary>Home-network addresses: IPv4 10/8, 172.16/12 and 192.168/16 only (plans/V122-1.md threat model). Loopback,
/// public, link-local and IPv6 addresses are refused.</summary>
public static class LanAddress
{
    public static bool IsPrivate(IPAddress address)
    {
        ArgumentNullException.ThrowIfNull(address);
        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }

        if (address.AddressFamily != AddressFamily.InterNetwork)
        {
            return false;
        }

        var b = address.GetAddressBytes();
        return b[0] == 10 || (b[0] == 172 && b[1] >= 16 && b[1] <= 31) || (b[0] == 192 && b[1] == 168);
    }
}

/// <summary>The 8-character code shown on the host and typed on the joining PC. 32 symbols (digits 2-9, letters without
/// I and O), so 40 bits. It keys the handshake and the stream; it never crosses the wire.</summary>
public static class PairingCode
{
    public const string Alphabet = "23456789ABCDEFGHJKLMNPQRSTUVWXYZ";
    public const int Length = 8;

    public static string New() => RandomNumberGenerator.GetString(Alphabet, Length);

    /// <summary>The typed code in canonical form (upper case, spaces and dashes dropped), or null if it cannot be one.</summary>
    public static string? Normalize(string? typed)
    {
        if (typed is null)
        {
            return null;
        }

        var code = typed.Replace(" ", "", StringComparison.Ordinal).Replace("-", "", StringComparison.Ordinal).Trim().ToUpperInvariant();
        return code.Length == Length && code.All(c => Alphabet.Contains(c, StringComparison.Ordinal)) ? code : null;
    }
}

/// <summary>Timings and limits of the wire. Defaults are the product's; tests shorten them.</summary>
public sealed record LinkWireOptions
{
    public const int MaxPayload = 4096;

    public TimeSpan ListenWindow { get; init; } = TimeSpan.FromMinutes(2);

    public TimeSpan Silence { get; init; } = TimeSpan.FromSeconds(10);

    /// <summary>An empty frame goes out after this long with nothing to send, so a quiet game is not taken for a lost
    /// PC. Zero turns it off (tests only).</summary>
    public TimeSpan KeepAlive { get; init; } = TimeSpan.FromSeconds(2);

    /// <summary>Clock for the Silence, KeepAlive and GoodbyeWait timers (V123-T1, V200-7): the system clock, except in tests that must not depend on real
    /// timer latency under load.</summary>
    public TimeProvider Clock { get; init; } = TimeProvider.System;

    /// <summary>V124-1: how long <see cref="LinkWireChannel.CloseAsync"/> waits for the queued payloads and the goodbye to leave before it
    /// closes anyway (a stalled peer delays Dispose by at most this). 4 s survives a starved machine (S481: 1 s did not).</summary>
    public TimeSpan GoodbyeWait { get; init; } = TimeSpan.FromSeconds(4);

    public TimeSpan HandshakeTimeout { get; init; } = TimeSpan.FromSeconds(10);

    public int MaxFailedHandshakes { get; init; } = 3;

    /// <summary>Which addresses may be bound, dialled or accepted. Tests use loopback through this; the product keeps
    /// <see cref="LanAddress.IsPrivate"/>.</summary>
    internal Func<IPAddress, bool> AddressAllowed { get; init; } = LanAddress.IsPrivate;
}

/// <summary>Task V122-5: the host side. Binds one home-network address, accepts exactly one peer that proves the pairing
/// code, then stops listening. Ends after <see cref="LinkWireOptions.ListenWindow"/>, on cancel, or after
/// <see cref="LinkWireOptions.MaxFailedHandshakes"/> failed handshakes.</summary>
public sealed class LinkWireServer : IDisposable
{
    private readonly TcpListener _listener;
    private readonly string _code;
    private readonly string _game;
    private readonly LinkWireOptions _options;

    public LinkWireServer(IPAddress bindTo, string code, string game, LinkWireOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(bindTo);
        _options = options ?? new LinkWireOptions();
        _code = PairingCode.Normalize(code) ?? throw new ArgumentException("not a pairing code", nameof(code));
        _game = game ?? throw new ArgumentNullException(nameof(game));
        if (!_options.AddressAllowed(bindTo))
        {
            throw new LinkWireException(LinkWireProblem.NotHomeNetwork, $"{bindTo} is not a home-network address.");
        }

        _listener = new TcpListener(bindTo, 0);
        try
        {
            _listener.Start(1);
        }
        catch (SocketException)
        {
            throw new LinkWireException(LinkWireProblem.NotHomeNetwork, $"This PC could not listen on {bindTo}. Check the Wi-Fi connection.");
        }
    }

    /// <summary>The address and port the joining PC types.</summary>
    public IPEndPoint EndPoint => (IPEndPoint)_listener.LocalEndpoint;

    public async Task<LinkWireChannel> AcceptAsync(CancellationToken cancel = default)
    {
        using var window = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        window.CancelAfter(_options.ListenWindow);
        var failures = 0;
        try
        {
            while (true)
            {
                TcpClient tcp;
                try
                {
                    tcp = await _listener.AcceptTcpClientAsync(window.Token).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (!cancel.IsCancellationRequested)
                {
                    throw new LinkWireException(LinkWireProblem.TimedOut, "Nobody joined in time. Host again for a new code.");
                }

                if (tcp.Client.RemoteEndPoint is not IPEndPoint remote || !_options.AddressAllowed(remote.Address))
                {
                    tcp.Dispose(); // not on the home network (or already gone): dropped before a byte is read
                    continue;
                }

                try
                {
                    return await LinkWireChannel.HostHandshakeAsync(tcp, _code, _game, _options,
                        _options.MaxFailedHandshakes - failures - 1, window.Token).ConfigureAwait(false);
                }
                catch (LinkWireException ex) when (ex.Problem == LinkWireProblem.DifferentGame)
                {
                    throw;
                }
                catch (OperationCanceledException) when (window.IsCancellationRequested && !cancel.IsCancellationRequested)
                {
                    tcp.Dispose();
                    throw new LinkWireException(LinkWireProblem.TimedOut, "Nobody joined in time. Host again for a new code.");
                }
                catch (Exception ex) when (ex is LinkWireException or IOException or SocketException or OperationCanceledException
                                           && !cancel.IsCancellationRequested)
                {
                    tcp.Dispose();
                    if (++failures >= _options.MaxFailedHandshakes)
                    {
                        throw new LinkWireException(LinkWireProblem.TooManyTries, "Too many wrong pairing codes. Hosting stopped.");
                    }
                }
                catch
                {
                    tcp.Dispose();
                    throw;
                }
            }
        }
        finally
        {
            _listener.Stop();
        }
    }

    public void Dispose() => _listener.Dispose();
}

public static class LinkWireClient
{
    /// <summary>Dials the host PC. Refuses a non-home-network address before any socket opens.</summary>
    public static async Task<LinkWireChannel> ConnectAsync(IPAddress host, int port, string code, string game,
        LinkWireOptions? options = null, CancellationToken cancel = default)
    {
        ArgumentNullException.ThrowIfNull(host);
        ArgumentNullException.ThrowIfNull(game);
        options ??= new LinkWireOptions();
        if (!options.AddressAllowed(host))
        {
            throw new LinkWireException(LinkWireProblem.NotHomeNetwork,
                "Only a home-network address works here (10.x, 172.16-31.x or 192.168.x).");
        }

        var canonical = PairingCode.Normalize(code)
            ?? throw new LinkWireException(LinkWireProblem.WrongCode, "A pairing code is 8 letters and digits.");
        var tcp = new TcpClient(AddressFamily.InterNetwork) { NoDelay = true };
        try
        {
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancel);
            limit.CancelAfter(options.HandshakeTimeout);
            try
            {
                await tcp.ConnectAsync(host, port, limit.Token).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is SocketException or OperationCanceledException && !cancel.IsCancellationRequested)
            {
                throw new LinkWireException(LinkWireProblem.NoHost, $"No Tallgrass host answered at {host}:{port}.");
            }

            return await LinkWireChannel.JoinHandshakeAsync(tcp, canonical, game, options, limit.Token).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or OperationCanceledException && !cancel.IsCancellationRequested)
        {
            tcp.Dispose();
            throw new LinkWireException(LinkWireProblem.Closed, "The host closed the connection.");
        }
        catch
        {
            tcp.Dispose();
            throw;
        }
    }
}

/// <summary>One paired stream between two PCs: length-prefixed AES-GCM frames (key from the pairing code, per-direction
/// frame counter as nonce), payloads up to <see cref="LinkWireOptions.MaxPayload"/> bytes. Sends are queued and written
/// by one writer task; <see cref="ReceiveAsync"/> has one reader. Any bad frame, oversize length or
/// <see cref="LinkWireOptions.Silence"/> without a frame closes it.</summary>
public sealed class LinkWireChannel : IDisposable
{
    private const byte KeepAliveFrame = 0;
    private const byte DataFrame = 1;
    private const byte ByeFrame = 2;
    private const byte GameFrame = 3;
    private const int TagSize = 16;
    private const int NonceSize = 16;
    private static readonly byte[] Magic = "TGW1"u8.ToArray();

    private const int MaxOutboundFrames = 512;
    private readonly TcpClient _tcp;
    private readonly IPEndPoint _peer;
    private readonly NetworkStream _stream;
    private readonly AesGcm _sendAes;
    private readonly AesGcm _recvAes;
    private readonly LinkWireOptions _options;
    private readonly Channel<(byte Type, byte[] Payload)> _out = Channel.CreateBounded<(byte, byte[])>(
        new BoundedChannelOptions(MaxOutboundFrames) { SingleReader = true, FullMode = BoundedChannelFullMode.DropOldest });
    private readonly CancellationTokenSource _life = new();
    private long _sendCounter;
    private long _recvCounter;
    private Task? _writer;
    private bool _ended;
    private int _disposed;

    private LinkWireChannel(TcpClient tcp, byte[] sendKey, byte[] recvKey, LinkWireOptions options)
    {
        _tcp = tcp;
        _peer = tcp.Client.RemoteEndPoint as IPEndPoint ?? new IPEndPoint(IPAddress.None, 0);
        _stream = tcp.GetStream();
        _sendAes = new AesGcm(sendKey, TagSize);
        _recvAes = new AesGcm(recvKey, TagSize);
        _options = options;
    }

    public string PeerGame { get; private set; } = "";

    public IPEndPoint Peer => _peer;

    /// <summary>Queues one payload; returns at once. Dropped once the channel has closed.</summary>
    public void Post(byte[] payload)
    {
        ArgumentNullException.ThrowIfNull(payload);
        if (payload.Length > LinkWireOptions.MaxPayload)
        {
            throw new ArgumentOutOfRangeException(nameof(payload), $"a frame carries at most {LinkWireOptions.MaxPayload} bytes");
        }

        _out.Writer.TryWrite((DataFrame, payload));
    }

    /// <summary>The next payload from the other PC, or null once it said goodbye (or this side closed). Throws
    /// <see cref="LinkWireException"/> (Silence, TooBig, Tampered, Closed) and closes the channel when the link is lost.</summary>
    public async Task<byte[]?> ReceiveAsync(CancellationToken cancel = default)
    {
        if (_ended || _life.IsCancellationRequested)
        {
            return null;
        }

        try
        {
            while (true)
            {
                using var silence = CancellationTokenSource.CreateLinkedTokenSource(cancel, _life.Token);
                using var silenceTimer = _options.Clock.CreateTimer(TryCancel, silence, _options.Silence, Timeout.InfiniteTimeSpan);
                (byte Type, byte[] Payload) frame;
                try
                {
                    frame = await ReadFrameAsync(silence.Token).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (!cancel.IsCancellationRequested && !_life.IsCancellationRequested)
                {
                    throw new LinkWireException(LinkWireProblem.Silence, "The other PC went quiet.");
                }

                switch (frame.Type)
                {
                    case KeepAliveFrame:
                        continue;
                    case DataFrame:
                        return frame.Payload;
                    case ByeFrame:
                        _ended = true;
                        Dispose();
                        return null;
                    default:
                        throw new LinkWireException(LinkWireProblem.Tampered, "The other PC sent something Tallgrass does not understand.");
                }
            }
        }
        catch (Exception ex) when (ex is IOException or SocketException or ObjectDisposedException or EndOfStreamException)
        {
            var closedHere = _life.IsCancellationRequested;
            Dispose();
            if (closedHere)
            {
                return null;
            }

            throw new LinkWireException(LinkWireProblem.Closed, "The other PC went away.");
        }
        catch (OperationCanceledException) when (_life.IsCancellationRequested && !cancel.IsCancellationRequested)
        {
            return null; // this side closed while the read waited
        }
        catch (LinkWireException)
        {
            Dispose();
            throw;
        }
    }

    /// <summary>Says goodbye (after the queued payloads) and closes. Safe to call twice.</summary>
    public async Task CloseAsync()
    {
        if (_out.Writer.TryWrite((ByeFrame, [])))
        {
            _out.Writer.TryComplete();
            if (_writer is { } writer)
            {
                // Long enough for a starved machine (S481: 1 s expired under heavy load and Dispose cut the goodbye off).
                await Task.WhenAny(writer, Task.Delay(_options.GoodbyeWait, _options.Clock)).ConfigureAwait(false);
            }
        }

        Dispose();
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 1)
        {
            return;
        }

        _out.Writer.TryComplete();
        _life.Cancel();
        _tcp.Dispose();
        _sendAes.Dispose();
        _recvAes.Dispose();
        _life.Dispose();
    }

    /// <summary>Test seam: writes a bare length header, as a broken or hostile peer would.</summary>
    internal Task WriteRawLengthAsync(ushort length)
    {
        var head = new byte[2];
        BinaryPrimitives.WriteUInt16BigEndian(head, length);
        return _stream.WriteAsync(head).AsTask();
    }

    internal static async Task<LinkWireChannel> HostHandshakeAsync(TcpClient tcp, string code, string game, LinkWireOptions options,
        int triesLeft, CancellationToken window)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(window);
        limit.CancelAfter(options.HandshakeTimeout);
        var ct = limit.Token;
        tcp.NoDelay = true;
        var stream = tcp.GetStream();

        var hello = new byte[Magic.Length + NonceSize];
        await stream.ReadExactlyAsync(hello, ct).ConfigureAwait(false);
        if (!hello.AsSpan(0, Magic.Length).SequenceEqual(Magic))
        {
            throw new LinkWireException(LinkWireProblem.Tampered, "Not a Tallgrass PC.");
        }

        var joinNonce = hello[Magic.Length..];
        var hostNonce = RandomNumberGenerator.GetBytes(NonceSize);
        await stream.WriteAsync(Magic.Concat(hostNonce).ToArray(), ct).ConfigureAwait(false);

        var proof = new byte[32];
        await stream.ReadExactlyAsync(proof, ct).ConfigureAwait(false);
        if (!CryptographicOperations.FixedTimeEquals(proof, Proof(code, "join", joinNonce, hostNonce)))
        {
            await stream.WriteAsync(new byte[] { 1, (byte)Math.Max(0, triesLeft) }, ct).ConfigureAwait(false);
            throw new LinkWireException(LinkWireProblem.WrongCode, "Wrong pairing code.");
        }

        await stream.WriteAsync(new byte[] { 0 }.Concat(Proof(code, "host", joinNonce, hostNonce)).ToArray(), ct).ConfigureAwait(false);
        var channel = new LinkWireChannel(tcp, Key(code, joinNonce, hostNonce, "host->join"), Key(code, joinNonce, hostNonce, "join->host"), options);
        return await channel.FinishAsync(game, ct).ConfigureAwait(false);
    }

    internal static async Task<LinkWireChannel> JoinHandshakeAsync(TcpClient tcp, string code, string game, LinkWireOptions options,
        CancellationToken ct)
    {
        var stream = tcp.GetStream();
        var joinNonce = RandomNumberGenerator.GetBytes(NonceSize);
        await stream.WriteAsync(Magic.Concat(joinNonce).ToArray(), ct).ConfigureAwait(false);

        var reply = new byte[Magic.Length + NonceSize];
        await stream.ReadExactlyAsync(reply, ct).ConfigureAwait(false);
        if (!reply.AsSpan(0, Magic.Length).SequenceEqual(Magic))
        {
            throw new LinkWireException(LinkWireProblem.NoHost, "That address is not a Tallgrass host.");
        }

        var hostNonce = reply[Magic.Length..];
        await stream.WriteAsync(Proof(code, "join", joinNonce, hostNonce), ct).ConfigureAwait(false);

        var status = new byte[1];
        await stream.ReadExactlyAsync(status, ct).ConfigureAwait(false);
        if (status[0] != 0)
        {
            await stream.ReadExactlyAsync(status, ct).ConfigureAwait(false);
            throw new LinkWireException(LinkWireProblem.WrongCode,
                status[0] == 0 ? "Wrong pairing code. The host stopped; ask for a new code." : $"Wrong pairing code ({status[0]} tries left).");
        }

        var hostProof = new byte[32];
        await stream.ReadExactlyAsync(hostProof, ct).ConfigureAwait(false);
        if (!CryptographicOperations.FixedTimeEquals(hostProof, Proof(code, "host", joinNonce, hostNonce)))
        {
            throw new LinkWireException(LinkWireProblem.Tampered, "The host did not prove the pairing code.");
        }

        var channel = new LinkWireChannel(tcp, Key(code, joinNonce, hostNonce, "join->host"), Key(code, joinNonce, hostNonce, "host->join"), options);
        return await channel.FinishAsync(game, ct).ConfigureAwait(false);
    }

    private static byte[] Proof(string code, string role, byte[] joinNonce, byte[] hostNonce) =>
        HMACSHA256.HashData(Encoding.ASCII.GetBytes(code), Encoding.ASCII.GetBytes(role).Concat(joinNonce).Concat(hostNonce).ToArray());

    private static byte[] Key(string code, byte[] joinNonce, byte[] hostNonce, string direction) =>
        HKDF.DeriveKey(HashAlgorithmName.SHA256, Encoding.ASCII.GetBytes(code), 32, joinNonce.Concat(hostNonce).ToArray(),
            Encoding.ASCII.GetBytes("tallgrass-wire " + direction));

    /// <summary>Both sides name their game family; a mismatch ends the link before any save is touched.</summary>
    private async Task<LinkWireChannel> FinishAsync(string game, CancellationToken ct)
    {
        try
        {
            var name = game.Length > 64 ? game[..64] : game;
            await WriteFrameAsync(GameFrame, Encoding.UTF8.GetBytes(name), ct).ConfigureAwait(false);
            var (type, payload) = await ReadFrameAsync(ct).ConfigureAwait(false);
            if (type != GameFrame)
            {
                throw new LinkWireException(LinkWireProblem.Tampered, "The other PC skipped a step.");
            }

            PeerGame = Encoding.UTF8.GetString(payload);
            if (!string.Equals(PeerGame, name, StringComparison.OrdinalIgnoreCase))
            {
                throw new LinkWireException(LinkWireProblem.DifferentGame, $"The other PC is playing {PeerGame}, not {name}.");
            }

            _writer = Task.Run(WriteLoopAsync, CancellationToken.None);
            return this;
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    private async Task WriteLoopAsync()
    {
        try
        {
            var token = _life.Token;
            while (true)
            {
                using (var wait = CancellationTokenSource.CreateLinkedTokenSource(token))
                {
                    using var keepAliveTimer = _options.KeepAlive > TimeSpan.Zero
                        ? _options.Clock.CreateTimer(TryCancel, wait, _options.KeepAlive, Timeout.InfiniteTimeSpan)
                        : null;

                    bool more;
                    try
                    {
                        more = await _out.Reader.WaitToReadAsync(wait.Token).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException) when (!token.IsCancellationRequested)
                    {
                        await WriteFrameAsync(KeepAliveFrame, [], token).ConfigureAwait(false);
                        continue;
                    }

                    if (!more)
                    {
                        return;
                    }
                }

                while (_out.Reader.TryRead(out var item))
                {
                    await WriteFrameAsync(item.Type, item.Payload, token).ConfigureAwait(false);
                    if (item.Type == ByeFrame)
                    {
                        return;
                    }
                }
            }
        }
        catch (Exception ex) when (ex is IOException or SocketException or ObjectDisposedException or OperationCanceledException)
        {
            Dispose(); // the reader sees the closed socket and reports the loss
        }
    }

    private async Task WriteFrameAsync(byte type, byte[] payload, CancellationToken ct)
    {
        var plainLength = 1 + payload.Length;
        var frame = new byte[2 + plainLength + TagSize];
        BinaryPrimitives.WriteUInt16BigEndian(frame, (ushort)(plainLength + TagSize));
        var plain = new byte[plainLength];
        plain[0] = type;
        payload.CopyTo(plain, 1);
        _sendAes.Encrypt(Nonce(_sendCounter++), plain, frame.AsSpan(2, plainLength), frame.AsSpan(2 + plainLength, TagSize));
        await _stream.WriteAsync(frame, ct).ConfigureAwait(false);
    }

    private async Task<(byte Type, byte[] Payload)> ReadFrameAsync(CancellationToken ct)
    {
        var head = new byte[2];
        await _stream.ReadExactlyAsync(head, ct).ConfigureAwait(false);
        var length = BinaryPrimitives.ReadUInt16BigEndian(head);
        if (length > 1 + LinkWireOptions.MaxPayload + TagSize)
        {
            throw new LinkWireException(LinkWireProblem.TooBig, "The other PC sent a frame that is too big.");
        }

        if (length < 1 + TagSize)
        {
            throw new LinkWireException(LinkWireProblem.Tampered, "The other PC sent a broken frame.");
        }

        var body = new byte[length];
        await _stream.ReadExactlyAsync(body, ct).ConfigureAwait(false);
        var plain = new byte[length - TagSize];
        try
        {
            _recvAes.Decrypt(Nonce(_recvCounter++), body.AsSpan(0, plain.Length), body.AsSpan(plain.Length), plain);
        }
        catch (AuthenticationTagMismatchException)
        {
            throw new LinkWireException(LinkWireProblem.Tampered, "A frame from the other PC did not check out.");
        }

        return (plain[0], plain[1..]);
    }

    internal static void TryCancel(object? state)
    {
        try
        {
            ((CancellationTokenSource)state!).Cancel();
        }
        catch (ObjectDisposedException)
        {
            // ITimer.Dispose is non-blocking; a racing callback must not crash the ThreadPool.
        }
    }

    private static byte[] Nonce(long counter)
    {
        var nonce = new byte[12];
        BinaryPrimitives.WriteInt64BigEndian(nonce.AsSpan(4), counter);
        return nonce;
    }
}

/// <summary>Task V122-5: one netpacket core joined to the other PC's core by a <see cref="LinkWireChannel"/>, the
/// two-PC form of <see cref="LinkPair"/>. The host PC's core is client 0, the joiner's client 1. Packets that arrived
/// are delivered before each frame and on a mid-frame poll; what the core sends is posted at once. No lockstep: each PC
/// runs at its own pace and a packet is late by network time (gpSP's protocol tolerates frame-scale delay).</summary>
public sealed class LinkWireCable : IDisposable
{
    private readonly ILinkCore _core;
    private readonly LinkWireChannel _channel;
    private readonly bool _isHost;
    private const int CablePacketSize = 24;
    private const int MaxQueuedPackets = 512;
    private readonly System.Collections.Concurrent.ConcurrentQueue<byte[]> _inbox = new();
    private Task? _pump;
    private volatile LinkWireException? _lost;
    private volatile bool _peerLeft;
    private bool _stopped;

    public LinkWireCable(ILinkCore core, LinkWireChannel channel, bool isHost)
    {
        _core = core ?? throw new ArgumentNullException(nameof(core));
        _channel = channel ?? throw new ArgumentNullException(nameof(channel));
        _isHost = isHost;
    }

    private ushort SelfId => _isHost ? LinkPair.HostId : LinkPair.GuestId;

    private ushort PeerId => _isHost ? LinkPair.GuestId : LinkPair.HostId;

    /// <summary>Why the link was lost, or null while it is up (or after a clean goodbye).</summary>
    public LinkWireException? Lost => _lost;

    /// <summary>The other PC ended the session cleanly.</summary>
    public bool PeerLeft => _peerLeft;

    public void Start()
    {
        _core.Send = (_, data, to) =>
        {
            if (!_stopped && (to == LinkPair.Broadcast || to == PeerId))
            {
                _channel.Post(data);
            }
        };
        _core.Poll = Drain;
        _core.StartSession(SelfId);
        if (_isHost && !_core.ClientConnected(LinkPair.GuestId))
        {
            throw new InvalidOperationException("the host game refused the second game on the link");
        }

        _pump = Task.Run(PumpAsync, CancellationToken.None);
    }

    /// <summary>Delivers waiting packets, then runs one frame of this PC's core.</summary>
    public void StepFrame()
    {
        Drain();
        _core.RunFrame();
    }

    public void Stop()
    {
        if (_stopped)
        {
            return;
        }

        _stopped = true;
        _core.StopSession();
        _channel.CloseAsync().GetAwaiter().GetResult();
    }

    public void Dispose()
    {
        Stop();
        _channel.Dispose();
    }

    private void Drain()
    {
        while (!_stopped && _inbox.TryDequeue(out var data))
        {
            _core.Deliver(data, PeerId);
        }
    }

    private async Task PumpAsync()
    {
        try
        {
            while (await _channel.ReceiveAsync().ConfigureAwait(false) is { } data)
            {
                // A gpSP link packet is exactly 24 bytes; anything else (or a flood while the game loop stalls) is dropped.
                if (data.Length == CablePacketSize && _inbox.Count < MaxQueuedPackets)
                {
                    _inbox.Enqueue(data);
                }
            }

            _peerLeft = !_stopped;
        }
        catch (LinkWireException ex)
        {
            _lost = ex;
        }
    }
}
