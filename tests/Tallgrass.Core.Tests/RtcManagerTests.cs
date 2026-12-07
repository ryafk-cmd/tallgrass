using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Same shape as BatterySaveManagerTests — RtcManager is BatterySaveManager's flush-on-dirty-timer
/// logic reused for a GBC MBC3's RTC registers instead of its SRAM (task 1.4-RTC).</summary>
public class RtcManagerTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("tallgrass-rtc-").FullName;
    private readonly string _rtcPath;

    public RtcManagerTests()
    {
        _rtcPath = Path.Combine(_root, "nested", "gold.rtc");
    }

    public void Dispose()
    {
        Directory.Delete(_root, recursive: true);
        GC.SuppressFinalize(this);
    }

    private sealed class FakeRtcCore : IRtcCore
    {
        public byte[] Current = [];
        public byte[]? LastSetRtcState;

        public byte[] GetRtcState() => Current;

        public void SetRtcState(byte[] data) => LastSetRtcState = data;
    }

    private sealed class ManualClock
    {
        public DateTimeOffset Now { get; set; } = new(2026, 9, 26, 0, 0, 0, TimeSpan.Zero);

        public DateTimeOffset Get() => Now;
    }

    [Fact]
    public void LoadIfPresentReturnsFalseWhenNoRtcFileExists()
    {
        var core = new FakeRtcCore();
        var manager = new RtcManager(core, _rtcPath);

        Assert.False(manager.LoadIfPresent());
        Assert.Null(core.LastSetRtcState);
    }

    [Fact]
    public void LoadIfPresentReadsTheFileAndSetsItOnTheCore()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_rtcPath)!);
        File.WriteAllBytes(_rtcPath, [1, 2, 3]);
        var core = new FakeRtcCore();
        var manager = new RtcManager(core, _rtcPath);

        Assert.True(manager.LoadIfPresent());
        Assert.Equal(new byte[] { 1, 2, 3 }, core.LastSetRtcState);
    }

    [Fact]
    public void TickDoesNothingForACartridgeWithNoRtcChip()
    {
        // A non-MBC3-RTC cartridge (or GBA entirely) reports zero bytes for RETRO_MEMORY_RTC.
        var core = new FakeRtcCore { Current = [] };
        var manager = new RtcManager(core, _rtcPath);

        Assert.False(manager.Tick());
        Assert.False(File.Exists(_rtcPath));
    }

    [Fact]
    public void TickDoesNotFlushBeforeTheIntervalElapses()
    {
        var clock = new ManualClock();
        var core = new FakeRtcCore { Current = [7, 7] };
        var manager = new RtcManager(core, _rtcPath, TimeSpan.FromSeconds(30), clock.Get);

        Assert.False(manager.Tick());

        clock.Now = clock.Now.AddSeconds(29);
        Assert.False(manager.Tick());
        Assert.False(File.Exists(_rtcPath));
    }

    [Fact]
    public void TickFlushesOnceTheIntervalElapsesFromTheFirstChange()
    {
        var clock = new ManualClock();
        var core = new FakeRtcCore { Current = [7, 7] };
        var manager = new RtcManager(core, _rtcPath, TimeSpan.FromSeconds(30), clock.Get);

        manager.Tick();
        clock.Now = clock.Now.AddSeconds(30);

        Assert.True(manager.Tick());
        Assert.Equal(new byte[] { 7, 7 }, File.ReadAllBytes(_rtcPath));
    }

    [Fact]
    public void FlushNowWritesImmediatelyRegardlessOfTheTimer()
    {
        var core = new FakeRtcCore { Current = [4, 2] };
        var manager = new RtcManager(core, _rtcPath);

        Assert.True(manager.FlushNow());
        Assert.Equal(new byte[] { 4, 2 }, File.ReadAllBytes(_rtcPath));
    }

    [Fact]
    public void EmptyRtcStateNeverOverwritesAnExistingFile()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_rtcPath)!);
        File.WriteAllBytes(_rtcPath, [9, 9, 9]);
        var core = new FakeRtcCore { Current = [] };
        var manager = new RtcManager(core, _rtcPath);
        manager.LoadIfPresent();

        Assert.False(manager.FlushNow());
        Assert.Equal(new byte[] { 9, 9, 9 }, File.ReadAllBytes(_rtcPath));
    }

    [Fact]
    public void DisposeFlushesAPendingChange()
    {
        var core = new FakeRtcCore { Current = [5] };
        using (var manager = new RtcManager(core, _rtcPath))
        {
            manager.Tick();
        }

        Assert.Equal(new byte[] { 5 }, File.ReadAllBytes(_rtcPath));
    }

    [Fact]
    public void FlushLeavesNoTempFileBehind()
    {
        var core = new FakeRtcCore { Current = [1, 2, 3] };
        var manager = new RtcManager(core, _rtcPath);

        manager.FlushNow();

        Assert.False(File.Exists(_rtcPath + ".tmp"));
    }
}
