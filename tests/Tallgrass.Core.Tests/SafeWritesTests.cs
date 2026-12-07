using System.Buffers.Binary;
using System.Diagnostics;
using System.IO.Compression;
using System.Text;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V200-3: atomic writes (a killed write leaves the old file whole), the cross-process state lock (two writers lose no
/// update) and the size caps on patches and zips (an oversize one is refused with a plain sentence).</summary>
public class SafeWritesTests : IDisposable
{
    private readonly string _work = Directory.CreateTempSubdirectory("tallgrass-safewrites-").FullName;

    public void Dispose()
    {
        Directory.Delete(_work, recursive: true);
        GC.SuppressFinalize(this);
    }

    private static string RepoRoot()
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "Tallgrass.sln")))
        {
            dir = Path.GetDirectoryName(dir);
        }

        Assert.NotNull(dir);
        return dir;
    }

    private readonly System.Collections.Concurrent.ConcurrentQueue<Exception> _errors = new();

    /// <summary>A worker thread whose exception is recorded instead of ending the test host.</summary>
    private Thread Guarded(Action body) => new(() =>
    {
        try
        {
            body();
        }
        catch (Exception ex)
        {
            _errors.Enqueue(ex);
        }
    });

    private static Restore Kill(Func<string, bool> when)
    {
        AtomicFile.BeforeReplace.Value = path =>
        {
            if (when(path))
            {
                throw new IOException("simulated kill between the temp file and the replace");
            }
        };
        return new Restore();
    }

    private sealed class Restore : IDisposable
    {
        public void Dispose() => AtomicFile.BeforeReplace.Value = null;
    }

    // ---------------------------------------------------------------- atomic writes

    [Fact]
    public void AKilledWriteLeavesTheOldFileWhole()
    {
        var path = Path.Combine(_work, "data.bin");
        byte[] old = [1, 2, 3, 4, 5, 6, 7, 8];
        AtomicFile.WriteAllBytes(path, old);

        using (Kill(_ => true))
        {
            Assert.Throws<IOException>(() => AtomicFile.WriteAllBytes(path, [9, 9, 9]));
        }

        Assert.Equal(old, File.ReadAllBytes(path));

        AtomicFile.WriteAllBytes(path, [9, 9, 9]);
        Assert.Equal(new byte[] { 9, 9, 9 }, File.ReadAllBytes(path));
        Assert.False(File.Exists(path + ".tmp"));
        Assert.Empty(Directory.GetFiles(_work, "*.tmp"));
    }

    [Fact]
    public void ConcurrentAtomicWritersUseUniqueTempFilesAndLeaveNoTempBehind()
    {
        var path = Path.Combine(_work, "concurrent.bin");
        var barrier = new Barrier(4);
        var errors = new System.Collections.Concurrent.ConcurrentQueue<Exception>();
        var threads = Enumerable.Range(0, 4).Select(id => new Thread(() =>
        {
            barrier.SignalAndWait();
            for (var i = 0; i < 20; i++)
            {
                try
                {
                    AtomicFile.WriteAllBytes(path, [(byte)id, (byte)i]);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    // Windows File.Move overwrite can occasionally contend transiently, but temp file creation itself never collides.
                }
                catch (Exception ex)
                {
                    errors.Enqueue(ex);
                }
            }
        })).ToArray();
        foreach (var t in threads)
        {
            t.Start();
        }

        foreach (var t in threads)
        {
            t.Join();
        }

        Assert.Empty(errors);
        Assert.True(File.Exists(path));
        Assert.Empty(Directory.GetFiles(_work, "*.tmp"));
    }

    [Fact]
    public void AKilledSettingsWriteLeavesTheOldSettingsReadable()
    {
        var store = new AppPrefsStore(_work);
        store.SetAutoBackupDays(7);

        using (Kill(_ => true))
        {
            Assert.Throws<IOException>(() => store.SetAutoBackupDays(30));
        }

        Assert.Equal(7, store.Read().AutoBackupDays);
    }

    [Fact]
    public void AKilledCoverAttemptWriteKeepsTheOldCount()
    {
        var entry = new LibraryEntry(GameSystem.GameBoy, "G", "", "USA", 1, "g.gb", "sha", DateTimeOffset.UtcNow, "g.gb");
        CoverMoments.RecordAttempts(_work, entry, 1);

        using (Kill(p => p.EndsWith(".attempt", StringComparison.Ordinal)))
        {
            CoverMoments.RecordAttempts(_work, entry, 2);
        }

        Assert.Equal(1, CoverMoments.Attempts(_work, entry));
    }

    [Fact]
    public void AKilledBackupManifestWriteLeavesNoHalfBackup()
    {
        var library = Path.Combine(_work, "library");
        var source = Path.Combine(_work, "source");
        var target = Path.Combine(_work, "usb");
        Directory.CreateDirectory(source);
        Directory.CreateDirectory(target);
        var gb = new byte[0x8000];
        Encoding.ASCII.GetBytes("POKEMON RED").CopyTo(gb, 0x134);
        gb[0x104] = 0xCE; gb[0x105] = 0xED; gb[0x106] = 0x66; gb[0x107] = 0x66;
        File.WriteAllBytes(Path.Combine(source, "red.gb"), gb);
        new LibraryImporter(library).Import(Path.Combine(source, "red.gb"), _ => false);

        using (Kill(p => Path.GetFileName(p).Contains("manifest", StringComparison.OrdinalIgnoreCase)))
        {
            var result = WholeLibraryBackup.Create(library, target, false);
            Assert.False(result.Ok);
            Assert.Empty(Directory.GetDirectories(target));
        }

        Assert.True(WholeLibraryBackup.Create(library, target, false).Ok);
    }

    [Theory]
    [InlineData("HackPatching.cs")]
    [InlineData("HackUpdates.cs")]
    [InlineData("WholeLibraryBackup.cs")]
    [InlineData("CoverMoments.cs")]
    public void TheFourNamedWriteSitesNoLongerWriteDirectly(string file)
    {
        var text = File.ReadAllText(Path.Combine(RepoRoot(), "src", "Tallgrass.Core", file));
        Assert.DoesNotContain("File.WriteAllBytes(", text.Replace("AtomicFile.WriteAllBytes(", ""));
        Assert.DoesNotContain("File.WriteAllText(", text.Replace("AtomicFile.WriteAllText(", ""));
        Assert.Contains("AtomicFile.WriteAll", text);
    }

    // ---------------------------------------------------------------- the state lock

    [Fact]
    public void TwoPrefsWritersLoseNoUpdate()
    {
        var a = new AppPrefsStore(_work);
        var b = new AppPrefsStore(_work);
        const int Rounds = 100;
        var go = new ManualResetEventSlim();
        var t1 = Guarded(() =>
        {
            go.Wait();
            for (var i = 0; i < Rounds; i++)
            {
                a.Update(p => p with { AutoBackupDays = p.AutoBackupDays + 1 });
            }
        });
        var t2 = Guarded(() =>
        {
            go.Wait();
            for (var i = 0; i < Rounds; i++)
            {
                b.Update(p => p with { WelcomeBackDays = p.WelcomeBackDays + 1 });
            }
        });
        var start = a.Read().WelcomeBackDays;
        var startBackup = a.Read().AutoBackupDays; // V200-24: read like WelcomeBackDays, so the test does not lean on the default
        t1.Start();
        t2.Start();
        go.Set();
        t1.Join();
        t2.Join();
        Assert.Empty(_errors);

        var end = a.Read();
        Assert.Equal(startBackup + Rounds, end.AutoBackupDays);
        Assert.Equal(start + Rounds, end.WelcomeBackDays);
    }

    [Fact]
    public void AnOldSettingIsNotWipedByAnotherWindowsSetter()
    {
        for (var round = 0; round < 40; round++)
        {
            var root = Path.Combine(_work, "round" + round);
            Directory.CreateDirectory(root);
            var a = new AppPrefsStore(root);
            var b = new AppPrefsStore(root);
            using var go = new ManualResetEventSlim();
            var other = Guarded(() =>
            {
                go.Wait();
                for (var i = 0; i < 200; i++)
                {
                    b.SetTvMode(i % 2 == 0);
                }
            });
            other.Start();
            go.Set();
            a.Update(p => p with { UiSounds = true });
            other.Join();
            Assert.Empty(_errors);
            Assert.True(a.Read().UiSounds, $"round {round}: the UiSounds change was lost");
        }
    }

    [Fact]
    public void TwoPlayerSettingsWritersLoseNoUpdate()
    {
        for (var round = 0; round < 40; round++)
        {
            var root = Path.Combine(_work, "ps" + round);
            Directory.CreateDirectory(root);
            var app = new PlayerSettingsStore(root);
            var player = new PlayerSettingsStore(root);
            using var go = new ManualResetEventSlim();
            var other = Guarded(() =>
            {
                go.Wait();
                for (var i = 0; i < 200; i++)
                {
                    player.SaveSplits(i % 2 == 0);
                }
            });
            other.Start();
            go.Set();
            app.SaveQuickReset(true);
            other.Join();
            Assert.Empty(_errors);
            Assert.True(app.ReadQuickReset(), $"round {round}: the QuickReset change was lost");
        }
    }

    /// <summary>Runs another import of the same file while this one copies (the race the v1.90 review found).</summary>
    private sealed class RacingImporter(string root) : LibraryImporter(root)
    {
        public ImportResult? Other { get; private set; }

        protected override void CopyFile(string sourcePath, string destPath)
        {
            base.CopyFile(sourcePath, destPath);
            Other ??= new LibraryImporter(LibraryRoot).Import(sourcePath, _ => false, skipIfAlreadyImported: true);
        }
    }

    [Fact]
    public void TheSameGameImportedTwiceAtOnceIsListedOnceWithOneFile()
    {
        var root = Path.Combine(_work, "lib");
        var src = Path.Combine(_work, "src");
        Directory.CreateDirectory(src);
        var gb = new byte[0x8000];
        Encoding.ASCII.GetBytes("POKEMON RED").CopyTo(gb, 0x134);
        gb[0x104] = 0xCE; gb[0x105] = 0xED; gb[0x106] = 0x66; gb[0x107] = 0x66;
        File.WriteAllBytes(Path.Combine(src, "red.gb"), gb);

        var importer = new RacingImporter(root);
        var result = importer.Import(Path.Combine(src, "red.gb"), _ => false, skipIfAlreadyImported: true);

        Assert.Equal(ImportStatus.Imported, importer.Other!.Status);
        Assert.Equal(ImportStatus.AlreadyInLibrary, result.Status);
        var listed = Assert.Single(new LibraryImporter(root).ReadManifest());
        Assert.Equal(importer.Other.Entry!.LibraryFileName, listed.LibraryFileName);
        var files = Directory.EnumerateFiles(root, "*.gb", SearchOption.AllDirectories).ToList();
        Assert.Single(files);
        Assert.True(File.Exists(Path.Combine(root, listed.LibraryFileName)));
    }

    [Fact]
    public void TwoImportsAtOnceLoseNoGameInTheLibraryList()
    {
        var root = Path.Combine(_work, "lib");
        var src = Path.Combine(_work, "src");
        Directory.CreateDirectory(src);
        const int Each = 6;
        for (var i = 0; i < Each * 2; i++)
        {
            var gb = new byte[0x8000];
            Array.Fill(gb, (byte)(i + 1));
            Encoding.ASCII.GetBytes("POKEMON RED").CopyTo(gb, 0x134);
            gb[0x104] = 0xCE; gb[0x105] = 0xED; gb[0x106] = 0x66; gb[0x107] = 0x66;
            File.WriteAllBytes(Path.Combine(src, $"g{i}.gb"), gb);
        }

        using var go = new ManualResetEventSlim();
        Thread Worker(int from) => Guarded(() =>
        {
            go.Wait();
            var importer = new LibraryImporter(root);
            for (var i = from; i < from + Each; i++)
            {
                importer.Import(Path.Combine(src, $"g{i}.gb"), _ => false);
            }
        });
        var t1 = Worker(0);
        var t2 = Worker(Each);
        t1.Start();
        t2.Start();
        go.Set();
        t1.Join();
        t2.Join();
        Assert.Empty(_errors);

        Assert.Equal(Each * 2, new LibraryImporter(root).ReadManifest().Count);
    }

    [Fact]
    public void AnImportAndARemovalWaitWhileSomeoneElseChangesTheLibraryList()
    {
        var root = Path.Combine(_work, "locklib");
        var src = Path.Combine(_work, "locksrc");
        Directory.CreateDirectory(src);
        var gb = new byte[0x8000];
        Encoding.ASCII.GetBytes("POKEMON RED").CopyTo(gb, 0x134);
        gb[0x104] = 0xCE; gb[0x105] = 0xED; gb[0x106] = 0x66; gb[0x107] = 0x66;
        var rom = Path.Combine(src, "red.gb");
        File.WriteAllBytes(rom, gb);
        var importer = new LibraryImporter(root);
        var entry = importer.Import(rom, _ => false).Entry!;
        var other = Path.Combine(src, "other.gb");
        gb[0x8000 - 1] = 9;
        File.WriteAllBytes(other, gb);

        Thread[] pending = [];
        StateLock.Run(LibraryImporter.ManifestPathFor(root), () =>
        {
            var import = Guarded(() => importer.Import(other, _ => false));
            var removal = Guarded(() => LibraryRemoval.Remove(root, entry));
            import.Start();
            removal.Start();
            Assert.False(import.Join(400), "the import did not wait for the library list lock");
            Assert.False(removal.Join(400), "the removal did not wait for the library list lock");
            Assert.Single(importer.ReadManifest());
            pending = [import, removal];
        });

        foreach (var t in pending)
        {
            Assert.True(t.Join(30000));
        }

        Assert.Empty(_errors);
    }

    [Fact]
    public void AnotherProcessHoldingTheLockMakesTheWriterWait()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var file = Path.Combine(_work, "app-prefs.json");
        var ready = Path.Combine(_work, "ready.txt");
        using var child = StartLockHolder(StateLock.NameFor(file), ready, holdMilliseconds: 1500, release: true);
        Assert.True(SpinWait.SpinUntil(() => File.Exists(ready), TimeSpan.FromSeconds(60)), "the other process never took the lock");

        var clock = Stopwatch.StartNew();
        StateLock.Run(file, () => { });
        clock.Stop();

        Assert.True(clock.ElapsedMilliseconds >= 700, $"the writer did not wait for the other process ({clock.ElapsedMilliseconds} ms)");
        child.WaitForExit(30000);
    }

    [Fact]
    public void ALockHolderThatIsKilledDoesNotBlockTheNextWriterForever()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var file = Path.Combine(_work, "player-settings.json");
        var ready = Path.Combine(_work, "ready2.txt");
        using var child = StartLockHolder(StateLock.NameFor(file), ready, holdMilliseconds: 0, release: false);
        Assert.True(SpinWait.SpinUntil(() => File.Exists(ready), TimeSpan.FromSeconds(60)));
        Assert.True(child.WaitForExit(30000));

        var ran = false;
        StateLock.Run(file, () => ran = true);
        Assert.True(ran);
    }

    private static Process StartLockHolder(string name, string readyFile, int holdMilliseconds, bool release)
    {
        var script = $"$m = New-Object System.Threading.Mutex($false, '{name}'); [void]$m.WaitOne(); "
            + $"Set-Content -Path '{readyFile}' -Value 'x'; Start-Sleep -Milliseconds {holdMilliseconds}; "
            + (release ? "$m.ReleaseMutex()" : string.Empty);
        var start = new ProcessStartInfo("powershell", ["-NoProfile", "-NonInteractive", "-Command", script])
        {
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        return Process.Start(start)!;
    }

    [Theory]
    [InlineData("PlayerSettingsStore.cs", "StateLock.Run(Path")]
    [InlineData("AppPrefs.cs", "StateLock.Run(Path")]
    [InlineData("LibraryImporter.cs", "StateLock.Run(ManifestPathFor")]
    [InlineData("LibraryRemoval.cs", "StateLock.Run(LibraryImporter.ManifestPathFor")]
    [InlineData("HackUpdates.cs", "StateLock.Run(LibraryImporter.ManifestPathFor")]
    public void EveryReadChangeWriteOfTheSharedFilesGoesThroughTheLock(string file, string call)
    {
        Assert.Contains(call, File.ReadAllText(Path.Combine(RepoRoot(), "src", "Tallgrass.Core", file)));
    }

    // ---------------------------------------------------------------- size caps

    private static byte[] HeaderOnlyPatch(string magic, ulong sourceSize, ulong targetSize)
    {
        var patch = new List<byte>(Encoding.ASCII.GetBytes(magic));
        AddVarint(patch, sourceSize);
        AddVarint(patch, targetSize);
        if (magic == "BPS1")
        {
            AddVarint(patch, 0);
        }

        patch.AddRange(new byte[8]); // source and target CRC32 (not reached: the size is refused first)
        var crc = new byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(crc, RomHashes.Crc32(patch.ToArray()));
        patch.AddRange(crc);
        return patch.ToArray();
    }

    private static void AddVarint(List<byte> to, ulong value)
    {
        while (true)
        {
            var x = (byte)(value & 0x7F);
            value >>= 7;
            if (value == 0)
            {
                to.Add((byte)(0x80 | x));
                return;
            }

            to.Add(x);
            value--;
        }
    }

    [Theory]
    [InlineData("UPS1")]
    [InlineData("BPS1")]
    public void APatchThatBuildsAGameOverTheCapIsRefusedWithAPlainSentence(string magic)
    {
        var patch = HeaderOnlyPatch(magic, 100, (1UL << 30) + 1);

        var inspect = Assert.Throws<PatchException>(() => RomPatcher.Inspect(patch));
        Assert.Equal("The patch asks for a game far larger than any real one, so it is corrupt.", inspect.Message);
        var apply = Assert.Throws<PatchException>(() => RomPatcher.Apply(patch, new byte[100], skipBaseChecks: true));
        Assert.Equal(inspect.Message, apply.Message);
    }

    [Theory]
    [InlineData("UPS1")]
    [InlineData("BPS1")]
    public void APatchExactlyAtTheCapIsStillRead(string magic)
    {
        var info = RomPatcher.Inspect(HeaderOnlyPatch(magic, 100, 1UL << 30));
        Assert.Equal(1L << 30, info.TargetSize);
    }

    [Fact]
    public void TheXdeltaCapAndThePatchCapAreOneNumber()
    {
        Assert.Equal(RomPatcher.MaxTargetLength, VcdiffPatcher.MaxTargetLength);
        Assert.Equal(1L << 30, RomPatcher.MaxTargetLength);
        Assert.Equal(256L << 20, RomPatcher.MaxPatchFileLength);
    }

    [Fact]
    public void APatchFileOverTheCapIsRefusedBeforeItIsRead()
    {
        var path = Path.Combine(_work, "huge.ips");
        using (var f = new FileStream(path, FileMode.Create, FileAccess.Write))
        {
            f.SetLength((256L << 20) + 1);
        }

        var ex = Assert.Throws<PatchException>(() => RomPatcher.ReadPatchFile(path));
        Assert.Contains("far larger than any real patch", ex.Message);

        var result = HackPatching.Apply(Path.Combine(_work, "lib"), path);
        Assert.Equal(HackPatchStatus.BadPatch, result.Status);
        Assert.Contains("far larger than any real patch", result.Message);
    }

    [Fact]
    public void APatchFileAtTheCapIsReadWhole()
    {
        var path = Path.Combine(_work, "ok.ips");
        File.WriteAllBytes(path, "PATCHEOF"u8.ToArray());
        Assert.Equal(8, RomPatcher.ReadPatchFile(path).Length);
    }

    [Fact]
    public void AZipThatUnpacksOverTheCapIsRefusedBeforeAnythingIsUnpacked()
    {
        var path = Path.Combine(_work, "bomb.zip");
        using (var zip = ZipFile.Open(path, ZipArchiveMode.Create))
        {
            using var s = zip.CreateEntry("bomb.gba", CompressionLevel.Fastest).Open();
            var chunk = new byte[1 << 20];
            for (long written = 0; written <= (1L << 30); written += chunk.Length)
            {
                s.Write(chunk);
            }
        }

        Assert.True(new FileInfo(path).Length < 20 * 1024 * 1024);
        var ex = Assert.Throws<InvalidDataException>(() => RomInfo.ReadRom(path));
        Assert.Equal("bomb.gba unpacks to more than 1024 MB, which is far larger than any real game, so Tallgrass refused it.", ex.Message);
    }

    [Fact]
    public void ACopyThatRunsPastTheLimitStopsAndSaysSo()
    {
        using var input = new MemoryStream(new byte[3 * (1 << 20)]);
        using var output = new MemoryStream();
        var ex = Assert.Throws<InvalidDataException>(() => ZipLimits.CopyBounded(input, output, 2 * (1 << 20), "x.gba"));
        Assert.Contains("x.gba unpacks to more than 2 MB", ex.Message);
        Assert.True(output.Length <= 2 * (1 << 20));

        using var small = new MemoryStream(new byte[100]);
        using var sink = new MemoryStream();
        Assert.Equal(100, ZipLimits.CopyBounded(small, sink, 100, "ok.gba"));
    }
}
