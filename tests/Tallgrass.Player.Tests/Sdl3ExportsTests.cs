using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Tallgrass.Player.Sdl;
using Xunit;

namespace Tallgrass.Player.Tests;

/// <summary>
/// Task V200-25 (25b) S1: every SDL3 import the Player declares is exported by the pinned SDL3.dll (native/win-x64, tools/DOWNLOADS.md),
/// and the new pixel format constant is the one SDL's header formula gives. The dll is git-ignored: missing = fail, never a pass.
/// </summary>
public sealed partial class Sdl3ExportsTests
{
    [Fact]
    public void EveryImportIsInThePinnedDll()
    {
        var root = FindRoot();
        var source = Path.Combine(root, "src", "Tallgrass.Player", "Sdl", "Sdl3.cs");
        Assert.True(File.Exists(source), $"missing {source}");
        var names = new List<string>();
        foreach (Match m in ImportRegex().Matches(File.ReadAllText(source)))
        {
            names.Add(m.Groups["entry"].Success ? m.Groups["entry"].Value : m.Groups["method"].Value);
        }

        Assert.True(names.Count > 0, $"no [LibraryImport(Lib ...)] found in {source}");
        var declared = Regex.Count(File.ReadAllText(source), @"\[LibraryImport\(Lib\b");
        Assert.True(declared == names.Count, $"{declared} [LibraryImport(Lib ...)] in {source} but the scan read {names.Count} method names");
        Assert.Contains("SDL_SetRenderTarget", names);

        var dll = Path.Combine(root, "native", "win-x64", "SDL3.dll");
        Assert.True(File.Exists(dll), $"the pinned SDL3.dll is missing: {dll} (tools/DOWNLOADS.md; get-sdl3.ps1)");
        Assert.True(NativeLibrary.TryLoad(dll, out var handle), $"could not load {dll}");
        try
        {
            var missing = names.Where(n => !NativeLibrary.TryGetExport(handle, n, out _)).ToList();
            Assert.True(missing.Count == 0, $"not exported by {dll}: {string.Join(", ", missing)}");
        }
        finally
        {
            NativeLibrary.Free(handle);
        }
    }

    [Fact]
    public void AbgrIsRgbaBytes()
    {
        // SDL_pixels.h: SDL_DEFINE_PIXELFORMAT(type, order, layout, bits, bytes); PACKED32 = 6, PACKEDORDER_ARGB = 3, ABGR = 7,
        // PACKEDLAYOUT_8888 = 6. The known ARGB constant checks the formula itself.
        static uint Define(uint type, uint order, uint layout, uint bits, uint bytes) =>
            (1u << 28) | (type << 24) | (order << 20) | (layout << 16) | (bits << 8) | bytes;
        Assert.Equal(Sdl3.PixelFormatArgb8888, Define(6, 3, 6, 32, 4));
        Assert.Equal(Sdl3.PixelFormatAbgr8888, Define(6, 7, 6, 32, 4));
    }

    private static string FindRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Tallgrass.sln")))
        {
            dir = dir.Parent;
        }

        Assert.NotNull(dir);
        return dir!.FullName;
    }

    [GeneratedRegex(@"\[LibraryImport\(Lib(?:[^\]]*?EntryPoint\s*=\s*""(?<entry>\w+)"")?[^\]]*\)\](?:\s*\[[^\]]*\])*\s*(?:public|private|internal)\s+static\s+partial\s+[\w\*\.]+\s+(?<method>\w+)\s*\(")]
    private static partial Regex ImportRegex();
}
