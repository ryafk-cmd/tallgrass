using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V1-15: every hash here is the real SHA-256 of the owner's own supplied file in test-games/
/// (computed once, directly, on the Windows machine that has them - never guessed or downloaded), so these
/// tests exercise the exact values production code ships with, without needing test-games at test time (it's
/// gitignored and unavailable in the cloud sandbox).</summary>
public class KnownDumpsTests
{
    [Fact]
    public void RecognisesTheOfficialYellowDump()
    {
        // Finding 2: the official Yellow (USA, Europe) previously showed as unrecognised ("POKEMON YEL").
        var dump = KnownDumps.Match("8CBAA499397E4F1A679C992EA9382A2DD7942AB398B48C19829C2D9529DE47BF");
        Assert.NotNull(dump);
        Assert.Equal("Pokémon Yellow Version", dump!.Title);
        Assert.Equal(GameSystem.GameBoyColor, dump.System);
    }

    [Fact]
    public void RecognisesPocketMonstersGreenJapan()
    {
        // Finding 2: Midori (Japan) previously showed as unrecognised ("POKEMON GREEN").
        var dump = KnownDumps.Match("6576B4E0979E93D4A6FA02DB893C294B7AEAB3B841B1ACC8658BC10B3554F33C");
        Assert.NotNull(dump);
        Assert.Equal("Pocket Monsters Green (Japan)", dump!.Title);
        Assert.Equal(GameSystem.GameBoy, dump.System);
    }

    [Fact]
    public void TellsTheTwoCrystalRevisionsApart()
    {
        // Finding 3: both Crystal revisions previously showed the same title ("Pokémon Crystal Version").
        var original = KnownDumps.Match("D6702E353DCBE2D2C69183046C878EF13A0DAE4006E8CDFF521CCA83DD1582FE");
        var rev1 = KnownDumps.Match("FDCC3C8C43813CF8731FC037D2A6D191BAC75439C34B24BA1C27526E6ACDC8A2");

        Assert.Equal("Pokémon Crystal Version", original?.Title);
        Assert.Equal("Pokémon Crystal Version (Rev 1)", rev1?.Title);
        Assert.NotEqual(original?.Title, rev1?.Title);
    }

    [Fact]
    public void MatchIsCaseInsensitive()
    {
        var lower = KnownDumps.Match("5ca7ba01642a3b27b0cc0b5349b52792795b62d3ed977e98a09390659af96b7b");
        Assert.Equal("Pokémon Red Version", lower?.Title);
    }

    [Fact]
    public void UnknownHashDoesNotMatch()
    {
        Assert.Null(KnownDumps.Match(new string('0', 64)));
        Assert.Null(KnownDumps.Match(""));
    }
}
