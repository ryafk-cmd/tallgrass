using Xunit;

namespace Tallgrass.Core.Tests;

public class PauseMenuTests
{
    [Fact]
    public void StartsOnResumeAndWrapsBothWays()
    {
        var menu = new PauseMenu(new PlaySpeed());
        Assert.Equal(MenuRow.Resume, menu.Selected);

        menu.Handle(MenuInput.Up);
        Assert.Equal(MenuRow.BackToLibrary, menu.Selected);
        menu.Handle(MenuInput.Down);
        Assert.Equal(MenuRow.Resume, menu.Selected);
    }

    [Fact]
    public void AcceptOnEachRowGivesItsAction()
    {
        var menu = new PauseMenu(new PlaySpeed());
        Assert.Equal(MenuAction.Resume, menu.Handle(MenuInput.Accept));
        menu.Handle(MenuInput.Down);
        Assert.Equal(MenuAction.SaveState, menu.Handle(MenuInput.Accept));
        menu.Handle(MenuInput.Down);
        Assert.Equal(MenuAction.LoadState, menu.Handle(MenuInput.Accept));
        menu.Handle(MenuInput.Down);
        Assert.Equal(MenuAction.None, menu.Handle(MenuInput.Accept));
        menu.Handle(MenuInput.Down);
        Assert.Equal(MenuAction.Screenshot, menu.Handle(MenuInput.Accept));
        menu.Handle(MenuInput.Down);
        Assert.Equal(MenuAction.BackToLibrary, menu.Handle(MenuInput.Accept));
    }

    [Fact]
    public void ScreenshotFileNamesAreSafeAndStamped()
    {
        var when = new DateTime(2026, 10, 3, 21, 5, 9);
        Assert.Equal("Pokemon Red 2026-10-03 21-05-09.png", ScreenshotsFolder.FileName("Pokemon: Red?", when));
        Assert.Equal("Tallgrass 2026-10-03 21-05-09.png", ScreenshotsFolder.FileName("", when));
    }

    [Fact]
    public void BackAlwaysResumes()
    {
        var menu = new PauseMenu(new PlaySpeed());
        menu.Handle(MenuInput.Up);
        Assert.Equal(MenuAction.Resume, menu.Handle(MenuInput.Back));
    }

    [Fact]
    public void LeftRightOnFastForwardCyclesTheSpeed()
    {
        var speed = new PlaySpeed();
        var menu = new PauseMenu(speed);
        for (var i = 0; i < 3; i++)
        {
            menu.Handle(MenuInput.Down);
        }

        Assert.Equal(MenuRow.FastForward, menu.Selected);
        Assert.Equal(FastForwardSpeed.X2, speed.Setting);
        menu.Handle(MenuInput.Right);
        Assert.Equal(FastForwardSpeed.X4, speed.Setting);
        menu.Handle(MenuInput.Right);
        Assert.Equal(FastForwardSpeed.Unlimited, speed.Setting);
        menu.Handle(MenuInput.Right);
        Assert.Equal(FastForwardSpeed.X2, speed.Setting);
        menu.Handle(MenuInput.Left);
        Assert.Equal(FastForwardSpeed.Unlimited, speed.Setting);
        Assert.Contains("Fast-forward: Unlimited", menu.Labels());
    }

    [Fact]
    public void AcceptOnFastForwardAdvancesTheSpeedAndStaysOpen()
    {
        var speed = new PlaySpeed();
        var menu = new PauseMenu(speed);
        for (var i = 0; i < 3; i++)
        {
            menu.Handle(MenuInput.Down);
        }

        Assert.Equal(MenuAction.None, menu.Handle(MenuInput.Accept));
        Assert.Equal(FastForwardSpeed.X4, speed.Setting);
    }

    [Fact]
    public void LeftRightOnSaveOrLoadCyclesTheSharedSlot()
    {
        var menu = new PauseMenu(new PlaySpeed());
        menu.Handle(MenuInput.Down);
        Assert.Equal(SaveStateManager.QuickSlot, menu.Slot);
        menu.Handle(MenuInput.Right);
        Assert.Equal(0, menu.Slot);
        Assert.Equal("Save state: Slot 1", menu.Labels()[1]);
        Assert.Equal("Load state: Slot 1", menu.Labels()[2]);
        menu.Handle(MenuInput.Left);
        menu.Handle(MenuInput.Left);
        Assert.Equal(9, menu.Slot);
        Assert.Equal("Save state: Slot 10", menu.Labels()[1]);
    }

    [Fact]
    public void LeftRightWalksQuickThenSlotsOneToTenAndWraps()
    {
        var menu = new PauseMenu(new PlaySpeed());
        menu.Handle(MenuInput.Down);
        var seen = new List<int> { menu.Slot };
        for (var i = 0; i < 11; i++)
        {
            menu.Handle(MenuInput.Right);
            seen.Add(menu.Slot);
        }

        Assert.Equal([SaveStateManager.QuickSlot, 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, SaveStateManager.QuickSlot], seen);
        Assert.Equal(11, PauseMenu.Slots.Length);
        Assert.Equal("Slot 7 of 10", PauseMenu.SlotOfCount(6));
        Assert.Equal("Quick", PauseMenu.SlotOfCount(SaveStateManager.QuickSlot));
    }

    [Fact]
    public void TheStripPagesFollowTheSelection()
    {
        var menu = new PauseMenu(new PlaySpeed());
        int[] firstPage = [SaveStateManager.QuickSlot, 0, 1, 2, 3, 4];
        int[] secondPage = [SaveStateManager.QuickSlot, 5, 6, 7, 8, 9];
        Assert.Equal(firstPage, menu.StripSlots); // Quick selected at open: 1-5
        Assert.Equal(PauseMenu.StripCells, menu.StripSlots.Count);

        menu.Handle(MenuInput.Down);
        for (var i = 0; i < 6; i++)
        {
            menu.Handle(MenuInput.Right); // slot 6
        }

        Assert.Equal(5, menu.Slot);
        Assert.Equal(secondPage, menu.StripSlots);

        for (var i = 0; i < 5; i++)
        {
            menu.Handle(MenuInput.Right); // slots 7-10, then Quick: the page last shown stays
        }

        Assert.Equal(SaveStateManager.QuickSlot, menu.Slot);
        Assert.Equal(secondPage, menu.StripSlots);

        menu.Handle(MenuInput.Right); // slot 1
        Assert.Equal(firstPage, menu.StripSlots);

        menu.Handle(MenuInput.Left);
        menu.Handle(MenuInput.Left); // Quick, then slot 10
        Assert.Equal(9, menu.Slot);
        Assert.Equal(secondPage, menu.StripSlots);

        menu.Reset(); // reopened with slot 10 chosen: its page
        Assert.Equal(secondPage, menu.StripSlots);
    }

    [Fact]
    public void LeftRightOnOtherRowsDoNothing()
    {
        var speed = new PlaySpeed();
        var menu = new PauseMenu(speed);
        Assert.Equal(MenuAction.None, menu.Handle(MenuInput.Right));
        Assert.Equal(FastForwardSpeed.X2, speed.Setting);
        Assert.Equal(SaveStateManager.QuickSlot, menu.Slot);
    }

    [Fact]
    public void ResetReturnsToResume()
    {
        var menu = new PauseMenu(new PlaySpeed());
        menu.Handle(MenuInput.Down);
        menu.Reset();
        Assert.Equal(MenuRow.Resume, menu.Selected);
    }

    [Fact]
    public void EverySlotIsAValidSaveStateSlot()
    {
        var folder = Path.Combine(Path.GetTempPath(), "tallgrass-menu-" + Guid.NewGuid().ToString("N"));
        var states = new SaveStateManager(folder);
        foreach (var slot in PauseMenu.Slots)
        {
            Assert.False(states.HasSlot(slot));
        }
    }

    [Fact]
    public void GameNameReadsTheFileNameBeforeTheCartridgeHeader()
    {
        Assert.Equal("Pokémon Emerald", PauseMenu.GameName(new RomInfo(GameSystem.GameBoyAdvance, "POKEMON EMER", "BPEE", "Pokemon - Emerald Version (USA, Europe).gba")));
        Assert.Equal("Pokémon Crystal (Rev 1)", PauseMenu.GameName(new RomInfo(GameSystem.GameBoyColor, "PM_CRYSTAL", "", "Pokemon - Crystal Version (USA, Europe) (Rev 1).gbc")));
        Assert.Equal("Radical Red", PauseMenu.GameName(new RomInfo(GameSystem.GameBoyAdvance, "POKEMON FIRE", "BPRE", "Radical Red.gba")));
        Assert.Equal("POKEMON EMER", PauseMenu.GameName(new RomInfo(GameSystem.GameBoyAdvance, "POKEMON EMER", "BPEE", "")));
        Assert.Equal("Paused", PauseMenu.GameName(new RomInfo(GameSystem.Nintendo3DS, "", "", "")));
        Assert.Equal("Paused", PauseMenu.GameName(null));
    }
}

public class PlaySpeedTests
{
    [Fact]
    public void NormalSpeedUntilHeldOrToggled()
    {
        var speed = new PlaySpeed();
        Assert.False(speed.Active);
        Assert.Equal(1, speed.Multiplier);

        speed.Held = true;
        Assert.Equal(2, speed.Multiplier);
        speed.Held = false;
        Assert.Equal(1, speed.Multiplier);

        speed.Toggle();
        Assert.True(speed.Active);
        speed.Setting = FastForwardSpeed.X4;
        Assert.Equal(4, speed.Multiplier);
        speed.Toggle();
        Assert.Equal(1, speed.Multiplier);
    }

    [Fact]
    public void HoldAndToggleTogetherStayOnUntilBothAreOff()
    {
        var speed = new PlaySpeed { Toggled = true };
        speed.Held = true;
        speed.Held = false;
        Assert.True(speed.Active);
    }

    [Fact]
    public void UnlimitedIsInfiniteOnlyWhileActive()
    {
        var speed = new PlaySpeed { Setting = FastForwardSpeed.Unlimited };
        Assert.False(speed.IsUnlimited);
        Assert.Equal(1, speed.Multiplier);
        speed.Held = true;
        Assert.True(speed.IsUnlimited);
        Assert.True(double.IsPositiveInfinity(speed.Multiplier));
    }

    [Fact]
    public void CycleWrapsBothDirections()
    {
        var speed = new PlaySpeed();
        speed.Cycle(-1);
        Assert.Equal(FastForwardSpeed.Unlimited, speed.Setting);
        speed.Cycle(1);
        Assert.Equal(FastForwardSpeed.X2, speed.Setting);
    }
}

public class PlayerShortcutsTests
{
    [Fact]
    public void KeyboardShortcutsAreDistinctFromTheGameKeys()
    {
        Assert.True(PlayerShortcuts.OpensMenu(PlayerShortcuts.ScancodeEscape));
        Assert.True(PlayerShortcuts.IsFastForwardHold(PlayerShortcuts.ScancodeTab));
        Assert.True(PlayerShortcuts.IsFastForwardToggle(PlayerShortcuts.ScancodeSpace));
        foreach (var gameKey in KeyboardMapping.Default.Bindings.Keys)
        {
            var scancode = gameKey switch
            {
                PlayerKey.Up => PlayerShortcuts.ScancodeUp,
                PlayerKey.Down => PlayerShortcuts.ScancodeDown,
                PlayerKey.Left => PlayerShortcuts.ScancodeLeft,
                PlayerKey.Right => PlayerShortcuts.ScancodeRight,
                PlayerKey.Z => PlayerShortcuts.ScancodeZ,
                PlayerKey.X => PlayerShortcuts.ScancodeX,
                PlayerKey.Enter => PlayerShortcuts.ScancodeReturn,
                _ => PlayerShortcuts.ScancodeBackspace,
            };
            Assert.False(PlayerShortcuts.OpensMenu(scancode));
            Assert.False(PlayerShortcuts.IsFastForwardHold(scancode));
            Assert.False(PlayerShortcuts.IsFastForwardToggle(scancode));
        }
    }

    [Fact]
    public void FullscreenIsF11OrAltEnterOnly()
    {
        Assert.True(PlayerShortcuts.TogglesFullscreen(PlayerShortcuts.ScancodeF11, altDown: false));
        Assert.True(PlayerShortcuts.TogglesFullscreen(PlayerShortcuts.ScancodeReturn, altDown: true));
        Assert.False(PlayerShortcuts.TogglesFullscreen(PlayerShortcuts.ScancodeReturn, altDown: false));
    }

    [Fact]
    public void MenuKeysMapToMenuInputs()
    {
        Assert.Equal(MenuInput.Up, PlayerShortcuts.MenuInputForKey(PlayerShortcuts.ScancodeUp));
        Assert.Equal(MenuInput.Accept, PlayerShortcuts.MenuInputForKey(PlayerShortcuts.ScancodeReturn));
        Assert.Equal(MenuInput.Back, PlayerShortcuts.MenuInputForKey(PlayerShortcuts.ScancodeEscape));
        Assert.Null(PlayerShortcuts.MenuInputForKey(PlayerShortcuts.ScancodeTab));
    }

    [Fact]
    public void PadButtonsDriveTheMenuAndTheShortcuts()
    {
        Assert.True(PlayerShortcuts.PadOpensMenu(PlayerShortcuts.ButtonGuide));
        Assert.True(PlayerShortcuts.PadIsFastForwardHold(PlayerShortcuts.ButtonRightStick));
        Assert.True(PlayerShortcuts.PadIsFastForwardToggle(PlayerShortcuts.ButtonLeftStick));
        Assert.Equal(MenuInput.Down, PlayerShortcuts.MenuInputForPadButton(PlayerShortcuts.ButtonDpadDown));
        Assert.Equal(MenuInput.Accept, PlayerShortcuts.MenuInputForPadButton(PlayerShortcuts.ButtonSouth));
        Assert.Equal(MenuInput.Back, PlayerShortcuts.MenuInputForPadButton(PlayerShortcuts.ButtonEast));
        Assert.Equal(MenuInput.Back, PlayerShortcuts.MenuInputForPadButton(PlayerShortcuts.ButtonGuide));
        Assert.Null(PlayerShortcuts.MenuInputForPadButton(3));
    }
}
