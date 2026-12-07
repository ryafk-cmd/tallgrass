using PKHeX.Core;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V111-6: the training helper's setting, live decode of IVs/EVs/nature, panel lines, pause menu row, saved setting and catalogue entry.</summary>
public class TrainingHelperTests : IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory("tallgrass-training-").FullName;

    public void Dispose()
    {
        Directory.Delete(root, recursive: true);
        GC.SuppressFinalize(this);
    }

    private static LivePartyMon Gen1Mon()
    {
        var pk = new PK1 { Species = 25, Stat_Level = 20, Stat_HPCurrent = 40, Stat_HPMax = 50, IV_ATK = 15, IV_DEF = 10, IV_SPE = 5, IV_SPC = 12 };
        pk.EV_ATK = 4096;
        pk.EV_DEF = 0;
        pk.EV_SPE = 65535;
        pk.EV_SPC = 1024;
        return LiveGameReader.Decode(1, pk.Data.ToArray());
    }

    private static LivePartyMon Gen3Mon(int ev = 0)
    {
        // A Gen 3 nature is PID % 25 (3 = Adamant), so the PID, not a setter, picks it.
        var pk = new PK3 { PID = 270544953, Species = 252, Language = 2, Stat_Level = 15 };
        pk.IV_HP = 31;
        pk.IV_ATK = 30;
        pk.IV_DEF = 20;
        pk.IV_SPA = 10;
        pk.IV_SPD = 0;
        pk.IV_SPE = 25;
        pk.EV_HP = ev;
        pk.EV_ATK = ev == 0 ? 0 : 252;
        pk.EV_SPE = ev == 0 ? 0 : 6;
        return LiveGameReader.Decode(3, pk.PartyBytes(encrypted: true));
    }

    [Fact]
    public void Gen1And2IvsAreDvsOfZeroToFifteen()
    {
        var t = Gen1Mon().Training;
        Assert.NotNull(t);
        Assert.True(t.Legacy);
        Assert.Equal(-1, t.Nature);
        Assert.Equal(15, t.Ivs[1]);
        Assert.Equal(10, t.Ivs[2]);
        Assert.Equal(5, t.Ivs[5]);
        Assert.Equal(12, t.Ivs[3]);
        Assert.All(t.Ivs, iv => Assert.InRange(iv, 0, 15));
        Assert.Equal(4096, t.Evs[1]);
        Assert.Equal(65535, t.Evs[5]);
        Assert.Equal(1024, t.Evs[3]);
    }

    [Fact]
    public void Gen2DecodeGivesDvsAndStatExpWithNoNature()
    {
        var pk = new PK2 { Species = 152, Stat_Level = 10, IV_ATK = 7, IV_DEF = 8, IV_SPE = 9, IV_SPC = 6 };
        pk.EV_SPE = 900;
        var t = LiveGameReader.Decode(2, pk.Data.ToArray()).Training;
        Assert.NotNull(t);
        Assert.True(t.Legacy);
        Assert.Equal(-1, t.Nature);
        Assert.Equal([7, 8, 9, 6], [t.Ivs[1], t.Ivs[2], t.Ivs[5], t.Ivs[3]]);
        Assert.Equal(900, t.Evs[5]);
    }

    [Fact]
    public void Gen3DecodeGivesIvsEvsAndNature()
    {
        var mon = Gen3Mon(ev: 1);
        var t = mon.Training;
        Assert.NotNull(t);
        Assert.False(t.Legacy);
        Assert.Equal([31, 30, 20, 10, 0, 25], t.Ivs);
        Assert.Equal([1, 252, 0, 0, 0, 6], t.Evs);
        Assert.Equal((int)Nature.Adamant, t.Nature);
    }

    [Fact]
    public void StatExpBonusFollowsTheGameFormula()
    {
        Assert.Equal(0, TrainingHelperPanelModel.StatExpBonus(0));
        Assert.Equal(0, TrainingHelperPanelModel.StatExpBonus(9));
        Assert.Equal(1, TrainingHelperPanelModel.StatExpBonus(15));
        Assert.Equal(16, TrainingHelperPanelModel.StatExpBonus(4096));
        Assert.Equal(63, TrainingHelperPanelModel.StatExpBonus(65535));
    }

    [Fact]
    public void NatureWordsNameTheRiseAndFall()
    {
        Assert.Equal("+Atk -SpA", TrainingHelperPanelModel.NatureWords((int)Nature.Adamant));
        Assert.Equal("+Spe -Def", TrainingHelperPanelModel.NatureWords((int)Nature.Hasty));
        Assert.Equal("neutral", TrainingHelperPanelModel.NatureWords((int)Nature.Hardy));
        Assert.Null(TrainingHelperPanelModel.NatureWords(-1));
    }

    [Fact]
    public void Gen3PanelShowsNatureIvEvAndTheNextStatToTrain()
    {
        var lines = TrainingHelperPanelModel.Lines(Gen3Mon(ev: 1), 1, 0).Select(l => l.Text).ToList();
        Assert.Equal("TRAINING (LEAD)", lines[0]);
        Assert.Equal("Treecko Lv15", lines[1]);
        Assert.Equal("Nature +Atk -SpA", lines[2]);
        Assert.Equal("     HP Atk Def SpA SpD Spe", lines[3]);
        Assert.Equal("IV   31  30  20  10   0  25", lines[4]);
        Assert.Equal("EV    1 252   0   0   0   6", lines[5]);
        Assert.Contains("IV total 116/186", lines);
        Assert.Contains("Weakest IV: SpD 0", lines);
        Assert.Contains("EVs 259/510, 251 left", lines);
        Assert.Contains("Train next: Def", lines);
    }

    [Fact]
    public void MaxedEvsSaySo()
    {
        var t = new LiveTraining([31, 31, 31, 31, 31, 31], [252, 252, 6, 0, 0, 0], 0, false);
        var mon = new LivePartyMon(6, "Charizard", 100, 1, 1, [], [], Training: t);
        var lines = TrainingHelperPanelModel.Lines(mon, 2, 0).Select(l => l.Text).ToList();
        Assert.Equal("TRAINING (SLOT 2)", lines[0]);
        Assert.Contains("EVs 510/510, maxed", lines);
        Assert.DoesNotContain(lines, l => l.StartsWith("Train next", StringComparison.Ordinal));
    }

    [Fact]
    public void Gen1PanelShowsDvsStatExpAndTheWeakestStat()
    {
        var lines = TrainingHelperPanelModel.Lines(Gen1Mon(), 1, 0).Select(l => l.Text).ToList();
        Assert.Equal("Pikachu Lv20", lines[1]);
        Assert.DoesNotContain(lines, l => l.StartsWith("Nature", StringComparison.Ordinal));
        Assert.Contains(lines, l => l.StartsWith("DV ", StringComparison.Ordinal));
        Assert.Contains(lines, l => l.StartsWith("SX ", StringComparison.Ordinal));
        Assert.Contains("DV total 42/60", lines);
        Assert.Contains("Weakest DV: Spe 5", lines);
        Assert.Contains("Train next: HP", lines);
    }

    [Fact]
    public void EmptySlotsAndMissingDataAreExplained()
    {
        Assert.Contains(TrainingHelperPanelModel.Lines(null, 1, 0), l => l.Text == "Waiting for the game");
        var bare = new LivePartyMon(25, "Pikachu", 5, 1, 1, [], []);
        Assert.Contains(TrainingHelperPanelModel.Lines(bare, 1, 0), l => l.Text == "No training data");
    }

    [Fact]
    public void LongPanelsAreCutToTheRoomGiven()
    {
        Assert.Equal(5, TrainingHelperPanelModel.Lines(Gen3Mon(ev: 1), 1, 5).Count);
    }

    [Fact]
    public void EveryLineFitsTheColumn()
    {
        var mons = new[] { Gen1Mon(), Gen3Mon(ev: 1), Gen3Mon() };
        foreach (var mon in mons)
        {
            Assert.All(TrainingHelperPanelModel.Lines(mon, 6, 0), l => Assert.True(l.Text.Length <= TrainingHelperPanelModel.MaxChars, $"'{l.Text}' is too long"));
        }
    }

    [Fact]
    public void SettingStepsThroughTheRealPartySlots()
    {
        var setting = new TrainingHelperSetting { PartyCount = 3 };
        Assert.False(setting.On);
        var seen = new List<string> { setting.Label };
        for (var i = 0; i < 4; i++)
        {
            setting.Step();
            seen.Add(setting.Label);
        }

        Assert.Equal(["Off", "Lead", "Slot 2", "Slot 3", "Off"], seen);
        setting.PartyCount = 0;
        setting.Step();
        Assert.Equal("Lead", setting.Label);
        setting.Step();
        Assert.False(setting.On);
        Assert.Equal(TrainingHelperSetting.MaxSlot, new TrainingHelperSetting(99).Slot);
    }

    [Fact]
    public void PauseMenuHasATrainingHelperRow()
    {
        var setting = new TrainingHelperSetting();
        var menu = new PauseMenu(new PlaySpeed(), livePanel: new LivePanelSetting(), training: setting);
        Assert.Contains("Training helper: Off", menu.Labels());
        while (menu.Selected != MenuRow.TrainingHelper)
        {
            menu.Handle(MenuInput.Down);
        }

        Assert.Equal(MenuAction.TrainingHelperChanged, menu.Handle(MenuInput.Accept));
        Assert.Equal(1, setting.Slot);
        Assert.Equal("Training helper: Lead", menu.Labels()[menu.SelectedIndex]);
        Assert.DoesNotContain(new PauseMenu(new PlaySpeed()).Labels(), l => l.StartsWith("Training helper", StringComparison.Ordinal));
    }

    [Fact]
    public void SettingDefaultsToOffAndIsRemembered()
    {
        var store = new PlayerSettingsStore(root);
        Assert.Equal(0, store.ReadTrainingHelper());
        store.SaveTrainingHelper(3);
        Assert.Equal(3, new PlayerSettingsStore(root).ReadTrainingHelper());
        store.SaveTrainingHelper(99);
        Assert.Equal(TrainingHelperSetting.MaxSlot, store.ReadTrainingHelper());
        store.SaveTrainingHelper(0);
        Assert.Equal(0, store.ReadTrainingHelper());
    }

    [Fact]
    public void TheHelperIsAHelperFeatureWithASettingsAddress()
    {
        var feature = FeatureCatalogue.All.Single(f => f.Id == "training-helper");
        Assert.Equal(FeatureKind.Helper, feature.Kind);
        Assert.Equal(FeatureHome.PauseMenu, feature.Home);
        Assert.Contains(SettingsIndex.Search("effort values"), s => s.Id == "training-helper");
    }

    [Theory]
    [InlineData(false, false, true, true, true, SecondColumn.Route)]      // route on: training never hides it
    [InlineData(false, false, false, true, true, SecondColumn.Nuzlocke)]  // an active Nuzlocke keeps its column
    [InlineData(false, false, false, true, false, SecondColumn.Training)]
    [InlineData(true, true, true, true, true, SecondColumn.Battle)]       // a foe with advice still wins
    [InlineData(true, false, false, false, false, SecondColumn.Battle)]
    [InlineData(false, false, false, false, false, SecondColumn.None)]
    public void TheSecondColumnGoesToTheHigherPriorityHelper(bool battle, bool advice, bool route, bool training, bool nuzlocke, SecondColumn expected)
    {
        Assert.Equal(expected, LivePanelModel.PickSecondColumn(battle, advice, route, training, nuzlocke));
    }
}
