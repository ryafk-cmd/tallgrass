using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V130-4: the sound controls: gain maths, the cycles, the pause-menu rows, who gets them and the saved values.</summary>
public class SoundSettingTests : IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory("tallgrass-sound-").FullName;

    public void Dispose()
    {
        Directory.Delete(root, recursive: true);
        GC.SuppressFinalize(this);
    }

    [Theory]
    [InlineData(100, 1f)]
    [InlineData(50, 0.25f)]
    [InlineData(0, 0f)]
    [InlineData(250, 1f)]
    [InlineData(-30, 0f)]
    public void GainIsThePercentSquaredAndNeverAboveOne(int percent, float expected) =>
        Assert.Equal(expected, SoundSetting.GainFor(percent), 4);

    [Fact]
    public void EveryStepStaysWithinZeroAndOneSoTheSoundCannotClip()
    {
        for (var p = -20; p <= 140; p++)
        {
            Assert.InRange(SoundSetting.GainFor(p), 0f, 1f);
        }
    }

    [Fact]
    public void ADefaultSettingChangesNothing()
    {
        var setting = new SoundSetting();
        Assert.True(setting.IsDefault);
        Assert.Equal(1f, setting.Gain);
        Assert.Equal(1f, setting.GainWhen(windowActive: false));
    }

    [Fact]
    public void ThisGamesVolumeWinsOverTheAllGamesVolume()
    {
        var setting = new SoundSetting(80, 30);
        Assert.Equal(30, setting.EffectivePercent);
        Assert.Equal(0.09f, setting.Gain, 4);
        Assert.Equal(0.64f, new SoundSetting(80).Gain, 4);
    }

    [Fact]
    public void MuteInBackgroundSilencesOnlyAnInactiveWindow()
    {
        var setting = new SoundSetting(100, null, muteInBackground: true);
        Assert.Equal(1f, setting.GainWhen(windowActive: true));
        Assert.Equal(0f, setting.GainWhen(windowActive: false));
    }

    [Fact]
    public void StrayValuesFromAHandEditedFileSnapToAStep()
    {
        Assert.Equal(70, new SoundSetting(67).MasterPercent);
        Assert.Equal(100, new SoundSetting(900).MasterPercent);
        Assert.Equal(0, new SoundSetting(-5).MasterPercent);
        Assert.Equal(40, new SoundSetting(100, 38).GamePercent);
    }

    [Fact]
    public void TheAllGamesVolumeStopsAtBothEnds()
    {
        var setting = new SoundSetting(10);
        setting.CycleMaster(-1);
        setting.CycleMaster(-1);
        Assert.Equal(0, setting.MasterPercent);
        for (var i = 0; i < 15; i++)
        {
            setting.CycleMaster(1);
        }

        Assert.Equal(100, setting.MasterPercent);
    }

    [Fact]
    public void ThisGamesVolumeFirstStepIsAudibleAndWrapsToSame()
    {
        var setting = new SoundSetting(60);
        Assert.Null(setting.GamePercent);
        setting.CycleGame(1);
        Assert.Equal(60, setting.GamePercent);
        setting.CycleGame(-1);
        Assert.Equal(50, setting.GamePercent);
        for (var i = 0; i < 5; i++)
        {
            setting.CycleGame(-1);
        }

        Assert.Equal(0, setting.GamePercent);
        setting.CycleGame(-1);
        Assert.Null(setting.GamePercent);
        Assert.Equal("Same as all games", setting.GameLabel);
        setting.CycleGame(-1);
        Assert.Equal(100, setting.GamePercent);
        setting.CycleGame(1);
        Assert.Null(setting.GamePercent);
    }

    [Fact]
    public void PauseMenuHasThreeSoundRowsAfterScreenshotAndTheyChangeTheSetting()
    {
        var setting = new SoundSetting();
        var menu = new PauseMenu(new PlaySpeed());
        Assert.DoesNotContain(menu.Labels(), l => l.StartsWith("Volume", StringComparison.Ordinal));

        menu.AddSound(setting);
        var labels = menu.Labels().ToList();
        var at = labels.IndexOf("Screenshot");
        Assert.Equal("Volume: 100%", labels[at + 1]);
        Assert.Equal("This game's volume: Same as all games", labels[at + 2]);
        Assert.Equal("Mute in background: Off", labels[at + 3]);

        while (menu.Selected != MenuRow.Volume)
        {
            menu.Handle(MenuInput.Down);
        }

        Assert.Equal(MenuAction.SoundChanged, menu.Handle(MenuInput.Left));
        Assert.Equal(90, setting.MasterPercent);
        menu.Handle(MenuInput.Down);
        Assert.Equal(MenuAction.SoundChanged, menu.Handle(MenuInput.Right));
        Assert.Equal(90, setting.GamePercent);
        menu.Handle(MenuInput.Down);
        Assert.Equal(MenuAction.SoundChanged, menu.Handle(MenuInput.Accept));
        Assert.True(setting.MuteInBackground);
        menu.AddSound(setting);
        Assert.Single(menu.Labels(), l => l.StartsWith("Volume", StringComparison.Ordinal));
    }

    [Fact]
    public void ComfortPlayersGetTheRowsAndClassicPlayersOnlyWhenAValueIsNotTheDefault()
    {
        var comfort = new AppPrefs { ComfortFeatures = true };
        var classic = new AppPrefs { ComfortFeatures = false };
        Assert.True(SoundSupport.ShowRows(comfort, new SoundSetting()));
        Assert.True(SoundSupport.ShowRows(classic, new SoundSetting())); // V200-6: always on
        Assert.True(SoundSupport.ShowRows(classic, new SoundSetting(60)));
        Assert.True(SoundSupport.ShowRows(classic, new SoundSetting(100, 50)));
        Assert.True(SoundSupport.ShowRows(classic, new SoundSetting(100, null, true)));
    }

    [Fact]
    public void TheAllGamesChoicesSurviveClearHelpers()
    {
        var store = new PlayerSettingsStore(root);
        Assert.Equal(100, store.ReadVolume());
        Assert.False(store.ReadMuteInBackground());
        store.SaveSound(40, true);
        var again = new PlayerSettingsStore(root);
        Assert.Equal(40, again.ReadVolume());
        Assert.True(again.ReadMuteInBackground());
        store.ClearHelpers();
        Assert.Equal(40, store.ReadVolume());
        Assert.True(store.ReadMuteInBackground());
    }

    [Fact]
    public void ThisGamesVolumeIsSavedAndNotWrittenWhenUnset()
    {
        var rom = Path.Combine(root, "Game.gba");
        File.WriteAllBytes(rom, new byte[16]);
        var store = new GameSettingsStore(root);
        Assert.Null(store.Read(rom).VolumeOverride);
        store.SaveVolume(rom, 30);
        Assert.Equal(30, new GameSettingsStore(root).Read(rom).VolumeOverride);
        store.SaveVolume(rom, null);
        Assert.Null(store.Read(rom).VolumeOverride);
        Assert.DoesNotContain("VolumeOverride", File.ReadAllText(store.PathFor(rom)), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void TheFeatureIsAComfortPauseMenuEntryWithASettingsAddress()
    {
        var feature = FeatureCatalogue.All.Single(f => f.Id == "sound-controls");
        Assert.Equal(FeatureKind.Comfort, feature.Kind);
        Assert.Equal(FeatureHome.PauseMenu, feature.Home);
        Assert.Contains(SettingsIndex.Search("loud mute"), s => s.Id == "sound-controls");
    }
}
