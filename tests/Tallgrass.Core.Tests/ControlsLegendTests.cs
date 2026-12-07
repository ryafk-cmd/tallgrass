using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V17-4d5: the Controls legend lines per system and the pause menu's Controls row.</summary>
public class ControlsLegendTests
{
    private static ControlsLine Line(GameSystem system, string action, bool rewind = false) =>
        ControlsLegend.For(system, rewind).Single(l => l.Action == action);

    [Fact]
    public void GameBoyHasArrowsAndZxButOnlyTwoFaceButtons()
    {
        var lines = ControlsLegend.For(GameSystem.GameBoy, false);
        Assert.Equal("Arrow keys", Line(GameSystem.GameBoy, "D-pad").Keyboard);
        Assert.Equal("X", Line(GameSystem.GameBoy, "A").Keyboard);
        Assert.Equal("Z", Line(GameSystem.GameBoy, "B").Keyboard);
        Assert.Equal("A", Line(GameSystem.GameBoy, "A").Pad);
        Assert.Equal("Enter", Line(GameSystem.GameBoy, "Start").Keyboard);
        Assert.DoesNotContain(lines, l => l.Action is "L" or "R" or "X" or "Y" or "ZL");
    }

    [Fact]
    public void GbaAddsShouldersOnQAndW()
    {
        Assert.Equal("Q", Line(GameSystem.GameBoyAdvance, "L").Keyboard);
        Assert.Equal("W", Line(GameSystem.GameBoyAdvance, "R").Keyboard);
        Assert.Equal("L bumper", Line(GameSystem.GameBoyAdvance, "L").Pad);
    }

    [Fact]
    public void DsAddsXyAndTheScreenKeys()
    {
        Assert.Equal("S", Line(GameSystem.NintendoDS, "X").Keyboard);
        Assert.Equal("A", Line(GameSystem.NintendoDS, "Y").Keyboard);
        Assert.Equal("F12", Line(GameSystem.NintendoDS, "Screen layout").Keyboard);
        Assert.DoesNotContain(ControlsLegend.For(GameSystem.GameBoy, false), l => l.Action == "Screen layout");
    }

    [Fact]
    public void ThreeDsHasZlZrOnOneAndTwoAndTheSticks()
    {
        Assert.Equal("1", Line(GameSystem.Nintendo3DS, "ZL").Keyboard);
        Assert.Equal("2", Line(GameSystem.Nintendo3DS, "ZR").Keyboard);
        Assert.Equal("L trigger", Line(GameSystem.Nintendo3DS, "ZL").Pad);
        Assert.Equal("T F G H", Line(GameSystem.Nintendo3DS, "D-pad").Keyboard);
        Assert.Equal("Arrow keys", Line(GameSystem.Nintendo3DS, "Circle pad").Keyboard);
        Assert.Equal("I J K L", Line(GameSystem.Nintendo3DS, "C-stick").Keyboard);
    }

    [Fact]
    public void RewindLineOnlyWhenOnAndSupported()
    {
        Assert.Contains(ControlsLegend.For(GameSystem.GameBoy, true), l => l.Action == "Rewind: hold");
        Assert.DoesNotContain(ControlsLegend.For(GameSystem.GameBoy, false), l => l.Action == "Rewind: hold");
        Assert.DoesNotContain(ControlsLegend.For(GameSystem.NintendoDS, true), l => l.Action == "Rewind: hold");
    }

    [Fact]
    public void MacroLineOnlyWhenAMacroIsActive()
    {
        Assert.Equal("\\", ControlsLegend.For(GameSystem.GameBoyAdvance, false, null, true).Single(l => l.Action == "Run macro").Keyboard);
        Assert.DoesNotContain(ControlsLegend.For(GameSystem.GameBoyAdvance, false), l => l.Action == "Run macro");
    }

    /// <summary>V200-23b S3: the legend's own-key cells follow the player's hotkey map.</summary>
    [Fact]
    public void LegendShowsRemappedKey()
    {
        const int keyY = 28;
        const int keyHome = 74; // Home (O is a one-handed game key)
        var map = new HotkeyMap();
        Assert.Equal(RemapOutcome.Done, map.Remap(HotkeyAction.FastForward, keyY, HotkeyMap.GameKeys()).Outcome);
        Assert.Equal(RemapOutcome.Done, map.Remap(HotkeyAction.QuickSave, keyHome, HotkeyMap.GameKeys()).Outcome);
        var lines = ControlsLegend.For(GameSystem.GameBoyAdvance, false, hotkeys: map);
        Assert.Equal("Y", lines.Single(l => l.Action == "Fast-forward: hold").Keyboard);
        Assert.Equal("Home / F9", lines.Single(l => l.Action == "Quick save / load").Keyboard);
        Assert.Equal("Space", lines.Single(l => l.Action == "Fast-forward: toggle").Keyboard);
    }

    [Fact]
    public void LegendMenuPadCellNamesChord()
    {
        var menu = ControlsLegend.For(GameSystem.GameBoy, false).Single(l => l.Action == "Menu");
        Assert.Equal(PauseHint.LegendPad, menu.Pad);
        Assert.Equal("Esc", menu.Keyboard);
        var map = new HotkeyMap();
        Assert.Equal(RemapOutcome.Done, map.Remap(HotkeyAction.Menu, 28, HotkeyMap.GameKeys()).Outcome);
        Assert.Equal("Esc, Y", ControlsLegend.For(GameSystem.GameBoy, false, hotkeys: map).Single(l => l.Action == "Menu").Keyboard);
    }

    [Fact]
    public void DefaultLegendUnchanged()
    {
        // The default map gives the same keyboard cells as before 23b (2.0's legend), on every system with every optional line.
        foreach (var system in new[] { GameSystem.GameBoy, GameSystem.GameBoyAdvance, GameSystem.NintendoDS, GameSystem.Nintendo3DS })
        {
            var lines = ControlsLegend.For(system, true, null, true, true).ToDictionary(l => l.Action, l => l.Keyboard);
            Assert.Equal("Esc", lines["Menu"]);
            Assert.Equal("Tab", lines["Fast-forward: hold"]);
            Assert.Equal("Space", lines["Fast-forward: toggle"]);
            Assert.Equal("F5 / F9", lines["Quick save / load"]);
            Assert.Equal("F11, Alt+Enter", lines["Fullscreen"]);
            Assert.Equal("N", lines["Snooze break reminder"]);
            Assert.Equal("\\", lines["Run macro"]);
            if (RewindSupport.Supports(system))
            {
                Assert.Equal("R", lines["Rewind: hold"]);
                Assert.Equal("C", lines["Save a clip (GIF)"]);
            }

            if (system == GameSystem.NintendoDS)
            {
                Assert.Equal("F12", lines["Screen layout"]);
                Assert.Equal("` (left of 1)", lines["Swap screens"]);
            }

            Assert.Equal(ControlsLegend.For(system, true, null, true, true), ControlsLegend.For(system, true, null, true, true, new HotkeyMap()));
        }
    }

    [Fact]
    public void MenuRowSitsBeforeBackToLibraryAndEnterOpensIt()
    {
        var menu = new PauseMenu(new PlaySpeed());
        menu.AddControls();
        menu.AddControls();
        Assert.Equal(["Controls", "Back to library"], menu.Labels().TakeLast(2));
        while (menu.Selected != MenuRow.Controls)
        {
            menu.Handle(MenuInput.Down);
        }

        Assert.Equal(MenuAction.Controls, menu.Handle(MenuInput.Accept));
    }
}
