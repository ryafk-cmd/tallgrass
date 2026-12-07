using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V200-27 (B8): the named-pipe relay between the two windows of a DS link pair on melonDS DS.</summary>
public class DsLinkRelayTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(5);

    private static async Task<(DsLinkRelay A, DsLinkRelay B)> Pair()
    {
        var name = DsLinkRelay.PipeName("tests", Guid.NewGuid());
        var host = DsLinkRelay.HostAsync(name, Wait);
        var join = DsLinkRelay.JoinAsync(name, Wait);
        return (await host, await join);
    }

    private static (ushort From, byte[] Data)? Next(DsLinkRelay relay)
    {
        var until = DateTime.UtcNow + Wait;
        while (DateTime.UtcNow < until)
        {
            if (relay.TryReceive(out var from, out var data))
            {
                return (from, data);
            }

            Thread.Sleep(5);
        }

        return null;
    }

    [Fact]
    public void FramesRoundTrip()
    {
        using var stream = new MemoryStream();
        DsLinkRelay.WriteFrame(stream, 1, [1, 2, 3]);
        DsLinkRelay.WriteFrame(stream, 0, new byte[1500]);
        Assert.Equal(new byte[] { 3, 0, 1, 0, 1, 2, 3 }, stream.ToArray()[..7]); // [u16 length][u16 from][bytes], little-endian

        stream.Position = 0;
        var first = DsLinkRelay.ReadFrame(stream);
        var second = DsLinkRelay.ReadFrame(stream);
        Assert.Equal((ushort)1, first!.Value.From);
        Assert.Equal(new byte[] { 1, 2, 3 }, first.Value.Data);
        Assert.Equal((ushort)0, second!.Value.From);
        Assert.Equal(1500, second.Value.Data.Length);
        Assert.Null(DsLinkRelay.ReadFrame(stream)); // clean end between frames

        using var cut = new MemoryStream([5, 0, 0, 0, 1, 2]);
        Assert.Throws<EndOfStreamException>(() => DsLinkRelay.ReadFrame(cut));
        Assert.Throws<ArgumentOutOfRangeException>(() => DsLinkRelay.WriteFrame(new MemoryStream(), 0, new byte[65536]));
    }

    [Fact]
    public async Task DirectedAndBroadcast()
    {
        var (a, b) = await Pair();
        using (a)
        using (b)
        {
            Assert.Equal((ushort)0, a.ClientId);
            Assert.Equal((ushort)1, b.ClientId);

            Assert.True(a.Send(1, [10])); // to the partner
            Assert.True(a.Send(DsLinkRelay.Broadcast, [11])); // to everyone
            Assert.False(a.Send(0, [12])); // to itself: never sent
            Assert.False(a.Send(7, [13])); // to a client that is not in the pair
            Assert.False(a.Send(1, [])); // the core's empty flush hint
            Assert.True(b.Send(0, [20])); // a reply to the host

            Assert.Equal(((ushort)0, (byte)10), Next(b) is { } p1 ? (p1.From, p1.Data[0]) : default);
            Assert.Equal(((ushort)0, (byte)11), Next(b) is { } p2 ? (p2.From, p2.Data[0]) : default);
            Assert.Equal(((ushort)1, (byte)20), Next(a) is { } p3 ? (p3.From, p3.Data[0]) : default);
            Thread.Sleep(100);
            Assert.False(b.TryReceive(out _, out _)); // 12 and 13 never arrived
            Assert.Equal(2, a.PacketsSent);
            Assert.Equal(2, b.PacketsReceived);
        }
    }

    [Fact]
    public async Task PartnerGoneEndsSession()
    {
        var (a, b) = await Pair();
        using (a)
        {
            Assert.False(a.PartnerGone);
            b.Dispose();
            var until = DateTime.UtcNow + Wait;
            while (!a.PartnerGone && DateTime.UtcNow < until)
            {
                Thread.Sleep(10);
            }

            Assert.True(a.PartnerGone);
            Assert.False(a.Send(1, [1])); // nothing more is sent once the partner is gone
        }

        // side B with no side A: the join gives up rather than hanging
        await Assert.ThrowsAnyAsync<Exception>(() => DsLinkRelay.JoinAsync(DsLinkRelay.PipeName("tests", Guid.NewGuid()), TimeSpan.FromMilliseconds(300)));
    }

    [Fact]
    public void PipeNameCarriesInstance()
    {
        var session = Guid.Parse("0123456789abcdef0123456789abcdef");
        Assert.Equal("tallgrass-dslink-track-S-0123456789abcdef0123456789abcdef", DsLinkRelay.PipeName("track-S", session));
        Assert.Equal("tallgrass-dslink-main-0123456789abcdef0123456789abcdef", DsLinkRelay.PipeName(null, session));
        Assert.Equal("tallgrass-dslink-a_b-0123456789abcdef0123456789abcdef", DsLinkRelay.PipeName("a b", session));
        Assert.Equal((ushort)0, DsLinkRelay.ClientIdFor("a"));
        Assert.Equal((ushort)1, DsLinkRelay.ClientIdFor("b"));
        Assert.Null(DsLinkRelay.ClientIdFor("c"));
    }

    [Fact]
    public void InboxIsBoundedAtMaxInboxPackets()
    {
        var total = DsLinkRelay.MaxInboxPackets + 50;
        using var stream = new MemoryStream();
        for (var i = 0; i < total; i++)
        {
            DsLinkRelay.WriteFrame(stream, 0, [(byte)(i & 0xFF)]);
        }

        stream.Position = 0;
        using var relay = new DsLinkRelay(stream, 1);
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(5);
        while (!relay.PartnerGone && DateTime.UtcNow < deadline)
        {
            Thread.Sleep(5);
        }

        Assert.True(relay.PartnerGone);
        Assert.Equal(total, relay.PacketsReceived);
        var drained = 0;
        while (relay.TryReceive(out _, out _))
        {
            drained++;
        }

        Assert.Equal(DsLinkRelay.MaxInboxPackets, drained);
    }
}
