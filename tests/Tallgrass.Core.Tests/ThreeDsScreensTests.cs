using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V13-3: the 3DS frame, touch conversion, layouts over unequal screens, sticks, buttons and options.</summary>
public class ThreeDsScreensTests
{
    /// <summary>Azahar's own mapping (input/mouse_tracker.cpp at the pinned tag): pointer -> frame pixel, ignored at
    /// exactly (0,0), then kept only inside the bottom screen and made bottom-screen relative.</summary>
    private static (int X, int Y)? AzaharTouch(short pointerX, short pointerY)
    {
        if (pointerX == 0 && pointerY == 0)
        {
            return null;
        }

        var x = ThreeDsScreens.FramePixelOf(pointerX, ThreeDsScreens.FrameWidth);
        var y = ThreeDsScreens.FramePixelOf(pointerY, ThreeDsScreens.FrameHeight);
        var (bx, by, bw, bh) = ThreeDsScreens.SourceRect(2);
        if (x < bx || x >= bx + bw || y < by || y >= by + bh)
        {
            return null;
        }

        return (x - bx, y - by);
    }

    [Fact]
    public void EveryBottomScreenPixelRoundTripsThroughAzaharMath()
    {
        for (var y = 0; y < ThreeDsScreens.ScreenHeight; y++)
        {
            for (var x = 0; x < ThreeDsScreens.BottomWidth; x++)
            {
                var (px, py) = DualScreenGeometry.ThreeDs.FramePointer(x, y);
                Assert.Equal((x, y), AzaharTouch(px, py));
            }
        }
    }

    [Fact]
    public void FramePointerClampsOffScreenPointsOntoTheEdge()
    {
        Assert.Equal((0, 0), AzaharTouch(DualScreenGeometry.ThreeDs.FramePointer(-5, -5).X, DualScreenGeometry.ThreeDs.FramePointer(-5, -5).Y));
        var far = DualScreenGeometry.ThreeDs.FramePointer(999, 999);
        Assert.Equal((ThreeDsScreens.BottomWidth - 1, ThreeDsScreens.ScreenHeight - 1), AzaharTouch(far.X, far.Y));
    }

    [Fact]
    public void FrameShapeMatchesWhatAzaharHandsThePlayer()
    {
        var g = DualScreenGeometry.ThreeDs;
        Assert.True(g.IsStackedFrame(400, 480));
        Assert.False(g.IsStackedFrame(256, 384));
        Assert.Equal((0, 0, 400, 240), g.SourceRect(1));
        Assert.Equal((40, 240, 320, 240), g.SourceRect(2));
        Assert.Same(DualScreenGeometry.ThreeDs, DualScreenGeometry.For(GameSystem.Nintendo3DS));
        Assert.Same(DualScreenGeometry.Ds, DualScreenGeometry.For(GameSystem.NintendoDS));
        Assert.Null(DualScreenGeometry.For(GameSystem.GameBoyAdvance));
    }

    [Fact]
    public void StackedWindowAtTwoXShowsBothScreensWholeAndCentred()
    {
        var view = new DsViewState(DualScreenGeometry.ThreeDs);
        Assert.Equal((800, 960), view.WindowSize(2));
        var p = view.Place(800, 960);
        Assert.Equal(new ScreenPlacement(2, 0, 0, 800, 480, false), p.Screen1);
        Assert.Equal(new ScreenPlacement(2, 80, 480, 640, 480, false), p.Screen2);
    }

    [Fact]
    public void SwappedStackedPutsTheTouchScreenOnTopWithItsOwnWidth()
    {
        var view = new DsViewState(DualScreenGeometry.ThreeDs);
        view.Swap();
        var p = view.Place(800, 960);
        Assert.Equal(new ScreenPlacement(2, 80, 0, 640, 480, false), p.Screen2);
        Assert.Equal(new ScreenPlacement(2, 0, 480, 800, 480, false), p.Screen1);
    }

    [Fact]
    public void SideBySideAndSingleScreenUseEachScreensOwnSize()
    {
        var view = new DsViewState(DualScreenGeometry.ThreeDs);
        view.Cycle();
        Assert.Equal(DsLayoutChoice.SideBySide, view.Layout);
        Assert.Equal((1440, 480), view.WindowSize(2));
        var side = view.Place(1440, 480);
        Assert.Equal(new ScreenPlacement(2, 0, 0, 800, 480, false), side.Screen1);
        Assert.Equal(new ScreenPlacement(2, 800, 0, 640, 480, false), side.Screen2);

        view.Swap();
        var swapped = view.Place(1440, 480);
        Assert.Equal(new ScreenPlacement(2, 0, 0, 640, 480, false), swapped.Screen2);
        Assert.Equal(new ScreenPlacement(2, 640, 0, 800, 480, false), swapped.Screen1);

        view.Cycle();
        Assert.Equal(DsLayoutChoice.SingleScreen, view.Layout);
        Assert.Equal((640, 480), view.WindowSize(2)); // swapped: the touch screen alone
        var single = view.Place(640, 480);
        Assert.Null(single.Screen1);
        Assert.Equal(new ScreenPlacement(2, 0, 0, 640, 480, false), single.Screen2);
    }

    [Fact]
    public void DsViewStillDefaultsToTheDsGeometry()
    {
        var view = new DsViewState();
        Assert.Same(DualScreenGeometry.Ds, view.Geometry);
        Assert.Equal((512, 768), view.WindowSize(2));
    }

    [Fact]
    public void StartScaleStepsDownUntilTheWindowFitsTheDesktop()
    {
        var view = new DsViewState(DualScreenGeometry.ThreeDs);
        Assert.Equal(2, StartWindow.Scale(2, view.WindowSize, 1920, 1032));   // 960 + frame fits 1032
        Assert.Equal(1, StartWindow.Scale(2, view.WindowSize, 1536, 824));    // 1080p at 125%: 960 doesn't fit
        Assert.Equal(1, StartWindow.Scale(3, view.WindowSize, 100, 100));     // never below 1x
        Assert.Equal(3, StartWindow.Scale(3, s => (160 * s, 144 * s), 1920, 1032));
    }

    [Fact]
    public void KeysPushTheSticksAllTheWay()
    {
        Assert.Equal(((short)0, (short)-StickInput.Full), StickInput.FromKeys(up: true, down: false, left: false, right: false));
        Assert.Equal((StickInput.Full, StickInput.Full), StickInput.FromKeys(up: false, down: true, left: false, right: true));
        Assert.Equal(((short)0, (short)0), StickInput.FromKeys(up: true, down: true, left: true, right: true));
    }

    [Fact]
    public void PadAxesKeepTheirValueButRestingDriftIsZero()
    {
        Assert.Equal(((short)0, (short)0), StickInput.FromAxes(1200, -1500));
        Assert.Equal(((short)-StickInput.Full, (short)12000), StickInput.FromAxes(short.MinValue, 12000));
        Assert.Equal(((short)5000, (short)0), StickInput.Merge((0, 0), (5000, 0)));
        Assert.Equal((StickInput.Full, (short)0), StickInput.Merge((StickInput.Full, 0), (5000, 0)));
    }

    [Fact]
    public void KeyboardPutsTheCirclePadOnTheArrowsAndTheDpadOnTfgh()
    {
        var map = KeyboardMapping.For(GameSystem.Nintendo3DS);
        Assert.False(map.Bindings.ContainsKey(PlayerKey.Up));
        Assert.Equal(JoypadButton.Up, map.Bindings[PlayerKey.T]);
        Assert.Equal(JoypadButton.Right, map.Bindings[PlayerKey.H]);
        Assert.Equal(JoypadButton.L2, map.Bindings[PlayerKey.Num1]);
        Assert.Equal(JoypadButton.R2, map.Bindings[PlayerKey.Num2]);
        Assert.Equal(JoypadButton.A, map.Bindings[PlayerKey.X]);
        Assert.Equal(JoypadButton.X, map.Bindings[PlayerKey.S]);
        Assert.DoesNotContain((JoypadButton)14, map.Bindings.Values); // L3 would swap the core's own screens

        Assert.Equal(((short)0, (short)-StickInput.Full), map.StickFrom(AnalogStick.CirclePad, k => k == PlayerKey.Up));
        Assert.Equal(((short)-StickInput.Full, (short)0), map.StickFrom(AnalogStick.CStick, k => k == PlayerKey.J));
        Assert.Equal(((short)0, (short)0), map.StickFrom(AnalogStick.CStick, k => k == PlayerKey.Up));

        // Every other system keeps its layout and has no stick keys.
        Assert.Empty(KeyboardMapping.For(GameSystem.NintendoDS).StickKeys);
        Assert.Equal(JoypadButton.Up, KeyboardMapping.For(GameSystem.NintendoDS).Bindings[PlayerKey.Up]);
    }

    [Fact]
    public void GamepadAndSetupCoverZlAndZr()
    {
        var pad = ControllerMapping.DefaultFor(GamepadKind.Xbox, GameSystem.Nintendo3DS);
        Assert.Equal(JoypadButton.L2, pad.Bindings[GamepadButton.LeftTrigger]);
        Assert.Equal(JoypadButton.R2, pad.Bindings[GamepadButton.RightTrigger]);
        Assert.Equal(JoypadButton.X, pad.Bindings[GamepadButton.North]);
        Assert.Equal(JoypadButton.L, pad.Bindings[GamepadButton.LeftShoulder]);
        Assert.False(ControllerMapping.DefaultFor(GamepadKind.Xbox, GameSystem.NintendoDS).Bindings.ContainsKey(GamepadButton.LeftTrigger));

        Assert.Equal([JoypadButton.X, JoypadButton.Y, JoypadButton.L, JoypadButton.R, JoypadButton.L2, JoypadButton.R2], ControllerSetupController.PromptsFor(GameSystem.Nintendo3DS).Skip(8));
        Assert.Equal("ZL", ControllerSetupController.PromptLabel(JoypadButton.L2));
        Assert.Equal("ZR", ControllerSetupController.PromptLabel(JoypadButton.R2));
        Assert.Equal("A", ControllerSetupController.PromptLabel(JoypadButton.A));
    }

    [Fact]
    public void InputStateAnswersBothAnalogSticks()
    {
        var state = new LibretroInputState();
        state.SetAnalog(AnalogStick.CirclePad, 100, -200);
        state.SetAnalog(AnalogStick.CStick, -300, 400);
        Assert.Equal(100, state.Analog(0, 0));
        Assert.Equal(-200, state.Analog(0, 1));
        Assert.Equal(-300, state.Analog(1, 0));
        Assert.Equal(400, state.Analog(1, 1));
        Assert.Equal(0, state.Analog(2, 0));
        Assert.Equal(0, state.Analog(0, 2));
    }

    [Fact]
    public void CoreOptionsPinTheFrameShapeAndPlainTouch()
    {
        var o = SystemCores.CoreOptions(GameSystem.Nintendo3DS);
        Assert.Equal("default", o["citra_layout_option"]);
        Assert.Equal("Top", o["citra_swap_screen"]);
        Assert.Equal("1", o["citra_resolution_factor"]);
        Assert.Equal("c_stick", o["citra_analog_function"]);
        Assert.Equal("enabled", o["citra_enable_touch_touchscreen"]);
        Assert.Equal("enabled", o["citra_use_disk_shader_cache"]);
    }
}
