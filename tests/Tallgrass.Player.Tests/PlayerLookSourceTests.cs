using System.Text.RegularExpressions;
using Xunit;

namespace Tallgrass.Player.Tests;

/// <summary>
/// Task V200-25b S4: a source read of the LCD mask texture. LcdMask.Cell/Tile write bytes R, G, B, A, which SDL reads in that order
/// only as ABGR8888 on little-endian (ARGB8888 would swap red and blue); the mask multiplies the picture (MOD blend), drawn nearest.
/// The S4 check's pixel test (red-led first column, blue-led third stripe) proves the order on screen.
/// </summary>
public sealed partial class PlayerLookSourceTests
{
    [Fact]
    public void MaskTextureIsAbgr8888()
    {
        var file = Path.Combine(FindRoot(), "src", "Tallgrass.Player", "Sdl", "PlaySession.Look.cs");
        Assert.True(File.Exists(file), $"missing {file}");
        var text = File.ReadAllText(file);
        var start = text.IndexOf("private bool DrawLcdMask(", StringComparison.Ordinal);
        Assert.True(start >= 0, "DrawLcdMask not found in PlaySession.Look.cs");
        var end = text.IndexOf("private void DestroyLcdMask(", start, StringComparison.Ordinal);
        Assert.True(end > start, "DestroyLcdMask not found after DrawLcdMask");
        var body = text[start..end];
        var creates = CreateRegex().Matches(body);
        var create = Assert.Single(creates);
        Assert.Equal("Sdl3.PixelFormatAbgr8888", create.Groups[1].Value);
        Assert.Contains("LcdMask.Tile(", body, StringComparison.Ordinal);
        Assert.Contains("Sdl3.SDL_SetTextureBlendMode(made, Sdl3.BlendModeMod)", body, StringComparison.Ordinal);
        Assert.Contains("Sdl3.SDL_SetTextureScaleMode(made, Sdl3.ScaleModeNearest)", body, StringComparison.Ordinal);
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

    [GeneratedRegex(@"CreateLookTexture\(([\w\.]+),")]
    private static partial Regex CreateRegex();
}
