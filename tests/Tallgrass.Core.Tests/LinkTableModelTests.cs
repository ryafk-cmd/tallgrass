using Tallgrass.Core;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V122-4: the Link Table's states and travel, with no window.</summary>
public sealed class LinkTableModelTests
{
    private static HeldMon Mon(string name) => new(1, name, 5, "OT", 1, "");

    private static LinkTrade Trade(string title, params HeldMon[] sent) => new(title, sent, [], null, false, true, "");

    private static readonly IReadOnlyList<LinkTrade> Swap = [Trade("Crystal", Mon("Pidgey")), Trade("Gold", Mon("Rattata"))];

    [Fact]
    public void WaitingShowsNoPokemonAndSaysWhetherASessionRuns()
    {
        var idle = LinkTableModel.Waiting(false);
        var running = LinkTableModel.Waiting(true);
        Assert.Equal(LinkTableState.Waiting, idle.State);
        Assert.Null(idle.LeftMon);
        Assert.Equal(0, running.Progress);
        Assert.NotEqual(idle.Caption, running.Caption);
    }

    [Fact]
    public void ATradeStartsTradingAtZeroAndIsDoneAfterTheCrossLength()
    {
        var start = LinkTableModel.After(Swap, TimeSpan.Zero);
        Assert.Equal(LinkTableState.Trading, start.State);
        Assert.Equal(0, start.Progress);
        Assert.Equal("Pidgey", start.LeftMon);
        Assert.Equal("Rattata", start.RightMon);

        var done = LinkTableModel.After(Swap, LinkTableModel.CrossLength);
        Assert.Equal(LinkTableState.Done, done.State);
        Assert.Equal(1, done.Progress);
        Assert.Equal(LinkTableState.Done, LinkTableModel.After(Swap, TimeSpan.FromSeconds(30)).State);
    }

    [Fact]
    public void TravelIsMonotonicEasesOutAndStaysInRange()
    {
        var last = -1.0;
        for (var ms = 0; ms <= 1500; ms += 100)
        {
            var p = LinkTableModel.After(Swap, TimeSpan.FromMilliseconds(ms)).Progress;
            Assert.InRange(p, 0, 1);
            Assert.True(p >= last);
            last = p;
        }

        Assert.True(LinkTableModel.After(Swap, TimeSpan.FromMilliseconds(750)).Progress > 0.5); // ease-out: past half-way at half the time
    }

    [Fact]
    public void WithoutAnimationATradeIsDoneAtOnce()
    {
        var m = LinkTableModel.After(Swap, TimeSpan.Zero, animate: false);
        Assert.Equal(LinkTableState.Done, m.State);
        Assert.Equal(1, m.Progress);
        Assert.Equal("Pidgey", m.LeftMon);
    }

    [Fact]
    public void NoPokemonMovedOrAnUnreadableSummaryIsDoneWithNothingCrossing()
    {
        Assert.Null(LinkTableModel.After([], TimeSpan.Zero).LeftMon);
        Assert.Equal(LinkTableState.Done, LinkTableModel.After([Trade("A"), Trade("B")], TimeSpan.Zero).State);
        var unreadable = new LinkTrade("B", [Mon("Rattata")], [], null, false, false, "no save");
        var m = LinkTableModel.After([Trade("A", Mon("Pidgey")), unreadable], TimeSpan.Zero);
        Assert.Equal(LinkTableState.Done, m.State);
        Assert.Null(m.RightMon);
        Assert.Equal(LinkTableState.Done, LinkTableModel.Battled().State);
    }
}
