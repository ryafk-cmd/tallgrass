using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.IO.Pipes;

namespace Tallgrass.Core;

/// <summary>Task V200-27 (B8, plans/V200-27.md section 6): the cable between the two windows of a DS link session on melonDS DS.
/// Each window's core hands its netpacket packets (libretro env 78) to this relay, which passes them to the other window over one
/// named pipe. A frame is [u16 length][u16 from-client][bytes], little-endian. Side A is client 0 and owns the pipe; side B is
/// client 1 and joins it. With two windows a packet goes over only when it is for everyone (0xFFFF) or for the partner; an empty
/// packet (the core's flush hint) is never sent. When the partner's pipe end goes away, <see cref="PartnerGone"/> turns true and
/// nothing more is sent.</summary>
public sealed class DsLinkRelay : IDisposable
{
    /// <summary>libretro's RETRO_NETPACKET_BROADCAST.</summary>
    public const ushort Broadcast = 0xFFFF;

    /// <summary>How long side A waits for side B (B starts 2.5 s later and loads its own core).</summary>
    public static readonly TimeSpan HostTimeout = TimeSpan.FromSeconds(60);

    /// <summary>How long side B keeps trying to reach side A's pipe.</summary>
    public static readonly TimeSpan JoinTimeout = TimeSpan.FromSeconds(30);

    /// <summary>Maximum packets buffered in the inbox before older unread packets are dropped.</summary>
    public const int MaxInboxPackets = 512;

    private static PipeOptions PlatformPipeOptions =>
        OperatingSystem.IsWindows() ? PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly : PipeOptions.Asynchronous;

    private readonly Stream stream;
    private readonly Lock writeLock = new();
    private readonly ConcurrentQueue<(ushort From, byte[] Data)> inbox = new();
    private readonly Thread reader;
    private volatile bool gone;
    private long sent;
    private long received;

    /// <summary>Starts relaying over a connected <paramref name="stream"/> as <paramref name="clientId"/> (0 = side A, 1 = side B).</summary>
    public DsLinkRelay(Stream stream, ushort clientId)
    {
        ArgumentNullException.ThrowIfNull(stream);
        if (clientId > 1)
        {
            throw new ArgumentOutOfRangeException(nameof(clientId), clientId, "a DS pair has clients 0 and 1");
        }

        this.stream = stream;
        ClientId = clientId;
        reader = new Thread(ReadLoop) { IsBackground = true, Name = "ds link relay" };
        reader.Start();
    }

    public ushort ClientId { get; }

    public ushort PartnerId => (ushort)(1 - ClientId);

    /// <summary>True once the partner's end closed or the pipe broke: the link session is over.</summary>
    public bool PartnerGone => gone;

    public long PacketsSent => Interlocked.Read(ref sent);

    public long PacketsReceived => Interlocked.Read(ref received);

    /// <summary>The client id for a side letter ("a" = 0, "b" = 1), or null for anything else.</summary>
    public static ushort? ClientIdFor(string? side) => side switch
    {
        "a" => 0,
        "b" => 1,
        _ => null,
    };

    /// <summary><c>tallgrass-dslink-&lt;instance or main&gt;-&lt;session guid&gt;</c>: a track run never meets Ryan's windows.</summary>
    public static string PipeName(string? instance, Guid session) =>
        $"tallgrass-dslink-{TempScratch.InstanceKey(instance) ?? TempScratch.MainInstance}-{session:N}";

    /// <summary>Side A: opens the pipe and waits for side B.</summary>
    public static async Task<DsLinkRelay> HostAsync(string pipeName, TimeSpan timeout)
    {
        var server = new NamedPipeServerStream(pipeName, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PlatformPipeOptions);
        try
        {
            using var cancel = new CancellationTokenSource(timeout);
            await server.WaitForConnectionAsync(cancel.Token).ConfigureAwait(false);
            return new DsLinkRelay(server, 0);
        }
        catch
        {
            await server.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    /// <summary>Side B: keeps trying side A's pipe until it opens or <paramref name="timeout"/> passes.</summary>
    public static async Task<DsLinkRelay> JoinAsync(string pipeName, TimeSpan timeout)
    {
        var client = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut, PlatformPipeOptions);
        try
        {
            await client.ConnectAsync(timeout, CancellationToken.None).ConfigureAwait(false);
            return new DsLinkRelay(client, 1);
        }
        catch
        {
            await client.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    /// <summary>Sends one core packet to <paramref name="destination"/>. False (nothing sent) for an empty packet, a packet for
    /// another client than the partner, one too long for a frame, or once the partner is gone.</summary>
    public bool Send(ushort destination, ReadOnlySpan<byte> data)
    {
        if (gone || data.IsEmpty || data.Length > ushort.MaxValue || (destination != Broadcast && destination != PartnerId))
        {
            return false;
        }

        try
        {
            lock (writeLock)
            {
                WriteFrame(stream, ClientId, data);
                stream.Flush();
            }

            Interlocked.Increment(ref sent);
            return true;
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException or InvalidOperationException)
        {
            gone = true;
            return false;
        }
    }

    /// <summary>The next packet from the partner, if one has arrived.</summary>
    public bool TryReceive(out ushort from, out byte[] data)
    {
        if (inbox.TryDequeue(out var packet))
        {
            (from, data) = packet;
            return true;
        }

        (from, data) = (0, []);
        return false;
    }

    /// <summary>Writes one frame.</summary>
    public static void WriteFrame(Stream stream, ushort from, ReadOnlySpan<byte> data)
    {
        ArgumentNullException.ThrowIfNull(stream);
        if (data.Length > ushort.MaxValue)
        {
            throw new ArgumentOutOfRangeException(nameof(data), data.Length, "a frame holds at most 65535 bytes");
        }

        var frame = new byte[4 + data.Length];
        BinaryPrimitives.WriteUInt16LittleEndian(frame, (ushort)data.Length);
        BinaryPrimitives.WriteUInt16LittleEndian(frame.AsSpan(2), from);
        data.CopyTo(frame.AsSpan(4));
        stream.Write(frame);
    }

    /// <summary>Reads one frame; null when the stream ends cleanly between frames. A frame cut short throws EndOfStreamException.</summary>
    public static (ushort From, byte[] Data)? ReadFrame(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);
        var header = new byte[4];
        var first = stream.Read(header, 0, 4);
        if (first == 0)
        {
            return null;
        }

        stream.ReadExactly(header, first, 4 - first);
        var data = new byte[BinaryPrimitives.ReadUInt16LittleEndian(header)];
        stream.ReadExactly(data);
        return (BinaryPrimitives.ReadUInt16LittleEndian(header.AsSpan(2)), data);
    }

    private void ReadLoop()
    {
        try
        {
            while (ReadFrame(stream) is { } frame)
            {
                while (inbox.Count >= MaxInboxPackets)
                {
                    inbox.TryDequeue(out _);
                }

                inbox.Enqueue(frame);
                Interlocked.Increment(ref received);
            }
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException or InvalidOperationException)
        {
            // the pipe broke or was closed: the partner is gone
        }

        gone = true;
    }

    public void Dispose()
    {
        gone = true;
        stream.Dispose();
        reader.Join(TimeSpan.FromSeconds(2));
    }
}
