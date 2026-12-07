using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task LF3-6: the Player's HUD rail keeps the game at 70% of the window width or more, and steps through its tabs.</summary>
public class HudRailTests
{
    [Theory]
    [InlineData(1100, 620)]
    [InlineData(1100, 720)]
    [InlineData(1100, 900)]
    [InlineData(1500, 720)]
    [InlineData(1500, 900)]
    [InlineData(1500, 1080)]
    [InlineData(1920, 1080)]
    [InlineData(2560, 1440)]
    public void TheGameKeepsAtLeast70PercentOfTheWindowWidth(int width, int height)
    {
        Assert.True(HudRail.GameShare(width, height, expanded: true) >= 0.70, $"{width}x{height}");
        Assert.True(HudRail.Width(width, height, expanded: true) > 0, "the rail still shows at this size");
    }

    [Fact]
    public void ACollapsedRailTakesNoWidth()
    {
        Assert.Equal(0, HudRail.Width(1100, 720, expanded: false));
        Assert.Equal(1.0, HudRail.GameShare(1100, 720, expanded: false));
    }

    [Fact]
    public void ATooNarrowWindowHidesTheRailInsteadOfSqueezingTheGame()
    {
        Assert.Equal(0, HudRail.Scale(700, 720));
        Assert.Equal(0, HudRail.Width(700, 720, expanded: true));
        Assert.True(HudRail.GameShare(700, 720, expanded: true) >= 0.70);
    }

    [Theory]
    [InlineData(480, 432)]   // Game Boy at 3x
    [InlineData(720, 480)]   // GBA at 3x
    [InlineData(512, 768)]   // DS at 2x
    [InlineData(960, 576)]
    [InlineData(1920, 1080)]
    public void TheStartWindowIsWideEnoughForTheRailAndTheGame(int gameWidth, int height)
    {
        var window = HudRail.WindowWidthFor(gameWidth, height, expanded: true);
        Assert.True(window >= gameWidth + HudRail.BaseWidth);
        Assert.True(HudRail.GameShare(window, height, expanded: true) >= 0.70, $"{window}x{height}");
        Assert.Equal(gameWidth, HudRail.WindowWidthFor(gameWidth, height, expanded: false));
    }

    [Fact]
    public void TabsAreOfferedOnlyForWhatIsOn()
    {
        Assert.Equal([HudTab.Party], HudRail.Tabs(run: false, soulLink: false));
        Assert.Equal([HudTab.Party, HudTab.Run], HudRail.Tabs(run: true, soulLink: false));
        Assert.Equal([HudTab.Party, HudTab.Run, HudTab.SoulLink], HudRail.Tabs(run: true, soulLink: true));
        Assert.Equal([HudTab.Party, HudTab.SoulLink], HudRail.Tabs(run: false, soulLink: true));
    }

    [Fact]
    public void SteppingWrapsAndAMissingTabFallsBackToParty()
    {
        var tabs = HudRail.Tabs(run: true, soulLink: true);
        Assert.Equal(HudTab.Run, HudRail.Step(HudTab.Party, tabs, 1));
        Assert.Equal(HudTab.Party, HudRail.Step(HudTab.SoulLink, tabs, 1));
        Assert.Equal(HudTab.SoulLink, HudRail.Step(HudTab.Party, tabs, -1));
        Assert.Equal(HudTab.Party, HudRail.Resolve(HudTab.Run, HudRail.Tabs(run: false, soulLink: true)));
        Assert.Equal(HudTab.SoulLink, HudRail.Resolve(HudTab.SoulLink, tabs));
    }

    [Fact]
    public void KeysAndPadCollapseAndStepTheRail()
    {
        Assert.True(PlayerShortcuts.TogglesHudRail(PlayerShortcuts.ScancodeP));
        Assert.False(PlayerShortcuts.TogglesHudRail(PlayerShortcuts.ScancodeTab));
        Assert.Equal(-1, PlayerShortcuts.HudTabStep(PlayerShortcuts.ScancodeLeftBracket));
        Assert.Equal(1, PlayerShortcuts.HudTabStep(PlayerShortcuts.ScancodeRightBracket));
        Assert.Equal(0, PlayerShortcuts.HudTabStep(PlayerShortcuts.ScancodeSpace));
        Assert.True(PlayerShortcuts.PadTogglesHudRail(leftStickDown: true, rightStickDown: true));
        Assert.False(PlayerShortcuts.PadTogglesHudRail(leftStickDown: true, rightStickDown: false));
    }

    [Fact]
    public void TheLabelsAreShortEnoughForTheTabStrip()
    {
        foreach (var tab in Enum.GetValues<HudTab>())
        {
            Assert.InRange(HudRail.Label(tab).Length, 3, 5);
        }
    }

    [Fact]
    public void TheWatchTabIsOnlyOfferedWhenAskedForAndSitsLast()
    {
        Assert.Equal([HudTab.Party], HudRail.Tabs(false, false));
        Assert.Equal([HudTab.Party, HudTab.Watch], HudRail.Tabs(false, false, watch: true));
        Assert.Equal([HudTab.Party, HudTab.Run, HudTab.SoulLink, HudTab.Watch], HudRail.Tabs(true, true, watch: true));
        Assert.Equal("WATCH", HudRail.Label(HudTab.Watch));
        Assert.Equal(HudTab.Party, HudRail.Resolve(HudTab.Watch, HudRail.Tabs(true, true)));
        Assert.Equal(HudTab.Party, HudRail.Step(HudTab.Watch, HudRail.Tabs(true, true, watch: true), 1));
    }

    [Fact]
    public void AllFourTabLabelsFitTheTabStripOfTheRail()
    {
        var chars = HudRail.Tabs(true, true, watch: true).Sum(t => HudRail.Label(t).Length) + (2 * 3);
        Assert.True((6 + (chars * 8)) <= HudRail.BaseWidth, "6px margin + labels with 2-character gaps");
    }

    /// <summary>V200-23b S3: the hidden toast names the key that brings the rail back, moved or not.</summary>
    [Fact]
    public void RailToastNamesRemappedKey()
    {
        var map = new HotkeyMap();
        Assert.Equal("HUD rail: hidden (P)", HudRail.Toast(false, map.KeyName(HotkeyAction.HudRail)));
        Assert.Equal(RemapOutcome.Done, map.Remap(HotkeyAction.HudRail, 28, HotkeyMap.GameKeys()).Outcome);
        Assert.Equal("HUD rail: hidden (Y)", HudRail.Toast(false, map.KeyName(HotkeyAction.HudRail)));
        Assert.Equal("HUD rail: shown", HudRail.Toast(true, map.KeyName(HotkeyAction.HudRail)));
    }
}
