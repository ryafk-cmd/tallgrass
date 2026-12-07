using System.Buffers.Binary;
using System.Text;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V16-2: the link engine's pure parts. LinkPair runs a fake core pair (relay order, latency, broadcast,
/// failure); BessState reads work RAM out of synthetic SameBoy states; LinkRoute picks the cable. The real cores are
/// checked by tools/win/v16-2-check.ps1.</summary>
public class LinkTests
{
    /// <summary>A fake netpacket core: on a scripted frame it sends a packet; it records what it receives and when.</summary>
    private sealed class FakeCore(string name) : ILinkCore
    {
        public Action<int, byte[], ushort>? Send { get; set; }

        public Action? Poll { get; set; }

        public ushort? ClientId { get; private set; }

        public bool Stopped { get; private set; }

        public bool RefuseClients { get; init; }

        public int Frame { get; private set; }

        public Dictionary<int, List<(byte[] Data, ushort To)>> Outgoing { get; } = [];

        public List<(int Frame, byte[] Data, ushort From)> Received { get; } = [];

        public int? ThrowOnFrame { get; init; }

        public bool PollMidFrame { get; init; }

        public void StartSession(ushort clientId) => ClientId = clientId;

        public bool ClientConnected(ushort clientId) => !RefuseClients;

        public void Deliver(byte[] data, ushort fromClient) => Received.Add((Frame, data, fromClient));

        public void RunFrame()
        {
            if (Frame == ThrowOnFrame)
            {
                throw new InvalidOperationException(name + " exploded");
            }

            if (Outgoing.TryGetValue(Frame, out var packets))
            {
                foreach (var (data, to) in packets)
                {
                    Send!(3, data, to);
                }
            }

            if (PollMidFrame)
            {
                Poll!();
            }

            Frame++;
        }

        public void StopSession() => Stopped = true;

        public void Queue(int frame, byte value, ushort to = LinkPair.Broadcast)
        {
            if (!Outgoing.TryGetValue(frame, out var list))
            {
                Outgoing[frame] = list = [];
            }

            list.Add(([value], to));
        }
    }

    [Fact]
    public void StartHostIsClient0GuestIsClient1()
    {
        var (a, b) = (new FakeCore("A"), new FakeCore("B"));
        var pair = new LinkPair(a, b);
        pair.Start();
        Assert.Equal((ushort)0, a.ClientId);
        Assert.Equal((ushort)1, b.ClientId);
    }

    [Fact]
    public void StartHostRefusingTheGuestThrows()
    {
        var pair = new LinkPair(new FakeCore("A") { RefuseClients = true }, new FakeCore("B"));
        Assert.Throws<InvalidOperationException>(pair.Start);
    }

    [Fact]
    public void RelayDeliversEveryPacketInOrderAtMostOneFrameLate()
    {
        var (a, b) = (new FakeCore("A"), new FakeCore("B"));
        for (var f = 0; f < 50; f++)
        {
            a.Queue(f, (byte)f);
            a.Queue(f, (byte)(100 + f));
            b.Queue(f, (byte)(200 - f), LinkPair.HostId);
        }

        var pair = new LinkPair(a, b);
        pair.Start();
        for (var f = 0; f < 52; f++)
        {
            pair.StepFrame();
        }

        // A runs first in each frame, so B sees A's frame-n packets before its own frame n (same frame);
        // A sees B's frame-n packet before its frame n+1 (one frame late). Nothing is lost or reordered.
        Assert.Equal(100, b.Received.Count);
        for (var f = 0; f < 50; f++)
        {
            Assert.Equal(((byte)f, (ushort)0, f), (b.Received[2 * f].Data[0], b.Received[2 * f].From, b.Received[2 * f].Frame));
            Assert.Equal((byte)(100 + f), b.Received[(2 * f) + 1].Data[0]);
            Assert.Equal(((byte)(200 - f), (ushort)1, f + 1), (a.Received[f].Data[0], a.Received[f].From, a.Received[f].Frame));
        }

        var stats = pair.Stats;
        Assert.Equal(150, stats.Packets);
        Assert.Equal(100, stats.PacketsFromHost);
        Assert.Equal(50, stats.PacketsFromGuest);
        Assert.Equal(1, stats.MaxLatencyFrames);
        Assert.Equal(49, stats.LastTrafficFrame);
        Assert.Equal(52, pair.Frames);
    }

    [Fact]
    public void RelayMidFramePollDeliversAtOnce()
    {
        // B polls in the middle of its frame: a packet A sent earlier in the same frame is already there.
        var a = new FakeCore("A");
        var b = new FakeCore("B") { PollMidFrame = true };
        a.Queue(0, 7);
        var pair = new LinkPair(a, b);
        pair.Start();
        pair.StepFrame();
        Assert.Single(b.Received);
        Assert.Equal(0, pair.Stats.MaxLatencyFrames);
    }

    [Fact]
    public void RelayPacketForAThirdPlayerIsDropped()
    {
        var (a, b) = (new FakeCore("A"), new FakeCore("B"));
        a.Queue(0, 1, to: 5);
        a.Queue(0, 2, to: LinkPair.GuestId);
        var pair = new LinkPair(a, b);
        pair.Start();
        pair.StepFrame();
        Assert.Equal([2], b.Received.Select(r => r.Data[0]));
    }

    [Fact]
    public void SideFailureEndsTheLinkAndStopsThePartner()
    {
        var a = new FakeCore("A");
        var b = new FakeCore("B") { ThrowOnFrame = 3 };
        var pair = new LinkPair(a, b);
        pair.Start();
        pair.StepFrame();
        pair.StepFrame();
        pair.StepFrame();
        var ex = Assert.Throws<LinkSideFailedException>(pair.StepFrame);
        Assert.Equal(1, ex.Side);
        Assert.Equal(1, pair.FailedSide);
        Assert.True(a.Stopped);
        Assert.False(b.Stopped); // the failed core is not called again
        Assert.Throws<InvalidOperationException>(pair.StepFrame);
    }

    [Fact]
    public void StopDropsQueuedPacketsAndIgnoresLateSends()
    {
        var (a, b) = (new FakeCore("A"), new FakeCore("B"));
        b.Queue(0, 9, LinkPair.HostId);
        var pair = new LinkPair(a, b);
        pair.Start();
        pair.StepFrame();      // B's packet waits for A's next frame
        pair.Stop();
        pair.Stop();           // twice is fine
        a.Send!(0, [1], LinkPair.Broadcast);
        Assert.Empty(a.Received);
        Assert.Empty(b.Received);
        Assert.True(a.Stopped && b.Stopped);
        Assert.Throws<InvalidOperationException>(pair.StepFrame);
    }

    [Theory]
    [InlineData(GameSystem.GameBoy, GameSystem.GameBoyColor, LinkKind.GameBoyDual, LinkRoute.SameBoyFileName)]
    [InlineData(GameSystem.GameBoy, GameSystem.GameBoy, LinkKind.GameBoyDual, LinkRoute.SameBoyFileName)]
    [InlineData(GameSystem.GameBoyAdvance, GameSystem.GameBoyAdvance, LinkKind.GbaNetpacket, LinkRoute.GpspFileName)]
    [InlineData(GameSystem.GameBoy, GameSystem.GameBoyAdvance, LinkKind.None, null)]
    [InlineData(GameSystem.NintendoDS, GameSystem.NintendoDS, LinkKind.DsLocalWireless, LinkRoute.MelonDsFileName)] // V200-27 review fix 2: legacy until the Manager's yes
    [InlineData(GameSystem.Nintendo3DS, GameSystem.Nintendo3DS, LinkKind.None, null)]
    public void RoutePicksTheCable(GameSystem a, GameSystem b, LinkKind kind, string? core)
    {
        var plan = LinkRoute.For(a, b);
        Assert.Equal(kind, plan.Kind);
        Assert.Equal(core, plan.CoreFileName);
        Assert.Equal(kind == LinkKind.None, plan.Refusal is not null);
    }

    /// <summary>A SameBoy-like state: native data holding the RAM, then NAME + CORE + END blocks and the BESS footer.</summary>
    private static byte[] FakeState(int ramSize, byte svbk, Action<byte[]> fillRam)
    {
        var native = new byte[64 + ramSize];
        Encoding.ASCII.GetBytes("BESS").CopyTo(native, 8); // a stray "BESS" in native data must not confuse the reader
        var ram = new byte[ramSize];
        fillRam(ram);
        ram.CopyTo(native, 64);
        var blocks = new List<byte>();
        void Block(string id, byte[] body)
        {
            blocks.AddRange(Encoding.ASCII.GetBytes(id));
            blocks.AddRange(BitConverter.GetBytes(body.Length));
            blocks.AddRange(body);
        }

        Block("NAME", Encoding.ASCII.GetBytes("SameBoy v1.0"));
        var core = new byte[0xD0];
        core[0x18 + 0x70] = svbk;
        BinaryPrimitives.WriteUInt32LittleEndian(core.AsSpan(0x98), (uint)ramSize);
        BinaryPrimitives.WriteUInt32LittleEndian(core.AsSpan(0x9C), 64);
        Block("CORE", core);
        Block("END ", []);
        var state = native.Concat(blocks).ToList();
        state.AddRange(BitConverter.GetBytes(native.Length)); // first block offset, from the state's own start
        state.AddRange(Encoding.ASCII.GetBytes("BESS"));
        return [.. state];
    }

    [Fact]
    public void BessReadsEachGameBoysWramFromATwoGameBoyState()
    {
        // Game Boy 1: DMG (8 KiB), wCurMap d35e = 0xEF; Game Boy 2: CGB (32 KiB), SVBK 0 (= bank 1), d35d = 0x26.
        var gb1 = FakeState(0x2000, 0, r => { r[0x135E] = 0xEF; r[0x0100] = 0x11; });
        var gb2 = FakeState(0x8000, 0, r => { r[0x135D] = 0x26; r[0x235D] = 0x99; });
        var dual = gb1.Concat(gb2).Concat(new byte[300]).ToArray(); // retro_serialize pads to its maximum size

        Assert.Equal(2, BessState.FindWram(dual).Count);
        Assert.Equal([0xEF], BessState.ReadWram(dual, 0, 0xD35E, 1));
        Assert.Equal([0x11], BessState.ReadWram(dual, 0, 0xC100, 1));
        Assert.Equal([0x11], BessState.ReadWram(dual, 0, 0xE100, 1)); // echo RAM
        Assert.Equal([0x26], BessState.ReadWram(dual, 1, 0xD35D, 1));
        Assert.Null(BessState.ReadWram(dual, 2, 0xD35E, 1));
        Assert.Null(BessState.ReadWram(dual, 0, 0x8000, 1));         // VRAM is not work RAM
        Assert.Null(BessState.ReadWram(dual, 0, 0xCFFF, 2));         // across the bank line
    }

    [Fact]
    public void BessCgbBankSelectPicksTheD000Bank()
    {
        var state = FakeState(0x8000, 2, r => { r[0x135D] = 1; r[0x235D] = 2; });
        Assert.Equal([2], BessState.ReadWram(state, 0, 0xD35D, 1));
    }

    [Fact]
    public void BessNoFooterFindsNothing()
    {
        Assert.Empty(BessState.FindWram(new byte[4096]));
        Assert.Null(BessState.ReadWram(Encoding.ASCII.GetBytes("xxxxBESSyyyyBESS"), 0, 0xC000, 1));
    }
}
