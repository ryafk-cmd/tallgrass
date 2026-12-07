using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task D1-3: the stacked DS frame, touch conversion, layouts, buttons and the DS pause-menu rows.</summary>
public class DsScreensTests
{
    /// <summary>melonDS's own Touch-mode math (src/libretro/input.cpp at the pinned commit) for Top/Bottom, gap 0:
    /// pointer -> frame pixel -> touch-screen pixel, or null when it lands off the touch screen.</summary>
    private static (int X, int Y)? MelonDsTouch(short pointerX, short pointerY)
    {
        var x = (uint)((pointerX + 0x8000) * DsScreens.FrameWidth / 0x10000);
        var y = (uint)((pointerY + 0x8000) * DsScreens.FrameHeight / 0x10000);
        const uint offsetY = DsScreens.ScreenHeight;
        if (x >= DsScreens.ScreenWidth || y < offsetY || y >= offsetY + DsScreens.ScreenHeight)
        {
            return null;
        }

        return ((int)x, (int)(y - offsetY));
    }

    [Fact]
    public void EveryTouchScreenPixelRoundTripsThroughMelonDsMath()
    {
        for (var y = 0; y < DsScreens.ScreenHeight; y++)
        {
            for (var x = 0; x < DsScreens.ScreenWidth; x++)
            {
                var (px, py) = DsScreens.FramePointer(x, y);
                Assert.Equal((x, y), MelonDsTouch(px, py));
            }
        }
    }

    /// <summary>V200-27 B4: melonDS DS's touch math (screenlayout.cpp:312 pointerMatrix = translate(buffer / 2) * scale(buffer /
    /// (2 * 32767)); screenlayout.hpp:240-243 the inverse bottom-screen matrix, for top-bottom with gap 0 and secondary scale 100
    /// a shift of 192; float math, then glm::ivec2 truncates). Null when it lands off the touch screen.</summary>
    private static (int X, int Y)? MelonDsDsTouch(short pointerX, short pointerY)
    {
        var frameX = (pointerX * (DsScreens.FrameWidth / (2f * 32767f))) + (DsScreens.FrameWidth / 2f);
        var frameY = (pointerY * (DsScreens.FrameHeight / (2f * 32767f))) + (DsScreens.FrameHeight / 2f);
        var x = (int)frameX;
        var y = (int)(frameY - DsScreens.ScreenHeight);
        return frameX < 0 || x >= DsScreens.ScreenWidth || frameY < DsScreens.ScreenHeight || y >= DsScreens.ScreenHeight ? null : (x, y);
    }

    [Fact]
    public void EveryTouchScreenPixelRoundTripsThroughMelonDsDsMath()
    {
        for (var y = 0; y < DsScreens.ScreenHeight; y++)
        {
            for (var x = 0; x < DsScreens.ScreenWidth; x++)
            {
                var (px, py) = DsScreens.FramePointer(x, y);
                Assert.Equal((x, y), MelonDsDsTouch(px, py));
            }
        }
    }

    [Fact]
    public void TouchScreenRelativePointerWouldMissTheTouchScreen()
    {
        // Why FramePointer exists: StylusMapping's touch-screen-relative value for the top-left touch pixel
        // lands on the top screen in melonDS's whole-frame math.
        var touch = StylusMapping.MapWindowPointToTouch(0, 0, new ScreenPlacement(1, 0, 0, 256, 192, false), 256, 192)!.Value;
        Assert.Null(MelonDsTouch(touch.PointerX, touch.PointerY));
    }

    [Fact]
    public void SourceRectsSplitTheStackedFrame()
    {
        Assert.Equal((0, 0, 256, 192), DsScreens.SourceRect(1));
        Assert.Equal((0, 192, 256, 192), DsScreens.SourceRect(2));
        Assert.True(DsScreens.IsStackedFrame(256, 384));
        Assert.False(DsScreens.IsStackedFrame(240, 160));
        Assert.Throws<ArgumentOutOfRangeException>(() => DsScreens.SourceRect(3));
    }

    [Fact]
    public void CoreOptionsPinTheStackedNoGapFrame()
    {
        Assert.Equal("Top/Bottom", MelonDsCoreOptions.Variables["melonds_screen_layout"]);
        Assert.Equal("0", MelonDsCoreOptions.Variables["melonds_screen_gap"]);
    }

    [Fact]
    public void StackedIsTheDefaultAndFillsItsOwnWindowSize()
    {
        var view = new DsViewState();
        Assert.Equal(DsLayoutChoice.Stacked, view.Layout);
        Assert.Equal((512, 768), view.WindowSize(2));
        var p = view.Place(512, 768);
        Assert.Equal(new ScreenPlacement(2, 0, 0, 512, 384, false), p.Screen1);
        Assert.Equal(new ScreenPlacement(2, 0, 384, 512, 384, false), p.Screen2);
    }

    [Fact]
    public void SwapPutsTheTouchScreenFirst()
    {
        var view = new DsViewState();
        view.Swap();
        var p = view.Place(512, 768);
        Assert.Equal(0, p.Screen2!.Value.Y);
        Assert.Equal(384, p.Screen1!.Value.Y);
        Assert.Equal("Swapped", view.SwapLabel);
    }

    [Fact]
    public void SideBySideAndSingleScreen()
    {
        var view = new DsViewState();
        view.Cycle();
        Assert.Equal(DsLayoutChoice.SideBySide, view.Layout);
        Assert.Equal((1024, 384), view.WindowSize(2));
        var side = view.Place(1024, 384);
        Assert.Equal(new ScreenPlacement(2, 0, 0, 512, 384, false), side.Screen1);
        Assert.Equal(new ScreenPlacement(2, 512, 0, 512, 384, false), side.Screen2);

        view.Cycle();
        Assert.Equal(DsLayoutChoice.SingleScreen, view.Layout);
        Assert.Equal("Single (top screen)", view.Label);
        var single = view.Place(1920, 1080);
        Assert.Null(single.Screen2);
        Assert.Equal(5, single.Screen1!.Value.Scale);

        view.Swap();
        Assert.Equal("Single (touch screen)", view.Label);
        var touchOnly = view.Place(1920, 1080);
        Assert.Null(touchOnly.Screen1);
        Assert.NotNull(touchOnly.Screen2);

        view.Cycle();
        Assert.Equal(DsLayoutChoice.Stacked, view.Layout); // wraps
        view.Cycle(-1);
        Assert.Equal(DsLayoutChoice.SingleScreen, view.Layout);
    }

    [Fact]
    public void ClickOnTheDrawnTouchScreenReachesTheRightPixel()
    {
        var view = new DsViewState();
        var p = view.Place(512, 768);
        var touch = StylusMapping.MapWindowPointToTouch(2 * 100 + 1, 384 + (2 * 50) + 1, p.Screen2, 256, 192)!.Value;
        Assert.Equal((100, 50), (touch.NativeX, touch.NativeY));
        var (px, py) = DsScreens.FramePointer(touch.NativeX, touch.NativeY);
        Assert.Equal((100, 50), MelonDsTouch(px, py));

        // A click on the top screen is no touch.
        Assert.Null(StylusMapping.MapWindowPointToTouch(100, 100, p.Screen2, 256, 192));
    }

    [Fact]
    public void KeyboardLayoutsPerSystem()
    {
        Assert.Same(KeyboardMapping.Default, KeyboardMapping.For(GameSystem.GameBoy));
        Assert.Same(KeyboardMapping.Default, KeyboardMapping.For(GameSystem.GameBoyColor));

        var gba = KeyboardMapping.For(GameSystem.GameBoyAdvance);
        Assert.Equal(10, gba.Bindings.Count);
        Assert.Equal(JoypadButton.L, gba.Bindings[PlayerKey.Q]);
        Assert.Equal(JoypadButton.R, gba.Bindings[PlayerKey.W]);
        Assert.False(gba.Bindings.ContainsKey(PlayerKey.S));

        var ds = KeyboardMapping.For(GameSystem.NintendoDS);
        Assert.Equal(12, ds.Bindings.Count);
        Assert.Equal(JoypadButton.X, ds.Bindings[PlayerKey.S]);
        Assert.Equal(JoypadButton.Y, ds.Bindings[PlayerKey.A]);
        Assert.Equal(12, ds.Bindings.Values.Distinct().Count()); // every DS button exactly once
    }

    [Theory]
    [InlineData(GamepadKind.Xbox)]
    [InlineData(GamepadKind.PlayStation)]
    [InlineData(GamepadKind.SwitchPro)]
    [InlineData(GamepadKind.Other)]
    public void GamepadDefaultsPerSystem(GamepadKind kind)
    {
        Assert.Equal(ControllerMapping.DefaultFor(kind).Bindings, ControllerMapping.DefaultFor(kind, GameSystem.GameBoy).Bindings);

        var gba = ControllerMapping.DefaultFor(kind, GameSystem.GameBoyAdvance);
        Assert.Equal(JoypadButton.L, gba.Bindings[GamepadButton.LeftShoulder]);
        Assert.Equal(JoypadButton.R, gba.Bindings[GamepadButton.RightShoulder]);
        Assert.False(gba.Bindings.ContainsKey(GamepadButton.North));

        var ds = ControllerMapping.DefaultFor(kind, GameSystem.NintendoDS);
        Assert.Equal(JoypadButton.X, ds.Bindings[GamepadButton.North]);
        Assert.Equal(JoypadButton.Y, ds.Bindings[GamepadButton.West]);
        Assert.Equal(12, ds.Bindings.Values.Distinct().Count());
        Assert.Equal(ControllerMapping.DefaultFor(kind).Bindings[GamepadButton.South], ds.Bindings[GamepadButton.South]);
    }

    [Fact]
    public void ProfileStoreFallsBackToTheSystemDefault()
    {
        var root = Path.Combine(Path.GetTempPath(), "tallgrass-ds-profile-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var store = new ControllerProfileStore(root);
            var mapping = store.GetMapping("pad", GameSystem.NintendoDS, GamepadKind.Xbox);
            Assert.Equal(JoypadButton.X, mapping.Bindings[GamepadButton.North]);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void ControllerSetupAsksForEachSystemsButtons()
    {
        Assert.Equal(8, ControllerSetupController.PromptsFor(GameSystem.GameBoy).Count);
        Assert.Equal([JoypadButton.L, JoypadButton.R], ControllerSetupController.PromptsFor(GameSystem.GameBoyAdvance).Skip(8));
        Assert.Equal([JoypadButton.X, JoypadButton.Y, JoypadButton.L, JoypadButton.R], ControllerSetupController.PromptsFor(GameSystem.NintendoDS).Skip(8));

        var setup = new ControllerSetupController(system: GameSystem.NintendoDS);
        for (var i = 0; i < 8; i++)
        {
            setup.SkipCurrent();
        }

        Assert.Equal(JoypadButton.X, setup.CurrentPrompt);
        setup.OnButtonPressed(GamepadButton.North);
        Assert.Equal(JoypadButton.Y, setup.CurrentPrompt);
    }

    [Fact]
    public void DsShortcutsDontCollideWithGameOrMenuKeys()
    {
        Assert.True(PlayerShortcuts.CyclesDsLayout(PlayerShortcuts.ScancodeF12));
        Assert.True(PlayerShortcuts.SwapsDsScreens(PlayerShortcuts.ScancodeGrave));
        Assert.Null(PlayerShortcuts.MenuInputForKey(PlayerShortcuts.ScancodeF12));
        Assert.Null(PlayerShortcuts.MenuInputForKey(PlayerShortcuts.ScancodeGrave));
        Assert.False(PlayerShortcuts.TogglesFullscreen(PlayerShortcuts.ScancodeF12, altDown: false));
    }

    [Fact]
    public void DsPauseMenuHasScreensRowsAndGameBoyMenuDoesNot()
    {
        Assert.Equal(6, new PauseMenu(new PlaySpeed()).Labels().Count);

        var view = new DsViewState();
        var menu = new PauseMenu(new PlaySpeed(), view);
        var labels = menu.Labels();
        Assert.Equal(8, labels.Count);
        Assert.Equal("Screens: Stacked", labels[5]);
        Assert.Equal("Swap screens: Normal", labels[6]);
        Assert.Equal("Back to library", labels[7]);

        for (var i = 0; i < 5; i++)
        {
            menu.Handle(MenuInput.Down);
        }

        Assert.Equal(MenuRow.Screens, menu.Selected);
        Assert.Equal(5, menu.SelectedIndex);
        Assert.Equal(MenuAction.ScreensChanged, menu.Handle(MenuInput.Right));
        Assert.Equal(DsLayoutChoice.SideBySide, view.Layout);
        Assert.Equal(MenuAction.ScreensChanged, menu.Handle(MenuInput.Accept));
        Assert.Equal(DsLayoutChoice.SingleScreen, view.Layout);

        menu.Handle(MenuInput.Down);
        Assert.Equal(MenuAction.ScreensChanged, menu.Handle(MenuInput.Accept));
        Assert.True(view.Swapped);

        menu.Handle(MenuInput.Down);
        Assert.Equal(MenuAction.BackToLibrary, menu.Handle(MenuInput.Accept));
        menu.Handle(MenuInput.Down);
        Assert.Equal(MenuRow.Resume, menu.Selected); // wraps over 8 rows
    }
}
