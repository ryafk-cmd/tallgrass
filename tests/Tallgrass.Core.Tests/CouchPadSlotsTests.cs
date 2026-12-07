using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V1141-4 (v1.13 review S2): a couch seat follows its pad's device id, so a pad dropping out never hands its
/// seat to the other player.</summary>
public class CouchPadSlotsTests
{
    private static HashSet<JoypadButton> Set(JoypadButton b) => [b];

    [Fact]
    public void ThePadThatStaysKeepsItsSeatWhenTheFirstPadIsUnplugged()
    {
        var slots = new CouchPadSlots();
        slots.Arrange([7u, 9u], [Set(JoypadButton.A), Set(JoypadButton.B)]);

        var (pads, missing) = slots.Arrange([9u], [Set(JoypadButton.B)]);

        Assert.Equal(2, pads.Count);
        Assert.Empty(pads[0]);
        Assert.Equal([JoypadButton.B], pads[1]);
        Assert.Equal([0], missing);
        var plan = CouchAssignment.Plan(2, true);
        Assert.Empty(CouchAssignment.Held(plan.Player1, new HashSet<JoypadButton>(), pads));
        Assert.Equal([JoypadButton.B], CouchAssignment.Held(plan.Player2, new HashSet<JoypadButton>(), pads));
        Assert.Equal("Player 1 controller missing", CouchAssignment.Describe(plan, 0, pads.Count, missing));
        Assert.Equal("Player 2 controller", CouchAssignment.Describe(plan, 1, pads.Count, missing));
    }

    [Fact]
    public void APlugBackInTakesTheEmptySeat()
    {
        var slots = new CouchPadSlots();
        slots.Arrange([7u, 9u], [Set(JoypadButton.A), Set(JoypadButton.B)]);
        slots.Arrange([9u], [Set(JoypadButton.B)]);

        var (pads, missing) = slots.Arrange([9u, 11u], [Set(JoypadButton.B), Set(JoypadButton.Start)]);

        Assert.Equal([JoypadButton.Start], pads[0]);
        Assert.Equal([JoypadButton.B], pads[1]);
        Assert.Empty(missing);
    }

    [Fact]
    public void TheOrderOfFirstConnectionIsKeptWhileNothingChanges()
    {
        var slots = new CouchPadSlots();

        var (pads, missing) = slots.Arrange([3u, 4u], [Set(JoypadButton.A), Set(JoypadButton.B)]);

        Assert.Equal([JoypadButton.A], pads[0]);
        Assert.Equal([JoypadButton.B], pads[1]);
        Assert.Empty(missing);
    }
}
