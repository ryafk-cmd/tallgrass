using Tallgrass.Player.Sdl;
using Xunit;

namespace Tallgrass.Player.Tests;

public sealed class ScriptedInputTests
{
    [Fact]
    public void ParseUntilReadsColourMaxLabelAndNegation()
    {
        var normal = ScriptedInput.ParseUntil("12;34;FF8010;120;title");
        Assert.Equal((12, 34, (byte)0xFF, (byte)0x80, (byte)0x10, 120, "title", false), normal);

        var negated = ScriptedInput.ParseUntil("5;6;!00FF00;60");
        Assert.Equal((5, 6, (byte)0x00, (byte)0xFF, (byte)0x00, 60, (string?)null, true), negated);
    }

    [Fact]
    public void ParsesWaitPressSnapTouchAndComputesEndFrame()
    {
        using var script = new ScriptedInput("wait:10,press:A:4,snap:shot.png,touch:80:60:3", useGamepad: false);
        Assert.False(script.Finished);
        // 10 + (4 + 1) + (3 + 1) = 19 -> EndFrame = 19 + 30 (tail margin) or >= 19
        Assert.True(script.EndFrame >= 19);
    }

    [Fact]
    public void ParsesChordPressesAndRejectsUnknownCommand()
    {
        using var chord = new ScriptedInput("press:L+R+Start+Select:6,label:done", useGamepad: false);
        Assert.False(chord.Finished);

        Assert.Throws<FormatException>(() => new ScriptedInput("bogus:123", useGamepad: false));
    }
}
