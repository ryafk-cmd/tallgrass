using Xunit;

namespace Tallgrass.Core.Tests;

public class NdsSavePathsTests
{
    [Theory]
    [InlineData("Pokemon Diamond.nds", "Pokemon Diamond.sav")]
    [InlineData("Pokemon Platinum.NDS", "Pokemon Platinum.sav")]
    [InlineData("game.with.dots.nds", "game.with.dots.sav")]
    public void ExpectedFileNameStripsTheExtensionAndAppendsSav(string romFileName, string expected)
    {
        Assert.Equal(expected, NdsSavePaths.ExpectedFileName(romFileName));
    }

    [Fact]
    public void ExpectedFileNameIgnoresTheDirectoryPartOfARomPath()
    {
        var romPath = Path.Combine("NintendoDS", "Pokemon Diamond.nds");

        Assert.Equal("Pokemon Diamond.sav", NdsSavePaths.ExpectedFileName(romPath));
    }

    [Fact]
    public void ExpectedPathCombinesTheSaveDirectoryWithTheExpectedFileName()
    {
        var path = NdsSavePaths.ExpectedPath(Path.Combine("C:", "Scratch"), "Pokemon Pearl.nds");

        Assert.Equal(Path.Combine("C:", "Scratch", "Pokemon Pearl.sav"), path);
    }
}
