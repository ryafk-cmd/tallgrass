using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using Avalonia.VisualTree;
using Tallgrass.Core;
using Xunit;
using static Tallgrass.App.Tests.MainWindowSupport;
using static Tallgrass.App.Tests.CoverCardViewSupport;

namespace Tallgrass.App.Tests;

/// <summary>Helpers of MainWindowTests that other test classes (or several of its split-out classes) also use (imported with using static).</summary>
internal static class MainWindowSupport
{
    /// <summary>V200-10: RGB bytes of a busy test picture (stripes), since an all-black capture is now rejected as a black frame.</summary>
    internal static byte[] Stripes(int length) => [.. Enumerable.Range(0, length).Select(i => (byte)(i * 7 % 251))];

    internal static string NewLibraryWithOneRedGame()
    {
        var dir = Directory.CreateTempSubdirectory("tallgrass-app-test-").FullName;
        var rom = Path.Combine(dir, "red.gb");
        var header = new byte[0x8000];
        System.Text.Encoding.ASCII.GetBytes("POKEMON RED").CopyTo(header, 0x134);
        header[0x104] = 0xCE; header[0x105] = 0xED; header[0x106] = 0x66; header[0x107] = 0x66;
        var sourcePath = rom + ".src";
        File.WriteAllBytes(sourcePath, header);

        var libraryDir = Path.Combine(dir, "library");
        new LibraryImporter(libraryDir).Import(sourcePath, _ => false);
        return libraryDir;
    }

    internal static string NewLibraryWithOneDiamondGame()
    {
        var dir = Directory.CreateTempSubdirectory("tallgrass-app-test-nds-").FullName;
        var rom = Path.Combine(dir, "diamond.nds");
        var header = new byte[0x8000];
        System.Text.Encoding.ASCII.GetBytes("POKEMON D").CopyTo(header, 0x00);
        System.Text.Encoding.ASCII.GetBytes("ADAE").CopyTo(header, 0x0C);
        header[0x15C] = 0x56; header[0x15D] = 0xCF; // logo CRC (RomInfo.Identify's NDS check)
        var sourcePath = rom + ".src";
        File.WriteAllBytes(sourcePath, header);

        var libraryDir = Path.Combine(dir, "library");
        new LibraryImporter(libraryDir).Import(sourcePath, _ => false);
        return libraryDir;
    }

    internal static string WriteRedRom(string dir, string name)
    {
        var header = new byte[0x8000];
        System.Text.Encoding.ASCII.GetBytes("POKEMON RED").CopyTo(header, 0x134);
        header[0x104] = 0xCE; header[0x105] = 0xED; header[0x106] = 0x66; header[0x107] = 0x66;
        var path = Path.Combine(dir, name);
        File.WriteAllBytes(path, header);
        return path;
    }

    /// <summary>A minimal NCSD whose ExeFS holds a full SMDH (English title, a non-blank icon) and whose NCCH product code is set.</summary>
    internal static byte[] BuildThreeDsImage(string productCode, string title)
    {
        var smdh = new byte[0x36C0];
        "SMDH"u8.CopyTo(smdh);
        System.Text.Encoding.Unicode.GetBytes(title).CopyTo(smdh, 8 + (SmdhInfo.EnglishLanguageIndex * 0x200));
        for (var i = 0; i < 0x1200; i++)
        {
            smdh[0x24C0 + i] = (byte)((i * 7) + 1);
        }

        const int ncch = 0x4000;
        const int exeFs = ncch + 0x1000;
        var img = new byte[exeFs + 0x200 + smdh.Length];
        "NCSD"u8.CopyTo(img.AsSpan(0x100));
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(img.AsSpan(0x120), ncch / 0x200);
        "NCCH"u8.CopyTo(img.AsSpan(ncch + 0x100));
        System.Text.Encoding.ASCII.GetBytes(productCode).CopyTo(img, ncch + 0x150);
        img[ncch + 0x18F] = 0x04; // V200-15: NoCrypto, a decrypted dump (an encrypted one is refused at import)
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(img.AsSpan(ncch + 0x1A0), (exeFs - ncch) / 0x200);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(img.AsSpan(ncch + 0x1A4), (uint)((0x200 + smdh.Length + 0x1FF) / 0x200));
        "icon"u8.CopyTo(img.AsSpan(exeFs));
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(img.AsSpan(exeFs + 12), (uint)smdh.Length);
        smdh.CopyTo(img, exeFs + 0x200);
        return img;
    }
}
