using System.Security.Cryptography;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>V200-27 B5 (plans/V200-27.md section 5, tests 8-11, 24, 26, 29): a DS session on melonDS DS in the order PlaySession
/// runs it: migration, load, DsSaveRam.Prepare, StartFrom, ticks, quit flush. The fake core acts like LibretroCore.SetMemory
/// (copies at most its own size; a 0-size core takes nothing).</summary>
public class DsSaveRamTests : IDisposable
{
    private const int Cart = 524288;
    private readonly string _root = Directory.CreateTempSubdirectory("tallgrass-dsram-").FullName;
    private readonly string _rom;
    private readonly string _sav;
    private readonly ManualClock _clock = new();

    public DsSaveRamTests()
    {
        _rom = Path.Combine(_root, "lib", "X.nds");
        _sav = Path.ChangeExtension(_rom, ".sav");
        Directory.CreateDirectory(Path.GetDirectoryName(_rom)!);
        File.WriteAllBytes(_rom, [1]);
    }

    public void Dispose()
    {
        AtomicFile.BeforeReplace.Value = null;
        Directory.Delete(_root, recursive: true);
        GC.SuppressFinalize(this);
    }

    private sealed class FakeDsCore(int size) : ISaveRamCore
    {
        public byte[] Ram = new byte[size];
        public bool IgnoreWrites;

        public byte[] GetSaveRam() => (byte[])Ram.Clone();

        public void SetSaveRam(byte[] data)
        {
            if (Ram.Length == 0 || data.Length == 0 || IgnoreWrites)
            {
                return;
            }

            Array.Copy(data, Ram, Math.Min(data.Length, Ram.Length));
        }
    }

    private sealed class ManualClock
    {
        public DateTimeOffset Now { get; set; } = new(2026, 11, 15, 0, 0, 0, TimeSpan.Zero);
    }

    private static byte[] Pattern(int length)
    {
        var bytes = new byte[length];
        for (var i = 0; i < length; i++)
        {
            bytes[i] = (byte)(i * 7 + 3);
        }

        return bytes;
    }

    private static string Hash(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));

    /// <summary>PlaySession's start order for melonDS DS; returns null when the game must not start.</summary>
    private BatterySaveManager? Start(FakeDsCore core, out DsSaveRamResult ram)
    {
        var battery = new BatterySaveManager(core, _sav, clock: () => _clock.Now, quietFlush: true, waitForStart: true);
        ram = DsSaveRam.Prepare(core, _rom);
        if (!ram.MayStart)
        {
            battery.Dispose();
            return null;
        }

        if (ram.Baseline is { } baseline)
        {
            battery.StartFrom(baseline);
        }

        return battery;
    }

    private void Play(BatterySaveManager battery, int seconds)
    {
        for (var i = 0; i < seconds; i++)
        {
            _clock.Now += TimeSpan.FromSeconds(1);
            battery.TryTick();
        }
    }

    [Theory]
    [InlineData(Cart + 122)]
    [InlineData(262144)]
    public void OddSizeLoadsLikeLegacy(int fileLength)
    {
        var file = Pattern(fileLength);
        File.WriteAllBytes(_sav, file);
        var core = new FakeDsCore(Cart);

        using (var battery = Start(core, out var ram))
        {
            Assert.NotNull(battery);
            var n = Math.Min(fileLength, Cart);
            Assert.Equal(file[..n], core.Ram[..n]);
            Assert.All(core.Ram[n..], b => Assert.Equal(0xFF, b));
            Assert.Equal(file, File.ReadAllBytes(Path.Combine(DsSaveMigration.BackupFolder(_rom), "library.sav")));

            // challenge note 2: load and ticks with no game write leave the library byte-identical
            Play(battery!, 5);
        }

        Assert.Equal(file, File.ReadAllBytes(_sav));
    }

    [Fact]
    public void ZeroByteFileActsAsNoSave()
    {
        File.WriteAllBytes(_sav, []);
        var core = new FakeDsCore(Cart);

        using (var battery = Start(core, out _))
        {
            Assert.All(core.Ram, b => Assert.Equal(0xFF, b));
            Play(battery!, 5);
        }

        Assert.Empty(File.ReadAllBytes(_sav));
        Assert.False(Directory.Exists(DsSaveMigration.BackupFolder(_rom)));
    }

    [Fact]
    public void FailedCopyMeansNoStart()
    {
        File.WriteAllBytes(_sav, Pattern(262144));
        var hash = Hash(_sav);
        AtomicFile.BeforeReplace.Value = _ => throw new IOException("disk full");
        var core = new FakeDsCore(Cart);

        Assert.Null(Start(core, out var ram));
        Assert.False(ram.MayStart);
        Assert.Equal(hash, Hash(_sav));
        Assert.All(core.Ram, b => Assert.Equal(0, b));
    }

    [Fact]
    public void NewGameWritesNoFile()
    {
        var core = new FakeDsCore(Cart);
        using (var battery = Start(core, out var ram))
        {
            Assert.All(ram.Baseline!, b => Assert.Equal(0xFF, b));
            Play(battery!, 5);
            battery!.TryFlushNow();
        }

        Assert.False(File.Exists(_sav));
    }

    [Fact]
    public void ErrorScreenKeepsSave()
    {
        File.WriteAllBytes(_sav, Pattern(Cart));
        var hash = Hash(_sav);
        var core = new FakeDsCore(0);

        using (var battery = Start(core, out var ram))
        {
            Assert.Null(ram.Baseline);
            core.Ram = new byte[16]; // even if the core showed a buffer later, nothing is written
            Play(battery!, 5);
            battery!.TryFlushNow();
        }

        Assert.Equal(hash, Hash(_sav));
    }

    [Fact]
    public void QuitFlushesAtOnce()
    {
        File.WriteAllBytes(_sav, Pattern(Cart));
        var core = new FakeDsCore(Cart);
        using var battery = Start(core, out _)!;
        Play(battery, 3);

        core.Ram[100] ^= 0xFF; // the game saves 0.5 s before quit
        _clock.Now += TimeSpan.FromMilliseconds(500);
        Assert.True(battery.TryFlushNow());

        Assert.Equal(core.Ram, File.ReadAllBytes(_sav));
    }

    [Fact]
    public void NewCoreNeverTouchesScratch()
    {
        File.WriteAllBytes(_sav, Pattern(Cart));
        var scratch = Path.Combine(_root, "scratch", "X.sav");
        Directory.CreateDirectory(Path.GetDirectoryName(scratch)!);
        File.WriteAllBytes(scratch, new byte[Cart]);
        File.SetLastWriteTimeUtc(scratch, DateTime.UtcNow.AddDays(1)); // stale, newer, but not a valid save
        var library = Hash(_sav);
        var scratchHash = Hash(scratch);

        Assert.True(DsSaveMigration.Run(_rom, scratch, null, "test").MayStart);
        var core = new FakeDsCore(Cart);
        using (var battery = Start(core, out _))
        {
            Play(battery!, 4);
            battery!.TryFlushNow();
        }

        Assert.Equal(library, Hash(_sav));
        Assert.Equal(scratchHash, Hash(scratch));
    }

    [Fact]
    public void FlushErrorKeepsPlaying()
    {
        File.WriteAllBytes(_sav, Pattern(Cart));
        var core = new FakeDsCore(Cart);
        var battery = Start(core, out _)!;
        core.Ram[0] ^= 0xFF;
        var errors = new Queue<Exception>([new IOException("locked"), new UnauthorizedAccessException("read only"), new IOException("still locked")]);
        AtomicFile.BeforeReplace.Value = path =>
        {
            if (string.Equals(path, _sav, StringComparison.OrdinalIgnoreCase) && errors.TryDequeue(out var e))
            {
                throw e;
            }
        };

        Play(battery, 3); // waits 2 s of quiet, then the IOException
        Assert.Contains("locked", battery.LastError, StringComparison.Ordinal);
        Assert.False(battery.TryFlushNow()); // UnauthorizedAccessException, no throw
        Assert.Contains("read only", battery.LastError, StringComparison.Ordinal);
        battery.Dispose(); // the third error, no throw
        Assert.Equal(Pattern(Cart), File.ReadAllBytes(_sav));

        Play(battery, 1); // the buffer stayed dirty: the next tick writes it
        Assert.Null(battery.LastError);
        Assert.Equal(core.Ram, File.ReadAllBytes(_sav));
    }

    [Fact]
    public void SaveRamReadBackMismatchStops()
    {
        File.WriteAllBytes(_sav, Pattern(Cart));
        var hash = Hash(_sav);
        var core = new FakeDsCore(Cart) { IgnoreWrites = true };

        Assert.Null(Start(core, out var ram));
        Assert.False(ram.MayStart);
        Assert.Equal(hash, Hash(_sav));
        Assert.Equal("Tallgrass couldn't make a safety copy of this game's save, so it didn't start it. Nothing was changed.", DsSaveMigration.FailedText);
    }

    [Fact]
    public void RetryToastWords()
    {
        Assert.Equal("Couldn't write the save. Retrying.", DsSaveRam.RetryToast);
        Assert.True(DsSaveRam.RetryToast.Length <= 38);
        Assert.Equal(TimeSpan.FromSeconds(30), DsSaveRam.RetryToastGap);
    }
}
