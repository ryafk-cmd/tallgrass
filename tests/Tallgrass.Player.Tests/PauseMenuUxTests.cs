using Tallgrass.Core;
using Tallgrass.Player.Sdl;
using Xunit;

namespace Tallgrass.Player.Tests;

public sealed class PauseMenuUxTests
{
    [Fact]
    public void FooterKeyChipsAdaptToKeyboardVsGamepad()
    {
        var kbNoVal = PlaySession.FooterKeyChips(padDriven: false, hasValue: false);
        Assert.Contains(kbNoVal, k => k.Key == "Up/Down");
        Assert.Contains(kbNoVal, k => k.Key == "Enter");
        Assert.DoesNotContain(kbNoVal, k => k.Key == "Left/Right");

        var kbVal = PlaySession.FooterKeyChips(padDriven: false, hasValue: true);
        Assert.Contains(kbVal, k => k.Key == "Left/Right");

        var padNoVal = PlaySession.FooterKeyChips(padDriven: true, hasValue: false);
        Assert.Contains(padNoVal, k => k.Key == "D-Pad");
        Assert.Contains(padNoVal, k => k.Key == "A");
        Assert.Contains(padNoVal, k => k.Key == "B");
        Assert.DoesNotContain(padNoVal, k => k.Key == "Enter");

        var padVal = PlaySession.FooterKeyChips(padDriven: true, hasValue: true);
        Assert.Contains(padVal, k => k.Key == "Left/Right");
    }

    [Fact]
    public void CustomNuzlockeRuleRowsAreIndentedAndHintsCoverSaveLoadUndoNuzlocke()
    {
        foreach (var ruleName in NuzlockeSetting.RuleNames)
        {
            Assert.True(PlaySession.IsIndentedRuleRow(ruleName));
        }

        Assert.False(PlaySession.IsIndentedRuleRow("Resume"));
        Assert.False(PlaySession.IsIndentedRuleRow("Nuzlocke"));

        var hotkeys = new HotkeyMap();
        Assert.NotNull(PlaySession.RowHintText(MenuRow.SaveState, hotkeys));
        Assert.NotNull(PlaySession.RowHintText(MenuRow.LoadState, hotkeys));
        Assert.NotNull(PlaySession.RowHintText(MenuRow.UndoLoad, hotkeys));
        Assert.NotNull(PlaySession.RowHintText(MenuRow.UndoSave, hotkeys));
        Assert.NotNull(PlaySession.RowHintText(MenuRow.Nuzlocke, hotkeys));
        Assert.Contains("[LB/RB] ±10", PlaySession.RowHintText(MenuRow.NuzlockeAddCatch, hotkeys));
    }

    [Fact]
    public void NuzlockeAddCatchStepsByTenOnShouldersAndPageKeysOnly()
    {
        Assert.Equal(-10, PlaySession.MenuStepDeltaForKey(Sdl3.ScancodePageUp, MenuRow.NuzlockeAddCatch));
        Assert.Equal(10, PlaySession.MenuStepDeltaForKey(Sdl3.ScancodePageDown, MenuRow.NuzlockeAddCatch));
        Assert.Equal(0, PlaySession.MenuStepDeltaForKey(Sdl3.ScancodePageUp, MenuRow.SaveState));

        Assert.Equal(-10, PlaySession.MenuStepDeltaForPadButton(Sdl3.GamepadButtonLeftShoulder, MenuRow.NuzlockeAddCatch));
        Assert.Equal(10, PlaySession.MenuStepDeltaForPadButton(Sdl3.GamepadButtonRightShoulder, MenuRow.NuzlockeAddCatch));
        Assert.Equal(0, PlaySession.MenuStepDeltaForPadButton(Sdl3.GamepadButtonLeftShoulder, MenuRow.Resume));

        var nuzlocke = new NuzlockeSetting("Classic");
        var fixes = new NuzlockeFixSetting(generation: 3);
        fixes.Refresh(new NuzlockeState(), "Route 101", "Route 101", null, null);
        var menu = new PauseMenu(new PlaySpeed(), nuzlocke: nuzlocke);
        menu.AddNuzlockeFixes(fixes);
        while (menu.Selected != MenuRow.NuzlockeAddCatch)
        {
            menu.Handle(MenuInput.Down);
        }

        var initialSpecies = fixes.CatchSpecies;
        PlaySession.StepMenu(menu, 10);
        Assert.Equal(initialSpecies + 10, fixes.CatchSpecies);

        PlaySession.StepMenu(menu, -10);
        Assert.Equal(initialSpecies, fixes.CatchSpecies);
    }
}
