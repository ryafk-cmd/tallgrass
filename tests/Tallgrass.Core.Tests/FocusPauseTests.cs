using Tallgrass.Core;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V131-1: pause when the window is behind another one.</summary>
public sealed class FocusPauseTests
{
    [Fact]
    public void LosingFocusPausesAndRegainingResumes()
    {
        var t = new FocusPauseTracker();
        Assert.Equal(FocusPauseAction.None, t.Update(true, true, false));
        Assert.Equal(FocusPauseAction.Pause, t.Update(true, false, false));
        Assert.True(t.Paused);
        Assert.Equal(FocusPauseAction.None, t.Update(true, false, false));
        Assert.Equal(FocusPauseAction.Resume, t.Update(true, true, false));
        Assert.False(t.Paused);
    }

    [Fact]
    public void OffNeverPauses()
    {
        var t = new FocusPauseTracker();
        t.Update(false, true, false);
        Assert.Equal(FocusPauseAction.None, t.Update(false, false, false));
        Assert.False(t.Paused);
    }

    [Fact]
    public void AGameStartedBehindAnotherWindowDoesNotBeginPaused()
    {
        var t = new FocusPauseTracker();
        Assert.Equal(FocusPauseAction.None, t.Update(true, false, false));
        Assert.Equal(FocusPauseAction.None, t.Update(true, false, false));
        Assert.Equal(FocusPauseAction.None, t.Update(true, true, false));
        Assert.Equal(FocusPauseAction.Pause, t.Update(true, false, false));
    }

    [Fact]
    public void AMenuPauseIsNeverTakenOverOrResumed()
    {
        var t = new FocusPauseTracker();
        t.Update(true, true, false);
        Assert.Equal(FocusPauseAction.None, t.Update(true, false, true));
        Assert.False(t.Paused);
        Assert.Equal(FocusPauseAction.None, t.Update(true, true, true));
    }

    [Fact]
    public void OpeningTheMenuWhileHeldHandsThePauseToTheMenu()
    {
        var t = new FocusPauseTracker();
        t.Update(true, true, false);
        t.Update(true, false, false);
        Assert.Equal(FocusPauseAction.Resume, t.Update(true, false, true));
        Assert.False(t.Paused);
    }

    [Fact]
    public void SwitchingTheSettingOffWhileHeldResumes()
    {
        var t = new FocusPauseTracker();
        t.Update(true, true, false);
        t.Update(true, false, false);
        Assert.Equal(FocusPauseAction.Resume, t.Update(false, false, false));
    }

    [Fact]
    public void TheRowIsForComfortPlayersOrWhileOn()
    {
        Assert.True(FocusPauseSetting.ShowRow(new AppPrefs(), false)); // V200-6: always on
        Assert.True(FocusPauseSetting.ShowRow(new AppPrefs(), true));
        Assert.True(FocusPauseSetting.ShowRow(new AppPrefs { ComfortFeatures = true }, false));
    }

    [Fact]
    public void ThePauseMenuRowTogglesAndReportsTheChange()
    {
        var menu = new PauseMenu(new PlaySpeed());
        var setting = new FocusPauseSetting();
        menu.AddFocusPause(setting);
        menu.AddFocusPause(setting);
        Assert.Single(menu.Labels(), l => l.StartsWith("Pause in background", StringComparison.Ordinal));
        Assert.Contains("Pause in background: Off", menu.Labels());
    }

    [Fact]
    public void TheSettingRoundTripsAndResetToClassicClearsIt()
    {
        var root = Path.Combine(Path.GetTempPath(), "tg-focus-" + Guid.NewGuid().ToString("N"));
        try
        {
            var store = new PlayerSettingsStore(root);
            Assert.False(store.ReadPauseInBackground());
            store.SavePauseInBackground(true);
            Assert.True(new PlayerSettingsStore(root).ReadPauseInBackground());
            store.ClearHelpers();
            Assert.False(store.ReadPauseInBackground());
        }
        finally
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, true);
            }
        }
    }

    [Fact]
    public void TheFeatureIsAComfortPauseMenuEntryWithASettingsAddress()
    {
        var feature = FeatureCatalogue.All.Single(f => f.Id == "pause-in-background");
        Assert.Equal(FeatureKind.Comfort, feature.Kind);
        Assert.Equal(FeatureHome.PauseMenu, feature.Home);
        Assert.Contains(SettingsIndex.Search("alt-tab lock"), s => s.Id == "pause-in-background");
    }

    [Fact]
    public void OnlyTheSoloPlayerSessionAsksForTheFocusPause()
    {
        // Link games run in LinkPlaySession / WireLinkPlaySession, which never use the tracker (a paused cable would stall the partner).
        var player = Path.Combine(FindRoot(), "src", "Tallgrass.Player", "Sdl");
        foreach (var file in new[] { "LinkPlaySession.cs", "WireLinkPlaySession.cs" })
        {
            var path = Path.Combine(player, file);
            if (File.Exists(path))
            {
                Assert.DoesNotContain("FocusPause", File.ReadAllText(path), StringComparison.Ordinal);
            }
        }

        Assert.Contains("FocusPauseStep", File.ReadAllText(Path.Combine(player, "PlaySession.cs")), StringComparison.Ordinal);
    }

    private static string FindRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Tallgrass.sln")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new DirectoryNotFoundException("repo root");
    }
}
