using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V14-2: the live party panel's sane checks, rows, pause menu row and saved setting.</summary>
public class LivePanelTests : IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory("tallgrass-livepanel-").FullName;

    public void Dispose()
    {
        Directory.Delete(root, recursive: true);
        GC.SuppressFinalize(this);
    }

    private static LivePartyMon Mon(int species = 25, string name = "PIKACHU", int level = 20, int hp = 30, int maxHp = 45, int[]? moves = null) =>
        new(species, name, level, hp, maxHp, moves ?? [84, 98], ["Thunder Shock", "Quick Attack"]);

    private static LiveSnapshot Snap(params LivePartyMon[] party) =>
        new("test", party, 3, 2, 1234, 0, 5);

    [Fact]
    public void ARealLookingPartyIsSane()
    {
        Assert.True(LivePanelModel.IsSane(Snap(Mon(), Mon(1, "BULBASAUR", 5, 19, 19, [33])), generation: 3));
        Assert.True(LivePanelModel.IsSane(Snap(), generation: 1));
    }

    [Theory]
    [InlineData(0, 20, 30, 45)]      // species 0
    [InlineData(412, 20, 30, 45)]    // past Gen 3's 386
    [InlineData(25, 0, 30, 45)]      // level 0
    [InlineData(25, 101, 30, 45)]    // level 101
    [InlineData(25, 20, 46, 45)]     // HP above max
    [InlineData(25, 20, -1, 45)]     // negative HP
    [InlineData(25, 20, 0, 0)]       // max HP 0
    public void AnImpossibleMemberMakesTheWholeReadInsane(int species, int level, int hp, int maxHp)
    {
        Assert.False(LivePanelModel.IsSane(Snap(Mon(), Mon(species, "X", level, hp, maxHp)), generation: 3));
    }

    [Fact]
    public void TheRejectReasonNamesTheFirstFailingCheckAndIsNullForASaneRead()
    {
        Assert.Null(LivePanelModel.RejectReason(Snap(Mon()), 3));
        Assert.Equal("party mon 2: species 0", LivePanelModel.RejectReason(Snap(Mon(), Mon(0, "X")), 3));
        Assert.Equal("party mon 1: level 0", LivePanelModel.RejectReason(Snap(Mon(level: 0)), 3));
        Assert.Equal("party mon 1: HP 46/45", LivePanelModel.RejectReason(Snap(Mon(hp: 46)), 3));
        Assert.Equal("party mon 1: moves 999", LivePanelModel.RejectReason(Snap(Mon(moves: [999])), 3));
        Assert.Equal("badge count 17", LivePanelModel.RejectReason(Snap(Mon()) with { BadgeCount = 17 }, 3));
        Assert.Equal("money 1000000", LivePanelModel.RejectReason(Snap(Mon()) with { Money = 1_000_000 }, 3));
    }

    [Fact]
    public void ImpossibleMovesBadgesAndMoneyAreInsane()
    {
        Assert.False(LivePanelModel.IsSane(Snap(Mon(moves: [999])), 3));
        Assert.False(LivePanelModel.IsSane(Snap(Mon(moves: [84, 98, 1, 2, 3])), 3));
        Assert.False(LivePanelModel.IsSane(Snap(Mon()) with { BadgeCount = 17 }, 3));
        Assert.False(LivePanelModel.IsSane(Snap(Mon()) with { Money = 1_000_000 }, 3));
        Assert.False(LivePanelModel.IsSane(Snap(Mon()) with { Money = -1 }, 3));
        Assert.False(LivePanelModel.IsSane(Snap(Mon(), Mon(), Mon(), Mon(), Mon(), Mon(), Mon()), 3));
    }

    [Fact]
    public void SpeciesAndMoveLimitsFollowTheGeneration()
    {
        Assert.True(LivePanelModel.IsSane(Snap(Mon(151, "MEW", moves: [165])), generation: 1));
        Assert.False(LivePanelModel.IsSane(Snap(Mon(152, "CHIKORITA")), generation: 1));
        Assert.False(LivePanelModel.IsSane(Snap(Mon(25, moves: [200])), generation: 1));
        Assert.True(LivePanelModel.IsSane(Snap(Mon(251, "CELEBI", moves: [251])), generation: 2));
        Assert.True(LivePanelModel.IsSane(Snap(Mon(386, "DEOXYS", moves: [354])), generation: 3));
        Assert.False(LivePanelModel.IsSane(Snap(Mon()), generation: 9));
    }

    /// <summary>A Rev 1/2 build read with Rev 0 addresses returns garbage: a party full of random bytes must show nothing.</summary>
    [Fact]
    public void AGarbagePartyShowsNothingInsteadOfWrongData()
    {
        var rng = new Random(1);
        var garbage = Enumerable.Range(0, 6).Select(_ => Mon(rng.Next(400, 65000), "??", rng.Next(101, 255), rng.Next(1000, 9000), rng.Next(1, 500))).ToArray();
        Assert.Null(LivePanelModel.Rows(Snap(garbage), generation: 3));
        Assert.Null(LivePanelModel.Rows(null, generation: 3));
    }

    [Fact]
    public void RowsCarryTitleHpAndMoves()
    {
        var rows = LivePanelModel.Rows(Snap(Mon(), Mon(25, "BULBASAURXXXXX", 7, 0, 20)), generation: 3)!;
        Assert.Equal(2, rows.Count);
        Assert.Equal("PIKACHU Lv20", rows[0].Title);
        Assert.Equal("HP 30/45", rows[0].HpText);
        Assert.Equal(30 / 45.0, rows[0].HpFraction, 6);
        Assert.Equal(["Thunder Shock", "Quick Attack"], rows[0].Moves);
        Assert.Equal("BULBASAURXX Lv7", rows[1].Title);
        Assert.Equal("FAINTED", rows[1].HpText);
        Assert.Equal(0, rows[1].HpFraction);
        Assert.Equal("Badges 2   $1234", LivePanelModel.Footer(Snap(Mon())));
    }

    [Fact]
    public void AnEggRowNeverNamesTheHiddenSpecies()
    {
        var rows = LivePanelModel.Rows(Snap(Mon(), Mon(25, "SECRETMON", 1, 20, 20) with { Egg = true }), generation: 3)!;
        Assert.Equal("Egg", rows[1].Title);
        Assert.Equal("Egg", rows[1].HpText);
        Assert.Empty(rows[1].Moves);
        Assert.DoesNotContain("SECRET", rows[1].Title);
    }

    [Fact]
    public void PauseMenuHasAPartyPanelRowBeforeBackToLibrary()
    {
        var setting = new LivePanelSetting();
        var menu = new PauseMenu(new PlaySpeed(), livePanel: setting);
        var labels = menu.Labels();
        Assert.Equal(7, labels.Count);
        Assert.Equal("Party panel: Off", labels[^2]);
        Assert.Equal("Back to library", labels[^1]);
        while (menu.Selected != MenuRow.LivePanel)
        {
            menu.Handle(MenuInput.Down);
        }

        Assert.Equal(MenuAction.LivePanelChanged, menu.Handle(MenuInput.Accept));
        Assert.True(setting.On);
        Assert.Equal("Party panel: On", menu.Labels()[menu.SelectedIndex]);
        Assert.Equal(MenuAction.LivePanelChanged, menu.Handle(MenuInput.Left));
        Assert.False(setting.On);
    }

    [Fact]
    public void AGameWithoutALiveMapHasNoPartyPanelRow()
    {
        Assert.DoesNotContain(new PauseMenu(new PlaySpeed()).Labels(), l => l.StartsWith("Party panel", StringComparison.Ordinal));
        Assert.DoesNotContain(new PauseMenu(new PlaySpeed(), new DsViewState()).Labels(), l => l.StartsWith("Party panel", StringComparison.Ordinal));
    }

    [Fact]
    public void SettingDefaultsToOffAndIsRemembered()
    {
        var store = new PlayerSettingsStore(root);
        Assert.False(store.ReadLivePanel());
        store.SaveLivePanel(true);
        Assert.True(new PlayerSettingsStore(root).ReadLivePanel());
        store.SaveStereo(StereoMode.Anaglyph);
        Assert.True(store.ReadLivePanel());
        Assert.Equal(StereoMode.Anaglyph, store.ReadStereo());
        store.SaveLivePanel(false);
        Assert.False(store.ReadLivePanel());
        Assert.Equal(StereoMode.Anaglyph, store.ReadStereo());
    }

    [Fact]
    public void AnOldSettingsFileWithoutTheFieldReadsAsOff()
    {
        var store = new PlayerSettingsStore(root);
        store.SaveStereo(StereoMode.SideBySide);
        Assert.False(store.ReadLivePanel());
    }
}
