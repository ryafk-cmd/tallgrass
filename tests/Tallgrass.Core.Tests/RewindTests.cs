using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V17-4d4: the rewind ring buffer, the pause menu row, who gets the row, the saved setting and the catalogue entry.</summary>
public class RewindTests : IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory("tallgrass-rewind-").FullName;

    public void Dispose()
    {
        Directory.Delete(root, recursive: true);
        GC.SuppressFinalize(this);
    }

    private static byte[] State(byte tag, int size = 10) => Enumerable.Repeat(tag, size).ToArray();

    [Fact]
    public void TickIsTrueEverySixthFrame()
    {
        var buffer = new RewindBuffer();
        var hits = Enumerable.Range(1, 18).Where(_ => buffer.Tick()).Count();
        Assert.Equal(3, hits);
        Assert.False(buffer.Tick());
    }

    [Fact]
    public void StepBackHandsOutNewestFirstAndKeepsTheLastOne()
    {
        var buffer = new RewindBuffer();
        buffer.Add(State(1));
        buffer.Add(State(2));
        buffer.Add(State(3));

        Assert.Equal(3, buffer.StepBack()![0]);
        Assert.Equal(2, buffer.StepBack()![0]);
        Assert.Equal(1, buffer.StepBack()![0]);
        Assert.Equal(1, buffer.StepBack()![0]);
        Assert.Equal(1, buffer.Count);
    }

    [Fact]
    public void AnEmptyBufferStepsBackToNothing()
    {
        Assert.Null(new RewindBuffer().StepBack());
    }

    [Fact]
    public void TheBudgetDropsTheOldestSnapshotsFirst()
    {
        var buffer = new RewindBuffer(maxBytes: 30);
        for (byte i = 1; i <= 5; i++)
        {
            buffer.Add(State(i));
        }

        Assert.Equal(3, buffer.Count);
        Assert.Equal(30, buffer.Bytes);
        Assert.Equal(5, buffer.StepBack()![0]);
        Assert.Equal(4, buffer.StepBack()![0]);
        Assert.Equal(3, buffer.StepBack()![0]);
    }

    [Fact]
    public void AStateBiggerThanTheBudgetIsStillKept()
    {
        var buffer = new RewindBuffer(maxBytes: 5);
        buffer.Add(State(1, 20));
        Assert.Equal(1, buffer.Count);
        buffer.Add(State(2, 20));
        Assert.Equal(1, buffer.Count);
        Assert.Equal(2, buffer.StepBack()![0]);
    }

    [Fact]
    public void ClearForgetsEverything()
    {
        var buffer = new RewindBuffer();
        buffer.Add(State(1));
        buffer.Clear();
        Assert.Equal(0, buffer.Count);
        Assert.Equal(0, buffer.Bytes);
        Assert.Null(buffer.StepBack());
    }

    [Fact]
    public void PauseMenuHasARewindRowAfterScreenshotAndItToggles()
    {
        var setting = new RewindSetting();
        var menu = new PauseMenu(new PlaySpeed());
        Assert.DoesNotContain(menu.Labels(), l => l.StartsWith("Rewind", StringComparison.Ordinal));

        menu.AddRewind(setting);
        var labels = menu.Labels();
        Assert.Equal("Rewind: Off", labels[labels.ToList().IndexOf("Screenshot") + 1]);
        while (menu.Selected != MenuRow.Rewind)
        {
            menu.Handle(MenuInput.Down);
        }

        Assert.Equal(MenuAction.RewindChanged, menu.Handle(MenuInput.Accept));
        Assert.True(setting.On);
        Assert.Equal("Rewind: On", menu.Labels()[menu.SelectedIndex]);
        menu.AddRewind(setting);
        Assert.Single(menu.Labels(), l => l.StartsWith("Rewind", StringComparison.Ordinal));
    }

    [Fact]
    public void OnlyGameBoyFamilyComfortPlayersGetTheRow()
    {
        var classic = new AppPrefs();
        var comfort = new AppPrefs { ComfortFeatures = true };
        Assert.True(RewindSupport.ShowRow(GameSystem.GameBoy, classic, false)); // V200-6: always on
        Assert.True(RewindSupport.ShowRow(GameSystem.GameBoy, classic, true)); // already on: it can be switched off
        Assert.True(RewindSupport.ShowRow(GameSystem.GameBoyColor, comfort, false));
        Assert.True(RewindSupport.ShowRow(GameSystem.GameBoyAdvance, comfort, false));
        Assert.False(RewindSupport.ShowRow(GameSystem.NintendoDS, comfort, true));
        Assert.False(RewindSupport.ShowRow(GameSystem.Nintendo3DS, comfort, true));
    }

    [Fact]
    public void TheSettingIsSavedAndClearedByClearHelpers()
    {
        var store = new PlayerSettingsStore(root);
        Assert.False(store.ReadRewind());
        store.SaveRewind(true);
        Assert.True(new PlayerSettingsStore(root).ReadRewind());
        store.ClearHelpers();
        Assert.False(store.ReadRewind());
    }

    [Fact]
    public void TheFeatureIsAComfortRowInThePauseMenuWithASettingsAddress()
    {
        var feature = FeatureCatalogue.All.Single(f => f.Id == "rewind");
        Assert.Equal(FeatureKind.Comfort, feature.Kind);
        Assert.Equal(FeatureHome.PauseMenu, feature.Home);
        Assert.Contains(SettingsIndex.Search("step back"), s => s.Id == "rewind");
        Assert.False(new RewindSetting().On);
    }
}
