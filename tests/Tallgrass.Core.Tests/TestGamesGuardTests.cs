using Xunit;

namespace Tallgrass.Core.Tests;

public class TestGamesGuardTests
{
    [Theory]
    [InlineData(@"C:\Users\x\Tallgrass\test-games\Pokemon Red.zip")]
    [InlineData(@"C:\Users\x\Tallgrass\TEST-GAMES\rom-hacks\hacks\Ambrosia.gba")]
    [InlineData("C:/Users/x/Tallgrass/test-games/Sun.3ds")]
    public void RefusesGamesUnderTestGames(string rom)
    {
        Assert.True(TestGamesGuard.IsUnderTestGames(rom));
        var message = TestGamesGuard.Refusal(rom, allowTestGames: false);
        Assert.NotNull(message);
        Assert.DoesNotContain('\n', message);
        Assert.Contains(TestGamesGuard.AllowFlag, message);
    }

    [Theory]
    [InlineData(@"C:\Users\x\Tallgrass\artifacts\v13-2-lib\Sun.3ds")]
    [InlineData(@"C:\Users\x\AppData\Local\Temp\tg-guard-1\Pokemon Red.gb")]
    [InlineData(@"C:\Users\x\Tallgrass\test-games-copy\Red.gb")]
    [InlineData(@"C:\Users\x\Tallgrass\my-test-games\Red.gb")]
    [InlineData(@"C:\Users\x\Tallgrass\test-games")] // a file literally named test-games is not inside the folder
    [InlineData("")]
    [InlineData(null)]
    public void AllowsOtherPaths(string? rom)
    {
        Assert.False(TestGamesGuard.IsUnderTestGames(rom));
        Assert.Null(TestGamesGuard.Refusal(rom, allowTestGames: false));
    }

    [Fact]
    public void FlagLetsATestGamesPathThrough()
    {
        Assert.Null(TestGamesGuard.Refusal(@"C:\Tallgrass\test-games\Red.zip", allowTestGames: true));
    }
}
