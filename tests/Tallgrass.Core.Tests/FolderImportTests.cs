using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V200-15: "Add folder" imports a whole folder of mixed files in one step, every skipped file has one plain reason, and
/// an encrypted 3DS dump is refused at import (not at Play). All files are synthetic bytes in scratch temp folders; no real ROM.</summary>
public sealed class FolderImportTests : IDisposable
{
    private readonly string _scratch = Directory.CreateTempSubdirectory("tallgrass-v200-15-").FullName;

    private string Source => Path.Combine(_scratch, "source");

    private string Library => Path.Combine(_scratch, "library");

    public FolderImportTests()
    {
        Directory.CreateDirectory(Source);
        Directory.CreateDirectory(Library);
    }

    public void Dispose()
    {
        foreach (var f in Directory.EnumerateFiles(_scratch, "*", SearchOption.AllDirectories))
        {
            File.SetAttributes(f, FileAttributes.Normal);
        }

        Directory.Delete(_scratch, recursive: true);
        GC.SuppressFinalize(this);
    }

    private string Write(string relative, byte[] bytes)
    {
        var path = Path.Combine(Source, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, bytes);
        return path;
    }

    private static byte[] GbRom(string title)
    {
        var h = new byte[0x8000];
        Encoding.ASCII.GetBytes(title).CopyTo(h, 0x134);
        h[0x104] = 0xCE; h[0x105] = 0xED; h[0x106] = 0x66; h[0x107] = 0x66;
        return h;
    }

    /// <summary>A synthetic NCSD whose partition-0 NCCH has neither the NoCrypto nor the FixedKey flag: what an encrypted retail dump
    /// looks like to <see cref="ThreeDsCrypto"/>. Headers only; there is no game in it.</summary>
    internal static byte[] EncryptedStyleNcsd()
    {
        var img = new byte[0x4200];
        "NCSD"u8.CopyTo(img.AsSpan(0x100));
        BinaryPrimitives.WriteUInt32LittleEndian(img.AsSpan(0x120), 0x4000 / 0x200);
        "NCCH"u8.CopyTo(img.AsSpan(0x4100));
        Encoding.ASCII.GetBytes("CTR-P-TEST").CopyTo(img, 0x4150);
        img[0x418F] = 0x00;
        return img;
    }

    private static byte[] Zip(string entryName, byte[] content)
    {
        using var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            using var s = zip.CreateEntry(entryName).Open();
            s.Write(content);
        }

        return ms.ToArray();
    }

    private sealed class Recorder : IProgress<ImportProgress>
    {
        public List<ImportProgress> Seen { get; } = [];

        public Action<ImportProgress>? Then { get; init; }

        public void Report(ImportProgress value)
        {
            Seen.Add(value);
            Then?.Invoke(value);
        }
    }

    [Fact]
    public void AMixedFolderImportsInOneStepAndEverySkipHasOnePlainReason()
    {
        var red = Write("red.gb", GbRom("POKEMON RED"));
        var blue = Write(Path.Combine("sub", "deeper", "blue.gb"), GbRom("POKEMON BLUE"));
        var copy = Write(Path.Combine("sub", "red copy.gb"), GbRom("POKEMON RED"));
        var notes = Write("notes.txt", Encoding.ASCII.GetBytes("not a game"));
        var picture = Write(Path.Combine("sub", "cover.png"), [0x89, 0x50, 0x4E, 0x47]);
        var cia = Write(Path.Combine("sub", "game.cia"), new byte[0x400]);
        var sevenZip = Write("pack.7z", [0x37, 0x7A, 0xBC, 0xAF]);
        var emptyZip = Write("readme.zip", Zip("readme.txt", Encoding.ASCII.GetBytes("hello")));
        var fake = Write("fake.gba", new byte[0x400]);
        var encrypted = Write(Path.Combine("3ds", "locked.3ds"), EncryptedStyleNcsd());
        var hidden = Write("desktop.ini", Encoding.ASCII.GetBytes("[x]"));
        File.SetAttributes(hidden, FileAttributes.Hidden | FileAttributes.System);
        var progress = new Recorder();

        var summary = LibraryImportBatch.Run(Library, [Source], progress: progress);

        Assert.Equal(2, summary.Imported.Count);
        var reasons = summary.Files.ToDictionary(f => f.Path, f => f.Reason, StringComparer.OrdinalIgnoreCase);
        Assert.Null(reasons[red]);
        Assert.Null(reasons[blue]);
        Assert.Equal(LibraryImportBatch.Reasons.Already, reasons[copy]);
        Assert.Equal(LibraryImportBatch.Reasons.Cia, reasons[cia]);
        Assert.Equal(LibraryImportBatch.Reasons.OtherArchive, reasons[sevenZip]);
        Assert.Equal(LibraryImportBatch.Reasons.ZipWithoutGame, reasons[emptyZip]);
        Assert.Equal(LibraryImportBatch.Reasons.NotRecognised, reasons[fake]);
        Assert.Equal(LibraryImportBatch.Reasons.Encrypted, reasons[encrypted]);

        // Every game-type file has exactly one result; V200-19: the notes and the picture are counted, never opened or listed,
        // and the hidden system file is not looked at at all.
        Assert.Equal(8, summary.Files.Count);
        Assert.DoesNotContain(notes, reasons.Keys);
        Assert.DoesNotContain(picture, reasons.Keys);
        Assert.DoesNotContain(hidden, reasons.Keys);
        Assert.Equal(2, summary.LeftOut);
        Assert.Equal([notes, picture], summary.LeftOutFiles.Order(StringComparer.OrdinalIgnoreCase)); // V200-19 G3: named for the report
        Assert.Equal(6, summary.Skipped.Count);
        Assert.All(summary.Skipped, s => Assert.False(string.IsNullOrWhiteSpace(s.Reason)));

        // Progress counts up to the total, one report per file plus the end.
        Assert.Equal(9, progress.Seen.Count);
        Assert.All(progress.Seen, p => Assert.Equal(8, p.Total));
        Assert.Equal(8, progress.Seen[^1].Done);
        Assert.Contains("encrypted dump", summary.Describe(), StringComparison.Ordinal);
    }

    [Fact]
    public void AnEncryptedStyle3dsFileIsRefusedAtImportWithItsReasonAndNothingIsCopied()
    {
        var bare = Write("locked.3ds", EncryptedStyleNcsd());
        var zipped = Write("locked-zip.zip", Zip("locked.cci", EncryptedStyleNcsd()));

        var summary = LibraryImportBatch.Run(Library, [bare, zipped]);

        Assert.Empty(summary.Imported);
        Assert.Equal(2, summary.Encrypted);
        Assert.All(summary.Files, f => Assert.Equal(LibraryImportBatch.Reasons.Encrypted, f.Reason));
        Assert.Empty(new LibraryImporter(Library).ReadManifest());
        Assert.Empty(Directory.EnumerateFiles(Library, "*.3ds", SearchOption.AllDirectories));
        Assert.Equal("2 3DS games are encrypted dumps; Tallgrass plays decrypted dumps only.", summary.Describe());
        Assert.True(File.Exists(bare)); // the original is never touched
    }

    [Fact]
    public void StopEndsTheImportBetweenFilesAndSaysHowManyWereNotLookedAt()
    {
        Write("a.gb", GbRom("POKEMON RED"));
        Write("b.gb", GbRom("POKEMON BLUE"));
        Write("c.gb", GbRom("POKEMON YELLOW"));
        using var cancel = new CancellationTokenSource();
        var progress = new Recorder { Then = p => { if (p.Done == 1) cancel.Cancel(); } };

        var summary = LibraryImportBatch.Run(Library, [Source], progress: progress, cancel: cancel.Token);

        Assert.Equal(2, summary.Imported.Count);
        Assert.Equal(1, summary.NotReached);
        Assert.Contains("Stopped before the last file.", summary.Describe(), StringComparison.Ordinal);
        Assert.Equal(2, new LibraryImporter(Library).ReadManifest().Count);
    }

    [Fact]
    public void AFolderOfNonGameFilesIsNeverOpenedFileByFile()
    {
        Write("red.gb", GbRom("POKEMON RED"));
        for (var i = 0; i < 40; i++)
        {
            Write(Path.Combine("browser cache", $"entry{i}.tmp"), [1, 2, 3]);
        }

        Write("empty.gb", []); // an empty file is not a game either
        // A locked non-game file: opening it would fail ("could not be read"); it is only counted.
        using var locked = new FileStream(Write("locked.dat", [1]), FileMode.Open, FileAccess.Read, FileShare.None);

        var summary = LibraryImportBatch.Run(Library, [Source]);

        Assert.Single(summary.Imported);
        Assert.Equal(0, summary.Failed);
        Assert.Equal(42, summary.LeftOut);
        Assert.Single(summary.Files);
        Assert.StartsWith("Added ", summary.Describe(), StringComparison.Ordinal);

        var none = LibraryImportBatch.Run(Library, [Path.Combine(Source, "browser cache")]);
        Assert.Equal("No games found: the 40 files there are not games.", none.Describe());
    }

    [Fact]
    public void AWholeDriveIsNotSearchedAndThePadBrowserNeverOffersIt()
    {
        var drive = Path.GetPathRoot(_scratch)!;
        Assert.True(LibraryImportBatch.IsDriveRoot(drive));
        Assert.False(LibraryImportBatch.IsDriveRoot(_scratch));

        var opened = new List<string>();
        var scan = LibraryImportBatch.Expand(Library, [drive], opened.Add, LibraryImportBatch.MaxFolderGames, LibraryImportBatch.MaxFolderFiles, CancellationToken.None);
        Assert.Empty(opened); // nothing on the drive was opened
        Assert.Equal(LibraryImportBatch.Reasons.WholeDrive, Assert.Single(scan.Refused).Reason);

        var summary = LibraryImportBatch.Run(Library, [drive]);
        Assert.Empty(summary.Imported);
        Assert.Contains("is a whole drive, so it was not searched", summary.Describe(), StringComparison.Ordinal);

        var onDrive = FolderBrowser.Open([new FolderRow("Drive", drive)]).Enter();
        Assert.Equal(drive, onDrive.Folder);
        Assert.DoesNotContain(onDrive.Rows, r => r.UseThis);
        var inFolder = FolderBrowser.Open([new FolderRow("Scratch", _scratch)]).Enter();
        Assert.True(inFolder.Rows[0].UseThis); // an ordinary folder still offers it
    }

    /// <summary>V200-19 G2 (skeptic finding 2): a picked junction that points at a drive root is refused as a whole drive before
    /// anything is opened, not walked until the file cap trips.</summary>
    [Fact]
    public void AJunctionToADriveRootIsRefusedAsAWholeDrive()
    {
        // Outside _scratch on purpose: Dispose walks _scratch, and it must never walk into a drive through the link.
        var link = Path.Combine(Path.GetTempPath(), "tallgrass-v200-19-junction-" + Guid.NewGuid().ToString("N"));
        var drive = Path.GetPathRoot(_scratch)!;
        using (var mklink = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe", $"/c mklink /J \"{link}\" \"{drive}\"")
        {
            CreateNoWindow = true,
            UseShellExecute = false,
            RedirectStandardOutput = true,
        })!)
        {
            mklink.StandardOutput.ReadToEnd();
            mklink.WaitForExit();
        }

        Assert.True(Directory.Exists(link), "the junction could not be made");
        try
        {
            var opened = new List<string>();
            var scan = LibraryImportBatch.Expand(Library, [link], opened.Add, LibraryImportBatch.MaxFolderGames, LibraryImportBatch.MaxFolderFiles, CancellationToken.None);

            Assert.Empty(opened);
            Assert.Equal(LibraryImportBatch.Reasons.WholeDrive, Assert.Single(scan.Refused).Reason);
            Assert.Empty(scan.Files);
        }
        finally
        {
            Directory.Delete(link); // the junction only, never its target
        }
    }

    [Fact]
    public void AFolderWithTooManyFilesIsRefusedWholeWithAPlainMessage()
    {
        for (var i = 0; i < 6; i++)
        {
            Write($"game{i}.gb", GbRom("POKEMON RED"));
        }

        var tooManyGames = LibraryImportBatch.Expand(Library, [Source], null, maxGames: 5, LibraryImportBatch.MaxFolderFiles, CancellationToken.None);
        Assert.Empty(tooManyGames.Files);
        Assert.Equal(LibraryImportBatch.Reasons.TooManyFiles, Assert.Single(tooManyGames.Refused).Reason);

        var tooManyFiles = LibraryImportBatch.Expand(Library, [Source], null, LibraryImportBatch.MaxFolderGames, maxFiles: 3, CancellationToken.None);
        Assert.Empty(tooManyFiles.Files);
        Assert.Single(tooManyFiles.Refused);

        Assert.Equal(6, LibraryImportBatch.Expand(Library, [Source]).Files.Count); // under the real limits: all six
        Assert.Equal(8, LibraryImportBatch.MaxFolderDepth);
    }

    [Fact]
    public void FoldersDeeperThanTheLimitAreNotSearched()
    {
        var deep = Path.Combine([.. Enumerable.Range(0, LibraryImportBatch.MaxFolderDepth + 1).Select(i => $"d{i}")]);
        Write(Path.Combine(deep, "too-deep.gb"), GbRom("POKEMON RED"));
        Write(Path.Combine(Path.GetDirectoryName(deep)!, "deep-enough.gb"), GbRom("POKEMON BLUE"));

        var scan = LibraryImportBatch.Expand(Library, [Source]);

        Assert.Equal("deep-enough.gb", Path.GetFileName(Assert.Single(scan.Files)));
    }

    [Fact]
    public void StopWorksWhileTheFolderIsStillBeingSearched()
    {
        for (var i = 0; i < 5; i++)
        {
            Write(Path.Combine($"folder{i}", "a.gb"), GbRom("POKEMON RED"));
        }

        using var stop = new CancellationTokenSource();
        var opened = 0;
        Assert.Throws<OperationCanceledException>(() => LibraryImportBatch.Expand(Library, [Source], _ =>
        {
            if (++opened == 2)
            {
                stop.Cancel(); // pressed while the second folder is being opened
            }
        }, LibraryImportBatch.MaxFolderGames, LibraryImportBatch.MaxFolderFiles, stop.Token));
        Assert.Equal(2, opened); // no folder after it was opened

        var summary = LibraryImportBatch.Run(Library, [Source], cancel: stop.Token);
        Assert.Equal("Stopped while looking in the folder. Nothing was added.", summary.Describe());
        Assert.Empty(new LibraryImporter(Library).ReadManifest());
    }

    [Fact]
    public void AFolderHoldingTheLibraryLeavesTheLibraryOutWithAReason()
    {
        Write("red.gb", GbRom("POKEMON RED"));
        var library = Path.Combine(Source, "Tallgrass Library");
        LibraryImportBatch.Run(library, [Path.Combine(Source, "red.gb")]);
        Write("blue.gb", GbRom("POKEMON BLUE"));

        var summary = LibraryImportBatch.Run(library, [Source]);

        var own = Assert.Single(summary.Files, f => f.Path.Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(library)), StringComparison.OrdinalIgnoreCase));
        Assert.Equal(LibraryImportBatch.Reasons.OwnLibrary, own.Reason);
        Assert.DoesNotContain(summary.Files, f => f.Path.StartsWith(library + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase));
        Assert.Single(summary.Imported);
        Assert.Equal(LibraryImportBatch.Reasons.Already, Assert.Single(summary.Files, f => f.Path.EndsWith("red.gb", StringComparison.Ordinal)).Reason);
    }
}
