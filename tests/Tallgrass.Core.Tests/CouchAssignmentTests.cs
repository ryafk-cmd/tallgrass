using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V113-4: couch mode's pure seat rules (two pads, pad + keyboard, refusals, every link pair type).</summary>
public class CouchAssignmentTests
{
    [Fact]
    public void TwoPadsGiveOnePadEachInConnectionOrder()
    {
        var plan = CouchAssignment.Plan(2, keyboardAvailable: true);
        Assert.True(plan.Ok);
        Assert.Equal(CouchSeat.Pad(0), plan.Player1);
        Assert.Equal(CouchSeat.Pad(1), plan.Player2);
    }

    [Fact]
    public void ThreePadsStillUseTheFirstTwo()
    {
        var plan = CouchAssignment.Plan(3, keyboardAvailable: false);
        Assert.True(plan.Ok);
        Assert.Equal(CouchSeat.Pad(0), plan.Player1);
        Assert.Equal(CouchSeat.Pad(1), plan.Player2);
    }

    [Theory]
    [InlineData(null, CouchSource.Pad, CouchSource.Keyboard)]
    [InlineData(0, CouchSource.Pad, CouchSource.Keyboard)]
    [InlineData(1, CouchSource.Keyboard, CouchSource.Pad)]
    public void OnePadAndKeyboardPadGoesToTheClaimant(int? claimant, CouchSource first, CouchSource second)
    {
        var plan = CouchAssignment.Plan(1, keyboardAvailable: true, claimant);
        Assert.True(plan.Ok);
        Assert.Equal(first, plan.Player1.Source);
        Assert.Equal(second, plan.Player2.Source);
        Assert.Equal(0, (plan.Player1.Source == CouchSource.Pad ? plan.Player1 : plan.Player2).PadIndex);
    }

    [Theory]
    [InlineData(1, false)]
    [InlineData(0, true)]
    [InlineData(0, false)]
    public void TooFewInputsAreRefusedWithAPlainReason(int pads, bool keyboard)
    {
        var plan = CouchAssignment.Plan(pads, keyboard);
        Assert.False(plan.Ok);
        Assert.Equal(CouchAssignment.NeedTwoInputs, plan.Refusal);
        Assert.Contains("second controller", plan.Refusal);
    }

    [Theory]
    [InlineData(LinkKind.GameBoyDual)]
    [InlineData(LinkKind.GbaNetpacket)]
    public void EveryLinkPairTypeIsSupported(LinkKind kind)
    {
        Assert.True(CouchAssignment.Supports(kind));
        Assert.True(CouchAssignment.Plan(kind, 2, true).Ok);
    }

    [Fact]
    public void GamesThatCannotLinkAreRefused()
    {
        Assert.False(CouchAssignment.Supports(LinkKind.None));
        var plan = CouchAssignment.Plan(LinkKind.None, 2, true);
        Assert.False(plan.Ok);
        Assert.Equal(CouchAssignment.NotLinkPair, plan.Refusal);
    }

    [Fact]
    public void HeldReadsOnlyTheSeatsOwnDevice()
    {
        var keys = new HashSet<JoypadButton> { JoypadButton.A };
        var pads = new List<HashSet<JoypadButton>> { new() { JoypadButton.B }, new() { JoypadButton.Start } };

        Assert.Equal([JoypadButton.A], CouchAssignment.Held(CouchSeat.Keyboard, keys, pads));
        Assert.Equal([JoypadButton.B], CouchAssignment.Held(CouchSeat.Pad(0), keys, pads));
        Assert.Equal([JoypadButton.Start], CouchAssignment.Held(CouchSeat.Pad(1), keys, pads));
    }

    [Fact]
    public void HeldAnUnpluggedPadHoldsNothingAndDoesNotThrow()
    {
        var keys = new HashSet<JoypadButton> { JoypadButton.A };
        var pads = new List<HashSet<JoypadButton>> { new() { JoypadButton.B } };

        Assert.Empty(CouchAssignment.Held(CouchSeat.Pad(1), keys, pads));
        Assert.Empty(CouchAssignment.Held(default, keys, pads));
    }

    [Theory]
    [InlineData(1, true, null, true)]
    [InlineData(1, true, 0, false)]
    [InlineData(1, true, 1, false)]
    [InlineData(2, true, null, false)]
    [InlineData(0, true, null, false)]
    [InlineData(1, false, null, false)]
    public void OnlyOnePadPlusKeyboardWaitsForAClaim(int pads, bool keyboard, int? claimant, bool expected) =>
        Assert.Equal(expected, CouchAssignment.NeedsClaim(pads, keyboard, claimant));

    [Theory]
    [InlineData(true, false, 0)]
    [InlineData(false, true, 1)]
    [InlineData(true, true, 0)]
    public void TheFirstPressClaimsAndThePadWinsATie(bool pad, bool keyboard, int expected) =>
        Assert.Equal(expected, CouchAssignment.Claim(pad, keyboard));

    [Fact]
    public void NothingPressedClaimsNothing() => Assert.Null(CouchAssignment.Claim(false, false));

    [Fact]
    public void PageTextCoversEveryPadCountAndPairKind()
    {
        Assert.Equal(CouchAssignment.NeedTwoInputs, CouchAssignment.PageText(LinkKind.GameBoyDual, 0));
        Assert.Contains("presses a button first", CouchAssignment.PageText(LinkKind.GameBoyDual, 1));
        Assert.Contains("presses a button first", CouchAssignment.PageText(LinkKind.GbaNetpacket, 1));
        Assert.Equal("Player 1 uses the first controller, Player 2 the second.", CouchAssignment.PageText(LinkKind.GbaNetpacket, 2));
        Assert.Equal(CouchAssignment.NotLinkPair, CouchAssignment.PageText(LinkKind.None, 2));
        Assert.Equal(CouchAssignment.NeedTwoInputs, CouchAssignment.PageText(LinkKind.GameBoyDual, 1, keyboardAvailable: false));
    }

    [Fact]
    public void DescribeNamesTheDeviceAndAMissingController()
    {
        var plan = CouchAssignment.Plan(2, true);
        Assert.Equal("Player 1 controller", CouchAssignment.Describe(plan, 0, 2));
        Assert.Equal("Player 2 controller missing", CouchAssignment.Describe(plan, 1, 1));

        var mixed = CouchAssignment.Plan(1, true, 1);
        Assert.Equal("Player 1 keyboard", CouchAssignment.Describe(mixed, 0, 1));
        Assert.Equal("Player 2 controller", CouchAssignment.Describe(mixed, 1, 1));
    }

    [Fact]
    public void SeatsNameBothPadsWhenTwoAreConnected()
    {
        var view = CouchAssignment.Seats(LinkKind.GameBoyDual, ["Xbox Controller", "8BitDo Pro"]);
        Assert.Null(view.EmptyTitle);
        Assert.Equal([new CouchBadge("P1", "Xbox Controller", true), new CouchBadge("P2", "8BitDo Pro", true)], view.Badges);
    }

    [Fact]
    public void SeatsWithOnePadAndTheKeyboardLeaveTheClaimToThePress()
    {
        var view = CouchAssignment.Seats(LinkKind.GbaNetpacket, ["Xbox Controller"]);
        Assert.Null(view.EmptyTitle);
        Assert.Equal(2, view.Badges.Count);
        Assert.Contains("Xbox Controller", view.Badges[0].Device);
        Assert.Contains("first", view.Badges[0].Device);
        Assert.All(view.Badges, b => Assert.True(b.Ready));
    }

    [Fact]
    public void SeatsWithNoPadShowThePlugInEmptyState()
    {
        var view = CouchAssignment.Seats(LinkKind.GameBoyDual, []);
        Assert.Equal("Plug in a controller", view.EmptyTitle);
        Assert.Equal(CouchAssignment.NeedTwoInputs, view.EmptyBody);
        Assert.Equal(new CouchBadge("P1", "Keyboard", true), view.Badges[0]);
        Assert.False(view.Badges[1].Ready);
    }

    [Fact]
    public void SeatsWithOnePadAndNoKeyboardAskForASecondPad()
    {
        var view = CouchAssignment.Seats(LinkKind.GameBoyDual, ["Xbox Controller"], keyboardAvailable: false);
        Assert.Equal("Plug in a second controller", view.EmptyTitle);
        Assert.Equal("Xbox Controller", view.Badges[0].Device);
        Assert.False(view.Badges[1].Ready);
    }

    [Fact]
    public void SeatsForAPairThatCannotLinkAreEmpty()
    {
        var view = CouchAssignment.Seats(LinkKind.None, ["A", "B"]);
        Assert.Empty(view.Badges);
        Assert.Null(view.EmptyTitle);
    }

    [Fact]
    public void BadgesFollowTheSeatsAndMarkAnUnpluggedPad()
    {
        var plan = CouchAssignment.Plan(1, true, 1); // Player 1 keyboard, Player 2 the pad
        var badges = CouchAssignment.Badges(plan, ["Xbox Controller"], null);
        Assert.Equal(new CouchBadge("P1", "Keyboard", true), badges[0]);
        Assert.Equal(new CouchBadge("P2", "Xbox Controller", true), badges[1]);

        var gone = CouchAssignment.Badges(plan, [null], new HashSet<int> { 0 });
        Assert.False(gone[1].Ready);
        Assert.Contains("missing", gone[1].Device);
        Assert.True(gone[0].Ready);
    }

    [Fact]
    public void PadSlotsExposeTheDeviceInEachSlotForNaming()
    {
        var slots = new CouchPadSlots();
        slots.Arrange([7u, 9u], [[], []]);
        Assert.Equal<uint?>([7u, 9u], slots.Slots);
        slots.Arrange([9u], [[]]);
        Assert.Equal<uint?>([null, 9u], slots.Slots);
    }
}
