using System.IO.Compression;
using Tallgrass.Core;
using Tallgrass.Player;
using Xunit;

namespace Tallgrass.Player.Tests;

public sealed class RomFileTests
{
    [Fact]
    public void ReadReturnsNullForNonExistentPath()
    {
        var result = RomFile.Read("non_existent_file_path.gb");
        Assert.Null(result);
    }

    [Fact]
    public void ReadReturnsBytesOfBareRomFile()
    {
        var temp = Path.GetTempFileName();
        try
        {
            var expected = new byte[] { 0x01, 0x02, 0x03, 0x04, 0x05 };
            File.WriteAllBytes(temp, expected);

            var actual = RomFile.Read(temp);
            Assert.NotNull(actual);
            Assert.Equal(expected, actual);
        }
        finally
        {
            File.Delete(temp);
        }
    }

    [Fact]
    public void ReadExtractsFirstPlayableRomInsideZip()
    {
        var zipPath = Path.Combine(Path.GetTempPath(), $"test-rom-{Guid.NewGuid():N}.zip");
        try
        {
            var romBytes = new byte[] { 0xAA, 0xBB, 0xCC, 0xDD };
            using (var archive = ZipFile.Open(zipPath, ZipArchiveMode.Create))
            {
                var textEntry = archive.CreateEntry("readme.txt");
                using (var writer = new StreamWriter(textEntry.Open()))
                {
                    writer.Write("info");
                }

                var romEntry = archive.CreateEntry("game.gba");
                using (var stream = romEntry.Open())
                {
                    stream.Write(romBytes);
                }
            }

            var actual = RomFile.Read(zipPath);
            Assert.NotNull(actual);
            Assert.Equal(romBytes, actual);
        }
        finally
        {
            if (File.Exists(zipPath)) File.Delete(zipPath);
        }
    }

    [Fact]
    public void ReadReturnsNullIfZipHasNoPlayableRom()
    {
        var zipPath = Path.Combine(Path.GetTempPath(), $"test-empty-{Guid.NewGuid():N}.zip");
        try
        {
            using (var archive = ZipFile.Open(zipPath, ZipArchiveMode.Create))
            {
                var entry = archive.CreateEntry("notes.txt");
                using var writer = new StreamWriter(entry.Open());
                writer.Write("nothing here");
            }

            var actual = RomFile.Read(zipPath);
            Assert.Null(actual);
        }
        finally
        {
            if (File.Exists(zipPath)) File.Delete(zipPath);
        }
    }
}
