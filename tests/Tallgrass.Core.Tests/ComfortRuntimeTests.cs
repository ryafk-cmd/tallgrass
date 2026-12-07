using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V19-2: the comfort switches change runtime RAM only, only when on, and only what they must.</summary>
public class ComfortRuntimeTests : IDisposable
{
    private const string EmeraldSha = "A9DEC84DFE7F62AB2220BAFAEF7479DA0929D066ECE16A6885F6226DB19085AF";
    private const uint Base = 0x02000000;

    private readonly string root = Directory.CreateTempSubdirectory("tallgrass-comfort-").FullName;

    public void Dispose()
    {
        Directory.Delete(root, recursive: true);
        GC.SuppressFinalize(this);
    }

    private static LiveComfortMap Emerald() =>
        ComfortRuntime.SupportingMap("BPEE")?.Comfort ?? throw new InvalidOperationException("no Emerald comfort map");

    private static ByteArrayGameMemory Ram(out byte[] bytes)
    {
        bytes = new byte[0x40000];
        return new ByteArrayGameMemory(Base, bytes);
    }

    private static int Offset(uint address) => (int)(address - Base);

    [Fact]
    public void EmeraldMapHasTheComfortBlockFromPretSymbols()
    {
        var map = Emerald();
        Assert.Equal(0x02037332u, map.AllowRunning);
        Assert.Equal(0x04, map.AllowRunningMask);
        Assert.Equal(0x020201B0u, map.Printers);
        Assert.Equal(32, map.PrinterCount);
        Assert.Equal(36, map.PrinterStride);
        Assert.Equal(0x1B, map.ActiveOffset);
        Assert.Equal(0x1D, map.TextSpeedOffset);
        Assert.Equal(0x1E, map.DelayCounterOffset);
    }

    [Fact]
    public void RunAnywhereSetsTheRunningBitOnlyWhenItIsClear()
    {
        var memory = Ram(out var bytes);
        var map = Emerald();
        bytes[Offset(map.AllowRunning)] = 0x03;   // cycling + escaping set, running clear (an indoor map)

        var change = ComfortRuntime.Apply(memory, memory, map, new ComfortSwitches(RunAnywhere: true));

        Assert.True(change.RunningAllowed);
        Assert.Equal(0x07, bytes[Offset(map.AllowRunning)]);   // other bits kept
        Assert.False(ComfortRuntime.Apply(memory, memory, map, new ComfortSwitches(RunAnywhere: true)).Any);   // already set: no write
    }

    [Fact]
    public void InstantTextClearsOnlyActivePrintersThatStillDelay()
    {
        var memory = Ram(out var bytes);
        var map = Emerald();
        void Printer(int i, byte active, byte speed, byte delay)
        {
            var at = Offset(map.Printers) + (i * map.PrinterStride);
            bytes[at + map.ActiveOffset] = active;
            bytes[at + map.TextSpeedOffset] = speed;
            bytes[at + map.DelayCounterOffset] = delay;
        }

        Printer(0, 1, 3, 2);   // active, slow: sped
        Printer(1, 0, 3, 2);   // inactive: left alone
        Printer(2, 1, 0, 0);   // active but already instant: not counted
        Printer(31, 1, 1, 0);  // last slot: sped

        var change = ComfortRuntime.Apply(memory, memory, map, new ComfortSwitches(InstantText: true));

        Assert.Equal(2, change.PrintersSped);
        Assert.False(change.RunningAllowed);
        var first = Offset(map.Printers);
        Assert.Equal((0, 0), (bytes[first + map.TextSpeedOffset], bytes[first + map.DelayCounterOffset]));
        var second = first + map.PrinterStride;
        Assert.Equal((3, 2), (bytes[second + map.TextSpeedOffset], bytes[second + map.DelayCounterOffset]));
        var last = first + (31 * map.PrinterStride);
        Assert.Equal((0, 0), (bytes[last + map.TextSpeedOffset], bytes[last + map.DelayCounterOffset]));
    }

    /// <summary>Work RAM (0x02..) plus the internal RAM page that holds the main callback (0x03..), as the GBA has them.</summary>
    private sealed class GbaRam : IReadOnlyGameMemory, IGameMemoryWriter
    {
        public readonly byte[] Ewram = new byte[0x40000];
        public readonly byte[] Iwram = new byte[0x8000];

        private ByteArrayGameMemory Region(uint address) => address >= 0x03000000 ? new(0x03000000, Iwram) : new(Base, Ewram);

        public bool TryRead(uint address, Span<byte> destination) => Region(address).TryRead(address, destination);

        public bool TryWrite(uint address, ReadOnlySpan<byte> source) => Region(address).TryWrite(address, source);

        public uint U32(uint address)
        {
            Span<byte> four = stackalloc byte[4];
            Assert.True(TryRead(address, four));
            return BitConverter.ToUInt32(four);
        }

        public void Set(uint address, uint value) => Assert.True(TryWrite(address, BitConverter.GetBytes(value)));

        public void SetInt(uint address, int value) => Assert.True(TryWrite(address, BitConverter.GetBytes(value)));
    }

    private const uint SpritesData = 0x02030000;
    private const uint Bars = 0x02031000;

    private static GbaRam Battle(LiveComfortBattle b, bool link = false)
    {
        var ram = new GbaRam();
        ram.Set(b.Callback2, b.BattleCallback);
        ram.Set(b.TypeFlags, link ? b.LinkMask | 8u : 8u);
        ram.Set(b.SpritesDataPointer, SpritesData);
        ram.Set(SpritesData + (uint)b.BarsPointerOffset, Bars);
        return ram;
    }

    private static void Bar(GbaRam ram, LiveComfortBattle b, int slot, int max, int old, int received, int current)
    {
        var at = Bars + (uint)(slot * b.BarStride);
        ram.SetInt(at + (uint)b.MaxOffset, max);
        ram.SetInt(at + (uint)b.OldOffset, old);
        ram.SetInt(at + (uint)b.ReceivedOffset, received);
        ram.SetInt(at + (uint)b.CurrentOffset, current);
    }

    private static int Current(GbaRam ram, LiveComfortBattle b, int slot) => (int)ram.U32(Bars + (uint)(slot * b.BarStride) + (uint)b.CurrentOffset);

    [Fact]
    public void EmeraldMapHasTheBattleAndIntroBlocksFromPretSymbols()
    {
        var map = Emerald();
        var b = map.Battle!;
        Assert.Equal((0x030022C4u, 0x08038421u, 0x02022FECu, 0x02024280u, 0x80u), (b.Callback2, b.BattleCallback, b.TypeFlags, b.HitMarker, b.NoAnimationsMask));
        Assert.Equal((0x020244D0u, 12, 4, 20), (b.SpritesDataPointer, b.BarsPointerOffset, b.BarCount, b.BarStride));
        Assert.Equal((4, 8, 12, 16), (b.MaxOffset, b.OldOffset, b.ReceivedOffset, b.CurrentOffset));
        Assert.Equal((0x030022C4u, 0x0816CC01u, 0x0816CC55u), (map.Intro!.Callback2, map.Intro.IntroCallback, map.Intro.EndIntroCallback));
    }

    [Fact]
    public void SkipIntroSwitchesCallbackOnlyWhileTheIntroRuns()
    {
        var map = Emerald();
        var intro = map.Intro!;
        var ram = new GbaRam();
        var on = new ComfortSwitches(SkipIntro: true);

        ram.Set(intro.Callback2, 0x08000001);   // some other callback (title screen, overworld): untouched
        Assert.False(ComfortRuntime.Apply(ram, ram, map, on).IntroSkipped);
        Assert.Equal(0x08000001u, ram.U32(intro.Callback2));

        ram.Set(intro.Callback2, intro.IntroCallback);
        Assert.False(ComfortRuntime.Apply(ram, ram, map, new ComfortSwitches()).Any);   // switch off: no write
        Assert.Equal(intro.IntroCallback, ram.U32(intro.Callback2));

        Assert.True(ComfortRuntime.Apply(ram, ram, map, on).IntroSkipped);
        Assert.Equal(intro.EndIntroCallback, ram.U32(intro.Callback2));
        Assert.False(ComfortRuntime.Apply(ram, ram, map, on).Any);   // already past the intro
    }

    [Fact]
    public void NoBattleAnimationsSetsTheHitMarkerBitOnlyInASoloBattle()
    {
        var map = Emerald();
        var b = map.Battle!;
        var on = new ComfortSwitches(NoBattleAnimations: true);
        var ram = Battle(b);
        ram.Set(b.HitMarker, 0x1u);

        Assert.True(ComfortRuntime.Apply(ram, ram, map, on).AnimationsOff);
        Assert.Equal(0x81u, ram.U32(b.HitMarker));   // other bits kept
        Assert.False(ComfortRuntime.Apply(ram, ram, map, on).Any);   // already set

        var link = Battle(b, link: true);
        Assert.False(ComfortRuntime.Apply(link, link, map, on).Any);
        Assert.Equal(0u, link.U32(b.HitMarker));

        var overworld = new GbaRam();
        Assert.False(ComfortRuntime.Apply(overworld, overworld, map, on).Any);
        Assert.Equal(0u, overworld.U32(b.HitMarker));
    }

    [Fact]
    public void FastBarsJumpAnimatingBarsToTheirTargetInRawAndFixedPointModes()
    {
        var map = Emerald();
        var b = map.Battle!;
        var ram = Battle(b);
        Bar(ram, b, 0, max: 200, old: 150, received: 60, current: 120);               // raw HP bar, damage: target 90
        Bar(ram, b, 1, max: 40, old: 30, received: 25, current: 30 << 8);              // fixed-point HP bar (small max), target 5
        Bar(ram, b, 2, max: 100, old: 10, received: -50, current: 25);                 // exp bar, gain (negative received): target 60
        Bar(ram, b, 3, max: 200, old: 150, received: 60, current: -32768);             // not started: untouched

        var change = ComfortRuntime.Apply(ram, ram, map, new ComfortSwitches(FastBars: true));

        Assert.Equal(3, change.BarsJumped);
        Assert.Equal(90, Current(ram, b, 0));
        Assert.Equal(5 << 8, Current(ram, b, 1));
        Assert.Equal(60, Current(ram, b, 2));
        Assert.Equal(-32768, Current(ram, b, 3));
        Assert.Equal(0, ComfortRuntime.Apply(ram, ram, map, new ComfortSwitches(FastBars: true)).BarsJumped);   // already there
    }

    [Fact]
    public void FastBarsKeepTheTargetInsideZeroAndMaxAndSkipFinishedBars()
    {
        var map = Emerald();
        var b = map.Battle!;
        var ram = Battle(b);
        Bar(ram, b, 0, max: 100, old: 20, received: 500, current: 10);   // overkill: clamps to 0
        Bar(ram, b, 1, max: 100, old: 90, received: -500, current: 95);  // exp overflow: clamps to max
        Bar(ram, b, 2, max: 100, old: 50, received: 10, current: 0);     // finished (0): untouched

        ComfortRuntime.Apply(ram, ram, map, new ComfortSwitches(FastBars: true));

        Assert.Equal(0, Current(ram, b, 0));
        Assert.Equal(100, Current(ram, b, 1));
        Assert.Equal(0, Current(ram, b, 2));
    }

    [Fact]
    public void FastBarsLeaveLinkBattlesAndTheOverworldAlone()
    {
        var map = Emerald();
        var b = map.Battle!;
        var link = Battle(b, link: true);
        Bar(link, b, 0, max: 200, old: 150, received: 60, current: 120);
        var before = (byte[])link.Ewram.Clone();

        Assert.False(ComfortRuntime.Apply(link, link, map, new ComfortSwitches(FastBars: true, NoBattleAnimations: true)).Any);
        Assert.Equal(before, link.Ewram);

        var overworld = Battle(b);
        overworld.Set(b.Callback2, 0x08000001);   // not the battle callback
        Bar(overworld, b, 0, max: 200, old: 150, received: 60, current: 120);
        Assert.False(ComfortRuntime.Apply(overworld, overworld, map, new ComfortSwitches(FastBars: true)).Any);
        Assert.Equal(120, Current(overworld, b, 0));
    }

    [Fact]
    public void BattleSwitchesStayQuietWhenTheBarPointersAreNotSetUpYet()
    {
        var map = Emerald();
        var b = map.Battle!;
        var ram = new GbaRam();
        ram.Set(b.Callback2, b.BattleCallback);   // battle callback running, sprite data pointer still null

        var change = ComfortRuntime.Apply(ram, ram, map, new ComfortSwitches(FastBars: true));

        Assert.Equal(0, change.BarsJumped);
        Assert.False(change.Any);
    }

    [Fact]
    public void SwitchesOffWriteNothingAtAll()
    {
        var memory = Ram(out var bytes);
        var map = Emerald();
        var at = Offset(map.Printers);
        bytes[at + map.ActiveOffset] = 1;
        bytes[at + map.TextSpeedOffset] = 3;
        bytes[at + map.DelayCounterOffset] = 3;
        bytes[Offset(map.AllowRunning)] = 0x03;
        var before = (byte[])bytes.Clone();

        var change = ComfortRuntime.Apply(memory, memory, map, new ComfortSwitches());

        Assert.False(change.Any);
        Assert.Equal(before, bytes);
    }

    [Fact]
    public void UnmappedMemoryIsNeverWrittenAndNeverThrows()
    {
        var empty = new ByteArrayGameMemory(0x03000000, new byte[16]);   // none of the comfort addresses are inside
        var change = ComfortRuntime.Apply(empty, empty, Emerald(), new ComfortSwitches(InstantText: true, RunAnywhere: true));
        Assert.False(change.Any);
    }

    [Fact]
    public void OnlyAnOfficialNonHackDumpWithAMapSupportsComfort()
    {
        LibraryEntry Entry(string code, string sha, bool hack) =>
            new(GameSystem.GameBoyAdvance, "Pokémon Emerald Version", code, "USA/Europe", 3, "e.gba", sha, DateTimeOffset.UnixEpoch, "e.gba", hack);

        Assert.True(ComfortRuntime.Supports(Entry("BPEE", EmeraldSha, hack: false)));
        Assert.False(ComfortRuntime.Supports(Entry("BPEE", EmeraldSha, hack: true)));
        Assert.False(ComfortRuntime.Supports(Entry("BPEE", new string('0', 64), hack: false)));   // unknown hash (patched or hacked)
        Assert.False(ComfortRuntime.Supports(Entry("", EmeraldSha, hack: false)));
        Assert.False(ComfortRuntime.Supports(Entry("ZZZZ", EmeraldSha, hack: false)));
    }

    [Fact]
    public void ApplyingNeverTouchesAFileOnDisk()
    {
        var rom = Path.Combine(root, "game.gba");
        File.WriteAllBytes(rom, [1, 2, 3, 4]);
        var before = File.ReadAllBytes(rom);
        var memory = Ram(out _);

        ComfortRuntime.Apply(memory, memory, Emerald(), new ComfortSwitches(true, true));

        Assert.Equal(before, File.ReadAllBytes(rom));
        Assert.Equal(["game.gba"], Directory.GetFileSystemEntries(root).Select(Path.GetFileName));
    }

    [Fact]
    public void SwitchesAreStoredPerGameAndDefaultToOff()
    {
        var library = Path.Combine(root, "library");
        var store = new GameSettingsStore(library);
        var a = Path.Combine(root, "a.gba");
        var b = Path.Combine(root, "b.gba");
        File.WriteAllBytes(a, [1]);
        File.WriteAllBytes(b, [2]);

        Assert.False(store.Read(a).Comfort.Any);
        store.SaveComfort(a, new ComfortSwitches(InstantText: true));

        Assert.Equal(new ComfortSwitches(InstantText: true), store.Read(a).Comfort);
        Assert.False(store.Read(b).Comfort.Any);
        store.SaveComfort(a, new ComfortSwitches(RunAnywhere: true));
        Assert.Equal(new ComfortSwitches(RunAnywhere: true), store.Read(a).Comfort);
        store.SaveComfort(a, new ComfortSwitches(SkipIntro: true, FastBars: true, NoBattleAnimations: true));
        Assert.Equal(new ComfortSwitches(SkipIntro: true, FastBars: true, NoBattleAnimations: true), store.Read(a).Comfort);
        Assert.False(store.Read(b).Comfort.Any);
    }
}
