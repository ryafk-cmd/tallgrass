using Xunit;

namespace Tallgrass.Core.Tests;

public class LibretroInputStateTests
{
    [Fact]
    public void NoButtonsAreHeldInitially()
    {
        var state = new LibretroInputState();

        foreach (JoypadButton button in Enum.GetValues<JoypadButton>())
        {
            Assert.False(state.IsButtonHeld((uint)button));
        }
    }

    [Fact]
    public void SetButtonPressedMarksItHeld()
    {
        var state = new LibretroInputState();

        state.SetButton(JoypadButton.A, pressed: true);

        Assert.True(state.IsButtonHeld((uint)JoypadButton.A));
        Assert.False(state.IsButtonHeld((uint)JoypadButton.B));
    }

    [Fact]
    public void SetButtonReleasedClearsIt()
    {
        var state = new LibretroInputState();
        state.SetButton(JoypadButton.A, pressed: true);

        state.SetButton(JoypadButton.A, pressed: false);

        Assert.False(state.IsButtonHeld((uint)JoypadButton.A));
    }

    [Fact]
    public void MultipleButtonsCanBeHeldAtOnce()
    {
        var state = new LibretroInputState();

        state.SetButton(JoypadButton.Up, pressed: true);
        state.SetButton(JoypadButton.A, pressed: true);

        Assert.True(state.IsButtonHeld((uint)JoypadButton.Up));
        Assert.True(state.IsButtonHeld((uint)JoypadButton.A));
        Assert.False(state.IsButtonHeld((uint)JoypadButton.Down));
    }

    [Fact]
    public void ReleaseAllButtonsClearsEveryHeldButton()
    {
        var state = new LibretroInputState();
        state.SetButton(JoypadButton.Up, pressed: true);
        state.SetButton(JoypadButton.A, pressed: true);

        state.ReleaseAllButtons();

        Assert.False(state.IsButtonHeld((uint)JoypadButton.Up));
        Assert.False(state.IsButtonHeld((uint)JoypadButton.A));
    }

    [Fact]
    public void PointerStartsAtOriginAndUnpressed()
    {
        var state = new LibretroInputState();

        Assert.Equal(0, state.PointerX);
        Assert.Equal(0, state.PointerY);
        Assert.False(state.PointerPressed);
    }

    [Fact]
    public void SetPointerUpdatesPositionAndPressState()
    {
        var state = new LibretroInputState();

        state.SetPointer(1234, -5678, pressed: true);

        Assert.Equal(1234, state.PointerX);
        Assert.Equal(-5678, state.PointerY);
        Assert.True(state.PointerPressed);
    }

    [Fact]
    public void ReleasePointerResetsPositionAndClearsPressed()
    {
        var state = new LibretroInputState();
        state.SetPointer(100, 200, pressed: true);

        state.ReleasePointer();

        Assert.Equal(0, state.PointerX);
        Assert.Equal(0, state.PointerY);
        Assert.False(state.PointerPressed);
    }

    [Fact]
    public void ButtonAndPointerStateAreIndependent()
    {
        var state = new LibretroInputState();

        state.SetButton(JoypadButton.A, pressed: true);
        state.SetPointer(10, 20, pressed: true);
        state.ReleaseAllButtons();

        Assert.False(state.IsButtonHeld((uint)JoypadButton.A));
        Assert.True(state.PointerPressed);
        Assert.Equal(10, state.PointerX);
    }
}
