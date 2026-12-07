using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V13-4: a 3DS game's save (Azahar's SD card files) packed into the library, restored before play, kept in
/// history and in update backups.</summary>
public class ThreeDsSaveSyncTests : IDisposable
{
    private const string Card = "Nintendo 3DS/00000000000000000000000000000000/00000000000000000000000000000000";
    private const string MainRel = Card + "/title/00040000/00164800/data/00000001/main";
    private const string MetaRel = Card + "/title/00040000/00164800/data/00000001.metadata";
    private const string ExtRel = Card + "/extdata/00000000/00001648/metadata";

    private readonly string _root = Directory.CreateTempSubdirectory("tallgrass-3dsave-").FullName;

    public void Dispose()
    {
        Directory.Delete(_root, recursive: true);
        GC.SuppressFinalize(this);
    }

    private string Scratch => Path.Combine(_root, "scratch");

    private string Sdmc => ThreeDsSaveSync.SdmcFolder(Scratch);

    private string Rom => Path.Combine(_root, "lib", "Nintendo3DS", "sun.zip");

    private void WriteCard(string rel, byte[] bytes)
    {
        var path = Path.Combine(Sdmc, rel);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, bytes);
    }

    private byte[] ReadCard(string rel) => File.ReadAllBytes(Path.Combine(Sdmc, rel));

    private void GameWritesASave(byte fill)
    {
        WriteCard(MainRel, Enumerable.Repeat(fill, 4096).ToArray());
        WriteCard(MetaRel, [0x10, 0, 0, 0, 1, 0, 0, 0, 1, 0, 0, 0, 0, 0, 0, 0]);
        WriteCard(ExtRel, [7, 7]);
    }

    [Fact]
    public void NoLibrarySaveEmptiesTheScratchCardSoAnOldSaveNeverComesBack()
    {
        GameWritesASave(0x11);
        var sync = new ThreeDsSaveSync(Scratch, Rom);

        Assert.False(sync.SyncBeforeSession());
        Assert.False(Directory.Exists(Sdmc));
        Assert.False(sync.Flush());
        Assert.False(File.Exists(ThreeDsSaveSync.PackPath(Rom)));
    }

    [Fact]
    public void ASaveIsPackedOnlyOnceItHasSettledAndRestoresExactly()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Rom)!);
        var sync = new ThreeDsSaveSync(Scratch, Rom);
        sync.SyncBeforeSession();

        GameWritesASave(0x22);
        Assert.False(sync.Tick()); // just written: wait one more tick in case the game is still writing
        Assert.True(sync.Tick());
        Assert.False(sync.Tick()); // unchanged: no new pack
        Assert.Equal(Enumerable.Repeat((byte)0x22, 4096), ThreeDsSaveSync.ReadMainSave(sync.Pack));

        // A later session on a wiped scratch dir gets every file back: save data, format record and extdata.
        Directory.Delete(Scratch, recursive: true);
        Assert.True(new ThreeDsSaveSync(Scratch, Rom).SyncBeforeSession());
        Assert.Equal(Enumerable.Repeat((byte)0x22, 4096), ReadCard(MainRel));
        Assert.Equal(16, ReadCard(MetaRel).Length);
        Assert.Equal([7, 7], ReadCard(ExtRel));
    }

    [Fact]
    public void PackBytesDependOnlyOnContentSoHistoryKeepsOneCopy()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Rom)!);
        var sync = new ThreeDsSaveSync(Scratch, Rom);
        sync.SyncBeforeSession();
        GameWritesASave(0x33);
        Assert.True(sync.Flush());
        var first = File.ReadAllBytes(sync.Pack);

        // Same contents written again later (new timestamps): the pack is byte-identical.
        Thread.Sleep(20);
        GameWritesASave(0x33);
        Assert.True(sync.Flush());
        Assert.Equal(first, File.ReadAllBytes(sync.Pack));

        var history = new SaveHistory(LibrarySavePaths.HistoryFolder(Rom));
        var v1 = history.SnapshotSaveEnd(sync.Pack);
        var again = history.SnapshotSaveEnd(sync.Pack);
        Assert.Equal(v1, again);
        Assert.Single(history.ListVersions());
    }

    [Fact]
    public void HistoryRestoreBringsAnOlderSaveBackIntoTheGame()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Rom)!);
        var history = new SaveHistory(LibrarySavePaths.HistoryFolder(Rom));
        var sync = new ThreeDsSaveSync(Scratch, Rom);
        sync.SyncBeforeSession();
        GameWritesASave(0x44);
        sync.Flush();
        var old = history.SnapshotSaveEnd(sync.Pack)!;

        GameWritesASave(0x55);
        sync.Flush();
        history.SnapshotSaveEnd(sync.Pack);

        history.Restore(sync.Pack, old);
        Assert.True(new ThreeDsSaveSync(Scratch, Rom).SyncBeforeSession());
        Assert.Equal(Enumerable.Repeat((byte)0x44, 4096), ReadCard(MainRel));
    }

    [Fact]
    public void AnEmptyCardNeverReplacesTheLibrarySave()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Rom)!);
        var sync = new ThreeDsSaveSync(Scratch, Rom);
        sync.SyncBeforeSession();
        GameWritesASave(0x66);
        sync.Flush();
        var kept = File.ReadAllBytes(sync.Pack);

        Directory.Delete(Sdmc, recursive: true); // e.g. the scratch dir was cleaned while playing
        Assert.True(sync.Flush());
        Assert.Equal(kept, File.ReadAllBytes(sync.Pack));
        Assert.False(File.Exists(sync.Pack + ".tmp"));
    }

    [Fact]
    public void APackEntryThatEscapesTheCardIsRefused()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Rom)!);
        using (var zip = ZipFile.Open(ThreeDsSaveSync.PackPath(Rom), ZipArchiveMode.Create))
        {
            zip.CreateEntry("../../evil.txt");
        }

        Assert.Throws<InvalidDataException>(() => new ThreeDsSaveSync(Scratch, Rom).SyncBeforeSession());
        Assert.False(File.Exists(Path.Combine(_root, "evil.txt")));
    }

    [Fact]
    public void UpdateBackupKeepsThePackWhereTheImporterPutsThe3dsGame()
    {
        var library = Path.Combine(_root, "Library");
        var source = Path.Combine(_root, "in", "Pokemon Sun.3ds");
        Directory.CreateDirectory(Path.GetDirectoryName(source)!);
        File.WriteAllBytes(source, Ncsd());
        var imported = new LibraryImporter(library).Import(source, _ => false);
        var entry = Assert.IsType<LibraryEntry>(imported.Entry);
        Assert.Equal(GameSystem.Nintendo3DS, entry.System);
        var romPath = Path.Combine(library, entry.LibraryFileName);
        Assert.Equal("Nintendo3DS", Path.GetFileName(Path.GetDirectoryName(romPath)));

        var sync = new ThreeDsSaveSync(Path.Combine(_root, "scratch2"), romPath);
        sync.SyncBeforeSession();
        var card = ThreeDsSaveSync.SdmcFolder(Path.Combine(_root, "scratch2"));
        Directory.CreateDirectory(Path.Combine(card, "x"));
        File.WriteAllBytes(Path.Combine(card, "x", "main"), [1, 2, 3]);
        Assert.True(sync.Flush());
        var packed = File.ReadAllBytes(sync.Pack);

        var backup = LibraryBackup.Create(library, "1.3.0");
        var backedUp = Path.Combine(backup, Path.GetRelativePath(library, sync.Pack));
        Assert.Equal(packed, File.ReadAllBytes(backedUp));
        Assert.False(File.Exists(Path.Combine(backup, entry.LibraryFileName)));

        File.WriteAllBytes(sync.Pack, [0]);
        LibraryBackup.Restore(library, backup);
        Assert.Equal(packed, File.ReadAllBytes(sync.Pack));
    }

    [Fact]
    public void ALockedCardFileAtQuitKeepsTheOldPackAndSalvagesTheNewestCard()
    {
        // Review V13-7 (M1): a scanner holding a card file at quit must not throw, must not touch the old pack, and must
        // leave a copy of the newest card because the next launch empties it.
        GameWritesASave(0x11);
        var first = new ThreeDsSaveSync(Scratch, Rom);
        first.SyncBeforeSession();
        GameWritesASave(0x11);
        Assert.True(first.Flush());
        var oldPack = File.ReadAllBytes(first.Pack);

        var sync = new ThreeDsSaveSync(Scratch, Rom);
        Assert.True(sync.SyncBeforeSession());
        GameWritesASave(0x22);
        using var hold = new FileStream(Path.Combine(Sdmc, MainRel), FileMode.Open, FileAccess.ReadWrite, FileShare.None);

        Assert.True(sync.Flush()); // the old pack is still there; no exception
        Assert.NotNull(sync.Problem);
        Assert.Equal(oldPack, File.ReadAllBytes(sync.Pack));
        Assert.NotEmpty(Directory.GetDirectories(Path.GetDirectoryName(Sdmc)!, "sdmc-unsaved-*"));
    }

    [Fact]
    public void ACorruptPackThrowsInvalidDataAndStaysUntouched()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Rom)!);
        var pack = ThreeDsSaveSync.PackPath(Rom);
        File.WriteAllBytes(pack, [1, 2, 3, 4]);

        Assert.Throws<InvalidDataException>(() => new ThreeDsSaveSync(Scratch, Rom).SyncBeforeSession());
        Assert.Equal(new byte[] { 1, 2, 3, 4 }, File.ReadAllBytes(pack));
    }

    [Fact]
    public void SyncBeforeSessionHandlesBackslashDirEntriesAndRejectsOversizedMainSave()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Rom)!);
        var pack = ThreeDsSaveSync.PackPath(Rom);
        using (var fs = File.Create(pack))
        using (var zip = new System.IO.Compression.ZipArchive(fs, System.IO.Compression.ZipArchiveMode.Create))
        {
            zip.CreateEntry("sub\\dir\\");
            var main = zip.CreateEntry("Nintendo 3DS/id0/id1/title/00040000/00055d00/data/00000001/main");
            using var s = main.Open();
            s.Write([1, 2, 3, 4]);
        }

        Assert.True(new ThreeDsSaveSync(Scratch, Rom).SyncBeforeSession());
        Assert.True(Directory.Exists(Path.Combine(Sdmc, "sub", "dir")));
        Assert.Equal(new byte[] { 1, 2, 3, 4 }, ThreeDsSaveSync.ReadMainSave(pack));

        // Oversized main save (> MaxMainSaveBytes) is refused without unbounded MemoryStream growth.
        var bombPack = Path.Combine(Path.GetDirectoryName(Rom)!, "bomb.3dsave");
        using (var fs = File.Create(bombPack))
        using (var zip = new System.IO.Compression.ZipArchive(fs, System.IO.Compression.ZipArchiveMode.Create))
        {
            var entry = zip.CreateEntry("Nintendo 3DS/id0/id1/title/00040000/00055d00/data/00000001/main", System.IO.Compression.CompressionLevel.Optimal);
            using var s = entry.Open();
            var zeros = new byte[1024 * 1024];
            for (var i = 0; i < (ThreeDsSaveSync.MaxMainSaveBytes / zeros.Length) + 1; i++)
            {
                s.Write(zeros);
            }
        }

        Assert.Throws<InvalidDataException>(() => ThreeDsSaveSync.ReadMainSave(bombPack));
    }

    /// <summary>A minimal NCSD image the importer identifies as 3DS (magic at 0x100, partition 0 NCCH at 0x4000).</summary>
    private static byte[] Ncsd()
    {
        var img = new byte[0x4200];
        Encoding.ASCII.GetBytes("NCSD").CopyTo(img, 0x100);
        BinaryPrimitives.WriteUInt32LittleEndian(img.AsSpan(0x120), 0x20);
        Encoding.ASCII.GetBytes("NCCH").CopyTo(img, 0x4100);
        return img;
    }
}
