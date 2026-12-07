using SkiaSharp;
using Tallgrass.Core;
using Xunit;
using static Tallgrass.App.Tests.MainWindowSupport;

namespace Tallgrass.App.Tests;

/// <summary>Task V200-10: the player's own art: png, jpg and webp, size limits, cover or hero, folder match by name, drops.</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed class CoverImportTests : HeadlessTestBase
{
    /// <summary>A plain test picture drawn here (a coloured rectangle with a circle), never real box art.</summary>
    internal static string TestPicture(string path, int width, int height, SKEncodedImageFormat format = SKEncodedImageFormat.Png)
    {
        using var surface = SKSurface.Create(new SKImageInfo(width, height));
        surface.Canvas.Clear(new SKColor(40, 90, 160));
        using var paint = new SKPaint { Color = new SKColor(240, 200, 60), IsAntialias = true };
        surface.Canvas.DrawCircle(width / 2f, height / 2f, Math.Min(width, height) / 3f, paint);
        using var image = surface.Snapshot();
        using var data = image.Encode(format, 90);
        File.WriteAllBytes(path, data.ToArray());
        return path;
    }

    [Fact]
    public async Task PngJpgAndWebpAreStoredAsPngCoversAndBadFilesAreRefused()
    {
        await Session.Dispatch(() =>
        {
            var dir = NewLibraryWithOneRedGame();
            var entry = new LibraryImporter(dir).ReadManifest().Single();
            foreach (var (name, format) in new[] { ("a.png", SKEncodedImageFormat.Png), ("a.jpg", SKEncodedImageFormat.Jpeg), ("a.webp", SKEncodedImageFormat.Webp) })
            {
                CustomCover.Reset(dir, entry);
                Assert.Null(CoverImport.ImportFile(dir, entry, TestPicture(Path.Combine(dir, name), 300, 450, format)));
                Assert.True(PngReader.Decode(File.ReadAllBytes(CustomCover.PathFor(dir, entry))) is { Width: 300, Height: 450 }, name);
            }

            Assert.NotNull(CoverImport.ImportFile(dir, entry, TestPicture(Path.Combine(dir, "tiny.png"), 32, 32)));
            File.WriteAllText(Path.Combine(dir, "fake.png"), "not a picture");
            Assert.NotNull(CoverImport.ImportFile(dir, entry, Path.Combine(dir, "fake.png")));
            Assert.NotNull(CoverImport.ImportFile(dir, entry, Path.Combine(dir, "a.gif")));
            Assert.True(PngReader.Decode(File.ReadAllBytes(CustomCover.PathFor(dir, entry))) is { Width: 300 }, "a refused file keeps the old cover");
            Assert.Empty(Directory.GetFiles(Path.Combine(dir, "Covers"), "*.tmp"));

            // a big hero is shrunk to 1920 on its long side and stored beside the cover
            Assert.Null(CoverImport.ImportFile(dir, entry, TestPicture(Path.Combine(dir, "Red_hero.png"), 3840, 1240), null, out var kind));
            Assert.Equal(ArtKind.Hero, kind);
            Assert.True(PngReader.Decode(File.ReadAllBytes(CustomArt.HeroPathFor(dir, entry))) is { Width: 1920 });
        }, CancellationToken.None);
    }

    [Fact]
    public async Task AFolderOfArtIsMatchedByNameAndDroppedPicturesAreArtNotGames()
    {
        await Session.Dispatch(async () =>
        {
            var dir = NewLibraryWithOneRedGame();
            var entry = new LibraryImporter(dir).ReadManifest().Single();
            var art = Directory.CreateDirectory(Path.Combine(dir, "my-art")).FullName;
            TestPicture(Path.Combine(art, "Pokemon Red.png"), 400, 600);
            TestPicture(Path.Combine(art, "Red_hero.jpg"), 920, 430, SKEncodedImageFormat.Jpeg);
            TestPicture(Path.Combine(art, "Zelda.png"), 400, 600);
            File.WriteAllText(Path.Combine(art, "readme.txt"), "x");
            var files = CoverImport.ArtFilesIn(art);
            Assert.Equal(3, files.Count);
            var r = CoverImport.ImportMatched(dir, [entry], files);
            Assert.Equal((1, 1, 1, 0), (r.Covers, r.Heroes, r.Unmatched, r.Refused));
            Assert.Equal("Saved 1 cover and 1 hero picture. 1 file matched no game.", CoverImport.Summary(r));
            Assert.True(CustomCover.Exists(dir, entry));
            Assert.True(CustomArt.HasHero(dir, entry));

            CustomCover.Reset(dir, entry);
            var window = new MainWindow(dir, _ => { });
            window.Show();
            Assert.False(window.DropArt([Path.Combine(dir, "red.gb")], null), "a game file is not art");
            Assert.True(window.DropArt([Path.Combine(art, "Pokemon Red.png")], null));
            await window.LastArtImport!; // V200-19 G4: the picture is stored off the UI thread
            Assert.True(CustomCover.Exists(dir, entry));
            window.Close();
            return 0;
        }, CancellationToken.None);
    }

    /// <summary>A PNG whose header claims <paramref name="side"/> x <paramref name="side"/> pixels but holds almost no data: what a
    /// small file with a huge picture looks like before it is decoded.</summary>
    private static string HugeHeaderPng(string path, int side)
    {
        static byte[] Chunk(string type, byte[] data)
        {
            var body = System.Text.Encoding.ASCII.GetBytes(type).Concat(data).ToArray();
            var chunk = new byte[12 + data.Length];
            System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(chunk, data.Length);
            body.CopyTo(chunk, 4);
            System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(chunk.AsSpan(8 + data.Length), RomHashes.Crc32(body));
            return chunk;
        }

        var ihdr = new byte[13];
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(ihdr, side);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(ihdr.AsSpan(4), side);
        ihdr[8] = 8; // bit depth
        ihdr[9] = 6; // RGBA
        byte[] png = [0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A, .. Chunk("IHDR", ihdr), .. Chunk("IDAT", [0x78, 0x9C, 0x03, 0x00]), .. Chunk("IEND", [])];
        File.WriteAllBytes(path, png);
        return path;
    }

    /// <summary>V200-19 G4 (review P2-8): the pixel size is checked from the header before any decode, so a tiny file claiming 30,000
    /// pixels a side is refused for its size (not "could not be read" after a failed or huge decode), and the old cover stays.</summary>
    [Fact]
    public async Task APictureTooLargeInPixelsIsRefusedBeforeItIsDecoded()
    {
        await Session.Dispatch(() =>
        {
            var dir = NewLibraryWithOneRedGame();
            var entry = new LibraryImporter(dir).ReadManifest().Single();
            Assert.Null(CoverImport.ImportFile(dir, entry, TestPicture(Path.Combine(dir, "ok.png"), 300, 450)));
            var huge = HugeHeaderPng(Path.Combine(dir, "Pokemon Red.png"), 30_000);
            Assert.True(new FileInfo(huge).Length < 1024);

            Assert.Equal($"is larger than {CustomArt.MaxSide} pixels", CoverImport.ImportFile(dir, entry, huge));
            Assert.True(PngReader.Decode(File.ReadAllBytes(CustomCover.PathFor(dir, entry))) is { Width: 300 }, "the old cover stays");
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    /// <summary>V200-19 G4 (review P2-8): a folder of pictures is decoded off the UI thread: the call hands the UI thread back before the
    /// work ends, a library move waits for it, and a second picture import is refused until it ends.</summary>
    [Fact]
    public async Task MatchingAFolderOfPicturesKeepsTheWindowResponsive()
    {
        await Session.Dispatch(async () =>
        {
            var dir = NewLibraryWithOneRedGame();
            var entry = new LibraryImporter(dir).ReadManifest().Single();
            var art = Directory.CreateDirectory(Path.Combine(dir, "my-art")).FullName;
            var files = new List<string> { TestPicture(Path.Combine(art, "Pokemon Red.png"), 2400, 3600) };
            for (var i = 0; i < 12; i++)
            {
                files.Add(TestPicture(Path.Combine(art, $"Other Game {i}.png"), 400, 600));
            }

            var window = new MainWindow(dir, _ => { });
            window.Show();
            // V200-19 LF5 H2: a scratch library is not the main profile's, which LibraryMoveBlocked refuses first; point the window at its
            // own app home (as LibraryFolderTests do) so the move is refused for the running import, the case under test
            window.LibraryPointerHomeOverride = Path.Combine(dir, "AppData", "Tallgrass");
            var uiThread = Environment.CurrentManagedThreadId;
            var import = window.ImportArtAsync(files);

            Assert.False(import.IsCompleted, "the decode ran on the UI thread");
            Assert.Equal(uiThread, Environment.CurrentManagedThreadId);
            Assert.True(window.ImportingArt);
            Assert.Equal("Pictures are being added. Wait for them to finish, then move the library.", window.LibraryMoveBlocked(out _));
            Assert.Equal("", await window.ImportArtAsync(files)); // one picture import at a time

            var line = await import;
            Assert.Equal("Saved 1 cover. 12 files matched no game.", line);
            Assert.False(window.ImportingArt);
            Assert.True(CustomCover.Exists(dir, entry));
            window.Close();
            return 0; // V200-19 LF5 H2: a value makes this Dispatch<Task<int>>: awaited (a plain async lambda is not awaited past its first await)
        }, CancellationToken.None);
    }
}
