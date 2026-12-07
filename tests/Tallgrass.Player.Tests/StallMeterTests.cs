using Tallgrass.Player.Sdl;
using Xunit;

namespace Tallgrass.Player.Tests;

/// <summary>V200-27c: the stall line names where a gap over 1 s between presents went.</summary>
public class StallMeterTests
{
    [Fact]
    public void NamesThePartsOfAGapOverOneSecond()
    {
        var m = new StallMeter();
        m.Present(1000, 60);
        m.Add("core.Run", 3);
        m.Add("save tick", 1500);
        m.Sleep(0.6);
        m.Sleep(400);
        m.Present(3000, 61);
        Assert.Equal(1, m.Count);
        Assert.Equal("stall: 2000 ms between presents from 1.00 s (frames 60->61): save tick 1500 ms, frame wait 401 ms, core.Run 3 ms, untimed 96 ms; longest 0.5 ms sleep 400 ms", m.Lines[0]);
    }

    [Fact]
    public void ShortGapsAndTheFirstPresentWriteNothing()
    {
        var m = new StallMeter();
        m.Add("core.Run", 5000); // before any present: not charged
        m.Present(0, 0);
        m.Add("core.Run", 900);
        m.Present(999, 1);
        Assert.Equal(0, m.Count);
        Assert.Empty(m.Lines);
    }

    [Fact]
    public void KeepsTheFirstEightLinesAndCountsAll()
    {
        var m = new StallMeter();
        m.Present(0, 0);
        for (var i = 1; i <= 10; i++)
        {
            m.Present(i * 2000, i);
        }

        Assert.Equal(10, m.Count);
        Assert.Equal(StallMeter.MaxLines, m.Lines.Count);
    }
}
