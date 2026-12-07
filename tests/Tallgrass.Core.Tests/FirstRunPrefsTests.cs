using Tallgrass.Core;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V200-16: who gets the 3-screen first run. Only a new install (no prefs file and no games at start); finishing or
/// skipping clears it for good.</summary>
public class FirstRunPrefsTests
{
    private static string Root() => Path.Combine(Directory.CreateTempSubdirectory("tallgrass-v200-16-core-").FullName, "library");

    private static AppPrefs Upgrade(string root, IReadOnlyList<LibraryEntry> games) =>
        new AppPrefsStore(root).UpgradeSwitchDiet(new PlayerSettingsStore(root), new GameSettingsStore(root), games, "2.0.0");

    private static LibraryEntry Game() =>
        new(GameSystem.GameBoy, "Pokémon Red Version", "POKEMON RED", "USA", 1, "GameBoy/red.gb", "AA", DateTimeOffset.UnixEpoch, "red.gb");

    [Fact]
    public void ANewInstallGetsTheFirstRunWithTheDefaultsAndNoTour()
    {
        var root = Root();
        var prefs = Upgrade(root, []);
        Assert.True(prefs.FirstRunPending);
        Assert.False(prefs.TourPending);
        // The defaults that replace the old question: always-on features, every Extra off, this version's news already seen.
        Assert.Equal(PlayStyle.Comfortable, prefs.Style);
        Assert.Empty(prefs.ExtrasOn);
        Assert.Equal("2.0.0", prefs.LastSeenVersion);
        Assert.Equal(ThemeChoice.Dark, prefs.Theme);
        Assert.False(prefs.TvMode);

        var done = new AppPrefsStore(root).FinishFirstRun();
        Assert.False(done.FirstRunPending);
        Assert.False(new AppPrefsStore(root).ReadRaw().FirstRunPending);
        // A later start (the upgrade is a no-op now) never sets it again.
        Assert.False(Upgrade(root, []).FirstRunPending);
    }

    [Fact]
    public void ExistingInstallsNeverGetTheFirstRun()
    {
        // Games but no prefs file: the Home tour as before, no first run.
        var withGames = Upgrade(Root(), [Game()]);
        Assert.False(withGames.FirstRunPending);
        Assert.True(withGames.TourPending);

        // A 1.x prefs file (never answered, no games): an existing install.
        var root = Root();
        new AppPrefsStore(root).Save(new AppPrefs { LastSeenVersion = "1.40.0" });
        Assert.False(Upgrade(root, []).FirstRunPending);
    }
}
