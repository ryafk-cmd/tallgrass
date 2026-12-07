using Tallgrass.Core;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V200-23a: holding Start + Select on any pad opens the pause menu (the Guide button is missing on many pads).</summary>
public sealed class PadChordTests
{
    private const int Start = 6;
    private const int Select = 4;
    private const int South = 0;

    private TimeSpan now = TimeSpan.Zero;

    private PadChord NewChord() => new(TimeSpan.FromMilliseconds(500), () => now);

    private void Wait(int ms) => now += TimeSpan.FromMilliseconds(ms);

    [Fact]
    public void FiresAfterHold()
    {
        var chord = NewChord();
        chord.Press(1, Start, true);
        chord.Press(1, Select, true);
        Wait(499);
        Assert.False(chord.Tick());
        Wait(1);
        Assert.True(chord.Tick());
    }

    [Fact]
    public void NotOnTap()
    {
        var chord = NewChord();
        chord.Press(1, Start, true);
        chord.Press(1, Select, true);
        Wait(100);
        Assert.False(chord.Tick());
        chord.Press(1, Start, false);
        chord.Press(1, Select, false);
        Wait(1000);
        Assert.False(chord.Tick());
    }

    [Fact]
    public void NotStartAlone()
    {
        var chord = NewChord();
        chord.Press(1, Start, true);
        Wait(2000);
        Assert.False(chord.Tick());
    }

    [Fact]
    public void NotSelectAlone()
    {
        var chord = NewChord();
        chord.Press(1, Select, true);
        Wait(2000);
        Assert.False(chord.Tick());
    }

    [Fact]
    public void NotWithAnotherButton()
    {
        var chord = NewChord();
        chord.Press(1, South, true);
        chord.Press(1, Start, true);
        chord.Press(1, Select, true);
        Wait(1000);
        Assert.False(chord.Tick());

        // A third button pressed mid-hold cancels too (Start + Select + A is a soft reset in many games).
        chord.Press(1, South, false);
        chord.Press(1, Start, false);
        chord.Press(1, Select, false);
        chord.Press(1, Start, true);
        chord.Press(1, Select, true);
        Wait(300);
        chord.Press(1, South, true);
        Wait(300);
        Assert.False(chord.Tick());
    }

    [Fact]
    public void OncePerHold()
    {
        var chord = NewChord();
        chord.Press(1, Start, true);
        chord.Press(1, Select, true);
        Wait(500);
        Assert.True(chord.Tick());
        Wait(16);
        Assert.False(chord.Tick());
        Wait(5000);
        Assert.False(chord.Tick());
    }

    [Fact]
    public void AgainAfterRelease()
    {
        var chord = NewChord();
        chord.Press(1, Start, true);
        chord.Press(1, Select, true);
        Wait(500);
        Assert.True(chord.Tick());
        chord.Press(1, Select, false);
        Assert.False(chord.Tick());
        chord.Press(1, Select, true);
        Wait(499);
        Assert.False(chord.Tick());
        Wait(1);
        Assert.True(chord.Tick());
    }

    [Fact]
    public void NotAcrossTwoPads()
    {
        var chord = NewChord();
        chord.Press(1, Start, true);
        chord.Press(2, Select, true);
        Wait(1000);
        Assert.False(chord.Tick());
    }

    [Fact]
    public void EarlyReleaseCancels()
    {
        var chord = NewChord();
        chord.Press(1, Start, true);
        chord.Press(1, Select, true);
        Wait(400);
        chord.Press(1, Start, false);
        Assert.False(chord.Tick());
        chord.Press(1, Start, true);
        Wait(400);
        Assert.False(chord.Tick()); // the hold restarted when Start came back
        Wait(100);
        Assert.True(chord.Tick());
    }

    [Fact]
    public void SwappedButtonIds()
    {
        var now2 = TimeSpan.Zero;
        var chord = new PadChord(TimeSpan.FromMilliseconds(500), () => now2, first: 9, second: 10);
        chord.Press(1, Start, true);
        chord.Press(1, Select, true);
        now2 += TimeSpan.FromSeconds(1);
        Assert.False(chord.Tick());
        chord.Press(1, Start, false);
        chord.Press(1, Select, false);
        chord.Press(1, 10, true);
        chord.Press(1, 9, true);
        now2 += TimeSpan.FromMilliseconds(500);
        Assert.True(chord.Tick());
    }

    [Fact]
    public void ResetClearsHeld()
    {
        // A pad removed or the window losing focus mid-hold: its key-up never arrives, so the caller resets.
        var chord = NewChord();
        chord.Press(1, Start, true);
        chord.Press(1, Select, true);
        Wait(300);
        chord.Reset();
        Wait(1000);
        Assert.False(chord.Tick());
        chord.Press(1, Start, true);
        chord.Press(1, Select, true);
        Wait(500);
        Assert.True(chord.Tick());
    }

    /// <summary>V200-23b S2: two pads holding the chord at once open the menu once, not open-then-close.</summary>
    [Fact]
    public void TwoPadsHoldingFireOnce()
    {
        var chord = NewChord();
        chord.Press(1, Start, true);
        chord.Press(1, Select, true);
        Wait(200);
        chord.Press(2, Start, true);
        chord.Press(2, Select, true);
        var fires = 0;
        for (var i = 0; i < 200; i++)
        {
            Wait(16);
            fires += chord.Tick() ? 1 : 0;
            if (i == 60)
            {
                chord.Press(1, Select, false); // the first pad lets go; the second still holds
            }
        }

        Assert.Equal(1, fires);
    }

    [Fact]
    public void FiresAgainAfterBothReleased()
    {
        var chord = NewChord();
        chord.Press(1, Start, true);
        chord.Press(1, Select, true);
        chord.Press(2, Start, true);
        chord.Press(2, Select, true);
        Wait(500);
        Assert.True(chord.Tick());
        chord.Press(1, Start, false);
        chord.Press(1, Select, false);
        Wait(1000);
        Assert.False(chord.Tick());
        chord.Press(2, Start, false);
        chord.Press(2, Select, false);
        chord.Press(1, Start, true);
        chord.Press(1, Select, true);
        Wait(499);
        Assert.False(chord.Tick());
        Wait(1);
        Assert.True(chord.Tick());
    }

    [Fact]
    public void RemovedPadMidHoldNeverFires()
    {
        // Pad 2 is pulled out mid-hold (its key-ups never come); the Player resets the chord on SDL's pad-removed event.
        var chord = NewChord();
        chord.Press(1, Start, true);
        chord.Press(2, Start, true);
        chord.Press(2, Select, true);
        Wait(300);
        chord.Reset();
        chord.Press(1, Select, true); // pad 1's Start was forgotten with the reset, so this is Select alone
        Wait(1000);
        Assert.False(chord.Tick());
    }

    [Fact]
    public void HintNamesTheChord()
    {
        // R1 (plans/V200-23.md): the game sees Start during the hold; 23b checks it on Emerald.
        Assert.Equal(("Start+Select", "menu"), PauseHint.PadChip);
        Assert.Equal("Guide, or hold Start + Select", PauseHint.LegendPad);
    }
}
