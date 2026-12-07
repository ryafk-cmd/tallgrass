using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V200-33: choosing Custom in the pause menu's Nuzlocke row shows the 4 existing rule switches; the run keeps what they say.</summary>
public class NuzlockeCustomRulesTests
{
    private static readonly MenuRow[] RuleRows = [MenuRow.NuzlockeDupes, MenuRow.NuzlockeFirstEncounter, MenuRow.NuzlockeLevelCaps, MenuRow.NuzlockeNoItems];

    private static LivePartyMon Mon(int species, int level = 10, int hp = 20) => new(species, $"MON{species}", level, hp, 30, [33], ["Tackle"]);

    private static LiveSnapshot Snap(int map, params LivePartyMon[] party) => new("test", party, 0, 0, 100, 0, map);

    private static PauseMenu Menu(NuzlockeSetting setting) => new(new PlaySpeed(), livePanel: new LivePanelSetting(), nuzlocke: setting);

    /// <summary>Moves the selection down to <paramref name="row"/>.</summary>
    private static void GoTo(PauseMenu menu, MenuRow row)
    {
        for (var i = 0; i < 40 && menu.Selected != row; i++)
        {
            menu.Handle(MenuInput.Down);
        }

        Assert.Equal(row, menu.Selected);
    }

    private static List<string> RuleLabels(PauseMenu menu)
    {
        var labels = menu.Labels();
        var at = labels.ToList().FindIndex(l => l.StartsWith("Nuzlocke:", StringComparison.Ordinal));
        return [.. labels.Skip(at + 1).Take(4)];
    }

    [Fact]
    public void CustomShowsTheFourSwitchesRightAfterTheNuzlockeRowAndOtherModesDoNot()
    {
        var setting = new NuzlockeSetting();
        var menu = Menu(setting);
        Assert.DoesNotContain(menu.Labels(), l => l.StartsWith("Level caps", StringComparison.Ordinal));
        GoTo(menu, MenuRow.Nuzlocke);
        Assert.Equal(MenuAction.NuzlockeChanged, menu.Handle(MenuInput.Right)); // Classic
        Assert.DoesNotContain(menu.Labels(), l => l.StartsWith("Level caps", StringComparison.Ordinal));
        menu.Handle(MenuInput.Right); // Hardcore
        menu.Handle(MenuInput.Right); // Custom
        Assert.Equal("Custom", setting.Mode);
        Assert.Equal(MenuRow.Nuzlocke, menu.Selected);
        Assert.Equal(["Dupes clause: On", "First encounter only: On", "Level caps: Off", "No items in battle (honour): Off"], RuleLabels(menu));
        Assert.Equal("End run", menu.Labels()[menu.Labels().ToList().FindIndex(l => l.StartsWith("Nuzlocke:", StringComparison.Ordinal)) + 5]);
        menu.Handle(MenuInput.Right); // Off again
        Assert.DoesNotContain(menu.Labels(), l => l.StartsWith("Level caps", StringComparison.Ordinal));
        Assert.Equal(MenuRow.Nuzlocke, menu.Selected);
    }

    [Fact]
    public void AGameThatOpensOnACustomRunShowsItsOwnRules()
    {
        var setting = new NuzlockeSetting("Custom");
        setting.SetCustomRules(NuzlockeRules.Custom(dupesClause: false, firstEncounterOnly: true, levelCaps: true, noBattleItems: true));
        var menu = Menu(setting);
        Assert.Equal(["Dupes clause: Off", "First encounter only: On", "Level caps: On", "No items in battle (honour): On"], RuleLabels(menu));
    }

    [Fact]
    public void ARunStartedWithCapsOnAndDupesOffBehavesSo()
    {
        var setting = new NuzlockeSetting();
        var menu = Menu(setting);
        GoTo(menu, MenuRow.Nuzlocke);
        menu.Handle(MenuInput.Left); // Off -> Custom
        Assert.Equal("Custom", setting.Mode);
        GoTo(menu, MenuRow.NuzlockeLevelCaps);
        Assert.Equal(MenuAction.NuzlockeRulesChanged, menu.Handle(MenuInput.Accept));
        GoTo(menu, MenuRow.NuzlockeDupes);
        Assert.Equal(MenuAction.NuzlockeRulesChanged, menu.Handle(MenuInput.Right));
        Assert.Equal(["Dupes clause: Off", "First encounter only: On", "Level caps: On", "No items in battle (honour): Off"], RuleLabels(menu));

        var rules = setting.CustomRules;
        Assert.Equal("Custom", rules.Preset);
        Assert.False(rules.DupesClause);
        Assert.True(rules.LevelCaps);

        // The run uses those rules: an owned species on a new route uses that route (dupes off), and a level over the cap is flagged (caps on).
        var tracker = new NuzlockeTracker(new NuzlockeState { GameId = "test", Rules = rules }, generation: 3, confirmReads: 1);
        tracker.SetLevelCap(15);
        tracker.Update(Snap(5, Mon(252, 14)));
        var dupe = tracker.Update(Snap(6, Mon(252, 14), Mon(252, 3)));
        Assert.Equal([NuzlockeEventKind.FirstEncounter], dupe.Select(e => e.Kind));
        Assert.Contains(tracker.State.Routes, r => r.MapKey == "0:6");
        var over = tracker.Update(Snap(6, Mon(252, 16), Mon(252, 3)));
        Assert.Equal([NuzlockeEventKind.LevelCapBreach], over.Select(e => e.Kind));
        Assert.Equal(15, over[0].Cap);

        // The same steps with plain Custom (dupes on, caps off) behave the other way, so the switches are what changed it.
        var plain = new NuzlockeTracker(new NuzlockeState { GameId = "test", Rules = NuzlockeRules.FromPreset("Custom") }, generation: 3, confirmReads: 1);
        plain.SetLevelCap(15);
        plain.Update(Snap(5, Mon(252, 14)));
        Assert.Equal([NuzlockeEventKind.DuplicateSkipped], plain.Update(Snap(6, Mon(252, 14), Mon(252, 3))).Select(e => e.Kind));
        Assert.Empty(plain.Update(Snap(6, Mon(252, 16), Mon(252, 3))));
    }

    [Fact]
    public void HonourStaysOnlyOnTheRuleTheAppCannotCheck()
    {
        var setting = new NuzlockeSetting("Custom");
        var labels = RuleLabels(Menu(setting));
        Assert.Single(labels, l => l.Contains("(honour)", StringComparison.Ordinal));
        Assert.StartsWith("No items in battle (honour)", labels[3], StringComparison.Ordinal);
        setting.ToggleRule(3);
        var state = new NuzlockeState { Rules = setting.CustomRules };
        Assert.Contains(NuzlockePanelModel.Lines(state, 20), l => l.Text == "No items in battle (honour)");
    }

    [Fact]
    public void ChangingASwitchKeepsCustomAndDropsTheRecipeName()
    {
        var setting = new NuzlockeSetting("Custom");
        setting.SetCustomRules(NuzlockeRules.Custom(true, true, false, false) with { RecipeName = "Mine" });
        Assert.Equal("Mine", setting.CustomRules.RecipeName);
        setting.ToggleRule(2);
        Assert.Null(setting.CustomRules.RecipeName);
        Assert.Equal("Custom", setting.CustomRules.Preset);
        Assert.True(setting.CustomRules.LevelCaps);
        setting.SetCustomRules(NuzlockeRules.Hardcore); // only Custom rules are shown as switches
        Assert.Equal("Custom", setting.CustomRules.Preset);
    }

    [Fact]
    public void TheRuleRowsAreTheFourExistingRulesAndNoMore()
    {
        var menu = Menu(new NuzlockeSetting("Custom"));
        var labels = menu.Labels().ToList();
        var nuzlocke = labels.FindIndex(l => l.StartsWith("Nuzlocke:", StringComparison.Ordinal));
        Assert.Equal(nuzlocke + 5, labels.IndexOf("End run"));
        foreach (var row in RuleRows)
        {
            GoTo(menu, row);
        }

        Assert.Equal(["Dupes clause", "First encounter only", "Level caps", "No items in battle (honour)"], NuzlockeSetting.RuleNames);
    }

    [Fact]
    public void TheChallengesExtraNoLongerPromisesNoItems()
    {
        var hint = Extras.Find("challenges")!.Hint;
        Assert.DoesNotContain("no items", hint, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Monotype", hint, StringComparison.Ordinal);
        Assert.Contains("small team", hint, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("no evolutions", hint, StringComparison.OrdinalIgnoreCase);
    }
}
