using Xunit;

namespace Tallgrass.Core.Tests;

public class BatterySaveManagerTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("tallgrass-battery-").FullName;
    private readonly string _savePath;

    public BatterySaveManagerTests()
    {
        _savePath = Path.Combine(_root, "nested", "red.sav");
    }

    public void Dispose()
    {
        Directory.Delete(_root, recursive: true);
        GC.SuppressFinalize(this);
    }

    private sealed class FakeSaveRamCore : ISaveRamCore
    {
        public byte[] Current = [];
        public byte[]? LastSetSaveRam;

        public byte[] GetSaveRam() => Current;

        public void SetSaveRam(byte[] data) => LastSetSaveRam = data;
    }

    private sealed class ManualClock
    {
        public DateTimeOffset Now { get; set; } = new(2026, 9, 26, 0, 0, 0, TimeSpan.Zero);

        public DateTimeOffset Get() => Now;
    }

    [Fact]
    public void LoadIfPresentReturnsFalseWhenNoSaveFileExists()
    {
        var core = new FakeSaveRamCore();
        var manager = new BatterySaveManager(core, _savePath);

        Assert.False(manager.LoadIfPresent());
        Assert.Null(core.LastSetSaveRam);
    }

    [Fact]
    public void LoadIfPresentReadsTheFileAndSetsItOnTheCore()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_savePath)!);
        File.WriteAllBytes(_savePath, [1, 2, 3]);
        var core = new FakeSaveRamCore();
        var manager = new BatterySaveManager(core, _savePath);

        Assert.True(manager.LoadIfPresent());
        Assert.Equal(new byte[] { 1, 2, 3 }, core.LastSetSaveRam);
    }

    [Fact]
    public void TickDoesNothingWhenSaveRamIsUnchanged()
    {
        var core = new FakeSaveRamCore { Current = [] };
        var manager = new BatterySaveManager(core, _savePath);

        Assert.False(manager.Tick());
        Assert.False(File.Exists(_savePath));
    }

    [Fact]
    public void TickDoesNotFlushBeforeTheIntervalElapses()
    {
        var clock = new ManualClock();
        var core = new FakeSaveRamCore { Current = [7, 7] };
        var manager = new BatterySaveManager(core, _savePath, TimeSpan.FromSeconds(30), clock.Get);

        Assert.False(manager.Tick());

        clock.Now = clock.Now.AddSeconds(29);
        Assert.False(manager.Tick());
        Assert.False(File.Exists(_savePath));
    }

    [Fact]
    public void TickFlushesOnceTheIntervalElapsesFromTheFirstChange()
    {
        var clock = new ManualClock();
        var core = new FakeSaveRamCore { Current = [7, 7] };
        var manager = new BatterySaveManager(core, _savePath, TimeSpan.FromSeconds(30), clock.Get);

        manager.Tick(); // first sight of the change: starts the 30s timer
        clock.Now = clock.Now.AddSeconds(30);

        Assert.True(manager.Tick());
        Assert.Equal(new byte[] { 7, 7 }, File.ReadAllBytes(_savePath));
    }

    [Fact]
    public void TickDoesNotFlushAgainOnceCaughtUp()
    {
        var clock = new ManualClock();
        var core = new FakeSaveRamCore { Current = [7, 7] };
        var manager = new BatterySaveManager(core, _savePath, TimeSpan.FromSeconds(30), clock.Get);
        manager.Tick();
        clock.Now = clock.Now.AddSeconds(30);
        Assert.True(manager.Tick());

        clock.Now = clock.Now.AddSeconds(30);
        Assert.False(manager.Tick());
    }

    [Fact]
    public void FlushNowWritesImmediatelyRegardlessOfTheTimer()
    {
        var core = new FakeSaveRamCore { Current = [4, 2] };
        var manager = new BatterySaveManager(core, _savePath);

        Assert.True(manager.FlushNow());
        Assert.Equal(new byte[] { 4, 2 }, File.ReadAllBytes(_savePath));
    }

    [Fact]
    public void FlushNowReturnsFalseWhenNothingChanged()
    {
        var core = new FakeSaveRamCore { Current = [] };
        var manager = new BatterySaveManager(core, _savePath);

        Assert.False(manager.FlushNow());
        Assert.False(File.Exists(_savePath));
    }

    [Fact]
    public void EmptySaveRamNeverOverwritesAnExistingSave()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_savePath)!);
        File.WriteAllBytes(_savePath, [9, 9, 9]);
        var core = new FakeSaveRamCore { Current = [] };
        var manager = new BatterySaveManager(core, _savePath);
        manager.LoadIfPresent();

        Assert.False(manager.FlushNow());
        Assert.Equal(new byte[] { 9, 9, 9 }, File.ReadAllBytes(_savePath));
    }

    [Fact]
    public void DisposeFlushesAPendingChange()
    {
        var core = new FakeSaveRamCore { Current = [5] };
        using (var manager = new BatterySaveManager(core, _savePath))
        {
            manager.Tick();
        }

        Assert.Equal(new byte[] { 5 }, File.ReadAllBytes(_savePath));
    }

    [Fact]
    public void FlushLeavesNoTempFileBehind()
    {
        var core = new FakeSaveRamCore { Current = [1, 2, 3] };
        var manager = new BatterySaveManager(core, _savePath);

        manager.FlushNow();

        Assert.False(File.Exists(_savePath + ".tmp"));
    }

    [Fact]
    public void QuietFlushWaitsForQuiet()
    {
        // V200-27 test 27 (melonDS DS): a save that keeps changing every second is not flushed until it has been unchanged for 2 s.
        var clock = new ManualClock();
        var core = new FakeSaveRamCore { Current = [0] };
        var manager = new BatterySaveManager(core, _savePath, clock: clock.Get, quietFlush: true, waitForStart: true);
        Assert.False(manager.Tick()); // before StartFrom nothing is written
        manager.StartFrom([0]);
        for (byte i = 1; i <= 5; i++)
        {
            core.Current = [i];
            clock.Now += TimeSpan.FromSeconds(1);
            Assert.False(manager.Tick());
        }

        Assert.False(File.Exists(_savePath));
        clock.Now += TimeSpan.FromSeconds(1);
        Assert.False(manager.Tick());
        clock.Now += TimeSpan.FromSeconds(1);
        Assert.True(manager.Tick());
        Assert.Equal(new byte[] { 5 }, File.ReadAllBytes(_savePath));

        core.Current = [6];
        Assert.True(manager.FlushNow()); // quit: at once
        Assert.Equal(new byte[] { 6 }, File.ReadAllBytes(_savePath));
    }
}
