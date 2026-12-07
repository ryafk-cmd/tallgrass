using Xunit;

namespace Tallgrass.Core.Tests;

public class ControllerSetupControllerTests
{
    [Fact]
    public void FirstPromptIsUp()
    {
        var setup = new ControllerSetupController();

        Assert.Equal(JoypadButton.Up, setup.CurrentPrompt);
        Assert.False(setup.IsComplete);
    }

    [Fact]
    public void PressingAButtonBindsTheCurrentPromptAndAdvances()
    {
        var setup = new ControllerSetupController();

        setup.OnButtonPressed(GamepadButton.DpadUp);

        Assert.Equal(JoypadButton.Down, setup.CurrentPrompt);
        var mapping = setup.BuildMapping();
        Assert.True(mapping.TryMap(GamepadButton.DpadUp, out var up));
        Assert.Equal(JoypadButton.Up, up);
    }

    [Fact]
    public void IsCompleteOnceEveryPromptHasBeenBound()
    {
        var setup = new ControllerSetupController();
        var presses = new[]
        {
            GamepadButton.DpadUp, GamepadButton.DpadDown, GamepadButton.DpadLeft, GamepadButton.DpadRight,
            GamepadButton.South, GamepadButton.East, GamepadButton.Start, GamepadButton.Back,
        };

        foreach (var press in presses)
        {
            setup.OnButtonPressed(press);
        }

        Assert.True(setup.IsComplete);
        Assert.Null(setup.CurrentPrompt);
    }

    [Fact]
    public void OnButtonPressedNoOpsOnceComplete()
    {
        var setup = new ControllerSetupController();
        for (var i = 0; i < 8; i++)
        {
            setup.OnButtonPressed(GamepadButton.South);
        }

        setup.OnButtonPressed(GamepadButton.North);

        Assert.True(setup.IsComplete);
        Assert.Single(setup.BuildMapping().Bindings);
    }

    [Fact]
    public void RebindingAnActionViaStartFromDropsItsEarlierPhysicalButton()
    {
        var startFrom = new ControllerMapping(new Dictionary<GamepadButton, JoypadButton>
        {
            [GamepadButton.DpadUp] = JoypadButton.Up,
        });
        var setup = new ControllerSetupController(startFrom);

        setup.OnButtonPressed(GamepadButton.South); // rebind Up to South instead of DpadUp

        var mapping = setup.BuildMapping();
        Assert.True(mapping.TryMap(GamepadButton.South, out var action));
        Assert.Equal(JoypadButton.Up, action);
        Assert.False(mapping.TryMap(GamepadButton.DpadUp, out _));
    }

    [Fact]
    public void SkipCurrentLeavesTheStartingBindingInPlaceAndAdvances()
    {
        var startFrom = new ControllerMapping(new Dictionary<GamepadButton, JoypadButton>
        {
            [GamepadButton.DpadUp] = JoypadButton.Up,
        });
        var setup = new ControllerSetupController(startFrom);

        setup.SkipCurrent();

        Assert.Equal(JoypadButton.Down, setup.CurrentPrompt);
        Assert.True(setup.BuildMapping().TryMap(GamepadButton.DpadUp, out var up));
        Assert.Equal(JoypadButton.Up, up);
    }

    [Fact]
    public void SkipCurrentNoOpsOnceComplete()
    {
        var setup = new ControllerSetupController();
        for (var i = 0; i < 8; i++)
        {
            setup.SkipCurrent();
        }

        setup.SkipCurrent();

        Assert.True(setup.IsComplete);
    }

    [Fact]
    public void PressingTheSamePhysicalButtonForANewActionMovesItRatherThanDuplicating()
    {
        var setup = new ControllerSetupController();
        setup.OnButtonPressed(GamepadButton.South); // Up -> South
        setup.OnButtonPressed(GamepadButton.South); // Down -> South (moves it off Up)

        var mapping = setup.BuildMapping();
        Assert.True(mapping.TryMap(GamepadButton.South, out var action));
        Assert.Equal(JoypadButton.Down, action);
        Assert.Single(mapping.Bindings);
    }

    [Fact]
    public void PromptsForNintendoDsAsksTheEightBaseActionsPlusXYLR()
    {
        Assert.Equal(
            [
                JoypadButton.Up, JoypadButton.Down, JoypadButton.Left, JoypadButton.Right,
                JoypadButton.A, JoypadButton.B, JoypadButton.Start, JoypadButton.Select,
                JoypadButton.X, JoypadButton.Y, JoypadButton.L, JoypadButton.R,
            ],
            ControllerSetupController.PromptsFor(GameSystem.NintendoDS));
    }

    [Fact]
    public void ADsSetupBindsAllTwelveActionsIncludingXYLR()
    {
        var setup = new ControllerSetupController(system: GameSystem.NintendoDS);
        var presses = new[]
        {
            GamepadButton.DpadUp, GamepadButton.DpadDown, GamepadButton.DpadLeft, GamepadButton.DpadRight,
            GamepadButton.South, GamepadButton.East, GamepadButton.Start, GamepadButton.Back,
            GamepadButton.North, GamepadButton.West, GamepadButton.LeftShoulder, GamepadButton.RightShoulder,
        };

        foreach (var press in presses)
        {
            Assert.False(setup.IsComplete);
            setup.OnButtonPressed(press);
        }

        Assert.True(setup.IsComplete);
        var mapping = setup.BuildMapping();
        Assert.Equal(12, mapping.Bindings.Count);
        Assert.True(mapping.TryMap(GamepadButton.North, out var x));
        Assert.Equal(JoypadButton.X, x);
        Assert.True(mapping.TryMap(GamepadButton.West, out var y));
        Assert.Equal(JoypadButton.Y, y);
        Assert.True(mapping.TryMap(GamepadButton.LeftShoulder, out var l));
        Assert.Equal(JoypadButton.L, l);
        Assert.True(mapping.TryMap(GamepadButton.RightShoulder, out var r));
        Assert.Equal(JoypadButton.R, r);
    }
}
