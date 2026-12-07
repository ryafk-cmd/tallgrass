using System.Buffers.Binary;
using System.Text;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task LF2-3: the hero and backdrop art split in two. <see cref="JourneyCard.NativeIcon"/> is the raw banner icon (never
/// upscaled or bordered), <see cref="JourneyCard.Capture"/> is a real picture only (never the icon).</summary>
public sealed class JourneyCardArtTests : IDisposable
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("tallgrass-journey-art-");

    public void Dispose() => _root.Delete(recursive: true);

    private static LibraryEntry Entry(GameSystem system, string file) =>
        new(system, "Pokemon Diamond", "ADAE", "USA", 4, file, new string('a', 64), DateTimeOffset.UnixEpoch, file);

    /// <summary>A minimal .nds: header with the banner offset at 0x68, then a banner whose icon is all palette index 1.</summary>
    private string WriteNds()
    {
        const int bannerOffset = 0x4000;
        var image = new byte[bannerOffset + 0x840];
        Encoding.ASCII.GetBytes("POKEMON D").CopyTo(image, 0x00);
        Encoding.ASCII.GetBytes("ADAE").CopyTo(image, 0x0C);
        BinaryPrimitives.WriteUInt32LittleEndian(image.AsSpan(0x68), bannerOffset);
        BinaryPrimitives.WriteUInt16LittleEndian(image.AsSpan(bannerOffset), 1);
        image.AsSpan(bannerOffset + 0x20, 0x200).Fill(0x11);
        BinaryPrimitives.WriteUInt16LittleEndian(image.AsSpan(bannerOffset + 0x222), 0x7C1F);
        var path = Path.Combine(_root.FullName, "d.nds");
        File.WriteAllBytes(path, image);
        return path;
    }

    private static (uint Width, uint Height) PngSize(byte[] png) =>
        (BinaryPrimitives.ReadUInt32BigEndian(png.AsSpan(16)), BinaryPrimitives.ReadUInt32BigEndian(png.AsSpan(20)));

    [Fact]
    public void NativeIconIsTheDsBannerIconAtItsOwn32PixelsWithNoBorder()
    {
        var rom = WriteNds();

        var icon = JourneyCard.NativeIcon(Entry(GameSystem.NintendoDS, "d.nds"), rom);

        Assert.NotNull(icon);
        Assert.Equal((32u, 32u), PngSize(icon!));
        // The old cover (x5 + border) is still what IconPicture gives the shelf until step 2 replaces it.
        Assert.True(PngSize(JourneyCard.IconPicture(Entry(GameSystem.NintendoDS, "d.nds"), rom)!).Width > 160);
    }

    [Fact]
    public void NativeIconIsNullForAGameBoyGameAndForAMissingDump()
    {
        Assert.Null(JourneyCard.NativeIcon(Entry(GameSystem.GameBoy, "red.gb"), Path.Combine(_root.FullName, "red.gb")));
        Assert.Null(JourneyCard.NativeIcon(Entry(GameSystem.NintendoDS, "gone.nds"), Path.Combine(_root.FullName, "gone.nds")));
        Assert.Null(JourneyCard.NativeIcon(Entry(GameSystem.Nintendo3DS, "gone.3ds"), Path.Combine(_root.FullName, "gone.3ds")));
    }

    [Fact]
    public void CaptureNeverFallsBackToTheIcon()
    {
        WriteNds();

        Assert.Null(JourneyCard.Capture(_root.FullName, Entry(GameSystem.NintendoDS, "d.nds")));
    }

    [Fact]
    public void CapturePrefersThePlayersCoverOverTheTitlePicture()
    {
        var entry = Entry(GameSystem.NintendoDS, "d.nds");
        WriteNds();
        var title = TitlePictureCache.PathFor(_root.FullName, entry);
        Directory.CreateDirectory(Path.GetDirectoryName(title)!);
        File.WriteAllBytes(title, [1, 2, 3]);

        Assert.Equal([1, 2, 3], JourneyCard.Capture(_root.FullName, entry));

        File.WriteAllBytes(CustomCover.PathFor(_root.FullName, entry), [4, 5]);

        Assert.Equal([4, 5], JourneyCard.Capture(_root.FullName, entry));
    }
}
