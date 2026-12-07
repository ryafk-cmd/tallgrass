using System.Buffers.Binary;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V14-6: the per-game clock offset: the shift maths on the .rtc buffer and the savestate, RtcManager applying it, and
/// where a game's offset comes from (own, else base game for a hack).</summary>
public class GameClockTests : IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory("tallgrass-clock-").FullName;

    public void Dispose()
    {
        Directory.Delete(root, recursive: true);
        GC.SuppressFinalize(this);
    }

    private static byte[] Buffer(long lastLatch, uint hour = 10, uint minute = 20, uint second = 30)
    {
        var b = new byte[GameClock.RtcBufferLength];
        BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(0, 4), second);
        BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(4, 4), minute);
        BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(8, 4), hour);
        BinaryPrimitives.WriteUInt64LittleEndian(b.AsSpan(40, 8), (ulong)lastLatch);
        return b;
    }

    private sealed class FakeRtcCore : IRtcCore
    {
        public byte[] State { get; set; } = [];

        public byte[] GetRtcState() => State;

        public void SetRtcState(byte[] data) => State = data;
    }

    [Fact]
    public void ShiftingForwardMovesTheLastLatchBackSoTheGameSeesExtraTime()
    {
        var shifted = GameClock.ShiftBuffer(Buffer(1_000_000), TimeSpan.FromHours(6));
        Assert.Equal(1_000_000 - 6 * 3600, GameClock.LastLatch(shifted));
        Assert.Equal(1_000_000 + 3600, GameClock.LastLatch(GameClock.ShiftBuffer(Buffer(1_000_000), TimeSpan.FromHours(-1))));
        // The registers themselves are not touched; only the last-latch time.
        Assert.Equal(GameClock.Describe(Buffer(1_000_000)), GameClock.Describe(shifted));
    }

    [Fact]
    public void ZeroShiftAndWrongSizedBuffersComeBackUnchanged()
    {
        var b = Buffer(5);
        Assert.Same(b, GameClock.ShiftBuffer(b, TimeSpan.Zero));
        var wrong = new byte[10];
        Assert.Same(wrong, GameClock.ShiftBuffer(wrong, TimeSpan.FromHours(1)));
        Assert.Same(wrong, GameClock.ShiftState(wrong, TimeSpan.FromHours(1)));
        Assert.Null(GameClock.LastLatch(wrong));
    }

    [Fact]
    public void StateShiftChangesOnlyTheEightLastLatchBytes()
    {
        var state = new byte[0x11800];
        new Random(7).NextBytes(state);
        var shifted = GameClock.ShiftState(state, TimeSpan.FromMinutes(90));
        var differing = Enumerable.Range(0, state.Length).Where(i => state[i] != shifted[i]).ToList();
        Assert.All(differing, i => Assert.InRange(i, 0x184, 0x18B));
        Assert.Equal(BinaryPrimitives.ReadUInt64LittleEndian(state.AsSpan(0x184, 8)) - 5400, BinaryPrimitives.ReadUInt64LittleEndian(shifted.AsSpan(0x184, 8)));
    }

    [Fact]
    public void FormatReadsAsHoursAndMinutes()
    {
        Assert.Equal("0", GameClock.Format(0));
        Assert.Equal("+6h", GameClock.Format(360));
        Assert.Equal("-1h30m", GameClock.Format(-90));
        Assert.Equal("+45m", GameClock.Format(45));
    }

    [Fact]
    public void RtcManagerAppliesTheShiftOnceAndWritesItToTheFile()
    {
        var rtcPath = Path.Combine(root, "crystal.rtc");
        File.WriteAllBytes(rtcPath, Buffer(2_000_000));
        var core = new FakeRtcCore();
        var manager = new RtcManager(core, rtcPath) { Shift = TimeSpan.FromHours(6) };

        Assert.True(manager.LoadIfPresent());
        Assert.True(manager.ShiftApplied);
        Assert.Equal(2_000_000 - 21600, GameClock.LastLatch(core.State));
        Assert.Equal(2_000_000 - 21600, GameClock.LastLatch(File.ReadAllBytes(rtcPath)));

        // Launching again with no further change (shift zero) leaves the file as it is.
        var again = new RtcManager(new FakeRtcCore(), rtcPath);
        Assert.True(again.LoadIfPresent());
        Assert.False(again.ShiftApplied);
        Assert.Equal(2_000_000 - 21600, GameClock.LastLatch(File.ReadAllBytes(rtcPath)));
    }

    [Fact]
    public void NoRtcFileMeansNoShiftAndNothingWritten()
    {
        var rtcPath = Path.Combine(root, "none.rtc");
        var manager = new RtcManager(new FakeRtcCore(), rtcPath) { Shift = TimeSpan.FromHours(6) };
        Assert.False(manager.LoadIfPresent());
        Assert.False(manager.ShiftApplied);
        Assert.False(File.Exists(rtcPath));
    }

    private (string RomPath, LibraryEntry Entry) Import(string name, string title, byte header)
    {
        var rom = Path.Combine(root, "src", name + ".gb");
        Directory.CreateDirectory(Path.GetDirectoryName(rom)!);
        var bytes = new byte[0x8000];
        System.Text.Encoding.ASCII.GetBytes(title).CopyTo(bytes, 0x134);
        bytes[0x105] = 0xED; bytes[0x106] = 0x66; bytes[0x107] = 0x66;
        bytes[0x104] = header;
        File.WriteAllBytes(rom, bytes);
        var importer = new LibraryImporter(Path.Combine(root, "library"));
        var entry = importer.Import(rom, _ => false).Entry!;
        return (Path.Combine(root, "library", entry.LibraryFileName), entry);
    }

    [Fact]
    public void OffsetComesFromTheGameItsBaseOrNothing()
    {
        var library = Path.Combine(root, "library");
        var store = new GameSettingsStore(library);
        var (crystal, crystalEntry) = Import("crystal", "POKEMON RED", 0xCE);
        var (other, otherEntry) = Import("other", "POKEMON BLUE", 0xCE);
        var hackEntry = otherEntry with { IsHack = true, BaseSha256 = crystalEntry.Sha256 };
        crystalEntry = crystalEntry with { IsHack = false };   // a fake dump is not in the known list, so the importer files it as a hack
        var manifest = new[] { crystalEntry, hackEntry };
        Assert.NotEqual(crystalEntry.LibraryFileName, otherEntry.LibraryFileName);

        Assert.Equal((0, "none"), store.EffectiveClockOffset(crystal, manifest));

        store.Save(crystal, new GameSettings { ClockOffsetMinutes = 360 });
        Assert.Equal((360, "own"), store.EffectiveClockOffset(crystal, manifest));

        // The hack has no setting of its own: it follows its base game. Its own setting wins once it exists.
        var inherited = store.EffectiveClockOffset(other, manifest);
        Assert.Equal(360, inherited.Minutes);
        Assert.StartsWith("base game", inherited.Source, StringComparison.Ordinal);
        store.Save(other, new GameSettings { ClockOffsetMinutes = -60 });
        Assert.Equal((-60, "own"), store.EffectiveClockOffset(other, manifest));
        store.Save(other, new GameSettings { ClockOffsetMinutes = 0 });
        Assert.Equal((0, "own"), store.EffectiveClockOffset(other, manifest));
    }

    [Fact]
    public void SupportFollowsTheSystemAndGame()
    {
        static LibraryEntry E(GameSystem system, int generation, string code) =>
            new(system, "t", code, "USA", generation, "f", "s", DateTimeOffset.UnixEpoch, "src");
        Assert.Equal(ClockSupport.Shiftable, GameSettingsStore.SupportFor(E(GameSystem.GameBoyColor, 2, "BYTE")));
        Assert.Equal(ClockSupport.NoClock, GameSettingsStore.SupportFor(E(GameSystem.GameBoy, 1, "")));
        Assert.Equal(ClockSupport.CoreReadsPcClock, GameSettingsStore.SupportFor(E(GameSystem.GameBoyAdvance, 3, "BPEE")));
        Assert.Equal(ClockSupport.NoClock, GameSettingsStore.SupportFor(E(GameSystem.GameBoyAdvance, 3, "BPRE")));
        Assert.Equal(ClockSupport.CoreReadsPcClock, GameSettingsStore.SupportFor(E(GameSystem.NintendoDS, 4, "CPUE")));
    }
}
